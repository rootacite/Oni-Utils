using System.Collections.Generic;
using HarmonyLib;
using Klei.AI;
using UnityEngine;

namespace OniUtils
{
    public static class StarvationPenalty
    {
        public const string EffectId = "OniUtils_StarvationPenalty";
        public const string EffectName = "饥饿虚弱";
        public const string EffectDesc = "该复制人因热量严重不足而浑身乏力。";
        public const float StarvationThresholdCalories = 1_000_000f; // 1000 kcal (ONI uses small calories)
        public const float MinMultiplier = 0.25f;

        public static readonly string[] TrackedAttributeIds = new[]
        {
            "Athletics",
            "Strength",
            "Digging",
            "Construction",
            "Art",
            "Caring",
            "Learning",
            "Machinery",
            "Cooking",
            "Botanist",
            "Ranching",
            "SpaceNavigation"
        };

        public static void EnsureEffectRegistered(Db db)
        {
            if (db == null || db.effects == null || db.effects.Exists(EffectId))
            {
                return;
            }

            Effect effect = new Effect(
                EffectId,
                EffectName,
                EffectDesc,
                0f,
                show_in_ui: true,
                trigger_floating_text: false,
                is_bad: true);
            db.effects.Add(effect);
        }

        public static float ComputeFactor(float caloriesValue)
        {
            if (caloriesValue >= StarvationThresholdCalories)
            {
                return 1f;
            }

            return Mathf.Clamp(caloriesValue / StarvationThresholdCalories, MinMultiplier, 1f);
        }

        public static string ResolveTooltip(string baseTooltip, object data)
        {
            if (data is EffectInstance inst && inst.gameObject != null)
            {
                if (inst.gameObject.TryGetComponent(out StarvationPenaltyComponent comp) && comp != null)
                {
                    float kcal = Mathf.Max(0f, comp.CurrentCalories / 1000f);
                    int retainedPct = Mathf.RoundToInt(comp.CurrentFactor * 100f);
                    int penaltyPct = Mathf.Max(0, 100 - retainedPct);
                    return $"{EffectDesc}\n\n    • 全技能属性: -{penaltyPct}%\n    • 当前热量: {kcal:0} 千卡";
                }
            }

            return EffectDesc;
        }
    }

    public sealed class StarvationPenaltyComponent : KMonoBehaviour, ISim1000ms
    {
        private AmountInstance calories;
        private Attributes attributes;
        private Effects effects;
        private KPrefabID kpid;
        private AttributeInstance[] attributeInstances;
        private AttributeModifier[] modifiers;
        private bool isPenaltyActive;
        private bool initialized;

        public float CurrentCalories { get; private set; }
        public float CurrentFactor { get; private set; } = 1f;

        protected override void OnSpawn()
        {
            base.OnSpawn();
            kpid = GetComponent<KPrefabID>();
            attributes = gameObject.GetAttributes();
            effects = GetComponent<Effects>();
            calories = Db.Get()?.Amounts?.Calories?.Lookup(gameObject);

            if (calories == null || calories.GetMax() <= 0f || attributes == null)
            {
                return;
            }

            string[] attrIds = StarvationPenalty.TrackedAttributeIds;
            attributeInstances = new AttributeInstance[attrIds.Length];
            modifiers = new AttributeModifier[attrIds.Length];
            for (int i = 0; i < attrIds.Length; i++)
            {
                AttributeInstance inst = attributes.Get(attrIds[i]);
                attributeInstances[i] = inst;
                if (inst != null)
                {
                    modifiers[i] = new AttributeModifier(
                        attrIds[i],
                        0f,
                        StarvationPenalty.EffectName,
                        is_multiplier: true,
                        uiOnly: false,
                        is_readonly: false);
                }
            }

            initialized = true;
            UpdatePenalty();
        }

        protected override void OnCleanUp()
        {
            ClearPenalty();
            base.OnCleanUp();
        }

        public void Sim1000ms(float dt)
        {
            if (!initialized)
            {
                return;
            }

            UpdatePenalty();
        }

