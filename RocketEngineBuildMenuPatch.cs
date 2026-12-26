using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using TUNING;
using UnityEngine;

namespace OniUtils
{
    /// <summary>
    /// Exposes Spaced Out! cluster rocket engines directly in the "Rocketry" build menu (engines subcategory),
    /// allows placing/cancelling/deconstructing them without a Rocket Platform, and guards vanilla
    /// CraftInterface null-dereferences so standalone engines never throw NullReferenceExceptions.
    /// </summary>
    public static class RocketEngineBuildMenuHelper
    {
        private static readonly string[] ClusterEngineIds =
        {
            "CO2Engine",
            "SugarEngine",
            "SteamEngineCluster",
            "KeroseneEngineClusterSmall",
            "KeroseneEngineCluster",
            "BiodieselEngineCluster",
            "HydrogenEngineCluster",
            "HEPEngine"
        };

        private static readonly HashedString RocketryCategory = new HashedString("Rocketry");
        private const string EnginesSubcategory = "engines";

        public static void RegisterClusterEngines()
        {
            int catIdx = BUILDINGS.PLANORDER.FindIndex(p => p.category == RocketryCategory);
            if (catIdx < 0)
            {
                return;
            }

            List<KeyValuePair<string, string>> entries = BUILDINGS.PLANORDER[catIdx].buildingAndSubcategoryData;
            int added = 0;

            for (int i = 0; i < ClusterEngineIds.Length; i++)
            {
                string id = ClusterEngineIds[i];
                BuildingDef def = Assets.GetBuildingDef(id);
                if (def == null || !def.IsAvailable())
                {
                    continue;
                }

                def.ShowInBuildMenu = true;
                def.Cancellable = true;
                def.BuildLocationRule = BuildLocationRule.Anywhere;

                bool alreadyInPlan = false;
                for (int j = 0; j < entries.Count; j++)
                {
                    if (entries[j].Key == id)
                    {
                        alreadyInPlan = true;
                        break;
                    }
                }

                if (!alreadyInPlan)
                {
                    ModUtil.AddBuildingToPlanScreen(RocketryCategory, id, EnginesSubcategory, "Gantry", ModUtil.BuildingOrdering.After);
                    added++;
                }

                if (!BUILDINGS.PLANSUBCATEGORYSORTING.ContainsKey(id))
                {
                    BUILDINGS.PLANSUBCATEGORYSORTING[id] = EnginesSubcategory;
                }
            }

            if (added > 0)
            {
                Debug.Log($"[Oni-Utils] Exposed {added} rocket engine(s) in the Rocketry build menu.");
            }
        }
    }

    [HarmonyPatch(typeof(GeneratedBuildings), nameof(GeneratedBuildings.LoadGeneratedBuildings))]
    public static class GeneratedBuildings_LoadGeneratedBuildings_RocketEnginesPatch
    {
        public static void Postfix()
        {
            RocketEngineBuildMenuHelper.RegisterClusterEngines();
        }
    }

    // Because we exposed cluster rocket engines in BUILDINGS.PLANORDER, CodexEntryGenerator
    // generates their entries during GenerateEntriesForBuildingsInCategory() and then
    // GenerateDLC1RocketryEntries() tries to add them a second time, throwing ArgumentException.
    // Reuse the existing CodexEntry when present so DLC1 rocketry stats still append cleanly.
    [HarmonyPatch(typeof(CodexEntryGenerator), "GenerateDLC1RocketryEntries")]
    public static class CodexEntryGenerator_GenerateDLC1RocketryEntries_NoDupPatch
    {
        private static readonly MethodInfo GenerateSingleBuildingEntryMethod =
            AccessTools.Method(typeof(CodexEntryGenerator), "GenerateSingleBuildingEntry", new[] { typeof(BuildingDef), typeof(string) });

        private static readonly MethodInfo GetOrGenerateMethod =
            AccessTools.Method(typeof(CodexEntryGenerator_GenerateDLC1RocketryEntries_NoDupPatch), nameof(GetOrGenerateSingleBuildingEntry));

        public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            foreach (CodeInstruction inst in instructions)
            {
                if (inst.Calls(GenerateSingleBuildingEntryMethod))
                {
                    yield return new CodeInstruction(OpCodes.Call, GetOrGenerateMethod);
                }
                else
                {
                    yield return inst;
                }
            }
        }

