using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace OniUtils
{
    /// <summary>
    /// Converts Steam Turbine activation and power scaling from temperature thresholds
    /// (125°C / 200°C) to ideal-gas steam partial pressure thresholds (kPa):
    ///   P (kPa) = R_specific * m (kg) * T (K), where R_specific = 8.31446 / 0.018015 ≈ 0.46153 kPa/(kg·K)
    ///   (1 m³ per ONI tile)
    ///
    /// Balanced thresholds ("easy to start, hard to max out"):
    ///   - MinActivePressureKPa = 1000 kPa  (≈ 160°C at 5 kg/tile; any steam > 100°C at ~5.8+ kg/tile)
    ///   - IdealPressureKPa     = 3200 kPa  (≈ 200°C at ~14.7 kg/tile; ~420°C at 10 kg/tile)
    ///
    /// Power output scales linearly from 0% at MinActivePressureKPa to 100% WattageRating
    /// at IdealPressureKPa. Status item names and tooltips are updated to display kPa limits.
    /// </summary>
    internal static class SteamTurbinePressureHelper
    {
        // Specific gas constant of water vapor in kPa·m³/(kg·K), with V = 1 m³ per tile.
        public const float SteamSpecificGasConstant = 0.46153f;

        public const float MinActivePressureKPa = 1000f;
        public const float IdealPressureKPa = 3200f;

        internal sealed class TurbinePressureState
        {
            public float MaxPressureKPa;
            public float EffectivePressureKPa;
            public float MaxMassKg;
            public int SteamCellCount;
        }

        private static readonly ConditionalWeakTable<SteamTurbine, TurbinePressureState> States =
            new ConditionalWeakTable<SteamTurbine, TurbinePressureState>();

        private static readonly FieldInfo SrcCellsField =
            AccessTools.Field(typeof(SteamTurbine), "srcCells");

        private static readonly FieldInfo InsufficientTempStatusItemField =
            AccessTools.Field(typeof(SteamTurbine), "insufficientTemperatureStatusItem");

        private static readonly FieldInfo ActiveWattageStatusItemField =
            AccessTools.Field(typeof(SteamTurbine), "activeWattageStatusItem");

        private static readonly FieldInfo AccumulatorField =
            AccessTools.Field(typeof(SteamTurbine), "accumulator");

        public static float CalcSteamPressureKPa(float massKg, float temperatureK)
        {
            if (massKg <= 0f || temperatureK <= 0f)
            {
                return 0f;
            }

            return SteamSpecificGasConstant * massKg * temperatureK;
        }

        public static TurbinePressureState GetOrCreateState(SteamTurbine turbine)
        {
            return States.GetValue(turbine, _ => new TurbinePressureState());
        }

        public static TurbinePressureState SamplePressure(SteamTurbine turbine)
        {
            TurbinePressureState state = GetOrCreateState(turbine);
            state.MaxPressureKPa = 0f;
            state.EffectivePressureKPa = 0f;
            state.MaxMassKg = 0f;
            state.SteamCellCount = 0;

            if (turbine == null || SrcCellsField == null)
            {
                return state;
            }

            int[] srcCells = SrcCellsField.GetValue(turbine) as int[];
            if (srcCells == null || srcCells.Length == 0)
            {
                return state;
            }

            float weightedPressureSum = 0f;
            float totalSteamMass = 0f;

            for (int i = 0; i < srcCells.Length; i++)
            {
                int cell = srcCells[i];
                if (!Grid.IsValidCell(cell))
                {
                    continue;
                }

                if (Grid.Element[cell].id != turbine.srcElem)
                {
                    continue;
                }

                float mass = Grid.Mass[cell];
                float temp = Grid.Temperature[cell];
                float pressure = CalcSteamPressureKPa(mass, temp);

                state.SteamCellCount++;
                if (mass > state.MaxMassKg)
                {
                    state.MaxMassKg = mass;
                }
                if (pressure > state.MaxPressureKPa)
                {
                    state.MaxPressureKPa = pressure;
                }

                weightedPressureSum += pressure * mass;
                totalSteamMass += mass;
            }

            state.EffectivePressureKPa = totalSteamMass > 0f
                ? weightedPressureSum / totalSteamMass
                : 0f;

            return state;
        }

        public static float ComputePowerRatio(float pressureKPa)
        {
            float span = IdealPressureKPa - MinActivePressureKPa;
            if (span <= 0f)
            {
                return pressureKPa >= MinActivePressureKPa ? 1f : 0f;
            }

            return Mathf.Clamp01((pressureKPa - MinActivePressureKPa) / span);
        }

        public static string FormatPressure(float pressureKPa)
        {
            return $"{Mathf.Max(0f, pressureKPa):F0} kPa";
        }

        private static Func<string, object, string> originalLowTempNameCallback;
        private static Func<string, object, string> originalLowTempTooltipCallback;
        private static Func<string, object, string> originalActiveWattageTooltipCallback;
        private static bool statusCallbacksCaptured;

        public static bool IsEnabled => ModConfig.Current.EnableSteamTurbinePressure;

        public static void ApplyStatusItemOverrides()
        {
            if (InsufficientTempStatusItemField?.GetValue(null) is StatusItem lowPressureItem)
            {
                if (!statusCallbacksCaptured)
                {
                    originalLowTempNameCallback = lowPressureItem.resolveStringCallback;
                    originalLowTempTooltipCallback = lowPressureItem.resolveTooltipCallback;
                }

                lowPressureItem.resolveStringCallback = ResolveLowPressureName;
                lowPressureItem.resolveTooltipCallback = ResolveLowPressureTooltip;
            }

            if (ActiveWattageStatusItemField?.GetValue(null) is StatusItem activeWattageItem)
            {
                if (!statusCallbacksCaptured)
                {
                    originalActiveWattageTooltipCallback = activeWattageItem.resolveTooltipCallback;
                }

                activeWattageItem.resolveTooltipCallback = ResolveActiveWattageTooltip;
            }

            statusCallbacksCaptured = true;
        }

        private static string ResolveLowPressureName(string str, object data)
        {
            if (!IsEnabled)
            {
                return originalLowTempNameCallback != null ? originalLowTempNameCallback(str, data) : str;
            }

            SteamTurbine turbine = data as SteamTurbine;
            string elemName = turbine != null
                ? ElementLoader.FindElementByHash(turbine.srcElem).name
                : "蒸汽";
            return $"{elemName}气压低于 {FormatPressure(MinActivePressureKPa)}";
        }

        private static string ResolveLowPressureTooltip(string str, object data)
        {
            if (!IsEnabled)
            {
                return originalLowTempTooltipCallback != null ? originalLowTempTooltipCallback(str, data) : str;
            }

            SteamTurbine turbine = data as SteamTurbine;
            if (turbine == null)
            {
                return $"该蒸汽涡轮机需要分压至少为 <b>{FormatPressure(MinActivePressureKPa)}</b> 才能发电";
            }

            TurbinePressureState state = SamplePressure(turbine);
            string elemName = ElementLoader.FindElementByHash(turbine.srcElem).name;
            return $"该涡轮机需要分压至少为 <b>{FormatPressure(MinActivePressureKPa)}</b> 的{elemName}才能发电"
                + $"\n\n当前最高分压：<b>{FormatPressure(state.MaxPressureKPa)}</b>"
                + $"\n满功率分压：<b>{FormatPressure(IdealPressureKPa)}</b>";
        }

        private static string ResolveActiveWattageTooltip(string str, object data)
        {
            if (!IsEnabled)
            {
                return originalActiveWattageTooltipCallback != null ? originalActiveWattageTooltipCallback(str, data) : str;
            }

            SteamTurbine turbine = data as SteamTurbine;
            if (turbine == null)
            {
                return str;
            }

            TurbinePressureState state = SamplePressure(turbine);
            float avgRate = 0f;
            if (AccumulatorField != null && Game.Instance != null && Game.Instance.accumulators != null)
            {
                HandleVector<int>.Handle handle = (HandleVector<int>.Handle)AccumulatorField.GetValue(turbine);
                avgRate = Game.Instance.accumulators.GetAverageRate(handle);
            }

            float maxWattage = Mathf.Max(0.001f, turbine.WattageRating);
            float efficiencyPct = (avgRate / maxWattage) * 100f;
            string elemName = ElementLoader.FindElementByHash(turbine.srcElem).name;

            return $"当前正在发电：{GameUtil.GetFormattedWattage(turbine.CurrentWattage)} / {GameUtil.GetFormattedWattage(turbine.WattageRating)}"
                + $"（<b>{GameUtil.GetFormattedPercent(efficiencyPct)}</b>）"
                + $"\n\n有效{elemName}分压：<b>{FormatPressure(state.EffectivePressureKPa)}</b>"
                + $"（最高 {FormatPressure(state.MaxPressureKPa)}）"
                + $"\n启动分压：<b>{FormatPressure(MinActivePressureKPa)}</b> · 满功率：<b>{FormatPressure(IdealPressureKPa)}</b>";
        }
    }

    [HarmonyPatch(typeof(SteamTurbine), nameof(SteamTurbine.InitializeStatusItems))]
    public static class SteamTurbine_InitializeStatusItems_Pressure_Patch
    {
        public static void Postfix()
        {
            SteamTurbinePressureHelper.ApplyStatusItemOverrides();
        }
    }

    [HarmonyPatch(typeof(SteamTurbine.Instance), "CanSteamFlow")]
    public static class SteamTurbine_CanSteamFlow_Pressure_Patch
    {
        public static bool Prefix(
            SteamTurbine.Instance __instance,
            ref bool insufficient_mass,
            ref bool insufficient_temperature,
            ref bool __result)
        {
            if (!SteamTurbinePressureHelper.IsEnabled || __instance == null || __instance.master == null)
            {
                return true;
            }

            SteamTurbinePressureHelper.TurbinePressureState state =
                SteamTurbinePressureHelper.SamplePressure(__instance.master);

            insufficient_mass = state.MaxMassKg < __instance.master.requiredMass;
            insufficient_temperature = state.MaxPressureKPa < SteamTurbinePressureHelper.MinActivePressureKPa;

            __result = !insufficient_mass && !insufficient_temperature;
            return false;
        }
    }

    [HarmonyPatch(typeof(SteamTurbine), nameof(SteamTurbine.JoulesToGenerate))]
    public static class SteamTurbine_JoulesToGenerate_Pressure_Patch
    {
        public static bool Prefix(SteamTurbine __instance, ref float __result)
        {
            if (!SteamTurbinePressureHelper.IsEnabled || __instance == null)
            {
                return true;
            }

            SteamTurbinePressureHelper.TurbinePressureState state =
                SteamTurbinePressureHelper.GetOrCreateState(__instance);

            if (state.SteamCellCount <= 0)
            {
                SteamTurbinePressureHelper.SamplePressure(__instance);
            }

            float ratio = SteamTurbinePressureHelper.ComputePowerRatio(state.EffectivePressureKPa);
            __result = __instance.WattageRating * ratio;
            return false;
        }
    }
}