        private void UpdatePenalty()
        {
            if (calories == null || calories.GetMax() <= 0f)
            {
                ClearPenalty();
                return;
            }

            if (kpid != null && (kpid.HasTag(GameTags.Dead) || kpid.HasTag(GameTags.Dying)))
            {
                ClearPenalty();
                return;
            }

            CurrentCalories = calories.value;
            float factor = StarvationPenalty.ComputeFactor(CurrentCalories);
            CurrentFactor = factor;

            if (factor >= 1f)
            {
                ClearPenalty();
                return;
            }

            float deltaMult = factor - 1f; // [-0.75f, 0f)

            if (!isPenaltyActive)
            {
                isPenaltyActive = true;
                for (int i = 0; i < modifiers.Length; i++)
                {
                    if (modifiers[i] != null && attributeInstances[i] != null)
                    {
                        modifiers[i].SetValue(0f);
                        attributes.Add(modifiers[i]);
                    }
                }

                if (effects != null)
                {
                    Effect effect = Db.Get()?.effects?.TryGet(StarvationPenalty.EffectId);
                    if (effect != null)
                    {
                        effects.Add(effect, should_save: false, StarvationPenalty.ResolveTooltip);
                    }
                }
            }

            for (int i = 0; i < modifiers.Length; i++)
            {
                AttributeModifier mod = modifiers[i];
                AttributeInstance inst = attributeInstances[i];
                if (mod == null || inst == null)
                {
                    continue;
                }

                float target = ComputeSafeDeltaMultiplier(inst, mod, deltaMult);
                if (Mathf.Abs(mod.Value - target) > 0.0005f)
                {
                    mod.SetValue(target);
                }
            }
        }

        private static float ComputeSafeDeltaMultiplier(AttributeInstance inst, AttributeModifier selfMod, float desiredDeltaMult)
        {
            float basePlusAdd = inst.Attribute.BaseValue;
            float otherMultSum = 0f;
            ArrayRef<AttributeModifier> list = inst.Modifiers;
            for (int i = 0; i < list.Count; i++)
            {
                AttributeModifier m = list[i];
                if (m == null || m == selfMod || m.UIOnly)
                {
                    continue;
                }

                if (!m.IsMultiplier)
                {
                    basePlusAdd += m.Value;
                }
                else
                {
                    otherMultSum += m.Value;
                }
            }

            // Never penalize zero/negative stats (in ONI, negative multiplier uses Abs(num) and would worsen negative values)
            if (basePlusAdd <= 0f)
            {
                return 0f;
            }

            float unpenalizedTotal = basePlusAdd + Mathf.Abs(basePlusAdd) * otherMultSum;
            if (unpenalizedTotal <= 0f)
            {
                return 0f;
            }

            // Prevent stacking with other negative multipliers (e.g. Zombie Spores) from flipping the total negative
            float maxNegativeDelta = -(1f + otherMultSum);
            float safeDelta = Mathf.Max(desiredDeltaMult, maxNegativeDelta);
            return Mathf.Min(0f, safeDelta);
        }

        private void ClearPenalty()
        {
            CurrentFactor = 1f;
            if (!isPenaltyActive)
            {
                return;
            }

            isPenaltyActive = false;

            if (modifiers != null && attributes != null)
            {
                for (int i = 0; i < modifiers.Length; i++)
                {
                    AttributeModifier mod = modifiers[i];
                    if (mod != null)
                    {
                        mod.SetValue(0f);
                        attributes.Remove(mod);
                    }
                }
            }

            if (effects != null)
            {
                effects.Remove(StarvationPenalty.EffectId);
            }
        }
    }

    [HarmonyPatch(typeof(Db), nameof(Db.Initialize))]
    public static class Db_Initialize_StarvationPenalty_Patch
    {
        public static void Postfix(Db __instance)
        {
            StarvationPenalty.EnsureEffectRegistered(__instance);
        }
    }

    [HarmonyPatch(typeof(MinionConfig), nameof(MinionConfig.CreatePrefab))]
    public static class MinionConfig_CreatePrefab_StarvationPenalty_Patch
    {
        public static void Postfix(GameObject __result)
        {
            if (__result != null)
            {
                __result.AddOrGet<StarvationPenaltyComponent>();
            }
        }
    }
}
