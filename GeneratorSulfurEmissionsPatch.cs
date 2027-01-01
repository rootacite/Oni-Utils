using HarmonyLib;
using UnityEngine;

namespace OniUtils
{
    /// <summary>
    /// Adds Sulfur Dioxide emissions to polluting generators:
    ///   - Coal Generator ("Generator"): CO2 20 g/s + SO2 5 g/s (1/4 of CO2).
    ///   - Natural Gas Generator ("MethaneGenerator"): DirtyWater 45 g/s + CO2 22.5 g/s + SO2 22.5 g/s.
    ///   - Petroleum Generator ("PetroleumGenerator"): DirtyWater 750 g/s + CO2 250 g/s + SO2 250 g/s.
    /// Unscrubbed SO2 + Water -> SulfurousAcid, then + O2 -> SulfuricAcid, which corrodes metal buildings.
    /// </summary>
    [HarmonyPatch(typeof(MethaneGeneratorConfig), nameof(MethaneGeneratorConfig.DoPostConfigureComplete))]
    public static class MethaneGeneratorConfig_SulfurEmission_Patch
    {
        public static void Postfix(GameObject go)
        {
            if (go == null) return;
            EnergyGenerator gen = go.GetComponent<EnergyGenerator>();
            if (gen == null) return;

            gen.formula.outputs = new[]
            {
                new EnergyGenerator.OutputItem(SimHashes.DirtyWater, 0.045f, false, new CellOffset(1, 1), 313.15f),
                new EnergyGenerator.OutputItem(SimHashes.CarbonDioxide, 0.0225f, true, new CellOffset(0, 2), 383.15f),
                new EnergyGenerator.OutputItem(SulfurChemistryElements.SulfurDioxideHash, 0.0225f, true, new CellOffset(0, 2), 383.15f)
            };
        }
    }

    [HarmonyPatch(typeof(PetroleumGeneratorConfig), nameof(PetroleumGeneratorConfig.DoPostConfigureComplete))]
    public static class PetroleumGeneratorConfig_SulfurEmission_Patch
    {
        public static void Postfix(GameObject go)
        {
            if (go == null) return;
            EnergyGenerator gen = go.GetComponent<EnergyGenerator>();
            if (gen == null) return;

            gen.formula.outputs = new[]
            {
                new EnergyGenerator.OutputItem(SimHashes.DirtyWater, 0.75f, false, new CellOffset(1, 1), 313.15f),
                new EnergyGenerator.OutputItem(SimHashes.CarbonDioxide, 0.25f, false, new CellOffset(0, 3), 383.15f),
                new EnergyGenerator.OutputItem(SulfurChemistryElements.SulfurDioxideHash, 0.25f, false, new CellOffset(1, 3), 383.15f)
            };
        }
    }

    [HarmonyPatch(typeof(GeneratorConfig), nameof(GeneratorConfig.ConfigureBuildingTemplate))]
    public static class CoalGeneratorConfig_SulfurEmission_Patch
    {
        public static void Postfix(GameObject go)
        {
            if (go == null) return;
            EnergyGenerator gen = go.GetComponent<EnergyGenerator>();
            if (gen == null) return;

            gen.formula.outputs = new[]
            {
                new EnergyGenerator.OutputItem(SimHashes.CarbonDioxide, 0.02f, false, new CellOffset(1, 2), 383.15f),
                new EnergyGenerator.OutputItem(SulfurChemistryElements.SulfurDioxideHash, 0.005f, false, new CellOffset(0, 2), 383.15f)
            };
        }
    }
}
