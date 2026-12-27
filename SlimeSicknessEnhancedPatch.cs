using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Klei.AI;
using STRINGS;
using TUNING;
using UnityEngine;

namespace OniUtils
{
    public static class SlimeSicknessEnhanced
    {
        public const float SicknessDurationCycles = 10f;
        public const float SicknessDurationSeconds = 6000f;
        public const float BreathMaxPenaltyPerCycle = -16f;
        public const float MinOxygenThresholdBonusKgPerCycle = 0.20f;

        internal static readonly FieldInfo SicknessDurationField =
            AccessTools.Field(typeof(Sickness), "sicknessDuration");

        internal static readonly MethodInfo AddSicknessComponentMethod =
            AccessTools.Method(typeof(Sickness), "AddSicknessComponent");

        internal static readonly AccessTools.FieldRef<SuffocationMonitor.Instance, AmountInstance> SuffocationBreathRef =
            AccessTools.FieldRefAccess<SuffocationMonitor.Instance, AmountInstance>("breath");

        public static readonly Chore.Precondition HasLungCapacity = new Chore.Precondition
        {
            id = "OniUtils_HasLungCapacity",
            description = "仍有肺活量",
            fn = delegate(ref Chore.Precondition.Context context, object data)
            {
                GameObject target = data as GameObject;
                if (target == null)
                {
                    return false;
                }

                AmountInstance breath = Db.Get().Amounts.Breath.Lookup(target);
                return breath == null || breath.GetMax() > 0f;
            }
        };

        internal static float GetBaseNoOxygenThreshold(GameObject go)
        {
            if (go == null)
            {
                return DUPLICANTSTATS.STANDARD.BaseStats.NO_OXYGEN_THRESHOLD;
            }

            DUPLICANTSTATS stats = DUPLICANTSTATS.GetStatsFor(go);
            return stats != null ? stats.BaseStats.NO_OXYGEN_THRESHOLD : DUPLICANTSTATS.STANDARD.BaseStats.NO_OXYGEN_THRESHOLD;
        }
    }

    public sealed class SlimeLungProgressiveComponent : Sickness.SicknessComponent
    {
        public sealed class StatesInstance : GameStateMachine<States, StatesInstance, SicknessInstance, object>.GameInstance
        {
            private AttributeModifier breathMaxModifier;
            private AttributeInstance breathMaxAttr;
            private AmountInstance breath;
            private OxygenBreather oxygenBreather;
            private float baseNoOxygenThreshold;
            private bool effectsApplied;

            public StatesInstance(SicknessInstance master)
                : base(master)
            {
            }

            public void ApplyInitial()
            {
                if (gameObject == null || effectsApplied)
                {
                    return;
                }

                Attributes attributes = gameObject.GetAttributes();
                if (attributes == null)
                {
                    return;
                }

                Amount breathAmount = Db.Get().Amounts.Breath;
                breath = breathAmount.Lookup(gameObject);
                breathMaxAttr = breathAmount.maxAttribute.Lookup(gameObject);
                oxygenBreather = gameObject.GetComponent<OxygenBreather>();
                baseNoOxygenThreshold = SlimeSicknessEnhanced.GetBaseNoOxygenThreshold(gameObject);

                breathMaxModifier = new AttributeModifier(
                    breathAmount.maxAttribute.Id,
                    0f,
                    DUPLICANTS.DISEASES.SLIMESICKNESS.NAME,
                    is_multiplier: false,
                    uiOnly: false,
                    is_readonly: false);

                attributes.Add(breathMaxModifier);
                effectsApplied = true;
                RefreshEffects();
            }

            public void RefreshEffects()
            {
                if (!effectsApplied || gameObject == null || master == null)
                {
                    return;
                }

                float elapsedCycles = Mathf.Clamp01(master.GetPercentCured()) * SlimeSicknessEnhanced.SicknessDurationCycles;
                float penalty = SlimeSicknessEnhanced.BreathMaxPenaltyPerCycle * elapsedCycles;

                if (breathMaxModifier != null)
                {
                    breathMaxModifier.SetValue(penalty);
                    breathMaxAttr?.OnDirty?.Invoke();
                }

                if (breath != null)
                {
                    float max = breath.GetMax();
                    if (breath.value > max)
                    {
                        breath.SetValue(max);
                    }
                }

                if (oxygenBreather != null)
                {
                    oxygenBreather.noOxygenThreshold =
                        baseNoOxygenThreshold + SlimeSicknessEnhanced.MinOxygenThresholdBonusKgPerCycle * elapsedCycles;
                }
            }

