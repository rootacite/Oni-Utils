using System;
using System.Reflection;
using HarmonyLib;
using Klei.AI;
using UnityEngine;

namespace OniUtils
{
    /// <summary>
    /// Converts the PowerTinker ("Engie's Tune-Up") buff on generators from a wall-clock
    /// duration into an energy-budget buff:
    ///   - EffectInstance.timeRemaining is preserved as "equivalent full-load seconds remaining".
    ///   - Remaining energy = timeRemaining * nominalBuffedWattage (BaseWattageRating * PowerTinker multiplier).
    ///   - Effects.Sim1000ms no longer decays PowerTinker on generators; idle generators keep the buff indefinitely.
    ///   - Generator.GenerateJoules consumes (joulesGenerated / nominalBuffedWattage) seconds per call,
    ///     removing the buff immediately once the energy budget hits zero.
    ///   - Existing saves load and unload cleanly with zero extra serialization fields.
    /// </summary>
    internal static class PowerTinkerEnergyHelper
    {
        public const string PowerTinkerId = "PowerTinker";
        public static readonly HashedString PowerTinkerIdHash = new HashedString(PowerTinkerId);

        private static readonly MethodInfo TinkerableUpdateVisualMethod =
            AccessTools.Method(typeof(Tinkerable), "UpdateVisual");

        /// <summary>
        /// Computes the generator's nominal wattage while affected by PowerTinker
        /// (using PowerTinker's own GeneratorOutput modifier rather than any unrelated temporary buffs).
        /// Falls back to generator.WattageRating if the modifier cannot be determined.
        /// </summary>
        public static float GetNominalBuffedWattage(Generator generator, Effect powerTinkerEffect)
        {
            if (generator == null)
            {
                return 0f;
            }

            float baseWattage = generator.BaseWattageRating;
            if (baseWattage > 0f && powerTinkerEffect != null && powerTinkerEffect.SelfModifiers != null)
            {
                string outputAttrId = Db.Get().Attributes.GeneratorOutput.Id;
                float additiveBonus = 0f;
                bool foundAdditive = false;

                for (int i = 0; i < powerTinkerEffect.SelfModifiers.Count; i++)
                {
                    AttributeModifier mod = powerTinkerEffect.SelfModifiers[i];
                    if (mod != null && mod.AttributeId == outputAttrId && !mod.IsMultiplier)
                    {
                        additiveBonus += mod.Value;
                        foundAdditive = true;
                    }
                }

                if (foundAdditive)
                {
                    float nominal = baseWattage * Mathf.Max(1f + additiveBonus / 100f, 0f);
                    if (nominal > 0f)
                    {
                        return nominal;
                    }
                }
            }

            return Mathf.Max(0f, generator.WattageRating);
        }

        public static string FormatEnergy(float joules)
        {
            float clamped = Mathf.Max(0f, joules);
            string fmt = Math.Abs(clamped) >= 1000000f ? "F2" : "F1";
            return GameUtil.GetFormattedJoules(clamped, fmt);
        }

        public static void RefreshTinkerableVisual(GameObject go)
        {
            if (go == null || TinkerableUpdateVisualMethod == null)
            {
                return;
            }

            Tinkerable tinkerable = go.GetComponent<Tinkerable>();
            if (tinkerable != null && tinkerable.addedEffect == PowerTinkerId)
            {
                TinkerableUpdateVisualMethod.Invoke(tinkerable, null);
            }
        }
    }

    [HarmonyPatch(typeof(Effects), nameof(Effects.Sim1000ms))]
    public static class Effects_Sim1000ms_PowerTinkerFreeze_Patch
    {
        public struct FreezeState
        {
            public EffectInstance Instance;
            public float SavedTimeRemaining;
        }

        public static void Prefix(Effects __instance, out FreezeState __state)
        {
            __state = default;
            if (__instance == null)
            {
                return;
            }

            EffectInstance ei = __instance.Get(PowerTinkerEnergyHelper.PowerTinkerIdHash);
            if (ei == null || ei.timeRemaining <= 0f)
            {
                return;
            }

            if (__instance.GetComponent<Generator>() == null)
            {
                return;
            }

            __state.Instance = ei;
            __state.SavedTimeRemaining = ei.timeRemaining;
        }

