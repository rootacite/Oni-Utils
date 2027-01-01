using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace OniUtils
{
    /// <summary>
    /// 1-game-second simulation pass for calcium / carbonate / NaOH(s) natural reactions,
    /// open-world thermal decompositions, and solid debris contact reactions:
    ///   - Thermal decomposition (open world tiles &amp; debris):
    ///       Lime (CaCO3)     >= 900 °C -> CaO + CO2
    ///       Ca(OH)2          >= 520 °C -> CaO + Steam
    ///       Na2CO3(aq)       >= 105 °C -> Steam + Na2CO3(s)
    ///   - Gas-liquid:
    ///       CO2 + NaOH(aq)   -> Na2CO3(aq)
    ///   - Liquid-liquid:
    ///       Na2CO3(aq) + HCl(aq) / H2SO4 / H2SO3 -> Brine/Water + Na2SO4/Na2SO3 + CO2
    ///   - Solid tiles &amp; debris (self + 4 orthogonal neighbors):
    ///       CaO      + Water / CO2 / HCl(aq) / H2SO4
    ///       Ca(OH)2  + CO2 / Na2CO3(aq) / HCl(aq) / H2SO4
    ///       Lime     + HCl(aq) / H2SO4
    ///       Na2CO3   + Water / HCl(aq) / H2SO4 / H2SO3
    ///       NaOH(s)  + Water / CO2 / HCl(aq) / H2SO4 / H2SO3
    /// </summary>
    public static class CalciumCarbonateReactions
    {
        // Calcination & hydration
        public const float CaOPerCaCO3 = CalciumCarbonateElements.MolarMassCaO / CalciumCarbonateElements.MolarMassCaCO3;
        public const float CaOPerCaOH2 = CalciumCarbonateElements.MolarMassCaO / CalciumCarbonateElements.MolarMassCaOH2;
        public const float WaterPerCaO = SulfurChemistryElements.MolarMassH2O / CalciumCarbonateElements.MolarMassCaO;
        public const float CaOPerWater = CalciumCarbonateElements.MolarMassCaO / SulfurChemistryElements.MolarMassH2O;

        // Carbonation
        public const float CO2PerCaO = CalciumCarbonateElements.MolarMassCO2 / CalciumCarbonateElements.MolarMassCaO;
        public const float CaOPerCO2 = CalciumCarbonateElements.MolarMassCaO / CalciumCarbonateElements.MolarMassCO2;
        public const float CO2PerCaOH2 = CalciumCarbonateElements.MolarMassCO2 / CalciumCarbonateElements.MolarMassCaOH2;
        public const float CaOH2PerCO2 = CalciumCarbonateElements.MolarMassCaOH2 / CalciumCarbonateElements.MolarMassCO2;
        public const float CaCO3PerCaOH2 = CalciumCarbonateElements.MolarMassCaCO3 / CalciumCarbonateElements.MolarMassCaOH2;

        // NaOH / Na2CO3 dissolution & carbonation
        public const float WaterPerNaOHSolid = (1f - ChlorAlkaliElements.NaOHSolutionMassFrac) / ChlorAlkaliElements.NaOHSolutionMassFrac;
        public const float NaOHSolidPerWater = 1f / WaterPerNaOHSolid;
        public const float CO2PerNaOHAq = CalciumCarbonateElements.CO2PerNaOHAq;
        public const float NaOHAqPerCO2 = 1f / CO2PerNaOHAq;
        public const float CO2PerNaOHSolid = CalciumCarbonateElements.MolarMassCO2 / (2f * ChlorAlkaliElements.MolarMassNaOH);
        public const float NaOHSolidPerCO2 = 1f / CO2PerNaOHSolid;
        public const float Na2CO3PerNaOHSolid = CalciumCarbonateElements.MolarMassNa2CO3 / (2f * ChlorAlkaliElements.MolarMassNaOH);
        public const float WaterPerNa2CO3Solid = (1f - CalciumCarbonateElements.Na2CO3SolutionMassFrac) / CalciumCarbonateElements.Na2CO3SolutionMassFrac;
        public const float Na2CO3SolidPerWater = 1f / WaterPerNa2CO3Solid;

        // Causticizing: Na2CO3(aq) + Ca(OH)2 -> 2 NaOH(aq) + CaCO3(s) (+ Water)
        private const float MolesNa2CO3PerKgSol = CalciumCarbonateElements.Na2CO3SolutionMassFrac / CalciumCarbonateElements.MolarMassNa2CO3;
        public const float CaOH2PerNa2CO3Aq = MolesNa2CO3PerKgSol * CalciumCarbonateElements.MolarMassCaOH2;
        public const float LimePerNa2CO3Aq = MolesNa2CO3PerKgSol * CalciumCarbonateElements.MolarMassCaCO3;
        public const float NaOHAqPerNa2CO3Aq = (2f * MolesNa2CO3PerKgSol * ChlorAlkaliElements.MolarMassNaOH) / ChlorAlkaliElements.NaOHSolutionMassFrac;
        public const float WaterOutPerNa2CO3Aq = (1f + CaOH2PerNa2CO3Aq) - LimePerNa2CO3Aq - NaOHAqPerNa2CO3Aq;

        // Acid reactions per 1 kg acid
        private const float MolesHClPerKg = ChlorAlkaliElements.HClSolutionMassFrac / ChlorAlkaliElements.MolarMassHCl;
        private const float MolesH2SO4PerKg = 1f / SulfurChemistryElements.MolarMassH2SO4;
        private const float MolesH2SO3PerKg = 1f / SulfurChemistryElements.MolarMassH2SO3;

        public const float LimePerHClAq = 0.5f * MolesHClPerKg * CalciumCarbonateElements.MolarMassCaCO3;
        public const float CaOH2PerHClAq = 0.5f * MolesHClPerKg * CalciumCarbonateElements.MolarMassCaOH2;
        public const float CaOPerHClAq = 0.5f * MolesHClPerKg * CalciumCarbonateElements.MolarMassCaO;
        public const float CaCl2PerHClAq = 0.5f * MolesHClPerKg * CalciumCarbonateElements.MolarMassCaCl2;
        public const float CO2PerHClAq = 0.5f * MolesHClPerKg * CalciumCarbonateElements.MolarMassCO2;
        public const float Na2CO3PerHClAq = 0.5f * MolesHClPerKg * CalciumCarbonateElements.MolarMassNa2CO3;
        public const float NaOHSolidPerHClAq = MolesHClPerKg * ChlorAlkaliElements.MolarMassNaOH;
        public const float BrinePerHClAq = (MolesHClPerKg * ChlorAlkaliElements.MolarMassNaCl) / 0.30f;

        public const float LimePerH2SO4 = MolesH2SO4PerKg * CalciumCarbonateElements.MolarMassCaCO3;
        public const float CaOH2PerH2SO4 = MolesH2SO4PerKg * CalciumCarbonateElements.MolarMassCaOH2;
        public const float CaOPerH2SO4 = MolesH2SO4PerKg * CalciumCarbonateElements.MolarMassCaO;
        public const float GypsumPerH2SO4 = MolesH2SO4PerKg * CalciumCarbonateElements.MolarMassCaSO4;
        public const float CO2PerH2SO4 = MolesH2SO4PerKg * CalciumCarbonateElements.MolarMassCO2;
        public const float Na2CO3PerH2SO4 = MolesH2SO4PerKg * CalciumCarbonateElements.MolarMassNa2CO3;
        public const float Na2SO4PerH2SO4 = MolesH2SO4PerKg * ChlorAlkaliElements.MolarMassNa2SO4;
        public const float NaOHSolidPerH2SO4 = 2f * MolesH2SO4PerKg * ChlorAlkaliElements.MolarMassNaOH;

        public const float Na2CO3PerH2SO3 = MolesH2SO3PerKg * CalciumCarbonateElements.MolarMassNa2CO3;
        public const float Na2SO3PerH2SO3 = MolesH2SO3PerKg * ChlorAlkaliElements.MolarMassNa2SO3;
        public const float CO2PerH2SO3 = MolesH2SO3PerKg * CalciumCarbonateElements.MolarMassCO2;
        public const float NaOHSolidPerH2SO3 = 2f * MolesH2SO3PerKg * ChlorAlkaliElements.MolarMassNaOH;

        // Acid-gas scrubbing (per 1 kg NaOH(25.26%) or Na2CO3(29.385%))
        private const float MolesNaOHPerKgSol = ChlorAlkaliElements.NaOHSolutionMassFrac / ChlorAlkaliElements.MolarMassNaOH;
        public const float SO2PerNaOHAq = 0.5f * MolesNaOHPerKgSol * SulfurChemistryElements.MolarMassSO2;              // ~0.20230
        public const float NaOHAqPerSO2 = 1f / SO2PerNaOHAq;
        public const float Na2SO3PerNaOHAqSO2 = 0.5f * MolesNaOHPerKgSol * ChlorAlkaliElements.MolarMassNa2SO3;        // ~0.39800
        public const float WaterOutPerNaOHAqSO2 = (1f + SO2PerNaOHAq) - Na2SO3PerNaOHAqSO2;                            // ~0.80430

        public const float SO3PerNaOHAq = 0.5f * MolesNaOHPerKgSol * SulfurChemistryElements.MolarMassSO3;              // ~0.25282
        public const float NaOHAqPerSO3 = 1f / SO3PerNaOHAq;
        public const float Na2SO4PerNaOHAqSO3 = 0.5f * MolesNaOHPerKgSol * ChlorAlkaliElements.MolarMassNa2SO4;        // ~0.44853
        public const float WaterOutPerNaOHAqSO3 = (1f + SO3PerNaOHAq) - Na2SO4PerNaOHAqSO3;                            // ~0.80430

        public const float SO2PerNa2CO3Aq = MolesNa2CO3PerKgSol * SulfurChemistryElements.MolarMassSO2;                // ~0.17762
        public const float Na2CO3AqPerSO2 = 1f / SO2PerNa2CO3Aq;
        public const float Na2SO3PerNa2CO3AqSO2 = MolesNa2CO3PerKgSol * ChlorAlkaliElements.MolarMassNa2SO3;           // ~0.34944
        public const float CO2PerNa2CO3AqSO2 = MolesNa2CO3PerKgSol * CalciumCarbonateElements.MolarMassCO2;            // ~0.12202
        public const float WaterOutPerNa2CO3AqSO2 = (1f + SO2PerNa2CO3Aq) - Na2SO3PerNa2CO3AqSO2 - CO2PerNa2CO3AqSO2;  // ~0.70616

        public const float SO3PerNa2CO3Aq = MolesNa2CO3PerKgSol * SulfurChemistryElements.MolarMassSO3;                // ~0.22197
        public const float Na2CO3AqPerSO3 = 1f / SO3PerNa2CO3Aq;
        public const float Na2SO4PerNa2CO3AqSO3 = MolesNa2CO3PerKgSol * ChlorAlkaliElements.MolarMassNa2SO4;           // ~0.39380
        public const float CO2PerNa2CO3AqSO3 = MolesNa2CO3PerKgSol * CalciumCarbonateElements.MolarMassCO2;            // ~0.12202
        public const float WaterOutPerNa2CO3AqSO3 = (1f + SO3PerNa2CO3Aq) - Na2SO4PerNa2CO3AqSO3 - CO2PerNa2CO3AqSO3;  // ~0.70616

        public const float HClGasPerNa2CO3Aq = 2f * MolesNa2CO3PerKgSol * ChlorAlkaliElements.MolarMassHCl;            // ~0.20217
        public const float Na2CO3AqPerHClGas = 1f / HClGasPerNa2CO3Aq;
        public const float CO2PerNa2CO3AqHCl = MolesNa2CO3PerKgSol * CalciumCarbonateElements.MolarMassCO2;            // ~0.12202
        // 29.385 wt% Na2CO3 + 2 HCl(g) yields ~30.001 wt% NaCl directly (clamped so Brine + CO2 never exceeds input).
        public const float BrineOutPerNa2CO3AqHCl = (1f + HClGasPerNa2CO3Aq) - CO2PerNa2CO3AqHCl;                      // ~1.08016

        // Solid-gas reactions (per 1 kg NaOH(s) or Na2CO3(s))
        public const float SO2PerNaOHSolid = SulfurChemistryElements.MolarMassSO2 / (2f * ChlorAlkaliElements.MolarMassNaOH);
        public const float Na2SO3PerNaOHSolidSO2 = ChlorAlkaliElements.MolarMassNa2SO3 / (2f * ChlorAlkaliElements.MolarMassNaOH);
        public const float SO3PerNaOHSolid = SulfurChemistryElements.MolarMassSO3 / (2f * ChlorAlkaliElements.MolarMassNaOH);
        public const float Na2SO4PerNaOHSolidSO3 = ChlorAlkaliElements.MolarMassNa2SO4 / (2f * ChlorAlkaliElements.MolarMassNaOH);
        public const float HClGasPerNaOHSolid = ChlorAlkaliElements.MolarMassHCl / ChlorAlkaliElements.MolarMassNaOH;
        public const float SaltPerNaOHSolidHCl = ChlorAlkaliElements.MolarMassNaCl / ChlorAlkaliElements.MolarMassNaOH;

        public const float SO2PerNa2CO3Solid = SulfurChemistryElements.MolarMassSO2 / CalciumCarbonateElements.MolarMassNa2CO3;
        public const float Na2SO3PerNa2CO3SolidSO2 = ChlorAlkaliElements.MolarMassNa2SO3 / CalciumCarbonateElements.MolarMassNa2CO3;
        public const float SO3PerNa2CO3Solid = SulfurChemistryElements.MolarMassSO3 / CalciumCarbonateElements.MolarMassNa2CO3;
        public const float Na2SO4PerNa2CO3SolidSO3 = ChlorAlkaliElements.MolarMassNa2SO4 / CalciumCarbonateElements.MolarMassNa2CO3;
        public const float HClGasPerNa2CO3Solid = (2f * ChlorAlkaliElements.MolarMassHCl) / CalciumCarbonateElements.MolarMassNa2CO3;
        public const float SaltPerNa2CO3SolidHCl = (2f * ChlorAlkaliElements.MolarMassNaCl) / CalciumCarbonateElements.MolarMassNa2CO3;
        public const float CO2PerNa2CO3SolidHCl = CalciumCarbonateElements.MolarMassCO2 / CalciumCarbonateElements.MolarMassNa2CO3;

        // Real exothermic enthalpies (kJ/mol -> kDTU per kg solid reactant; 1 kJ == 1 kDTU in ONI)
        public const float CaOHydrationHeatKDTUPerKg = 65.2f / (CalciumCarbonateElements.MolarMassCaO * 0.001f);       // ~1162.7
        public const float CaOCarbonationHeatKDTUPerKg = 178.3f / (CalciumCarbonateElements.MolarMassCaO * 0.001f);    // ~3179.5
        public const float CaOH2CarbonationHeatKDTUPerKg = 113.1f / (CalciumCarbonateElements.MolarMassCaOH2 * 0.001f); // ~1526.5
        public const float NaOHDissolveHeatKDTUPerKg = 44.5f / (ChlorAlkaliElements.MolarMassNaOH * 0.001f);           // ~1112.6

        private const float AcidNeutralizeHeatBoostK = 35f;
        private const float CO2NaOHHeatBoostK = 25f;
        private const float SafeAqTempCapK = 370f;
        private const float MinMassKg = 0.0005f;
        private const float TickIntervalSec = 1.0f;

        private static float accumDt;
        private static readonly int[] DX = { 0, 1, -1, 0 };
        private static readonly int[] DY = { 1, 0, 0, -1 };

        private static float shcWater = 4.179f, waterMaxMass = 1000f;
        private static float shcCO2 = 0.846f;
        private static float shcLime = 0.834f;
        private static float shcCaO = 0.75f;
        private static float shcCaOH2 = 1.18f;
        private static float shcNaOHAq = 3.60f, naohAqMaxMass = 1280f;
        private static float shcNaOHSolid = 1.49f;
        private static float shcNa2CO3Aq = 3.30f, na2co3AqMaxMass = 1320f;
        private static float shcNa2CO3Solid = 1.06f;
        private static float shcHClAq = 3.20f;
        private static float shcHClGas = 0.799f;
        private static float shcSO2 = 0.622f;
        private static float shcSO3Gas = 0.633f;
        private static float shcH2SO4 = 1.42f;
        private static float shcH2SO3 = 1.40f;
        private static bool shcReady;

        public static void Reset()
        {
            accumDt = 0f;
            shcReady = false;
        }

        private static void EnsureShc()
        {
            if (shcReady) return;
            Element w = ElementLoader.FindElementByHash(SimHashes.Water);
            if (w != null) { shcWater = w.specificHeatCapacity; waterMaxMass = w.maxMass; }
            Element co2 = ElementLoader.FindElementByHash(SimHashes.CarbonDioxide);
            if (co2 != null) shcCO2 = co2.specificHeatCapacity;
            Element lime = ElementLoader.FindElementByHash(SimHashes.Lime);
            if (lime != null) shcLime = lime.specificHeatCapacity;
            Element cao = ElementLoader.FindElementByHash(CalciumCarbonateElements.CalciumOxideHash);
            if (cao != null) shcCaO = cao.specificHeatCapacity;
            Element caoh = ElementLoader.FindElementByHash(CalciumCarbonateElements.CalciumHydroxideHash);
            if (caoh != null) shcCaOH2 = caoh.specificHeatCapacity;
            Element naohAq = ElementLoader.FindElementByHash(ChlorAlkaliElements.SodiumHydroxideSolutionHash);
            if (naohAq != null) { shcNaOHAq = naohAq.specificHeatCapacity; naohAqMaxMass = naohAq.maxMass; }
            Element naohS = ElementLoader.FindElementByHash(ChlorAlkaliElements.SodiumHydroxideHash);
            if (naohS != null) shcNaOHSolid = naohS.specificHeatCapacity;
            Element na2co3Aq = ElementLoader.FindElementByHash(CalciumCarbonateElements.SodiumCarbonateSolutionHash);
            if (na2co3Aq != null) { shcNa2CO3Aq = na2co3Aq.specificHeatCapacity; na2co3AqMaxMass = na2co3Aq.maxMass; }
            Element na2co3S = ElementLoader.FindElementByHash(CalciumCarbonateElements.SodiumCarbonateHash);
            if (na2co3S != null) shcNa2CO3Solid = na2co3S.specificHeatCapacity;
            Element hcl = ElementLoader.FindElementByHash(ChlorAlkaliElements.HydrochloricAcidHash);
            if (hcl != null) shcHClAq = hcl.specificHeatCapacity;
            Element hclG = ElementLoader.FindElementByHash(ChlorAlkaliElements.HydrogenChlorideHash);
            if (hclG != null) shcHClGas = hclG.specificHeatCapacity;
            Element so2 = ElementLoader.FindElementByHash(SulfurChemistryElements.SulfurDioxideHash);
            if (so2 != null) shcSO2 = so2.specificHeatCapacity;
            Element so3G = ElementLoader.FindElementByHash(SulfurChemistryElements.SulfurTrioxideHash);
            if (so3G != null) shcSO3Gas = so3G.specificHeatCapacity;
            Element h2so4 = ElementLoader.FindElementByHash(SulfurChemistryElements.SulfuricAcidHash);
            if (h2so4 != null) shcH2SO4 = h2so4.specificHeatCapacity;
            Element h2so3 = ElementLoader.FindElementByHash(SulfurChemistryElements.SulfurousAcidHash);
            if (h2so3 != null) shcH2SO3 = h2so3.specificHeatCapacity;
            shcReady = true;
        }

        public static void Tick(float dt)
        {
            if (!ChemistryTickLock.IsReady() || Game.Instance == null || Grid.CellCount <= 0 || !Grid.IsValidCell(0))
            {
                return;
            }
            if (!SulfurChemistryElements.EnsureIndices() || !ChlorAlkaliElements.EnsureIndices() || !CalciumCarbonateElements.EnsureIndices())
            {
                return;
            }
            EnsureShc();

            accumDt += dt;
            if (accumDt < TickIntervalSec)
            {
                return;
            }
            accumDt -= TickIntervalSec;
            if (accumDt > TickIntervalSec)
            {
                accumDt = 0f;
            }

            RunPass();
        }

        private static void RunPass()
        {
            int count = Grid.CellCount;
            ChemistryTickLock.EnsureFrame();

            int width = Grid.WidthInCells;
            int height = Grid.HeightInCells;

            ushort limeIdx = CalciumCarbonateElements.LimeIdx;
            ushort caoIdx = CalciumCarbonateElements.CalciumOxideIdx;
            ushort caohIdx = CalciumCarbonateElements.CalciumHydroxideIdx;
            ushort na2co3AqIdx = CalciumCarbonateElements.SodiumCarbonateSolutionIdx;
            ushort na2co3SIdx = CalciumCarbonateElements.SodiumCarbonateIdx;
            ushort naohSIdx = CalciumCarbonateElements.SodiumHydroxideSolidIdx;
            ushort naohAqIdx = ChlorAlkaliElements.SodiumHydroxideSolutionIdx;
            ushort co2Idx = CalciumCarbonateElements.CO2Idx;
            ushort so2Idx = SulfurChemistryElements.SulfurDioxideIdx;
            ushort so3Idx = SulfurChemistryElements.SulfurTrioxideIdx;
            ushort hclGasIdx = ChlorAlkaliElements.HydrogenChlorideIdx;
            ushort vacIdx = SulfurChemistryElements.VacuumIdx;
            ushort waterIdx = SulfurChemistryElements.WaterIdx;
            ushort hclAqIdx = ChlorAlkaliElements.HydrochloricAcidIdx;
            ushort h2so4Idx = SulfurChemistryElements.SulfuricAcidIdx;
            ushort h2so3Idx = SulfurChemistryElements.SulfurousAcidIdx;

            bool prevSuppress = SimMessages_AddRemoveSubstance_SemiPermeableTile_Patch.SuppressRedirect;
            SimMessages_AddRemoveSubstance_SemiPermeableTile_Patch.SuppressRedirect = true;
            try
            {
            for (int cell = 0; cell < count; cell++)
            {
                ushort idx = Grid.ElementIdx[cell];
                if (idx != limeIdx && idx != caoIdx && idx != caohIdx && idx != na2co3AqIdx
                    && idx != na2co3SIdx && idx != naohSIdx && idx != co2Idx
                    && idx != so2Idx && idx != so3Idx && idx != hclGasIdx)
                {
                    continue;
                }
                if (ChemistryTickLock.IsCellLocked(cell))
                {
                    continue;
                }
                float mass = Grid.Mass[cell];
                if (mass < MinMassKg)
                {
                    continue;
                }
                float temp = Grid.Temperature[cell];
                int cx = cell % width;
                int cy = cell / width;

                if (idx == co2Idx)
                {
                    float availGas = ChemistryTickLock.GetAvailableGasMass(cell);
                    if (availGas < MinMassKg || availGas < mass - MinMassKg)
                    {
                        continue;
                    }
                    TryReactCO2WithAdjacentNaOHSolution(cell, cx, cy, width, height, mass, temp, naohAqIdx);
                }
                else if (idx == so2Idx || idx == so3Idx || idx == hclGasIdx)
                {
                    float availGas = ChemistryTickLock.GetAvailableGasMass(cell);
                    if (availGas < MinMassKg || availGas < mass - MinMassKg)
                    {
                        continue;
                    }
                    TryReactAcidGasWithAdjacentBaseLiquid(cell, cx, cy, width, height, idx, mass, temp,
                        naohAqIdx, na2co3AqIdx, so2Idx, so3Idx, hclGasIdx, vacIdx, co2Idx);
                }
                else if (idx == na2co3AqIdx)
                {
                    if (ChemistryTickLock.HasPendingLiquid(cell))
                    {
                        continue;
                    }
                    if (temp >= CalciumCarbonateElements.Na2CO3SolutionBoilTempK)
                    {
                        DecomposeNa2CO3Solution(cell, mass, temp);
                    }
                    else
                    {
                        TryReactNa2CO3AqWithAdjacentAcid(cell, cx, cy, width, height, mass, temp, hclAqIdx, h2so4Idx, h2so3Idx, vacIdx, co2Idx);
                    }
                }
                else if (idx == limeIdx)
                {
                    if (temp >= CalciumCarbonateElements.CaCO3DecompTempK)
                    {
                        TryDecomposeSolidTile(cell, cx, cy, width, height, mass, temp,
                            CalciumCarbonateElements.CalciumOxideHash, CaOPerCaCO3, SimHashes.CarbonDioxide, vacIdx, co2Idx);
                    }
                    else
                    {
                        TryReactSolidTileWithNeighbors(cell, cx, cy, width, height, SimHashes.Lime, mass, temp,
                            waterIdx, co2Idx, hclAqIdx, h2so4Idx, h2so3Idx, na2co3AqIdx, vacIdx);
                    }
                }
                else if (idx == caohIdx)
                {
                    if (temp >= CalciumCarbonateElements.CaOH2DecompTempK)
                    {
                        TryDecomposeSolidTile(cell, cx, cy, width, height, mass, temp,
                            CalciumCarbonateElements.CalciumOxideHash, CaOPerCaOH2, SimHashes.Steam, vacIdx, SulfurChemistryElements.SteamIdx);
                    }
                    else
                    {
                        TryReactSolidTileWithNeighbors(cell, cx, cy, width, height, CalciumCarbonateElements.CalciumHydroxideHash, mass, temp,
                            waterIdx, co2Idx, hclAqIdx, h2so4Idx, h2so3Idx, na2co3AqIdx, vacIdx);
                    }
                }
                else if (idx == caoIdx)
                {
                    TryReactSolidTileWithNeighbors(cell, cx, cy, width, height, CalciumCarbonateElements.CalciumOxideHash, mass, temp,
                        waterIdx, co2Idx, hclAqIdx, h2so4Idx, h2so3Idx, na2co3AqIdx, vacIdx);
                }
                else if (idx == na2co3SIdx)
                {
                    TryReactSolidTileWithNeighbors(cell, cx, cy, width, height, CalciumCarbonateElements.SodiumCarbonateHash, mass, temp,
                        waterIdx, co2Idx, hclAqIdx, h2so4Idx, h2so3Idx, na2co3AqIdx, vacIdx);
                }
                else if (idx == naohSIdx)
                {
                    TryReactSolidTileWithNeighbors(cell, cx, cy, width, height, ChlorAlkaliElements.SodiumHydroxideHash, mass, temp,
                        waterIdx, co2Idx, hclAqIdx, h2so4Idx, h2so3Idx, na2co3AqIdx, vacIdx);
                }
            }
            }
            finally
            {
                SimMessages_AddRemoveSubstance_SemiPermeableTile_Patch.SuppressRedirect = prevSuppress;
            }
        }

        private static bool TryDecomposeSolidTile(
            int cell, int cx, int cy, int width, int height,
            float mass, float temp,
            SimHashes solidOutHash, float solidFrac, SimHashes gasOutHash, ushort vacIdx, ushort sameGasIdx)
        {
            int gasTarget = FindGasEmissionTarget(cx, cy, width, height, vacIdx, sameGasIdx);
            if (gasTarget == -1) return false;

            float solidMass = mass * solidFrac;
            float gasMass = mass - solidMass;

            SimMessages.ReplaceElement(cell, solidOutHash, CellEventLogger.Instance.ReceiveElementChanged,
                solidMass, temp, byte.MaxValue, 0);
            SimMessages.AddRemoveSubstance(gasTarget, gasOutHash, CellEventLogger.Instance.ExhaustSimUpdate,
                gasMass, temp, byte.MaxValue, 0);

            ChemistryTickLock.LockCell(cell);
            ChemistryTickLock.LockCell(gasTarget);
            return true;
        }

        private static void DecomposeNa2CO3Solution(int cell, float mass, float temp)
        {
            float solidMass = mass * CalciumCarbonateElements.Na2CO3SolutionMassFrac;
            float steamMass = mass - solidMass;

            SimMessages.ReplaceElement(cell, SimHashes.Steam, CellEventLogger.Instance.ReceiveElementChanged,
                steamMass, temp, byte.MaxValue, 0);
            SpawnSolid(CalciumCarbonateElements.SodiumCarbonateHash, Grid.CellToPosCCC(cell, Grid.SceneLayer.Ore), solidMass, temp);

            ChemistryTickLock.LockCell(cell);
        }

        private static bool TryReactAcidGasWithAdjacentBaseLiquid(
            int gasCell, int cx, int cy, int width, int height,
            ushort gasIdx, float gasMass, float gasTemp,
            ushort naohAqIdx, ushort na2co3AqIdx,
            ushort so2Idx, ushort so3Idx, ushort hclGasIdx,
            ushort vacIdx, ushort co2Idx)
        {
            SimHashes gasHash = gasIdx == so2Idx ? SulfurChemistryElements.SulfurDioxideHash
                : (gasIdx == so3Idx ? SulfurChemistryElements.SulfurTrioxideHash : ChlorAlkaliElements.HydrogenChlorideHash);
            float gasShc = gasIdx == so2Idx ? shcSO2 : (gasIdx == so3Idx ? shcSO3Gas : shcHClGas);
            float heatBoost = gasIdx == so3Idx ? 45f : AcidNeutralizeHeatBoostK;

            for (int d = 0; d < 4; d++)
            {
                int nx = cx + DX[d];
                int ny = cy + DY[d];
                if (nx < 0 || ny < 0 || nx >= width || ny >= height) continue;
                int baseCell = ny * width + nx;
                if (ChemistryTickLock.IsCellLocked(baseCell) || ChemistryTickLock.HasPendingLiquid(baseCell) || SemiPermeableTileManager.IsSemiPermeableTile(baseCell)) continue;

                ushort bIdx = Grid.ElementIdx[baseCell];
                if (bIdx == naohAqIdx)
                {
                    // HCl(g) + NaOH(aq) is already handled by ChlorAlkaliReactions.
                    if (gasIdx == hclGasIdx) continue;

                    float baseMass = Grid.Mass[baseCell];
                    if (baseMass < MinMassKg) continue;
                    float baseTemp = Grid.Temperature[baseCell];

                    float gasPerBase = gasIdx == so2Idx ? SO2PerNaOHAq : SO3PerNaOHAq;
                    float saltPerBase = gasIdx == so2Idx ? Na2SO3PerNaOHAqSO2 : Na2SO4PerNaOHAqSO3;
                    SimHashes saltHash = gasIdx == so2Idx ? ChlorAlkaliElements.SodiumSulfiteHash : ChlorAlkaliElements.SodiumSulfateHash;

                    float needBase = gasMass / gasPerBase;
                    float needGas = baseMass * gasPerBase;
                    float usedBase = Mathf.Min(baseMass, needBase);
                    float usedGas = Mathf.Min(gasMass, needGas);
                    if (usedBase < MinMassKg || usedGas < MinMassKg) continue;

                    float saltMass = usedBase * saltPerBase;
                    float waterMass = (usedBase + usedGas) - saltMass;
                    float outTemp = Mathf.Min(SafeAqTempCapK,
                        SulfurChemistryReactions.CalculateMixedTemperature(usedBase, shcNaOHAq, baseTemp, usedGas, gasShc, gasTemp)
                        + heatBoost * (usedBase / (baseMass + gasMass) * 2f));

                    ApplyGasBaseOutcome(gasCell, baseCell, width, height,
                        gasHash, gasMass, needGas, gasTemp,
                        naohAqIdx, ChlorAlkaliElements.SodiumHydroxideSolutionHash, naohAqMaxMass, baseMass, needBase, baseTemp,
                        SimHashes.Water, waterMass, saltHash, saltMass, 0f, -1, outTemp);
                    return true;
                }
                if (bIdx == na2co3AqIdx)
                {
                    float baseMass = Grid.Mass[baseCell];
                    if (baseMass < MinMassKg) continue;
                    float baseTemp = Grid.Temperature[baseCell];

                    float gasPerBase = gasIdx == so2Idx ? SO2PerNa2CO3Aq : (gasIdx == so3Idx ? SO3PerNa2CO3Aq : HClGasPerNa2CO3Aq);
                    float co2PerBase = gasIdx == so2Idx ? CO2PerNa2CO3AqSO2 : (gasIdx == so3Idx ? CO2PerNa2CO3AqSO3 : CO2PerNa2CO3AqHCl);

                    float needBase = gasMass / gasPerBase;
                    float needGas = baseMass * gasPerBase;
                    float usedBase = Mathf.Min(baseMass, needBase);
                    float usedGas = Mathf.Min(gasMass, needGas);
                    if (usedBase < MinMassKg || usedGas < MinMassKg) continue;

                    int co2Target = FindGasEmissionTarget(nx, ny, width, height, vacIdx, co2Idx);
                    if (co2Target == -1) co2Target = FindGasEmissionTarget(cx, cy, width, height, vacIdx, co2Idx);
                    if (co2Target == -1 && gasMass <= needGas + MinMassKg) co2Target = gasCell;
                    if (co2Target == -1) continue;

                    float co2Mass = usedBase * co2PerBase;
                    float outTemp = Mathf.Min(SafeAqTempCapK,
                        SulfurChemistryReactions.CalculateMixedTemperature(usedBase, shcNa2CO3Aq, baseTemp, usedGas, gasShc, gasTemp)
                        + heatBoost * (usedBase / (baseMass + gasMass) * 2f));

                    if (gasIdx == hclGasIdx)
                    {
                        float brineMass = Mathf.Min(usedBase * BrineOutPerNa2CO3AqHCl, (usedBase + usedGas) - co2Mass);
                        ApplyGasBaseOutcome(gasCell, baseCell, width, height,
                            gasHash, gasMass, needGas, gasTemp,
                            na2co3AqIdx, CalciumCarbonateElements.SodiumCarbonateSolutionHash, na2co3AqMaxMass, baseMass, needBase, baseTemp,
                            SimHashes.Brine, brineMass, SimHashes.Vacuum, 0f, co2Mass, co2Target, outTemp);
                    }
                    else
                    {
                        float saltPerBase = gasIdx == so2Idx ? Na2SO3PerNa2CO3AqSO2 : Na2SO4PerNa2CO3AqSO3;
                        SimHashes saltHash = gasIdx == so2Idx ? ChlorAlkaliElements.SodiumSulfiteHash : ChlorAlkaliElements.SodiumSulfateHash;
                        float saltMass = usedBase * saltPerBase;
                        float waterMass = (usedBase + usedGas) - saltMass - co2Mass;
                        ApplyGasBaseOutcome(gasCell, baseCell, width, height,
                            gasHash, gasMass, needGas, gasTemp,
                            na2co3AqIdx, CalciumCarbonateElements.SodiumCarbonateSolutionHash, na2co3AqMaxMass, baseMass, needBase, baseTemp,
                            SimHashes.Water, waterMass, saltHash, saltMass, co2Mass, co2Target, outTemp);
                    }
                    return true;
                }
            }
            return false;
        }

        private static void ApplyGasBaseOutcome(
            int gasCell, int baseCell, int width, int height,
            SimHashes gasHash, float gasMass, float needGas, float gasTemp,
            ushort baseIdx, SimHashes baseHash, float baseMaxMass, float baseMass, float needBase, float baseTemp,
            SimHashes liqOutHash, float liqOutMass,
            SimHashes solidOutHash, float solidOutMass,
            float co2Mass, int co2Target, float outTemp)
        {
            if (baseMass > needBase + MinMassKg)
            {
                SimMessages.ReplaceElement(baseCell, liqOutHash, CellEventLogger.Instance.ReceiveElementChanged,
                    liqOutMass, outTemp, byte.MaxValue, 0);
                DistributeExcessLiquid(baseCell, gasCell, width, height,
                    baseIdx, baseHash, baseMaxMass, baseMass - needBase, baseTemp);
            }
            else if (gasMass > needGas + MinMassKg)
            {
                SimMessages.ReplaceElement(baseCell, liqOutHash, CellEventLogger.Instance.ReceiveElementChanged,
                    liqOutMass, outTemp, byte.MaxValue, 0);
                SimMessages.ReplaceElement(gasCell, gasHash, CellEventLogger.Instance.ReceiveElementChanged,
                    gasMass - needGas, gasTemp, byte.MaxValue, 0);
            }
            else
            {
                SimMessages.ReplaceElement(baseCell, liqOutHash, CellEventLogger.Instance.ReceiveElementChanged,
                    liqOutMass, outTemp, byte.MaxValue, 0);
                SimMessages.ReplaceElement(gasCell, SimHashes.Vacuum, CellEventLogger.Instance.ReceiveElementChanged,
                    0f, 0f, byte.MaxValue, 0);
            }

            if (solidOutHash != SimHashes.Vacuum && solidOutMass > MinMassKg)
            {
                SpawnSolid(solidOutHash, Grid.CellToPosCCC(baseCell, Grid.SceneLayer.Ore), solidOutMass, outTemp);
            }
            if (co2Mass > MinMassKg && co2Target != -1)
            {
                SimMessages.AddRemoveSubstance(co2Target, SimHashes.CarbonDioxide, CellEventLogger.Instance.ExhaustSimUpdate,
                    co2Mass, outTemp, byte.MaxValue, 0);
                ChemistryTickLock.LockCell(co2Target);
            }

            ChemistryTickLock.LockCell(gasCell);
            ChemistryTickLock.LockCell(baseCell);
        }

        private static bool TryReactSolidWithAcidGas(
            float solidMass, float solidTemp, float solidShc,
            int gasCell, int gx, int gy, int width, int height,
            float gasMass, float gasTemp, SimHashes gasHash, float gasShc, float gasPerSolid,
            SimHashes solidProdHash, float solidProdPerSolid,
            bool emitWater, bool emitCO2, ushort vacIdx, ushort co2Idx, Vector3 spawnPos,
            out float usedSolid)
        {
            usedSolid = 0f;
            float availGas = ChemistryTickLock.GetAvailableGasMass(gasCell);
            if (availGas < MinMassKg || availGas < gasMass - MinMassKg) return false;

            float usedS = Mathf.Min(solidMass, gasMass / gasPerSolid);
            float usedG = usedS * gasPerSolid;
            float remG = Mathf.Max(0f, gasMass - usedG);
            if (usedS < MinMassKg || usedG < MinMassKg) return false;

            float solidProdMass = usedS * solidProdPerSolid;
            float co2Mass = emitCO2
                ? (emitWater ? usedS * CO2PerNa2CO3SolidHCl : (usedS + usedG) - solidProdMass)
                : 0f;
            float waterMass = emitWater ? (usedS + usedG) - solidProdMass - co2Mass : 0f;

            int co2Target = -1;
            if (co2Mass > MinMassKg)
            {
                co2Target = FindGasEmissionTarget(gx, gy, width, height, vacIdx, co2Idx);
                if (co2Target == -1) co2Target = gasCell;
            }

            float heatBoost = gasHash == SulfurChemistryElements.SulfurTrioxideHash ? 45f : CO2NaOHHeatBoostK;
            float outTemp = Mathf.Min(SafeAqTempCapK,
                SulfurChemistryReactions.CalculateMixedTemperature(usedG, gasShc, gasTemp, usedS, solidShc, solidTemp) + heatBoost);

            if (remG > MinMassKg)
            {
                SimMessages.ReplaceElement(gasCell, gasHash, CellEventLogger.Instance.ReceiveElementChanged,
                    remG, gasTemp, byte.MaxValue, 0);
                if (waterMass > MinMassKg)
                {
                    EmitLiquidParticle(gasCell, SulfurChemistryElements.WaterIdx, SimHashes.Water, waterMass, outTemp);
                }
            }
            else if (waterMass > MinMassKg)
            {
                SimMessages.ReplaceElement(gasCell, SimHashes.Water, CellEventLogger.Instance.ReceiveElementChanged,
                    waterMass, outTemp, byte.MaxValue, 0);
            }
            else
            {
                SimMessages.ReplaceElement(gasCell, SimHashes.Vacuum, CellEventLogger.Instance.ReceiveElementChanged,
                    0f, 0f, byte.MaxValue, 0);
            }

            SpawnSolid(solidProdHash, spawnPos, solidProdMass, outTemp);
            if (co2Mass > MinMassKg && co2Target != -1)
            {
                SimMessages.AddRemoveSubstance(co2Target, SimHashes.CarbonDioxide, CellEventLogger.Instance.ExhaustSimUpdate,
                    co2Mass, outTemp, byte.MaxValue, 0);
                ChemistryTickLock.LockCell(co2Target);
            }

            ChemistryTickLock.LockCell(gasCell);
            usedSolid = usedS;
            return true;
        }

        private static bool TryReactCO2WithAdjacentNaOHSolution(
            int co2Cell, int cx, int cy, int width, int height,
            float gasMass, float gasTemp, ushort naohAqIdx)
        {
            for (int d = 0; d < 4; d++)
            {
                int nx = cx + DX[d];
                int ny = cy + DY[d];
                if (nx < 0 || ny < 0 || nx >= width || ny >= height) continue;
                int baseCell = ny * width + nx;
                if (ChemistryTickLock.IsCellLocked(baseCell) || ChemistryTickLock.HasPendingLiquid(baseCell) || SemiPermeableTileManager.IsSemiPermeableTile(baseCell)) continue;
                if (Grid.ElementIdx[baseCell] != naohAqIdx || Grid.Mass[baseCell] < MinMassKg) continue;

                float baseMass = Grid.Mass[baseCell];
                float baseTemp = Grid.Temperature[baseCell];
                float needBase = gasMass * NaOHAqPerCO2;
                float needGas = baseMass * CO2PerNaOHAq;

                float usedBase = Mathf.Min(baseMass, needBase);
                float usedGas = Mathf.Min(gasMass, needGas);
                if (usedBase < MinMassKg || usedGas < MinMassKg) continue;

                float prodMass = usedBase + usedGas;
                float outTemp = SulfurChemistryReactions.CalculateMixedTemperature(usedBase, shcNaOHAq, baseTemp, usedGas, shcCO2, gasTemp)
                    + CO2NaOHHeatBoostK * (usedBase / (baseMass + gasMass) * 2f);
                if (outTemp >= CalciumCarbonateElements.Na2CO3SolutionBoilTempK)
                {
                    continue;
                }

                if (baseMass > needBase + MinMassKg)
                {
                    SimMessages.ReplaceElement(baseCell, CalciumCarbonateElements.SodiumCarbonateSolutionHash, CellEventLogger.Instance.ReceiveElementChanged,
                        prodMass, outTemp, byte.MaxValue, 0);
                    DistributeExcessLiquid(baseCell, co2Cell, width, height,
                        naohAqIdx, ChlorAlkaliElements.SodiumHydroxideSolutionHash, naohAqMaxMass,
                        baseMass - needBase, baseTemp);
                }
                else if (gasMass > needGas + MinMassKg)
                {
                    SimMessages.ReplaceElement(baseCell, CalciumCarbonateElements.SodiumCarbonateSolutionHash, CellEventLogger.Instance.ReceiveElementChanged,
                        prodMass, outTemp, byte.MaxValue, 0);
                    SimMessages.ReplaceElement(co2Cell, SimHashes.CarbonDioxide, CellEventLogger.Instance.ReceiveElementChanged,
                        gasMass - needGas, gasTemp, byte.MaxValue, 0);
                }
                else
                {
                    SimMessages.ReplaceElement(baseCell, CalciumCarbonateElements.SodiumCarbonateSolutionHash, CellEventLogger.Instance.ReceiveElementChanged,
                        prodMass, outTemp, byte.MaxValue, 0);
                    SimMessages.ReplaceElement(co2Cell, SimHashes.Vacuum, CellEventLogger.Instance.ReceiveElementChanged,
                        0f, 0f, byte.MaxValue, 0);
                }

                ChemistryTickLock.LockCell(co2Cell);
                ChemistryTickLock.LockCell(baseCell);
                return true;
            }
            return false;
        }

        private static bool TryReactNa2CO3AqWithAdjacentAcid(
            int baseCell, int cx, int cy, int width, int height,
            float baseMass, float baseTemp,
            ushort hclAqIdx, ushort h2so4Idx, ushort h2so3Idx, ushort vacIdx, ushort co2Idx)
        {
            float frac = CalciumCarbonateElements.Na2CO3SolutionMassFrac;
            for (int d = 0; d < 4; d++)
            {
                int nx = cx + DX[d];
                int ny = cy + DY[d];
                if (nx < 0 || ny < 0 || nx >= width || ny >= height) continue;
                int acidCell = ny * width + nx;
                if (ChemistryTickLock.IsCellLocked(acidCell) || ChemistryTickLock.HasPendingLiquid(acidCell)) continue;

                ushort aIdx = Grid.ElementIdx[acidCell];
                if (aIdx != hclAqIdx && aIdx != h2so4Idx && aIdx != h2so3Idx) continue;
                float acidMass = Grid.Mass[acidCell];
                if (acidMass < MinMassKg) continue;
                float acidTemp = Grid.Temperature[acidCell];

                float solidPerAcid = aIdx == hclAqIdx ? Na2CO3PerHClAq : (aIdx == h2so4Idx ? Na2CO3PerH2SO4 : Na2CO3PerH2SO3);
                float basePerAcid = solidPerAcid / frac;

                float usedAcid = Mathf.Min(acidMass, baseMass / basePerAcid);
                float usedBase = usedAcid * basePerAcid;
                if (usedAcid < MinMassKg || usedBase < MinMassKg) continue;

                float acidShc = aIdx == hclAqIdx ? shcHClAq : (aIdx == h2so4Idx ? shcH2SO4 : shcH2SO3);
                float outTemp = Mathf.Min(SafeAqTempCapK,
                    SulfurChemistryReactions.CalculateMixedTemperature(usedBase, shcNa2CO3Aq, baseTemp, usedAcid, acidShc, acidTemp)
                    + AcidNeutralizeHeatBoostK * (usedAcid / (baseMass + acidMass) * 4f));

                float co2Mass = usedAcid * (aIdx == hclAqIdx ? CO2PerHClAq : (aIdx == h2so4Idx ? CO2PerH2SO4 : CO2PerH2SO3));
                int co2Target = FindGasEmissionTarget(cx, cy, width, height, vacIdx, co2Idx);
                if (co2Target == -1) co2Target = FindGasEmissionTarget(nx, ny, width, height, vacIdx, co2Idx);
                if (co2Target == -1) continue;

                SimHashes acidHash = aIdx == hclAqIdx ? ChlorAlkaliElements.HydrochloricAcidHash
                    : (aIdx == h2so4Idx ? SulfurChemistryElements.SulfuricAcidHash : SulfurChemistryElements.SulfurousAcidHash);

                if (aIdx == hclAqIdx)
                {
                    float brineMass = usedAcid * BrinePerHClAq;
                    float waterMass = (usedBase + usedAcid) - brineMass - co2Mass;
                    ApplyLiquidAcidOutcome(baseCell, acidCell, baseMass, usedBase, baseTemp, acidMass, usedAcid, acidTemp,
                        CalciumCarbonateElements.SodiumCarbonateSolutionHash, acidHash,
                        SimHashes.Brine, brineMass, SimHashes.Water, waterMass, SimHashes.Vacuum, 0f, outTemp);
                }
                else if (aIdx == h2so4Idx)
                {
                    float saltMass = usedAcid * Na2SO4PerH2SO4;
                    float waterMass = (usedBase + usedAcid) - saltMass - co2Mass;
                    ApplyLiquidAcidOutcome(baseCell, acidCell, baseMass, usedBase, baseTemp, acidMass, usedAcid, acidTemp,
                        CalciumCarbonateElements.SodiumCarbonateSolutionHash, acidHash,
                        SimHashes.Water, waterMass, SimHashes.Vacuum, 0f, ChlorAlkaliElements.SodiumSulfateHash, saltMass, outTemp);
                }
                else
                {
                    float saltMass = usedAcid * Na2SO3PerH2SO3;
                    float waterMass = (usedBase + usedAcid) - saltMass - co2Mass;
                    ApplyLiquidAcidOutcome(baseCell, acidCell, baseMass, usedBase, baseTemp, acidMass, usedAcid, acidTemp,
                        CalciumCarbonateElements.SodiumCarbonateSolutionHash, acidHash,
                        SimHashes.Water, waterMass, SimHashes.Vacuum, 0f, ChlorAlkaliElements.SodiumSulfiteHash, saltMass, outTemp);
                }

                if (co2Mass > MinMassKg)
                {
                    SimMessages.AddRemoveSubstance(co2Target, SimHashes.CarbonDioxide, CellEventLogger.Instance.ExhaustSimUpdate,
                        co2Mass, outTemp, byte.MaxValue, 0);
                    ChemistryTickLock.LockCell(co2Target);
                }

                ChemistryTickLock.LockCell(baseCell);
                ChemistryTickLock.LockCell(acidCell);
                return true;
            }
            return false;
        }

        private static bool TryReactSolidTileWithNeighbors(
            int solidCell, int sx, int sy, int width, int height,
            SimHashes solidHash, float solidMass, float solidTemp,
            ushort waterIdx, ushort co2Idx, ushort hclAqIdx, ushort h2so4Idx, ushort h2so3Idx, ushort na2co3AqIdx, ushort vacIdx)
        {
            for (int d = 0; d < 4; d++)
            {
                int nx = sx + DX[d];
                int ny = sy + DY[d];
                if (nx < 0 || ny < 0 || nx >= width || ny >= height) continue;
                int targetCell = ny * width + nx;
                if (ChemistryTickLock.IsCellLocked(targetCell) || ChemistryTickLock.HasPendingLiquid(targetCell)) continue;

                ushort tIdx = Grid.ElementIdx[targetCell];
                float tMass = Grid.Mass[targetCell];
                if (tMass < MinMassKg) continue;
                float tTemp = Grid.Temperature[targetCell];

                if (TryExecuteSolidCellReaction(
                    isDebris: false, solidCell, solidHash, solidMass, solidTemp,
                    targetCell, nx, ny, width, height, tIdx, tMass, tTemp,
                    waterIdx, co2Idx, hclAqIdx, h2so4Idx, h2so3Idx, na2co3AqIdx, vacIdx,
                    Vector3.zero, out float usedSolid))
                {
                    if (usedSolid >= solidMass - MinMassKg)
                    {
                        SimMessages.ReplaceElement(solidCell, SimHashes.Vacuum, CellEventLogger.Instance.ReceiveElementChanged,
                            0f, 0f, byte.MaxValue, 0);
                    }
                    else
                    {
                        // Keep remaining tile mass updated cleanly if reaction didn't already rewrite solidCell
                        if (!ChemistryTickLock.IsCellLocked(solidCell))
                        {
                            SimMessages.ReplaceElement(solidCell, solidHash, CellEventLogger.Instance.ReceiveElementChanged,
                                solidMass - usedSolid, solidTemp, byte.MaxValue, 0);
                        }
                    }
                    ChemistryTickLock.LockCell(solidCell);
                    return true;
                }
            }
            return false;
        }

        internal static bool TryExecuteSolidCellReaction(
            bool isDebris,
            int solidCell, SimHashes solidHash, float solidMass, float solidTemp,
            int targetCell, int tx, int ty, int width, int height,
            ushort tIdx, float tMass, float tTemp,
            ushort waterIdx, ushort co2Idx, ushort hclAqIdx, ushort h2so4Idx, ushort h2so3Idx, ushort na2co3AqIdx, ushort vacIdx,
            Vector3 spawnPos,
            out float usedSolid)
        {
            EnsureShc();
            usedSolid = 0f;
            Vector3 pos = isDebris ? spawnPos : Grid.CellToPosCCC(targetCell, Grid.SceneLayer.Ore);

            // 1. CaO reactions
            if (solidHash == CalciumCarbonateElements.CalciumOxideHash)
            {
                if (tIdx == waterIdx)
                {
                    float usedS = Mathf.Min(solidMass, tMass * CaOPerWater);
                    float usedW = usedS * WaterPerCaO;
                    float remW = Mathf.Max(0f, tMass - usedW);
                    if (usedS < MinMassKg || usedW < MinMassKg) return false;

                    float prodMass = usedS + usedW;
                    float qExo = usedS * CaOHydrationHeatKDTUPerKg;
                    float baseMix = SulfurChemistryReactions.CalculateMixedTemperature(
                        remW > MinMassKg ? tMass : usedW, shcWater, tTemp, usedS, shcCaO, solidTemp);
                    float cap = prodMass * shcCaOH2 + (remW > MinMassKg ? remW * shcWater : 0f);
                    float outTemp = baseMix + qExo / Mathf.Max(0.001f, cap);
                    if (outTemp > CalciumCarbonateElements.CaOH2DecompTempK) return false;

                    if (remW > MinMassKg)
                    {
                        SimMessages.ReplaceElement(targetCell, SimHashes.Water, CellEventLogger.Instance.ReceiveElementChanged,
                            remW, outTemp, byte.MaxValue, 0);
                    }
                    else
                    {
                        SimMessages.ReplaceElement(targetCell, SimHashes.Vacuum, CellEventLogger.Instance.ReceiveElementChanged,
                            0f, 0f, byte.MaxValue, 0);
                    }
                    SpawnSolid(CalciumCarbonateElements.CalciumHydroxideHash, pos, prodMass, outTemp);
                    ChemistryTickLock.LockCell(targetCell);
                    usedSolid = usedS;
                    return true;
                }
                if (tIdx == co2Idx)
                {
                    float availGas = ChemistryTickLock.GetAvailableGasMass(targetCell);
                    if (availGas < MinMassKg || availGas < tMass - MinMassKg) return false;

                    float usedS = Mathf.Min(solidMass, tMass * CaOPerCO2);
                    float usedG = usedS * CO2PerCaO;
                    float remG = Mathf.Max(0f, tMass - usedG);
                    float remS = Mathf.Max(0f, solidMass - usedS);
                    if (usedS < MinMassKg || usedG < MinMassKg) return false;

                    float limeMass = usedS + usedG;
                    float qExo = usedS * CaOCarbonationHeatKDTUPerKg;
                    float baseMix = SulfurChemistryReactions.CalculateMixedTemperature(tMass, shcCO2, tTemp, solidMass, shcCaO, solidTemp);
                    float cap = limeMass * shcLime + remG * shcCO2 + remS * shcCaO;
                    float outTemp = baseMix + qExo / Mathf.Max(0.001f, cap);
                    if (outTemp > CalciumCarbonateElements.CaCO3DecompTempK) return false;

                    if (remG > MinMassKg)
                    {
                        SimMessages.ReplaceElement(targetCell, SimHashes.CarbonDioxide, CellEventLogger.Instance.ReceiveElementChanged,
                            remG, outTemp, byte.MaxValue, 0);
                    }
                    else
                    {
                        SimMessages.ReplaceElement(targetCell, SimHashes.Vacuum, CellEventLogger.Instance.ReceiveElementChanged,
                            0f, 0f, byte.MaxValue, 0);
                    }
                    if (!isDebris && remS > MinMassKg)
                    {
                        SimMessages.ReplaceElement(solidCell, solidHash, CellEventLogger.Instance.ReceiveElementChanged,
                            remS, outTemp, byte.MaxValue, 0);
                        ChemistryTickLock.LockCell(solidCell);
                    }
                    SpawnSolid(SimHashes.Lime, pos, limeMass, outTemp);
                    ChemistryTickLock.LockCell(targetCell);
                    usedSolid = usedS;
                    return true;
                }
                if (tIdx == hclAqIdx)
                {
                    return ReactSolidWithAcid(solidHash, solidMass, solidTemp, shcCaO, targetCell, tx, ty, width, height,
                        tMass, tTemp, ChlorAlkaliElements.HydrochloricAcidHash, shcHClAq, CaOPerHClAq,
                        SimHashes.Water, 0f, CalciumCarbonateElements.CalciumChlorideHash, CaCl2PerHClAq, 0f, vacIdx, pos, out usedSolid);
                }
                if (tIdx == h2so4Idx)
                {
                    return ReactSolidWithAcid(solidHash, solidMass, solidTemp, shcCaO, targetCell, tx, ty, width, height,
                        tMass, tTemp, SulfurChemistryElements.SulfuricAcidHash, shcH2SO4, CaOPerH2SO4,
                        SimHashes.Water, 0f, CalciumCarbonateElements.GypsumHash, GypsumPerH2SO4, 0f, vacIdx, pos, out usedSolid);
                }
                return false;
            }

            // 2. Ca(OH)2 reactions
            if (solidHash == CalciumCarbonateElements.CalciumHydroxideHash)
            {
                if (tIdx == co2Idx)
                {
                    float availGas = ChemistryTickLock.GetAvailableGasMass(targetCell);
                    if (availGas < MinMassKg || availGas < tMass - MinMassKg) return false;

                    float usedS = Mathf.Min(solidMass, tMass * CaOH2PerCO2);
                    float usedG = usedS * CO2PerCaOH2;
                    float remG = Mathf.Max(0f, tMass - usedG);
                    float remS = Mathf.Max(0f, solidMass - usedS);
                    if (usedS < MinMassKg || usedG < MinMassKg) return false;

                    float limeMass = usedS * CaCO3PerCaOH2;
                    float waterMass = (usedS + usedG) - limeMass;
                    float qExo = usedS * CaOH2CarbonationHeatKDTUPerKg;
                    float baseMix = SulfurChemistryReactions.CalculateMixedTemperature(tMass, shcCO2, tTemp, solidMass, shcCaOH2, solidTemp);
                    float cap = limeMass * shcLime + waterMass * shcWater + remG * shcCO2 + remS * shcCaOH2;
                    float outTemp = baseMix + qExo / Mathf.Max(0.001f, cap);
                    if (outTemp > CalciumCarbonateElements.CaCO3DecompTempK) return false;

                    if (remG > MinMassKg)
                    {
                        SimMessages.ReplaceElement(targetCell, SimHashes.CarbonDioxide, CellEventLogger.Instance.ReceiveElementChanged,
                            remG, outTemp, byte.MaxValue, 0);
                        EmitLiquidParticle(targetCell, SulfurChemistryElements.WaterIdx, SimHashes.Water, waterMass, outTemp);
                    }
                    else
                    {
                        SimMessages.ReplaceElement(targetCell, SimHashes.Water, CellEventLogger.Instance.ReceiveElementChanged,
                            waterMass, outTemp, byte.MaxValue, 0);
                    }
                    if (!isDebris && remS > MinMassKg)
                    {
                        SimMessages.ReplaceElement(solidCell, solidHash, CellEventLogger.Instance.ReceiveElementChanged,
                            remS, outTemp, byte.MaxValue, 0);
                        ChemistryTickLock.LockCell(solidCell);
                    }
                    SpawnSolid(SimHashes.Lime, pos, limeMass, outTemp);
                    ChemistryTickLock.LockCell(targetCell);
                    usedSolid = usedS;
                    return true;
                }
                if (tIdx == na2co3AqIdx)
                {
                    float usedS = Mathf.Min(solidMass, tMass * CaOH2PerNa2CO3Aq);
                    float usedL = usedS / CaOH2PerNa2CO3Aq;
                    float remL = Mathf.Max(0f, tMass - usedL);
                    if (usedS < MinMassKg || usedL < MinMassKg) return false;

                    float naohAqMass = usedL * NaOHAqPerNa2CO3Aq;
                    float limeMass = usedL * LimePerNa2CO3Aq;
                    float waterOutMass = (usedL + usedS) - naohAqMass - limeMass;
                    float outTemp = SulfurChemistryReactions.CalculateMixedTemperature(usedL, shcNa2CO3Aq, tTemp, usedS, shcCaOH2, solidTemp);

                    if (remL > MinMassKg)
                    {
                        SimMessages.ReplaceElement(targetCell, CalciumCarbonateElements.SodiumCarbonateSolutionHash, CellEventLogger.Instance.ReceiveElementChanged,
                            remL, tTemp, byte.MaxValue, 0);
                        EmitLiquidParticle(targetCell, ChlorAlkaliElements.SodiumHydroxideSolutionIdx, ChlorAlkaliElements.SodiumHydroxideSolutionHash, naohAqMass, outTemp);
                    }
                    else
                    {
                        SimMessages.ReplaceElement(targetCell, ChlorAlkaliElements.SodiumHydroxideSolutionHash, CellEventLogger.Instance.ReceiveElementChanged,
                            naohAqMass, outTemp, byte.MaxValue, 0);
                    }
                    if (waterOutMass > MinMassKg)
                    {
                        EmitLiquidParticle(targetCell, SulfurChemistryElements.WaterIdx, SimHashes.Water, waterOutMass, outTemp);
                    }
                    SpawnSolid(SimHashes.Lime, pos, limeMass, outTemp);
                    ChemistryTickLock.LockCell(targetCell);
                    usedSolid = usedS;
                    return true;
                }
                if (tIdx == hclAqIdx)
                {
                    return ReactSolidWithAcid(solidHash, solidMass, solidTemp, shcCaOH2, targetCell, tx, ty, width, height,
                        tMass, tTemp, ChlorAlkaliElements.HydrochloricAcidHash, shcHClAq, CaOH2PerHClAq,
                        SimHashes.Water, 0f, CalciumCarbonateElements.CalciumChlorideHash, CaCl2PerHClAq, 0f, vacIdx, pos, out usedSolid);
                }
                if (tIdx == h2so4Idx)
                {
                    return ReactSolidWithAcid(solidHash, solidMass, solidTemp, shcCaOH2, targetCell, tx, ty, width, height,
                        tMass, tTemp, SulfurChemistryElements.SulfuricAcidHash, shcH2SO4, CaOH2PerH2SO4,
                        SimHashes.Water, 0f, CalciumCarbonateElements.GypsumHash, GypsumPerH2SO4, 0f, vacIdx, pos, out usedSolid);
                }
                return false;
            }

            // 3. Lime (CaCO3) reactions
            if (solidHash == SimHashes.Lime)
            {
                if (tIdx == hclAqIdx)
                {
                    return ReactSolidWithAcid(solidHash, solidMass, solidTemp, shcLime, targetCell, tx, ty, width, height,
                        tMass, tTemp, ChlorAlkaliElements.HydrochloricAcidHash, shcHClAq, LimePerHClAq,
                        SimHashes.Water, 0f, CalciumCarbonateElements.CalciumChlorideHash, CaCl2PerHClAq, CO2PerHClAq, vacIdx, pos, out usedSolid);
                }
                if (tIdx == h2so4Idx)
                {
                    return ReactSolidWithAcid(solidHash, solidMass, solidTemp, shcLime, targetCell, tx, ty, width, height,
                        tMass, tTemp, SulfurChemistryElements.SulfuricAcidHash, shcH2SO4, LimePerH2SO4,
                        SimHashes.Water, 0f, CalciumCarbonateElements.GypsumHash, GypsumPerH2SO4, CO2PerH2SO4, vacIdx, pos, out usedSolid);
                }
                return false;
            }

            // 4. Na2CO3 solid reactions
            if (solidHash == CalciumCarbonateElements.SodiumCarbonateHash)
            {
                if (tIdx == waterIdx)
                {
                    float usedS = Mathf.Min(solidMass, tMass * Na2CO3SolidPerWater);
                    float usedW = usedS * WaterPerNa2CO3Solid;
                    float remW = Mathf.Max(0f, tMass - usedW);
                    if (usedS < MinMassKg || usedW < MinMassKg) return false;

                    float prodMass = usedS + usedW;
                    float outTemp = SulfurChemistryReactions.CalculateMixedTemperature(usedW, shcWater, tTemp, usedS, shcNa2CO3Solid, solidTemp);
                    if (outTemp >= CalciumCarbonateElements.Na2CO3SolutionBoilTempK) return false;

                    if (remW > MinMassKg)
                    {
                        SimMessages.ReplaceElement(targetCell, SimHashes.Water, CellEventLogger.Instance.ReceiveElementChanged,
                            remW, tTemp, byte.MaxValue, 0);
                        EmitLiquidParticle(targetCell, CalciumCarbonateElements.SodiumCarbonateSolutionIdx,
                            CalciumCarbonateElements.SodiumCarbonateSolutionHash, prodMass, outTemp);
                    }
                    else
                    {
                        SimMessages.ReplaceElement(targetCell, CalciumCarbonateElements.SodiumCarbonateSolutionHash, CellEventLogger.Instance.ReceiveElementChanged,
                            prodMass, outTemp, byte.MaxValue, 0);
                    }
                    ChemistryTickLock.LockCell(targetCell);
                    usedSolid = usedS;
                    return true;
                }
                if (tIdx == hclAqIdx)
                {
                    return ReactSolidWithAcid(solidHash, solidMass, solidTemp, shcNa2CO3Solid, targetCell, tx, ty, width, height,
                        tMass, tTemp, ChlorAlkaliElements.HydrochloricAcidHash, shcHClAq, Na2CO3PerHClAq,
                        SimHashes.Brine, BrinePerHClAq, SimHashes.Vacuum, 0f, CO2PerHClAq, vacIdx, pos, out usedSolid);
                }
                if (tIdx == h2so4Idx)
                {
                    return ReactSolidWithAcid(solidHash, solidMass, solidTemp, shcNa2CO3Solid, targetCell, tx, ty, width, height,
                        tMass, tTemp, SulfurChemistryElements.SulfuricAcidHash, shcH2SO4, Na2CO3PerH2SO4,
                        SimHashes.Water, 0f, ChlorAlkaliElements.SodiumSulfateHash, Na2SO4PerH2SO4, CO2PerH2SO4, vacIdx, pos, out usedSolid);
                }
                if (tIdx == h2so3Idx)
                {
                    return ReactSolidWithAcid(solidHash, solidMass, solidTemp, shcNa2CO3Solid, targetCell, tx, ty, width, height,
                        tMass, tTemp, SulfurChemistryElements.SulfurousAcidHash, shcH2SO3, Na2CO3PerH2SO3,
                        SimHashes.Water, 0f, ChlorAlkaliElements.SodiumSulfiteHash, Na2SO3PerH2SO3, CO2PerH2SO3, vacIdx, pos, out usedSolid);
                }
                if (tIdx == SulfurChemistryElements.SulfurDioxideIdx)
                {
                    return TryReactSolidWithAcidGas(solidMass, solidTemp, shcNa2CO3Solid, targetCell, tx, ty, width, height,
                        tMass, tTemp, SulfurChemistryElements.SulfurDioxideHash, shcSO2, SO2PerNa2CO3Solid,
                        ChlorAlkaliElements.SodiumSulfiteHash, Na2SO3PerNa2CO3SolidSO2,
                        emitWater: false, emitCO2: true, vacIdx, co2Idx, pos, out usedSolid);
                }
                if (tIdx == SulfurChemistryElements.SulfurTrioxideIdx)
                {
                    return TryReactSolidWithAcidGas(solidMass, solidTemp, shcNa2CO3Solid, targetCell, tx, ty, width, height,
                        tMass, tTemp, SulfurChemistryElements.SulfurTrioxideHash, shcSO3Gas, SO3PerNa2CO3Solid,
                        ChlorAlkaliElements.SodiumSulfateHash, Na2SO4PerNa2CO3SolidSO3,
                        emitWater: false, emitCO2: true, vacIdx, co2Idx, pos, out usedSolid);
                }
                if (tIdx == ChlorAlkaliElements.HydrogenChlorideIdx)
                {
                    return TryReactSolidWithAcidGas(solidMass, solidTemp, shcNa2CO3Solid, targetCell, tx, ty, width, height,
                        tMass, tTemp, ChlorAlkaliElements.HydrogenChlorideHash, shcHClGas, HClGasPerNa2CO3Solid,
                        SimHashes.Salt, SaltPerNa2CO3SolidHCl,
                        emitWater: true, emitCO2: true, vacIdx, co2Idx, pos, out usedSolid);
                }
                return false;
            }

            // 5. NaOH(s) natural dissolution, carbonation, and neutralization
            if (solidHash == ChlorAlkaliElements.SodiumHydroxideHash)
            {
                bool isDirtyWater = tIdx == SulfurChemistryElements.DirtyWaterIdx;
                if (tIdx == waterIdx || isDirtyWater)
                {
                    float effWater = isDirtyWater ? tMass * SulfurChemistryReactions.DirtyWaterWaterFrac : tMass;
                    float usedS = Mathf.Min(solidMass, effWater * NaOHSolidPerWater);
                    float usedW = usedS * WaterPerNaOHSolid;
                    float usedLiq = isDirtyWater ? usedW / SulfurChemistryReactions.DirtyWaterWaterFrac : usedW;
                    float remLiq = Mathf.Max(0f, tMass - usedLiq);
                    if (usedS < MinMassKg || usedW < MinMassKg) return false;

                    float prodMass = usedS + usedW;
                    float qExo = usedS * NaOHDissolveHeatKDTUPerKg;
                    float baseMix = SulfurChemistryReactions.CalculateMixedTemperature(
                        remLiq > MinMassKg ? tMass : usedLiq, shcWater, tTemp, usedS, shcNaOHSolid, solidTemp);
                    float cap = prodMass * shcNaOHAq + (remLiq > MinMassKg ? remLiq * shcWater : 0f);
                    float outTemp = baseMix + qExo / Mathf.Max(0.001f, cap);
                    if (outTemp >= ChlorAlkaliElements.NaOHSolutionBoilTempK) return false;

                    if (remLiq > MinMassKg)
                    {
                        SimMessages.ReplaceElement(targetCell, isDirtyWater ? SimHashes.DirtyWater : SimHashes.Water, CellEventLogger.Instance.ReceiveElementChanged,
                            remLiq, outTemp, byte.MaxValue, 0);
                        EmitLiquidParticle(targetCell, ChlorAlkaliElements.SodiumHydroxideSolutionIdx,
                            ChlorAlkaliElements.SodiumHydroxideSolutionHash, prodMass, outTemp);
                    }
                    else
                    {
                        SimMessages.ReplaceElement(targetCell, ChlorAlkaliElements.SodiumHydroxideSolutionHash, CellEventLogger.Instance.ReceiveElementChanged,
                            prodMass, outTemp, byte.MaxValue, 0);
                    }
                    if (isDirtyWater)
                    {
                        SulfurChemistryReactions.SpawnDirtFromDirtyWater(targetCell, usedLiq, outTemp);
                    }
                    ChemistryTickLock.LockCell(targetCell);
                    usedSolid = usedS;
                    return true;
                }
                if (tIdx == co2Idx)
                {
                    float availGas = ChemistryTickLock.GetAvailableGasMass(targetCell);
                    if (availGas < MinMassKg || availGas < tMass - MinMassKg) return false;

                    float usedS = Mathf.Min(solidMass, tMass * NaOHSolidPerCO2);
                    float usedG = usedS * CO2PerNaOHSolid;
                    float remG = Mathf.Max(0f, tMass - usedG);
                    if (usedS < MinMassKg || usedG < MinMassKg) return false;

                    float na2co3Mass = usedS * Na2CO3PerNaOHSolid;
                    float waterMass = (usedS + usedG) - na2co3Mass;
                    float outTemp = Mathf.Min(SafeAqTempCapK,
                        SulfurChemistryReactions.CalculateMixedTemperature(usedG, shcCO2, tTemp, usedS, shcNaOHSolid, solidTemp) + CO2NaOHHeatBoostK);

                    if (remG > MinMassKg)
                    {
                        SimMessages.ReplaceElement(targetCell, SimHashes.CarbonDioxide, CellEventLogger.Instance.ReceiveElementChanged,
                            remG, tTemp, byte.MaxValue, 0);
                        EmitLiquidParticle(targetCell, SulfurChemistryElements.WaterIdx, SimHashes.Water, waterMass, outTemp);
                    }
                    else
                    {
                        SimMessages.ReplaceElement(targetCell, SimHashes.Water, CellEventLogger.Instance.ReceiveElementChanged,
                            waterMass, outTemp, byte.MaxValue, 0);
                    }
                    SpawnSolid(CalciumCarbonateElements.SodiumCarbonateHash, pos, na2co3Mass, outTemp);
                    ChemistryTickLock.LockCell(targetCell);
                    usedSolid = usedS;
                    return true;
                }
                if (tIdx == hclAqIdx)
                {
                    return ReactSolidWithAcid(solidHash, solidMass, solidTemp, shcNaOHSolid, targetCell, tx, ty, width, height,
                        tMass, tTemp, ChlorAlkaliElements.HydrochloricAcidHash, shcHClAq, NaOHSolidPerHClAq,
                        SimHashes.Brine, BrinePerHClAq, SimHashes.Vacuum, 0f, 0f, vacIdx, pos, out usedSolid);
                }
                if (tIdx == h2so4Idx)
                {
                    return ReactSolidWithAcid(solidHash, solidMass, solidTemp, shcNaOHSolid, targetCell, tx, ty, width, height,
                        tMass, tTemp, SulfurChemistryElements.SulfuricAcidHash, shcH2SO4, NaOHSolidPerH2SO4,
                        SimHashes.Water, 0f, ChlorAlkaliElements.SodiumSulfateHash, Na2SO4PerH2SO4, 0f, vacIdx, pos, out usedSolid);
                }
                if (tIdx == h2so3Idx)
                {
                    return ReactSolidWithAcid(solidHash, solidMass, solidTemp, shcNaOHSolid, targetCell, tx, ty, width, height,
                        tMass, tTemp, SulfurChemistryElements.SulfurousAcidHash, shcH2SO3, NaOHSolidPerH2SO3,
                        SimHashes.Water, 0f, ChlorAlkaliElements.SodiumSulfiteHash, Na2SO3PerH2SO3, 0f, vacIdx, pos, out usedSolid);
                }
                if (tIdx == SulfurChemistryElements.SulfurDioxideIdx)
                {
                    return TryReactSolidWithAcidGas(solidMass, solidTemp, shcNaOHSolid, targetCell, tx, ty, width, height,
                        tMass, tTemp, SulfurChemistryElements.SulfurDioxideHash, shcSO2, SO2PerNaOHSolid,
                        ChlorAlkaliElements.SodiumSulfiteHash, Na2SO3PerNaOHSolidSO2,
                        emitWater: true, emitCO2: false, vacIdx, co2Idx, pos, out usedSolid);
                }
                if (tIdx == SulfurChemistryElements.SulfurTrioxideIdx)
                {
                    return TryReactSolidWithAcidGas(solidMass, solidTemp, shcNaOHSolid, targetCell, tx, ty, width, height,
                        tMass, tTemp, SulfurChemistryElements.SulfurTrioxideHash, shcSO3Gas, SO3PerNaOHSolid,
                        ChlorAlkaliElements.SodiumSulfateHash, Na2SO4PerNaOHSolidSO3,
                        emitWater: true, emitCO2: false, vacIdx, co2Idx, pos, out usedSolid);
                }
                if (tIdx == ChlorAlkaliElements.HydrogenChlorideIdx)
                {
                    return TryReactSolidWithAcidGas(solidMass, solidTemp, shcNaOHSolid, targetCell, tx, ty, width, height,
                        tMass, tTemp, ChlorAlkaliElements.HydrogenChlorideHash, shcHClGas, HClGasPerNaOHSolid,
                        SimHashes.Salt, SaltPerNaOHSolidHCl,
                        emitWater: true, emitCO2: false, vacIdx, co2Idx, pos, out usedSolid);
                }
            }

            return false;
        }

        private static bool ReactSolidWithAcid(
            SimHashes solidHash, float solidMass, float solidTemp, float solidShc,
            int acidCell, int ax, int ay, int width, int height,
            float acidMass, float acidTemp, SimHashes acidHash, float acidShc, float solidPerAcid,
            SimHashes primaryLiqHash, float primaryLiqPerAcid,
            SimHashes solidProdHash, float solidProdPerAcid,
            float co2PerAcid, ushort vacIdx, Vector3 spawnPos,
            out float usedSolid)
        {
            usedSolid = 0f;
            float usedA = Mathf.Min(acidMass, solidMass / solidPerAcid);
            float usedS = usedA * solidPerAcid;
            float remA = Mathf.Max(0f, acidMass - usedA);
            if (usedA < MinMassKg || usedS < MinMassKg) return false;

            float co2Mass = co2PerAcid > 0f ? usedA * co2PerAcid : 0f;
            int co2Target = -1;
            if (co2Mass > MinMassKg)
            {
                co2Target = FindGasEmissionTarget(ax, ay, width, height, vacIdx, CalciumCarbonateElements.CO2Idx);
                if (co2Target == -1)
                {
                    if (remA <= MinMassKg) co2Target = acidCell;
                    else return false;
                }
            }

            float solidProdMass = (solidProdHash != SimHashes.Vacuum && solidProdPerAcid > 0f) ? usedA * solidProdPerAcid : 0f;
            float primaryLiqMass = primaryLiqPerAcid > 0f ? usedA * primaryLiqPerAcid : 0f;
            float waterMass;
            if (primaryLiqHash == SimHashes.Water)
            {
                waterMass = (usedA + usedS) - solidProdMass - co2Mass;
                primaryLiqMass = waterMass;
            }
            else
            {
                waterMass = (usedA + usedS) - primaryLiqMass - solidProdMass - co2Mass;
            }

            float outTemp = Mathf.Min(SafeAqTempCapK,
                SulfurChemistryReactions.CalculateMixedTemperature(usedA, acidShc, acidTemp, usedS, solidShc, solidTemp) + AcidNeutralizeHeatBoostK);

            Element primElem = ElementLoader.FindElementByHash(primaryLiqHash);
            ushort primIdx = primElem != null ? primElem.idx : SulfurChemistryElements.WaterIdx;

            if (remA > MinMassKg)
            {
                SimMessages.ReplaceElement(acidCell, acidHash, CellEventLogger.Instance.ReceiveElementChanged,
                    remA, acidTemp, byte.MaxValue, 0);
                if (primaryLiqMass > MinMassKg)
                {
                    EmitLiquidParticle(acidCell, primIdx, primaryLiqHash, primaryLiqMass, outTemp);
                }
            }
            else
            {
                if (primaryLiqMass > MinMassKg)
                {
                    SimMessages.ReplaceElement(acidCell, primaryLiqHash, CellEventLogger.Instance.ReceiveElementChanged,
                        primaryLiqMass, outTemp, byte.MaxValue, 0);
                }
                else
                {
                    SimMessages.ReplaceElement(acidCell, SimHashes.Vacuum, CellEventLogger.Instance.ReceiveElementChanged,
                        0f, 0f, byte.MaxValue, 0);
                }
            }

            if (primaryLiqHash != SimHashes.Water && waterMass > MinMassKg)
            {
                EmitLiquidParticle(acidCell, SulfurChemistryElements.WaterIdx, SimHashes.Water, waterMass, outTemp);
            }
            if (solidProdMass > MinMassKg)
            {
                SpawnSolid(solidProdHash, spawnPos, solidProdMass, outTemp);
            }
            if (co2Mass > MinMassKg && co2Target != -1)
            {
                SimMessages.AddRemoveSubstance(co2Target, SimHashes.CarbonDioxide, CellEventLogger.Instance.ExhaustSimUpdate,
                    co2Mass, outTemp, byte.MaxValue, 0);
                ChemistryTickLock.LockCell(co2Target);
            }

            ChemistryTickLock.LockCell(acidCell);
            usedSolid = usedS;
            return true;
        }

        private static void ApplyLiquidAcidOutcome(
            int baseCell, int acidCell,
            float baseMass, float usedBase, float baseTemp,
            float acidMass, float usedAcid, float acidTemp,
            SimHashes baseHash, SimHashes acidHash,
            SimHashes mainLiqHash, float mainLiqMass,
            SimHashes extraLiqHash, float extraLiqMass,
            SimHashes solidOutHash, float solidOutMass,
            float outTemp)
        {
            float remBase = baseMass - usedBase;
            float remAcid = acidMass - usedAcid;

            if (remBase <= MinMassKg && remAcid <= MinMassKg)
            {
                SimMessages.ReplaceElement(baseCell, mainLiqHash, CellEventLogger.Instance.ReceiveElementChanged,
                    mainLiqMass, outTemp, byte.MaxValue, 0);
                if (extraLiqHash != SimHashes.Vacuum && extraLiqMass > MinMassKg)
                {
                    SimMessages.ReplaceElement(acidCell, extraLiqHash, CellEventLogger.Instance.ReceiveElementChanged,
                        extraLiqMass, outTemp, byte.MaxValue, 0);
                }
                else
                {
                    SimMessages.ReplaceElement(acidCell, SimHashes.Vacuum, CellEventLogger.Instance.ReceiveElementChanged,
                        0f, 0f, byte.MaxValue, 0);
                }
            }
            else if (remBase > remAcid)
            {
                SimMessages.ReplaceElement(baseCell, baseHash, CellEventLogger.Instance.ReceiveElementChanged,
                    remBase, baseTemp, byte.MaxValue, 0);
                SimMessages.ReplaceElement(acidCell, mainLiqHash, CellEventLogger.Instance.ReceiveElementChanged,
                    mainLiqMass, outTemp, byte.MaxValue, 0);
                if (extraLiqHash != SimHashes.Vacuum && extraLiqMass > MinMassKg)
                {
                    Element el = ElementLoader.FindElementByHash(extraLiqHash);
                    EmitLiquidParticle(acidCell, el != null ? el.idx : SulfurChemistryElements.WaterIdx, extraLiqHash, extraLiqMass, outTemp);
                }
            }
            else
            {
                SimMessages.ReplaceElement(baseCell, mainLiqHash, CellEventLogger.Instance.ReceiveElementChanged,
                    mainLiqMass, outTemp, byte.MaxValue, 0);
                SimMessages.ReplaceElement(acidCell, acidHash, CellEventLogger.Instance.ReceiveElementChanged,
                    remAcid, acidTemp, byte.MaxValue, 0);
                if (extraLiqHash != SimHashes.Vacuum && extraLiqMass > MinMassKg)
                {
                    Element el = ElementLoader.FindElementByHash(extraLiqHash);
                    EmitLiquidParticle(baseCell, el != null ? el.idx : SulfurChemistryElements.WaterIdx, extraLiqHash, extraLiqMass, outTemp);
                }
            }

            if (solidOutHash != SimHashes.Vacuum && solidOutMass > MinMassKg)
            {
                SpawnSolid(solidOutHash, Grid.CellToPosCCC(baseCell, Grid.SceneLayer.Ore), solidOutMass, outTemp);
            }
        }

        private static bool DistributeExcessLiquid(
            int liqCell, int gasCell, int width, int height,
            ushort liqIdx, SimHashes liqHash, float liqMaxMass,
            float remLiq, float liqTemp)
        {
            float left = remLiq;
            int lx = liqCell % width;
            int ly = liqCell / width;

            for (int nd = 0; nd < 4 && left > MinMassKg; nd++)
            {
                int nnx = lx + DX[nd];
                int nny = ly + DY[nd];
                if (nnx < 0 || nny < 0 || nnx >= width || nny >= height) continue;
                int nCell = nny * width + nnx;
                if (nCell == liqCell || nCell == gasCell || ChemistryTickLock.IsCellLocked(nCell) || Grid.Solid[nCell]) continue;
                if (Grid.ElementIdx[nCell] != liqIdx) continue;

                float already = ChemistryTickLock.GetPendingLiquidAdd(nCell);
                float cap = liqMaxMass - (Grid.Mass[nCell] + already);
                if (cap <= MinMassKg) continue;

                float move = Mathf.Min(left, cap);
                SimMessages.AddRemoveSubstance(nCell, liqHash, CellEventLogger.Instance.ExhaustSimUpdate,
                    move, liqTemp, byte.MaxValue, 0);
                ChemistryTickLock.RecordPendingLiquidAdd(nCell, move);
                left -= move;
            }

            if (left > MinMassKg)
            {
                SimMessages.ReplaceElement(gasCell, liqHash, CellEventLogger.Instance.ReceiveElementChanged,
                    left, liqTemp, byte.MaxValue, 0);
                return false;
            }

            SimMessages.ReplaceElement(gasCell, SimHashes.Vacuum, CellEventLogger.Instance.ReceiveElementChanged,
                0f, 0f, byte.MaxValue, 0);
            return true;
        }

        internal static void EmitLiquidParticle(int cell, ushort elemIdx, SimHashes elemHash, float mass, float temp)
        {
            if (mass <= MinMassKg) return;
            if (FallingWater.instance != null && elemIdx != ushort.MaxValue)
            {
                FallingWater.instance.AddParticle(cell, elemIdx, mass, temp, byte.MaxValue, 0, skip_sound: true);
            }
            else
            {
                SimMessages.AddRemoveSubstance(cell, elemHash, CellEventLogger.Instance.ExhaustSimUpdate, mass, temp, byte.MaxValue, 0);
            }
        }

        internal static void SpawnSolid(SimHashes hash, Vector3 pos, float mass, float temp)
        {
            if (mass <= MinMassKg) return;
            Element elem = ElementLoader.FindElementByHash(hash);
            if (elem != null && elem.substance != null)
            {
                elem.substance.SpawnResource(pos, mass, temp, byte.MaxValue, 0);
            }
        }

        private static int FindGasEmissionTarget(int cx, int cy, int width, int height, ushort vacIdx, ushort sameGasIdx)
        {
            for (int d = 0; d < 4; d++)
            {
                int nx = cx + DX[d];
                int ny = cy + DY[d];
                if (nx < 0 || ny < 0 || nx >= width || ny >= height) continue;
                int nCell = ny * width + nx;
                if (ChemistryTickLock.IsCellLocked(nCell) || Grid.Solid[nCell]) continue;
                ushort nIdx = Grid.ElementIdx[nCell];
                if (nIdx == vacIdx || nIdx == sameGasIdx) return nCell;
            }
            for (int d = 0; d < 4; d++)
            {
                int nx = cx + DX[d];
                int ny = cy + DY[d];
                if (nx < 0 || ny < 0 || nx >= width || ny >= height) continue;
                int nCell = ny * width + nx;
                if (ChemistryTickLock.IsCellLocked(nCell) || Grid.Solid[nCell]) continue;
                if (Grid.Element[nCell] != null && Grid.Element[nCell].IsGas) return nCell;
            }
            return -1;
        }
    }

    /// <summary>
    /// Attached to Lime, CalciumOxide, CalciumHydroxide, SodiumCarbonate, and SodiumHydroxide debris
    /// so solid chunks decompose at high temperature and react with water / CO2 / acids / Na2CO3(aq)
    /// in their own cell or 4 orthogonal neighbors.
    /// </summary>
    public class CalciumCarbonateDebrisMonitor : KMonoBehaviour, ISim1000ms
    {
        [MyCmpGet]
        private PrimaryElement primaryElement = null;

        [MyCmpGet]
        private Pickupable pickupable = null;

        private const float MaxSolidReactRateKgPerSec = 5f;
        private const float MinMassKg = 0.0005f;

        private static readonly int[] CheckDX = { 0, 0, 1, -1, 0 };
        private static readonly int[] CheckDY = { 0, 1, 0, 0, -1 };

        public void Sim1000ms(float dt)
        {
            if (!ChemistryTickLock.IsReady() || primaryElement == null || primaryElement.Mass <= MinMassKg
                || !SulfurChemistryElements.EnsureIndices()
                || !ChlorAlkaliElements.EnsureIndices()
                || !CalciumCarbonateElements.EnsureIndices())
            {
                return;
            }
            if (pickupable != null && pickupable.storage != null)
            {
                return;
            }

            int rootCell = Grid.PosToCell(transform.position);
            if (!Grid.IsValidCell(rootCell))
            {
                return;
            }

            SimHashes id = primaryElement.ElementID;
            float temp = primaryElement.Temperature;
            float maxReact = Mathf.Min(primaryElement.Mass, MaxSolidReactRateKgPerSec * dt);

            // Open-world thermal decomposition of debris chunks
            if (id == SimHashes.Lime && temp >= CalciumCarbonateElements.CaCO3DecompTempK && !Grid.Solid[rootCell])
            {
                float caoMass = maxReact * CalciumCarbonateReactions.CaOPerCaCO3;
                float co2Mass = maxReact - caoMass;
                CalciumCarbonateReactions.SpawnSolid(CalciumCarbonateElements.CalciumOxideHash, transform.position, caoMass, temp);
                SimMessages.AddRemoveSubstance(rootCell, SimHashes.CarbonDioxide, CellEventLogger.Instance.ExhaustSimUpdate, co2Mass, temp, byte.MaxValue, 0);
                ConsumeMass(maxReact);
                return;
            }
            if (id == CalciumCarbonateElements.CalciumHydroxideHash && temp >= CalciumCarbonateElements.CaOH2DecompTempK && !Grid.Solid[rootCell])
            {
                float caoMass = maxReact * CalciumCarbonateReactions.CaOPerCaOH2;
                float steamMass = maxReact - caoMass;
                CalciumCarbonateReactions.SpawnSolid(CalciumCarbonateElements.CalciumOxideHash, transform.position, caoMass, temp);
                SimMessages.AddRemoveSubstance(rootCell, SimHashes.Steam, CellEventLogger.Instance.ExhaustSimUpdate, steamMass, temp, byte.MaxValue, 0);
                ConsumeMass(maxReact);
                return;
            }

            int width = Grid.WidthInCells;
            int height = Grid.HeightInCells;
            int rx = rootCell % width;
            int ry = rootCell / width;

            ushort waterIdx = SulfurChemistryElements.WaterIdx;
            ushort co2Idx = CalciumCarbonateElements.CO2Idx;
            ushort hclAqIdx = ChlorAlkaliElements.HydrochloricAcidIdx;
            ushort h2so4Idx = SulfurChemistryElements.SulfuricAcidIdx;
            ushort h2so3Idx = SulfurChemistryElements.SulfurousAcidIdx;
            ushort na2co3AqIdx = CalciumCarbonateElements.SodiumCarbonateSolutionIdx;
            ushort vacIdx = SulfurChemistryElements.VacuumIdx;

            for (int d = 0; d < CheckDX.Length; d++)
            {
                int nx = rx + CheckDX[d];
                int ny = ry + CheckDY[d];
                if (nx < 0 || ny < 0 || nx >= width || ny >= height) continue;
                int targetCell = ny * width + nx;
                if (ChemistryTickLock.IsCellLocked(targetCell) || ChemistryTickLock.HasPendingLiquid(targetCell)) continue;
                float tMass = Grid.Mass[targetCell];
                if (tMass < MinMassKg) continue;

                if (CalciumCarbonateReactions.TryExecuteSolidCellReaction(
                    isDebris: true, rootCell, id, maxReact, temp,
                    targetCell, nx, ny, width, height,
                    Grid.ElementIdx[targetCell], tMass, Grid.Temperature[targetCell],
                    waterIdx, co2Idx, hclAqIdx, h2so4Idx, h2so3Idx, na2co3AqIdx, vacIdx,
                    transform.position, out float usedSolid))
                {
                    ConsumeMass(usedSolid);
                    return;
                }
            }
        }

        private void ConsumeMass(float amount)
        {
            primaryElement.Mass -= amount;
            if (primaryElement.Mass <= MinMassKg)
            {
                Util.KDestroyGameObject(gameObject);
            }
        }
    }

    [HarmonyPatch(typeof(GeneratedOre), nameof(GeneratedOre.LoadGeneratedOre))]
    public static class GeneratedOre_LoadGeneratedOre_CalciumCarb_Patch
    {
        public static void Postfix()
        {
            Tag[] tags =
            {
                SimHashes.Lime.CreateTag(),
                CalciumCarbonateElements.CalciumOxideTag,
                CalciumCarbonateElements.CalciumHydroxideTag,
                CalciumCarbonateElements.SodiumCarbonateTag,
                ChlorAlkaliElements.SodiumHydroxideTag
            };
            for (int i = 0; i < tags.Length; i++)
            {
                GameObject prefab = Assets.GetPrefab(tags[i]);
                if (prefab != null)
                {
                    prefab.AddOrGet<CalciumCarbonateDebrisMonitor>();
                }
            }
        }
    }

    [HarmonyPatch(typeof(Game), "SimEveryTick")]
    public static class Game_SimEveryTick_CalciumCarb_Patch
    {
        public static void Postfix(float dt)
        {
            CalciumCarbonateReactions.Tick(dt);
        }
    }
}