            public void CleanupEffects()
            {
                if (!effectsApplied)
                {
                    return;
                }

                effectsApplied = false;

                if (gameObject != null)
                {
                    if (breathMaxModifier != null)
                    {
                        Attributes attributes = gameObject.GetAttributes();
                        attributes?.Remove(breathMaxModifier);
                        breathMaxAttr?.OnDirty?.Invoke();
                    }

                    if (oxygenBreather != null)
                    {
                        oxygenBreather.noOxygenThreshold = baseNoOxygenThreshold;
                    }
                }

                breathMaxModifier = null;
                breathMaxAttr = null;
                breath = null;
                oxygenBreather = null;
            }
        }

        public sealed class States : GameStateMachine<States, StatesInstance, SicknessInstance>
        {
            public State active;

            public override void InitializeStates(out BaseState default_state)
            {
                default_state = active;
                active
                    .Enter("ApplyInitial", smi => smi.ApplyInitial())
                    .Update("RefreshProgressiveLungDamage", (smi, dt) => smi.RefreshEffects(), UpdateRate.SIM_1000ms)
                    .Exit("CleanupEffects", smi => smi.CleanupEffects());
            }
        }

        public override object OnInfect(GameObject go, SicknessInstance diseaseInstance)
        {
            if (go == null || go.PrefabID() != MinionConfig.ID)
            {
                return null;
            }

            StatesInstance smi = new StatesInstance(diseaseInstance);
            smi.StartSM();
            return smi;
        }

        public override void OnCure(GameObject go, object instance_data)
        {
            if (instance_data is StatesInstance smi)
            {
                smi.CleanupEffects();
                smi.StopSM("Cured");
            }
        }

        public override List<Descriptor> GetSymptoms()
        {
            return new List<Descriptor>
            {
                new Descriptor(
                    "呼吸值上限: 每周期 -16",
                    "感染期间呼吸值上限持续下降，痊愈后恢复。",
                    Descriptor.DescriptorType.Symptom),
                new Descriptor(
                    "最低呼吸氧气气压: 每周期 +200克",
                    "感染期间可呼吸的最低氧气气压持续升高，痊愈后恢复。",
                    Descriptor.DescriptorType.Symptom)
            };
        }

        public override List<Descriptor> GetSymptoms(GameObject victim)
        {
            if (victim == null)
            {
                return GetSymptoms();
            }

            if (victim.PrefabID() != MinionConfig.ID)
            {
                return null;
            }

            SicknessInstance inst = victim.GetSicknesses()?.Get(SlimeSickness.ID);
            if (inst == null)
            {
                return GetSymptoms();
            }

            float elapsedCycles = Mathf.Clamp01(inst.GetPercentCured()) * SlimeSicknessEnhanced.SicknessDurationCycles;
            float penalty = SlimeSicknessEnhanced.BreathMaxPenaltyPerCycle * elapsedCycles;
            float baseNoO2 = SlimeSicknessEnhanced.GetBaseNoOxygenThreshold(victim);
            float currentThresholdKg = baseNoO2 + SlimeSicknessEnhanced.MinOxygenThresholdBonusKgPerCycle * elapsedCycles;

            return new List<Descriptor>
            {
                new Descriptor(
                    string.Format("呼吸值上限: {0:0.#} (每周期 -16)", penalty),
                    "感染期间呼吸值上限持续下降，痊愈后恢复。",
                    Descriptor.DescriptorType.Symptom),
                new Descriptor(
                    string.Format("最低呼吸氧气气压: {0} (每周期 +200克)", GameUtil.GetFormattedMass(currentThresholdKg)),
                    "感染期间可呼吸的最低氧气气压持续升高，痊愈后恢复。",
                    Descriptor.DescriptorType.Symptom)
            };
        }
    }

    [HarmonyPatch(typeof(Database.Amounts), nameof(Database.Amounts.Load))]
    public static class Amounts_Load_BreathMaxLowerBound_Patch
    {
        public static void Postfix(Database.Amounts __instance)
        {
            if (__instance?.Breath?.maxAttribute != null)
            {
                __instance.Breath.maxAttribute.TotalValueLowerBound = 0f;
            }
        }
    }

    [HarmonyPatch(typeof(SlimeSickness), MethodType.Constructor)]
    public static class SlimeSickness_Ctor_Patch
    {
        public static void Postfix(SlimeSickness __instance)
        {
            if (__instance == null)
            {
                return;
            }

            if (SlimeSicknessEnhanced.SicknessDurationField != null)
            {
                SlimeSicknessEnhanced.SicknessDurationField.SetValue(__instance, SlimeSicknessEnhanced.SicknessDurationSeconds);
            }
            else
            {
                Debug.LogWarning("[Oni-Utils] SlimeSickness enhanced patch: missing Sickness.sicknessDuration field.");
            }

            if (SlimeSicknessEnhanced.AddSicknessComponentMethod != null)
            {
                SlimeSicknessEnhanced.AddSicknessComponentMethod.Invoke(__instance, new object[] { new SlimeLungProgressiveComponent() });
            }
            else
            {
                Debug.LogWarning("[Oni-Utils] SlimeSickness enhanced patch: missing Sickness.AddSicknessComponent method.");
            }
        }
    }