        public static void Postfix(Effects __instance, ref FreezeState __state)
        {
            if (__state.Instance != null && __instance != null && __instance.HasEffect(PowerTinkerEnergyHelper.PowerTinkerIdHash))
            {
                __state.Instance.timeRemaining = __state.SavedTimeRemaining;
            }
        }
    }

    [HarmonyPatch(typeof(Generator), nameof(Generator.GenerateJoules), new[] { typeof(float), typeof(bool) })]
    public static class Generator_GenerateJoules_PowerTinkerConsume_Patch
    {
        public static void Postfix(Generator __instance, float joulesAvailable)
        {
            if (__instance == null || joulesAvailable <= 0f)
            {
                return;
            }

            Effects effects = __instance.GetComponent<Effects>();
            if (effects == null)
            {
                return;
            }

            EffectInstance ei = effects.Get(PowerTinkerEnergyHelper.PowerTinkerIdHash);
            if (ei == null)
            {
                return;
            }

            float nominalWattage = PowerTinkerEnergyHelper.GetNominalBuffedWattage(__instance, ei.effect);
            if (nominalWattage <= 0f)
            {
                return;
            }

            ei.timeRemaining -= joulesAvailable / nominalWattage;
            if (ei.timeRemaining <= 0f)
            {
                ei.timeRemaining = 0f;
                effects.Remove(PowerTinkerEnergyHelper.PowerTinkerIdHash);
                PowerTinkerEnergyHelper.RefreshTinkerableVisual(__instance.gameObject);
            }
        }
    }

    [HarmonyPatch(typeof(EffectInstance), nameof(EffectInstance.ResolveTooltip), new[] { typeof(string), typeof(object) })]
    public static class EffectInstance_ResolveTooltip_PowerTinker_Patch
    {
        public static bool Prefix(string str, object data, ref string __result)
        {
            EffectInstance ei = data as EffectInstance;
            if (ei == null || ei.effect == null || ei.effect.IdHash != PowerTinkerEnergyHelper.PowerTinkerIdHash)
            {
                return true;
            }

            GameObject go = ei.gameObject;
            if (go == null)
            {
                return true;
            }

            Generator generator = go.GetComponent<Generator>();
            if (generator == null)
            {
                return true;
            }

            float nominalWattage = PowerTinkerEnergyHelper.GetNominalBuffedWattage(generator, ei.effect);
            if (nominalWattage <= 0f)
            {
                return true;
            }

            float remainingSeconds = Mathf.Max(0f, ei.timeRemaining);
            float remainingJoules = remainingSeconds * nominalWattage;

            string text = str;
            string effectsTooltip = Effect.CreateTooltip(ei.effect, showDuration: false);
            if (!string.IsNullOrEmpty(effectsTooltip))
            {
                text = text + "\n\n" + effectsTooltip;
            }

            text = text
                + "\n\n剩余电量：" + PowerTinkerEnergyHelper.FormatEnergy(remainingJoules)
                + "（满载约 " + GameUtil.GetFormattedCycles(remainingSeconds) + "）"
                + "\n基准功率：" + GameUtil.GetFormattedWattage(nominalWattage)
                + "（按发电量消耗，停机不损耗）";

            __result = text;
            return false;
        }
    }

    [HarmonyPatch(typeof(Effect), nameof(Effect.CreateTooltip), new[] { typeof(Effect), typeof(bool), typeof(string), typeof(bool) })]
    public static class Effect_CreateTooltip_PowerTinker_Patch
    {
        public static void Postfix(Effect effect, bool showDuration, ref string __result)
        {
            if (showDuration && effect != null && effect.IdHash == PowerTinkerEnergyHelper.PowerTinkerIdHash && !string.IsNullOrEmpty(__result))
            {
                __result += "\n    • 按发电量消耗（满载功率 × 持续时长折算，停机不损耗）";
            }
        }
    }
}
