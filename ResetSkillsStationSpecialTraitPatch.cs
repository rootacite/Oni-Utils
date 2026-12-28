using System;
using System.Collections.Generic;
using HarmonyLib;
using KSerialization;
using STRINGS;
using UnityEngine;

namespace OniUtils
{
    public static class ResetSkillsStationSpecialTrait
    {
        public const string TitleKey = "STRINGS.ONIUTILS.SIDESCREEN.RESETSKILL_SPECIALTRAIT_TITLE";
        public const float RerollPowerMultiplier = 2f;
        public const float RerollTimeMultiplier = 2f;

        public static void RegisterStrings()
        {
            Strings.Add(TitleKey, "涤除模式");
        }
    }

    [SerializationConfig(KSerialization.MemberSerialization.OptIn)]
    public sealed class ResetSkillsStationSpecialTraitMode : KMonoBehaviour, ICheckboxControl, ISaveLoadable
    {
        [MyCmpGet]
        private ResetSkillsStation station = null;

        [MyCmpGet]
        private EnergyConsumer energyConsumer = null;

        [MyCmpGet]
        private Building building = null;

        [KSerialization.Serialize]
        private bool rerollSpecialTrait;

        private float baseWorkTime = 180f;
        private float baseWattage = 480f;
        private bool baseValuesCaptured;

        public bool RerollSpecialTrait => rerollSpecialTrait;

        public string CheckboxTitleKey => ResetSkillsStationSpecialTrait.TitleKey;
        public string CheckboxLabel => "改变特殊特性";
        public string CheckboxTooltip => "勾选后，功率与工作时间均翻倍（960瓦 / 360秒）；完成后不再重置技能点，而是为该复制人随机赋予一个特殊特性（若已拥有则替换为不同的特性）。";

        private static readonly Action<object, object> OnCopySettingsDelegate = (object component, object data) =>
        {
            ((ResetSkillsStationSpecialTraitMode)component).OnCopySettings(data);
        };

        protected override void OnPrefabInit()
        {
            base.OnPrefabInit();
            Subscribe(-905833192, OnCopySettingsDelegate, this);
        }

        protected override void OnSpawn()
        {
            base.OnSpawn();
            CaptureBaseValues();
            ApplyModeModifiers(resetRemaining: false);
        }

        private void CaptureBaseValues()
        {
            if (baseValuesCaptured)
            {
                return;
            }

            if (station != null && station.workTime > 0f)
            {
                baseWorkTime = station.workTime;
            }
            if (building != null && building.Def != null && building.Def.EnergyConsumptionWhenActive > 0f)
            {
                baseWattage = building.Def.EnergyConsumptionWhenActive;
            }
            else if (energyConsumer != null && energyConsumer.BaseWattageRating > 0f)
            {
                baseWattage = energyConsumer.BaseWattageRating;
            }

            baseValuesCaptured = true;
        }

        public void ApplyModeModifiers(bool resetRemaining = false)
        {
            CaptureBaseValues();
            float timeMult = rerollSpecialTrait ? ResetSkillsStationSpecialTrait.RerollTimeMultiplier : 1f;
            float powerMult = rerollSpecialTrait ? ResetSkillsStationSpecialTrait.RerollPowerMultiplier : 1f;
            float targetWorkTime = baseWorkTime * timeMult;

            if (station != null)
            {
                float oldWorkTime = station.workTime;
                station.workTime = targetWorkTime;
                if (resetRemaining
                    || float.IsInfinity(station.WorkTimeRemaining)
                    || float.IsNaN(station.WorkTimeRemaining)
                    || station.WorkTimeRemaining <= 0f
                    || station.WorkTimeRemaining > targetWorkTime)
                {
                    station.WorkTimeRemaining = targetWorkTime;
                }
                else if (oldWorkTime > 0f && Mathf.Abs(station.WorkTimeRemaining - oldWorkTime) < 0.01f)
                {
                    // Idle station previously initialized to old workTime (e.g. 180s -> 360s)
                    station.WorkTimeRemaining = targetWorkTime;
                }
            }
            if (energyConsumer != null)
            {
                energyConsumer.BaseWattageRating = baseWattage * powerMult;
            }
        }

        private void OnCopySettings(object data)
        {
            if (data is GameObject sourceGo && sourceGo.TryGetComponent(out ResetSkillsStationSpecialTraitMode src) && src != null)
            {
                SetCheckboxValue(src.rerollSpecialTrait);
            }
        }

        public bool GetCheckboxValue()
        {
            return rerollSpecialTrait;
        }

        public void SetCheckboxValue(bool value)
        {
            if (rerollSpecialTrait == value)
            {
                return;
            }

            rerollSpecialTrait = value;
            ApplyModeModifiers(resetRemaining: true);
        }
    }

    [HarmonyPatch(typeof(ResetSkillsStationConfig), nameof(ResetSkillsStationConfig.ConfigureBuildingTemplate))]
    public static class ResetSkillsStationConfig_ConfigureBuildingTemplate_SpecialTrait_Patch
    {
        public static void Postfix(GameObject go)
        {
            if (go != null)
            {
                go.AddOrGet<ResetSkillsStationSpecialTraitMode>();
            }
        }
    }

    [HarmonyPatch(typeof(ResetSkillsStation), "OnStartWork")]
    public static class ResetSkillsStation_OnStartWork_SpecialTrait_Patch
    {
        public static void Prefix(ResetSkillsStation __instance)
        {
            if (__instance != null && __instance.TryGetComponent(out ResetSkillsStationSpecialTraitMode mode) && mode != null)
            {
                mode.ApplyModeModifiers();
            }
        }
    }

    [HarmonyPatch(typeof(ResetSkillsStation), "OnCompleteWork")]
    public static class ResetSkillsStation_OnCompleteWork_SpecialTrait_Patch
    {
        public static bool Prefix(ResetSkillsStation __instance, WorkerBase worker)
        {
            if (__instance == null || worker == null)
            {
                return true;
            }

            if (!__instance.TryGetComponent(out ResetSkillsStationSpecialTraitMode mode) || mode == null || !mode.RerollSpecialTrait)
            {
                return true;
            }

            if (__instance.assignable != null)
            {
                __instance.assignable.Unassign();
            }

            Notifier notifier = worker.GetComponent<Notifier>();
            if (worker.gameObject.PrefabID() != MinionConfig.ID)
            {
                if (notifier != null)
                {
                    Notification skipNotice = new Notification(
                        "无法改造特殊特性",
                        NotificationType.Neutral,
                        (List<Notification> _, object _) => "当前仅标准复制人可通过技能涤除器改变特殊特性。技能点未受影响。");
                    notifier.Add(skipNotice);
                }
                return false;
            }

            SpecialTraits.SpecialTraitDef newTrait = SpecialTraits.AssignRandomSpecialTrait(worker.gameObject);
            if (newTrait != null)
            {
                if (PopFXManager.Instance != null)
                {
                    PopFXManager.Instance.SpawnFX(
                        PopFXManager.Instance.sprite_Plus,
                        "新特性：" + newTrait.Name,
                        worker.transform,
                        Vector3.up * 2f);
                }

                if (notifier != null)
                {
                    string traitName = newTrait.Name;
                    string traitDesc = newTrait.Description;
                    string workerName = worker.GetProperName();
                    Notification notification = new Notification(
                        $"特殊特性已变更：{traitName}",
                        NotificationType.Good,
                        (List<Notification> _, object _) => $"{workerName} 获得了特殊特性【{traitName}】\n{traitDesc}");
                    notifier.Add(notification);
                }
            }

            return false;
        }
    }
}