        private static CodexEntry GetOrGenerateSingleBuildingEntry(BuildingDef def, string categoryEntryID)
        {
            if (def != null)
            {
                string key = CodexCache.FormatLinkID(def.PrefabID);
                if (CodexCache.entries != null && CodexCache.entries.TryGetValue(key, out CodexEntry existing) && existing != null)
                {
                    return existing;
                }
            }

            return (CodexEntry)GenerateSingleBuildingEntryMethod.Invoke(null, new object[] { def, categoryEntryID });
        }
    }

    // Guard CraftInterface null access when a rocket module is spawned without a LaunchPad.
    // Uses a Transpiler so base.OnCleanUp() executes normally without virtual-dispatch recursion.
    [HarmonyPatch(typeof(RocketModuleCluster), "OnCleanUp")]
    public static class RocketModuleCluster_OnCleanUp_NullSafePatch
    {
        private static readonly MethodInfo RemoveModuleMethod =
            AccessTools.Method(typeof(CraftModuleInterface), nameof(CraftModuleInterface.RemoveModule));

        private static readonly MethodInfo SafeRemoveModuleMethod =
            AccessTools.Method(typeof(RocketModuleCluster_OnCleanUp_NullSafePatch), nameof(SafeRemoveModule));

        public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            foreach (CodeInstruction inst in instructions)
            {
                if (inst.Calls(RemoveModuleMethod))
                {
                    yield return new CodeInstruction(OpCodes.Call, SafeRemoveModuleMethod);
                }
                else
                {
                    yield return inst;
                }
            }
        }

        private static void SafeRemoveModule(CraftModuleInterface craftInterface, RocketModuleCluster module)
        {
            if (craftInterface != null)
            {
                craftInterface.RemoveModule(module);
            }
        }
    }

    [HarmonyPatch(typeof(RocketModuleCluster), nameof(RocketModuleCluster.FindLaunchConditionManager))]
    public static class RocketModuleCluster_FindLaunchConditionManager_NullSafePatch
    {
        public static bool Prefix(RocketModuleCluster __instance, ref LaunchConditionManager __result)
        {
            if (__instance != null && __instance.CraftInterface == null)
            {
                __result = null;
                return false;
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(RocketModuleCluster), "RegisterWithCraftModuleInterface")]
    public static class RocketModuleCluster_RegisterWithCraftModuleInterface_NullSafePatch
    {
        public static bool Prefix(RocketModuleCluster __instance)
        {
            if (__instance == null)
            {
                return false;
            }

            AttachableBuilding attachable = __instance.GetComponent<AttachableBuilding>();
            if (attachable == null)
            {
                return false;
            }

            ListPool<GameObject, FunctionScope>.PooledList pooledList = ListPool<GameObject, FunctionScope>.Allocate();
            AttachableBuilding.CollectAttachedBuildings(attachable, pooledList);
            foreach (GameObject item in pooledList)
            {
                if (item == __instance.gameObject)
                {
                    continue;
                }

                RocketModuleCluster other = item.GetComponent<RocketModuleCluster>();
                if (other != null && other.CraftInterface != null)
                {
                    other.CraftInterface.AddModule(__instance);
                    break;
                }
            }
            pooledList.Recycle();
            return false;
        }
    }

    // ReorderableBuilding.OnSpawn reads component.CraftInterface.CurrentPad unconditionally;
    // swap the CraftInterface getter call with a null-safe check so standalone modules initialize cleanly.
    [HarmonyPatch(typeof(ReorderableBuilding), "OnSpawn")]
    public static class ReorderableBuilding_OnSpawn_NullSafePatch
    {
        private static readonly MethodInfo GetCraftInterfaceMethod =
            AccessTools.PropertyGetter(typeof(RocketModuleCluster), nameof(RocketModuleCluster.CraftInterface));

        private static readonly MethodInfo GetCurrentPadMethod =
            AccessTools.PropertyGetter(typeof(CraftModuleInterface), nameof(CraftModuleInterface.CurrentPad));

        private static readonly MethodInfo SafeGetCurrentPadMethod =
            AccessTools.Method(typeof(ReorderableBuilding_OnSpawn_NullSafePatch), nameof(SafeGetCurrentPad));

        public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            List<CodeInstruction> list = new List<CodeInstruction>(instructions);
            for (int i = 0; i < list.Count - 1; i++)
            {
                if (list[i].Calls(GetCraftInterfaceMethod) && list[i + 1].Calls(GetCurrentPadMethod))
                {
                    list[i] = new CodeInstruction(OpCodes.Call, SafeGetCurrentPadMethod);
                    list.RemoveAt(i + 1);
                    break;
                }
            }
            return list;
        }

        private static LaunchPad SafeGetCurrentPad(RocketModuleCluster module)
        {
            return module != null && module.CraftInterface != null
                ? module.CraftInterface.CurrentPad
                : null;
        }
    }

    [HarmonyPatch(typeof(RocketEngineCluster.States), "IsReadyToLaunch")]
    public static class RocketEngineCluster_IsReadyToLaunch_NullSafePatch
    {
        public static bool Prefix(RocketEngineCluster.StatesInstance smi, ref bool __result)
        {
            RocketModuleCluster mod = smi != null ? smi.GetComponent<RocketModuleCluster>() : null;
            if (mod == null || mod.CraftInterface == null)
            {
                __result = false;
                return false;
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(RocketEngineCluster.StatesInstance), nameof(RocketEngineCluster.StatesInstance.BeginBurn))]
    public static class RocketEngineCluster_BeginBurn_NullSafePatch
    {
        public static bool Prefix(RocketEngineCluster.StatesInstance __instance)
        {
            RocketModuleCluster mod = __instance != null && __instance.master != null
                ? __instance.master.GetComponent<RocketModuleCluster>()
                : null;
            return mod != null && mod.CraftInterface != null;
        }
    }

    // RocketLaunchConditionVisualizerEffect.OnPostRender dereferences component.CraftInterface.GetPassengerModule()
    // when a standalone RocketModuleCluster (or its blueprint) is selected without a LaunchPad.
    [HarmonyPatch(typeof(RocketLaunchConditionVisualizerEffect), "OnPostRender")]
    public static class RocketLaunchConditionVisualizerEffect_OnPostRender_NullSafePatch
    {
        private static readonly MethodInfo GetCraftInterfaceMethod =
            AccessTools.PropertyGetter(typeof(RocketModuleCluster), nameof(RocketModuleCluster.CraftInterface));

        private static readonly MethodInfo GetPassengerModuleMethod =
            AccessTools.Method(typeof(CraftModuleInterface), nameof(CraftModuleInterface.GetPassengerModule));

        private static readonly MethodInfo SafeGetPassengerModuleMethod =
            AccessTools.Method(typeof(RocketLaunchConditionVisualizerEffect_OnPostRender_NullSafePatch), nameof(SafeGetPassengerModule));

        public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            List<CodeInstruction> list = new List<CodeInstruction>(instructions);
            for (int i = 0; i < list.Count - 1; i++)
            {
                if (list[i].Calls(GetCraftInterfaceMethod) && list[i + 1].Calls(GetPassengerModuleMethod))
                {
                    list[i] = new CodeInstruction(OpCodes.Call, SafeGetPassengerModuleMethod);
                    list.RemoveAt(i + 1);
                    break;
                }
            }
            return list;
        }

        private static PassengerRocketModule SafeGetPassengerModule(RocketModuleCluster module)
        {
            return module != null && module.CraftInterface != null
                ? module.CraftInterface.GetPassengerModule()
                : null;
        }
    }

    // RocketSimpleInfoPanel.GetRocketStuffFromTarget dereferences craftModuleInterface.GetComponent<Clustercraft>()
    // when a standalone RocketModuleCluster is selected without a LaunchPad.
    [HarmonyPatch(typeof(RocketSimpleInfoPanel), nameof(RocketSimpleInfoPanel.GetRocketStuffFromTarget))]
    public static class RocketSimpleInfoPanel_GetRocketStuffFromTarget_NullSafePatch
    {
        public static bool Prefix(
            GameObject selectedTarget,
            ref RocketModuleCluster rocketModuleCluster,
            ref Clustercraft clusterCraft,
            ref CraftModuleInterface craftModuleInterface)
        {
            if (selectedTarget == null)
            {
                rocketModuleCluster = null;
                clusterCraft = null;
                craftModuleInterface = null;
                return false;
            }

            rocketModuleCluster = selectedTarget.GetComponent<RocketModuleCluster>();
            clusterCraft = selectedTarget.GetComponent<Clustercraft>();
            craftModuleInterface = null;

            if (rocketModuleCluster != null)
            {
                craftModuleInterface = rocketModuleCluster.CraftInterface;
                if (clusterCraft == null && craftModuleInterface != null)
                {
                    clusterCraft = craftModuleInterface.GetComponent<Clustercraft>();
                }
            }
            else if (clusterCraft != null)
            {
                craftModuleInterface = clusterCraft.ModuleInterface;
            }

            return false;
        }
    }

    // Prevent LaunchButtonSideScreen.SetTarget from dereferencing CraftInterface == null on standalone rocket modules.
    [HarmonyPatch(typeof(LaunchButtonSideScreen), nameof(LaunchButtonSideScreen.IsValidForTarget))]
    public static class LaunchButtonSideScreen_IsValidForTarget_NullSafePatch
    {
        public static void Postfix(GameObject target, ref bool __result)
        {
            if (__result
                && target != null
                && target.TryGetComponent<RocketModuleCluster>(out RocketModuleCluster rmc)
                && rmc.CraftInterface == null
                && target.GetComponent<LaunchPad>() == null)
            {
                __result = false;
            }
        }
    }

    // Prevent RocketInteriorSectionSideScreen.SetTarget from calling moduleInterface.Unsubscribe_obsolete when CraftInterface == null.
    [HarmonyPatch(typeof(RocketInteriorSectionSideScreen), nameof(RocketInteriorSectionSideScreen.IsValidForTarget))]
    public static class RocketInteriorSectionSideScreen_IsValidForTarget_NullSafePatch
    {
        public static void Postfix(GameObject target, ref bool __result)
        {
            if (__result
                && target != null
                && target.TryGetComponent<RocketModuleCluster>(out RocketModuleCluster rmc)
                && rmc.CraftInterface == null
                && target.GetComponent<Clustercraft>() == null
                && target.GetComponent<ClustercraftInteriorDoor>() == null
                && target.GetComponent<RocketControlStation>() == null)
            {
                __result = false;
            }
        }
    }

    [HarmonyPatch(typeof(ReorderableBuilding), "RocketSpecificPostAdd")]
    public static class ReorderableBuilding_RocketSpecificPostAdd_NullSafePatch
    {
        public static bool Prefix(ReorderableBuilding __instance, GameObject obj)
        {
            if (__instance == null || obj == null)
            {
                return false;
            }

            RocketModuleCluster self = __instance.GetComponent<RocketModuleCluster>();
            return self == null || self.CraftInterface != null;
        }
    }

    [HarmonyPatch(typeof(ReorderableBuilding), nameof(ReorderableBuilding.ConvertModule))]
    public static class ReorderableBuilding_ConvertModule_NullSafePatch
    {
        private static readonly MethodInfo AddModuleMethod =
            AccessTools.Method(typeof(CraftModuleInterface), nameof(CraftModuleInterface.AddModule));

        private static readonly MethodInfo SafeAddModuleMethod =
            AccessTools.Method(typeof(ReorderableBuilding_ConvertModule_NullSafePatch), nameof(SafeAddModule));

        public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            foreach (CodeInstruction inst in instructions)
            {
                if (inst.Calls(AddModuleMethod))
                {
                    yield return new CodeInstruction(OpCodes.Call, SafeAddModuleMethod);
                }
                else
                {
                    yield return inst;
                }
            }
        }

        private static void SafeAddModule(CraftModuleInterface craftInterface, RocketModuleCluster module)
        {
            if (craftInterface != null)
            {
                craftInterface.AddModule(module);
            }
        }
    }

    internal static class LaunchableRocketClusterNullGuard
    {
        public static bool HasNullCraftInterface(LaunchableRocketCluster.StatesInstance smi)
        {
            if (smi == null || smi.master == null)
            {
                return true;
            }

            RocketModuleCluster rmc = smi.master.GetComponent<RocketModuleCluster>();
            return rmc == null || rmc.CraftInterface == null;
        }
    }

    [HarmonyPatch(typeof(LaunchableRocketCluster.StatesInstance), nameof(LaunchableRocketCluster.StatesInstance.IsGrounded))]
    public static class LaunchableRocketCluster_IsGrounded_NullSafePatch
    {
        public static bool Prefix(LaunchableRocketCluster.StatesInstance __instance, ref bool __result)
        {
            if (LaunchableRocketClusterNullGuard.HasNullCraftInterface(__instance))
            {
                __result = true;
                return false;
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(LaunchableRocketCluster.StatesInstance), nameof(LaunchableRocketCluster.StatesInstance.IsNotSpaceBound))]
    public static class LaunchableRocketCluster_IsNotSpaceBound_NullSafePatch
    {
        public static bool Prefix(LaunchableRocketCluster.StatesInstance __instance, ref bool __result)
        {
            if (LaunchableRocketClusterNullGuard.HasNullCraftInterface(__instance))
            {
                __result = true;
                return false;
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(LaunchableRocketCluster.StatesInstance), nameof(LaunchableRocketCluster.StatesInstance.IsNotGroundBound))]
    public static class LaunchableRocketCluster_IsNotGroundBound_NullSafePatch
    {
        public static bool Prefix(LaunchableRocketCluster.StatesInstance __instance, ref bool __result)
        {
            if (LaunchableRocketClusterNullGuard.HasNullCraftInterface(__instance))
            {
                __result = false;
                return false;
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(LaunchableRocketCluster.StatesInstance), nameof(LaunchableRocketCluster.StatesInstance.FinalizeLanding))]
    public static class LaunchableRocketCluster_FinalizeLanding_NullSafePatch
    {
        private static readonly MethodInfo SetDistanceAboveGround =
            AccessTools.PropertySetter(typeof(LaunchableRocketCluster.StatesInstance), "DistanceAboveGround");

        private static readonly MethodInfo SetRocketSpeed =
            AccessTools.PropertySetter(typeof(LaunchableRocketCluster), nameof(LaunchableRocketCluster.rocketSpeed));

        public static bool Prefix(LaunchableRocketCluster.StatesInstance __instance)
        {
            if (!LaunchableRocketClusterNullGuard.HasNullCraftInterface(__instance))
            {
                return true;
            }

            if (__instance != null && __instance.master != null)
            {
                if (__instance.master.TryGetComponent<KSelectable>(out KSelectable sel))
                {
                    sel.IsSelectable = true;
                }
                SetRocketSpeed?.Invoke(__instance.master, new object[] { 0f });
                SetDistanceAboveGround?.Invoke(__instance, new object[] { 0f });
            }
            return false;
        }
    }

    // RocketHeightLimit dereferences component.CraftInterface.MaxHeight / .RocketHeight / .GetEngine()
    // unconditionally when opening SelectModuleSideScreen (e.g. changing material / replacing module)
    // on a standalone rocket engine without a LaunchPad.
    [HarmonyPatch(typeof(RocketHeightLimit), nameof(RocketHeightLimit.EvaluateCondition))]
    public static class RocketHeightLimit_EvaluateCondition_NullSafePatch
    {
        public static bool Prefix(
            GameObject existingModule,
            BuildingDef selectedPart,
            SelectModuleCondition.SelectionContext selectionContext,
            ref bool __result)
        {
            if (existingModule == null || selectedPart == null)
            {
                return true;
            }

            if (!existingModule.TryGetComponent<RocketModuleCluster>(out RocketModuleCluster rmc) || rmc.CraftInterface != null)
            {
                return true;
            }

            int maxHeight = ROCKETRY.ROCKET_HEIGHT.MAX_MODULE_STACK_HEIGHT;
            RocketEngineCluster selectedEngine = selectedPart.BuildingComplete != null
                ? selectedPart.BuildingComplete.GetComponent<RocketEngineCluster>()
                : null;
            if (selectedEngine != null && (selectionContext == SelectModuleCondition.SelectionContext.ReplaceModule || selectionContext == SelectModuleCondition.SelectionContext.AddModuleBelow))
            {
                maxHeight = selectedEngine.maxHeight;
            }

            if (maxHeight == -1)
            {
                __result = true;
                return false;
            }

            int totalHeight = selectedPart.HeightInCells;
            if (selectionContext != SelectModuleCondition.SelectionContext.ReplaceModule
                && existingModule.TryGetComponent<Building>(out Building existingBuilding)
                && existingBuilding.Def != null)
            {
                totalHeight += existingBuilding.Def.HeightInCells;
            }

            __result = totalHeight <= maxHeight;
            return false;
        }
    }

    [HarmonyPatch(typeof(RocketHeightLimit), nameof(RocketHeightLimit.GetStatusTooltip))]
    public static class RocketHeightLimit_GetStatusTooltip_NullSafePatch
    {
        public static bool Prefix(bool ready, GameObject moduleBase, ref string __result)
        {
            if (moduleBase != null
                && moduleBase.TryGetComponent<RocketModuleCluster>(out RocketModuleCluster rmc)
                && rmc.CraftInterface != null)
            {
                return true;
            }

            __result = ready
                ? STRINGS.UI.UISIDESCREENS.SELECTMODULESIDESCREEN.CONSTRAINTS.MAX_HEIGHT.COMPLETE
                : STRINGS.UI.UISIDESCREENS.SELECTMODULESIDESCREEN.CONSTRAINTS.MAX_HEIGHT.FAILED;
            return false;
        }
    }
}
