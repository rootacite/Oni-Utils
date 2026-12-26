using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace OniUtils
{
    /// <summary>
    /// Scales a geyser's overpressure limit (maxPressure) by the exact same percentage
    /// as its output boost (massPerCycleModifier) when tuned by GeoTuners.
    ///   - Updates GeoTunerConfig.CategorySettings & geotunerGeyserSettings templates
    ///     so new tunings use Klei's built-in maxPressureModifier pipeline natively.
    ///   - Also backfills legacy active GeoTuner modifications (where saved maxPressureModifier == 0)
    ///     at runtime inside Geyser.UpdateModifier without mutating the saved struct list,
    ///     so RemoveModification equality checks and save/unload remain completely safe.
    ///   - Appends the effective overpressure limit to the GeyserGeotuned status tooltip.
    /// </summary>
    internal static class GeoTunerOverpressureHelper
    {
        private static bool templatesSynced;
        private static bool tooltipPatched;

        private static readonly FieldInfo GeyserModifierField =
            AccessTools.Field(typeof(Geyser), "modifier");

        public static void SyncTemplates()
        {
            if (templatesSynced)
            {
                return;
            }

            if (GeoTunerConfig.CategorySettings != null)
            {
                List<GeoTunerConfig.Category> keys = new List<GeoTunerConfig.Category>(GeoTunerConfig.CategorySettings.Keys);
                for (int i = 0; i < keys.Count; i++)
                {
                    GeoTunerConfig.Category key = keys[i];
                    GeoTunerConfig.GeotunedGeyserSettings setting = GeoTunerConfig.CategorySettings[key];
                    setting.template.maxPressureModifier = setting.template.massPerCycleModifier;
                    GeoTunerConfig.CategorySettings[key] = setting;
                }
            }

            if (GeoTunerConfig.geotunerGeyserSettings != null)
            {
                List<HashedString> keys = new List<HashedString>(GeoTunerConfig.geotunerGeyserSettings.Keys);
                for (int i = 0; i < keys.Count; i++)
                {
                    HashedString key = keys[i];
                    GeoTunerConfig.GeotunedGeyserSettings setting = GeoTunerConfig.geotunerGeyserSettings[key];
                    setting.template.maxPressureModifier = setting.template.massPerCycleModifier;
                    GeoTunerConfig.geotunerGeyserSettings[key] = setting;
                }
            }

            templatesSynced = true;
            Debug.Log("[Oni-Utils] GeoTuner overpressure scaling templates synced.");
        }

        public static void EnsureStatusTooltipPatched()
        {
            if (tooltipPatched || Db.Get() == null || Db.Get().BuildingStatusItems == null)
            {
                return;
            }

            StatusItem item = Db.Get().BuildingStatusItems.GeyserGeotuned;
            if (item == null)
            {
                return;
            }

            Func<string, object, string> original = item.resolveTooltipCallback;
            item.resolveTooltipCallback = (string str, object data) =>
            {
                string result = original != null ? original(str, data) : str;
                if (data is Geyser geyser && geyser.configuration != null)
                {
                    float basePressure = geyser.configuration.geyserType.maxPressure;
                    float currentPressure = geyser.configuration.GetMaxPressure();
                    if (basePressure > 0f)
                    {
                        float pct = ((currentPressure / basePressure) - 1f) * 100f;
                        string pctText = pct >= 0f ? $"+{pct:F0}%" : $"{pct:F0}%";
                        result += $"\n\n超压上限：{GameUtil.GetFormattedMass(basePressure)} → <b>{GameUtil.GetFormattedMass(currentPressure)}</b>（{pctText}）";
                    }
                }
                return result;
            };

            tooltipPatched = true;
        }

        public static void ApplyLegacyBackfill(Geyser geyser)
        {
            if (geyser == null || geyser.configuration == null || geyser.modifications == null)
            {
                return;
            }

            float missingPressureMod = 0f;
            for (int i = 0; i < geyser.modifications.Count; i++)
            {
                Geyser.GeyserModification mod = geyser.modifications[i];
                if (!string.IsNullOrEmpty(mod.originID)
                    && mod.originID.Contains("GeoTuner")
                    && Mathf.Approximately(mod.maxPressureModifier, 0f)
                    && !Mathf.Approximately(mod.massPerCycleModifier, 0f))
                {
                    missingPressureMod += mod.massPerCycleModifier;
                }
            }

            if (Mathf.Approximately(missingPressureMod, 0f))
            {
                return;
            }

            Geyser.GeyserModification combined = geyser.configuration.GetModifier();
            combined.maxPressureModifier += missingPressureMod;
            geyser.configuration.SetModifier(combined);
            GeyserModifierField?.SetValue(geyser, combined);
            geyser.ApplyConfigurationEmissionValues(geyser.configuration);
        }
    }

    [HarmonyPatch(typeof(GeoTunerConfig), nameof(GeoTunerConfig.ConfigureBuildingTemplate))]
    public static class GeoTunerConfig_ConfigureBuildingTemplate_OverpressurePatch
    {
        public static void Postfix()
        {
            GeoTunerOverpressureHelper.SyncTemplates();
        }
    }

    [HarmonyPatch(typeof(Geyser), "UpdateModifier")]
    public static class Geyser_UpdateModifier_OverpressureBackfillPatch
    {
        public static void Postfix(Geyser __instance)
        {
            GeoTunerOverpressureHelper.ApplyLegacyBackfill(__instance);
        }
    }

    [HarmonyPatch(typeof(Geyser), "RefreshGeotunerStatusItem")]
    public static class Geyser_RefreshGeotunerStatusItem_TooltipPatch
    {
        public static void Prefix()
        {
            GeoTunerOverpressureHelper.EnsureStatusTooltipPatched();
        }
    }
}