    [HarmonyPatch(typeof(BreathMonitor.Instance), nameof(BreathMonitor.Instance.GetBreath))]
    public static class BreathMonitor_GetBreath_Patch
    {
        public static bool Prefix(BreathMonitor.Instance __instance, ref float __result)
        {
            if (__instance.breath == null || __instance.breath.GetMax() <= 0f)
            {
                __result = 0f;
                return false;
            }

            return true;
        }
    }

    [HarmonyPatch(typeof(BreathMonitor), "IsLowBreath")]
    public static class BreathMonitor_IsLowBreath_Patch
    {
        public static bool Prefix(BreathMonitor.Instance smi, ref bool __result)
        {
            if (smi?.breath == null)
            {
                return true;
            }

            float max = smi.breath.GetMax();
            if (max <= 0f)
            {
                __result = false;
                return false;
            }

            float baseMax = DUPLICANTSTATS.STANDARD.Breath.BREATH_BAR_TOTAL_AMOUNT;
            if (max < baseMax)
            {
                WorldContainer myWorld = smi.master.gameObject.GetMyWorld();
                bool isRedAlert = myWorld != null && myWorld.AlertManager.IsRedAlert();
                float baseThreshold = isRedAlert
                    ? DUPLICANTSTATS.STANDARD.Breath.SUFFOCATE_AMOUNT
                    : DUPLICANTSTATS.STANDARD.Breath.RETREAT_AMOUNT;
                float scaledThreshold = baseThreshold * (max / baseMax);
                __result = smi.breath.value < scaledThreshold;
                return false;
            }

            return true;
        }
    }

    [HarmonyPatch(typeof(SuffocationMonitor.Instance), nameof(SuffocationMonitor.Instance.CanBreath))]
    public static class SuffocationMonitor_CanBreath_Patch
    {
        public static bool Prefix(SuffocationMonitor.Instance __instance, ref bool __result)
        {
            AmountInstance breath = SlimeSicknessEnhanced.SuffocationBreathRef(__instance);
            if (breath != null && breath.GetMax() <= 0f
                && (__instance.oxygenBreather == null || !__instance.oxygenBreather.prefabID.HasTag(GameTags.InTransitTube)))
            {
                __result = false;
                return false;
            }

            return true;
        }
    }

    [HarmonyPatch(typeof(SuffocationMonitor.Instance), nameof(SuffocationMonitor.Instance.IsBreathLow))]
    public static class SuffocationMonitor_IsBreathLow_Patch
    {
        public static bool Prefix(SuffocationMonitor.Instance __instance, ref bool __result)
        {
            AmountInstance breath = SlimeSicknessEnhanced.SuffocationBreathRef(__instance);
            if (breath == null)
            {
                return true;
            }

            float max = breath.GetMax();
            float baseMax = DUPLICANTSTATS.STANDARD.Breath.BREATH_BAR_TOTAL_AMOUNT;
            if (max < baseMax)
            {
                float scaledThreshold = DUPLICANTSTATS.STANDARD.Breath.SUFFOCATE_AMOUNT * (Mathf.Max(0f, max) / baseMax);
                __result = breath.value <= scaledThreshold;
                return false;
            }

            return true;
        }
    }

    [HarmonyPatch(typeof(SuffocationMonitor.Instance), nameof(SuffocationMonitor.Instance.IsSuffocating))]
    public static class SuffocationMonitor_IsSuffocating_Patch
    {
        public static bool Prefix(SuffocationMonitor.Instance __instance, ref bool __result)
        {
            AmountInstance breath = SlimeSicknessEnhanced.SuffocationBreathRef(__instance);
            if (breath == null)
            {
                return true;
            }

            float max = breath.GetMax();
            float baseMax = DUPLICANTSTATS.STANDARD.Breath.BREATH_BAR_TOTAL_AMOUNT;
            if (max < baseMax)
            {
                float scaledThreshold = DUPLICANTSTATS.STANDARD.Breath.SUFFOCATE_AMOUNT * (Mathf.Max(0f, max) / baseMax);
                __result = breath.deltaAttribute.GetTotalValue() <= 0f && breath.value <= scaledThreshold;
                return false;
            }

            return true;
        }
    }

    [HarmonyPatch(typeof(ResuscitateSuffocatedChore), MethodType.Constructor, new[] { typeof(IStateMachineTarget), typeof(GameObject) })]
    public static class ResuscitateSuffocatedChore_Ctor_Patch
    {
        public static void Postfix(ResuscitateSuffocatedChore __instance, GameObject incapacitatedDuplicant)
        {
            if (__instance != null && incapacitatedDuplicant != null)
            {
                __instance.AddPrecondition(SlimeSicknessEnhanced.HasLungCapacity, incapacitatedDuplicant);
            }
        }
    }
}
