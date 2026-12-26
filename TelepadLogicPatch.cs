using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using KSerialization;
using UnityEngine;

namespace OniUtils
{
    internal static class TelepadLogicPortsConfig
    {
        public static readonly HashedString TriggerPrintPortId = new HashedString("OniUtils_TriggerPrint");
        public static readonly HashedString PrintAvailablePortId = new HashedString("OniUtils_PrintAvailable");

        public static readonly CellOffset TriggerInputOffset = new CellOffset(-1, 0);
        public static readonly CellOffset AvailableOutputOffset = new CellOffset(1, 0);

        public static LogicPorts.Port CreateInputPort()
        {
            return LogicPorts.Port.InputPort(
                TriggerPrintPortId,
                TriggerInputOffset,
                "随机打印",
                "若有可用打印物，在上升沿立即随机打印一项",
                "等待触发信号",
                show_wire_missing_icon: false,
                display_custom_name: true);
        }

        public static LogicPorts.Port CreateOutputPort()
        {
            return LogicPorts.Port.OutputPort(
                PrintAvailablePortId,
                AvailableOutputOffset,
                "新打印物就绪",
                "存在未领取的新打印物",
                "无可用打印物",
                show_wire_missing_icon: false,
                display_custom_name: true);
        }

        public static void ApplyToBuildingDef(BuildingDef def)
        {
            if (def == null)
            {
                return;
            }

            if (def.LogicInputPorts == null)
            {
                def.LogicInputPorts = new List<LogicPorts.Port>();
            }
            if (!def.LogicInputPorts.Exists(p => p.id == TriggerPrintPortId))
            {
                def.LogicInputPorts.Add(CreateInputPort());
            }

            if (def.LogicOutputPorts == null)
            {
                def.LogicOutputPorts = new List<LogicPorts.Port>();
            }
            if (!def.LogicOutputPorts.Exists(p => p.id == PrintAvailablePortId))
            {
                def.LogicOutputPorts.Add(CreateOutputPort());
            }

            if (!string.IsNullOrEmpty(def.PrefabID))
            {
                GeneratedBuildings.RegisterWithOverlay(OverlayModes.Logic.HighlightItemIDs, def.PrefabID);
            }
        }
    }

    /// <summary>
    /// Equips the Printing Pod (and Spaced Out Mini-Pod) with automation I/O:
    ///   - Output port (green while Immigration has an unclaimed print ready and pod is operational).
    ///   - Input port (rising edge immediately delivers one random print item or duplicant).
    /// </summary>
    [SerializationConfig(MemberSerialization.OptIn)]
    public class TelepadLogicController : KMonoBehaviour, ISaveLoadable
    {
        private static readonly Action<object, object> OnLogicValueChangedDelegate = (object component, object data) =>
        {
            ((TelepadLogicController)component).OnLogicValueChanged(data);
        };

        private static readonly Action<object, object> OnOperationalChangedDelegate = (object component, object data) =>
        {
            ((TelepadLogicController)component).SyncOutputSignal(force: false);
        };

        private static readonly FieldInfo ContainersField =
            AccessTools.Field(typeof(CharacterSelectionController), "containers");

        [MyCmpGet]
        private Telepad telepad = null;

        [MyCmpGet]
        private LogicPorts ports = null;

        [MyCmpGet]
        private Operational operational = null;

        [Serialize]
        private bool lastInputActive;

        private int lastSentOutput = -1;
        private bool isAutoPrinting;

        protected override void OnSpawn()
        {
            base.OnSpawn();
            Subscribe((int)GameHashes.LogicEvent, OnLogicValueChangedDelegate, this);
            Subscribe((int)GameHashes.OperationalChanged, OnOperationalChangedDelegate, this);
            SyncOutputSignal(force: true);
        }

        public bool IsPrintAvailable()
        {
            if (telepad == null || Immigration.Instance == null || !Immigration.Instance.ImmigrantsAvailable)
            {
                return false;
            }

            if (operational != null && !operational.IsOperational)
            {
                return false;
            }

            if (GameFlowManager.Instance != null && GameFlowManager.Instance.IsGameOver())
            {
                return false;
            }

            return true;
        }

        public void SyncOutputSignal(bool force = false)
        {
            if (ports == null || gameObject == null)
            {
                return;
            }

            int signal = IsPrintAvailable() ? 1 : 0;
            if (!force && signal == lastSentOutput)
            {
                return;
            }

            lastSentOutput = signal;
            ports.SendSignal(TelepadLogicPortsConfig.PrintAvailablePortId, signal);
        }

        private void OnLogicValueChanged(object data)
        {
            if (this == null || gameObject == null || ports == null || !(data is LogicValueChanged changed))
            {
                return;
            }

            if (changed.portID != TelepadLogicPortsConfig.TriggerPrintPortId)
            {
                return;
            }

            bool isActive = LogicCircuitNetwork.IsBitActive(0, changed.newValue);
            bool isRisingEdge = isActive && !lastInputActive;
            lastInputActive = isActive;

            if (isRisingEdge && !isAutoPrinting)
            {
                TryAutoPrintRandom();
            }
        }

        private void TryAutoPrintRandom()
        {
            if (!IsPrintAvailable())
            {
                return;
            }

            isAutoPrinting = true;
            try
            {
                ITelepadDeliverable deliverable = PrintingPodBiasHelper.CreateRandomDeliverableForAutomation(out string displayName);
                if (deliverable == null)
                {
                    return;
                }

                telepad.OnAcceptDelivery(deliverable);
                CloseOpenImmigrantScreenIfShowing(telepad);
                SyncOutputSignal(force: true);

                if (PopFXManager.Instance != null && !string.IsNullOrEmpty(displayName))
                {
                    PopFXManager.Instance.SpawnFX(
                        PopFXManager.Instance.sprite_Plus,
                        displayName,
                        telepad.transform,
                        Vector3.up);
                }
            }
            finally
            {
                isAutoPrinting = false;
            }
        }

        private static void CloseOpenImmigrantScreenIfShowing(Telepad activeTelepad)
        {
            ImmigrantScreen screen = ImmigrantScreen.instance;
            if (screen == null || activeTelepad == null || screen.Telepad != activeTelepad)
            {
                return;
            }

            if (screen.gameObject.activeSelf)
            {
                screen.Show(show: false);
            }

            if (ContainersField?.GetValue(screen) is List<ITelepadDeliverableContainer> containers && containers.Count > 0)
            {
                for (int i = 0; i < containers.Count; i++)
                {
                    GameObject go = containers[i]?.GetGameObject();
                    if (go != null)
                    {
                        UnityEngine.Object.Destroy(go);
                    }
                }
                containers.Clear();
            }
        }
    }

    [HarmonyPatch(typeof(HeadquartersConfig), nameof(HeadquartersConfig.CreateBuildingDef))]
    public static class HeadquartersConfig_CreateBuildingDef_LogicPatch
    {
        public static void Postfix(BuildingDef __result)
        {
            TelepadLogicPortsConfig.ApplyToBuildingDef(__result);
        }
    }

    [HarmonyPatch(typeof(ExobaseHeadquartersConfig), nameof(ExobaseHeadquartersConfig.CreateBuildingDef))]
    public static class ExobaseHeadquartersConfig_CreateBuildingDef_LogicPatch
    {
        public static void Postfix(BuildingDef __result)
        {
            TelepadLogicPortsConfig.ApplyToBuildingDef(__result);
        }
    }

    [HarmonyPatch(typeof(Telepad), "OnPrefabInit")]
    public static class Telepad_OnPrefabInit_LogicPatch
    {
        public static void Postfix(Telepad __instance)
        {
            if (__instance != null)
            {
                __instance.gameObject.AddOrGet<TelepadLogicController>();
            }
        }
    }

    [HarmonyPatch(typeof(Telepad), nameof(Telepad.Update))]
    public static class Telepad_Update_LogicPatch
    {
        public static void Postfix(Telepad __instance)
        {
            if (__instance != null && __instance.TryGetComponent(out TelepadLogicController controller))
            {
                controller.SyncOutputSignal(force: false);
            }
        }
    }

    [HarmonyPatch(typeof(Telepad), nameof(Telepad.OnAcceptDelivery))]
    public static class Telepad_OnAcceptDelivery_LogicPatch
    {
        public static void Postfix(Telepad __instance)
        {
            if (__instance != null && __instance.TryGetComponent(out TelepadLogicController controller))
            {
                controller.SyncOutputSignal(force: true);
            }
        }
    }

    [HarmonyPatch(typeof(Telepad), nameof(Telepad.RejectAll))]
    public static class Telepad_RejectAll_LogicPatch
    {
        public static void Postfix(Telepad __instance)
        {
            if (__instance != null && __instance.TryGetComponent(out TelepadLogicController controller))
            {
                controller.SyncOutputSignal(force: true);
            }
        }
    }
}
