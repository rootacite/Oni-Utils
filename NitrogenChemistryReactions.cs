using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace OniUtils
{
    /// <summary>
    /// 1-game-second simulation pass for nitrogen / urea / ammonia / ammonium natural reactions
    /// and open-world thermal decompositions:
    ///   1. SuspendedDirtyWater &gt;= 104 °C -&gt; 60% Steam + 20% Urea(s) + 20% Dirt(s)
    ///   2. AmmoniaWater(25%)   &gt;= 100 °C    -&gt; 25% Ammonia(g) + 75% Steam
    ///   3. Ammonia(g) + Water(l)             -&gt; AmmoniaWater(25%)  (mixed temp &lt; 100 °C)
    ///      Cell rule: water excess =&gt; NH3 cell becomes AmmoniaWater, water cell keeps leftover water;
    ///                 NH3 excess   =&gt; water cell becomes AmmoniaWater, NH3 cell keeps leftover NH3.
    ///   4. NH4Cl(s) &gt;= 338 °C                -&gt; HCl(g) + NH3(g)
    ///      HCl(g) + NH3(g) (&lt; 338 °C)        -&gt; NH4Cl(s) debris
    ///   5. Acid + NH3 / AmmoniaWater:
    ///        - HCl(aq) + NH3(g)              -&gt; NH4Cl(s) + Water
    ///        - HCl(g)  + NH3(aq)             -&gt; NH4Cl(s) + Water
    ///        - HCl(aq) + NH3(aq)             -&gt; NH4Cl(s) + Water
    ///        - H2SO4   + 2 NH3(g)            -&gt; (NH4)2SO4(s)
    ///        - H2SO4   + 2 NH3(aq)           -&gt; (NH4)2SO4(s) + Water
    ///        - SO3(g/l/s) + 2 NH3(aq)        -&gt; (NH4)2SO4(s) + Water
    ///   6. Strong base displacement (solid tiles &amp; debris):
    ///        - NaOH(aq)   + NH4Cl(s)         -&gt; AmmoniaWater(25%) + Brine(30%) + Salt(s)
    ///        - 2 NaOH(aq) + (NH4)2SO4(s)     -&gt; Na2SO4(s) + AmmoniaWater(25%) + Water
    ///   NOTE: Urea + NaOH(aq) is intentionally restricted to the Solid-Liquid Contactor (ChemicalRefinery).
    /// </summary>
    public static class NitrogenChemistryReactions
    {
        // --- Ammonia absorption (25.00 wt% AmmoniaWater) ---
        public const float NH3PerWater = NitrogenChemistryElements.AmmoniaWaterMassFrac / (1f - NitrogenChemistryElements.AmmoniaWaterMassFrac); // 1/3
        public const float WaterPerNH3 = 1f / NH3PerWater; // 3.0

        // --- Urea + 2 NaOH(25.26%) -> Na2CO3(s) + 2 NH3(25% aq) + H2O (Contactor-only) ---
        private const float MolesNaOHPerKgSol = ChlorAlkaliElements.NaOHSolutionMassFrac / ChlorAlkaliElements.MolarMassNaOH;
        public const float NaOHAqPerUrea = (2f / NitrogenChemistryElements.MolarMassUrea) / MolesNaOHPerKgSol; // ~5.27319
        public const float Na2CO3PerUrea = CalciumCarbonateElements.MolarMassNa2CO3 / NitrogenChemistryElements.MolarMassUrea; // ~1.76484
        public const float NH3AqPerUrea = (2f * NitrogenChemistryElements.MolarMassNH3 / NitrogenChemistryElements.MolarMassUrea) / NitrogenChemistryElements.AmmoniaWaterMassFrac; // ~2.26865
        public const float WaterOutPerUrea = (1f + NaOHAqPerUrea) - Na2CO3PerUrea - NH3AqPerUrea; // ~2.23970

        // --- NH4Cl <-> HCl + NH3 ---
        public const float HClFracInNH4Cl = ChlorAlkaliElements.MolarMassHCl / NitrogenChemistryElements.MolarMassNH4Cl; // ~0.68162
        public const float NH3FracInNH4Cl = NitrogenChemistryElements.MolarMassNH3 / NitrogenChemistryElements.MolarMassNH4Cl; // ~0.31838
        public const float NH3PerHClGas = NitrogenChemistryElements.MolarMassNH3 / ChlorAlkaliElements.MolarMassHCl;
        public const float HClGasPerNH3 = 1f / NH3PerHClGas;

        // --- HCl(aq, 20.2%) + NH3(g) -> NH4Cl(s) + Water ---
        private const float MolesHClPerKgHClAq = ChlorAlkaliElements.HClSolutionMassFrac / ChlorAlkaliElements.MolarMassHCl;
        public const float NH3GasPerHClAq = MolesHClPerKgHClAq * NitrogenChemistryElements.MolarMassNH3;
        public const float NH4ClPerHClAq = MolesHClPerKgHClAq * NitrogenChemistryElements.MolarMassNH4Cl;
        public const float WaterOutPerHClAqNH3 = 1f - ChlorAlkaliElements.HClSolutionMassFrac; // 0.798

        // --- HCl(g) + NH3(aq, 25%) -> NH4Cl(s) + Water ---
        private const float MolesNH3PerKgNH3Aq = NitrogenChemistryElements.AmmoniaWaterMassFrac / NitrogenChemistryElements.MolarMassNH3;
        public const float HClGasPerNH3Aq = MolesNH3PerKgNH3Aq * ChlorAlkaliElements.MolarMassHCl;
        public const float NH4ClPerNH3AqHClGas = MolesNH3PerKgNH3Aq * NitrogenChemistryElements.MolarMassNH4Cl;
        public const float WaterOutPerNH3AqHClGas = 1f - NitrogenChemistryElements.AmmoniaWaterMassFrac; // 0.75

        // --- HCl(aq, 20.2%) + NH3(aq, 25%) -> NH4Cl(s) + Water ---
        public const float NH3AqPerHClAq = NH3GasPerHClAq / NitrogenChemistryElements.AmmoniaWaterMassFrac;
        public const float WaterOutPerHClAqNH3Aq = (1f + NH3AqPerHClAq) - NH4ClPerHClAq;

        // --- H2SO4(100%) + 2 NH3(g) -> (NH4)2SO4(s) ---
        private const float MolesH2SO4PerKg = 1f / SulfurChemistryElements.MolarMassH2SO4;
        public const float NH3GasPerH2SO4 = 2f * MolesH2SO4PerKg * NitrogenChemistryElements.MolarMassNH3;
        public const float AmmSulfatePerH2SO4 = MolesH2SO4PerKg * NitrogenChemistryElements.MolarMassAmmoniumSulfate;

        // --- H2SO4(100%) + 2 NH3(aq, 25%) -> (NH4)2SO4(s) + Water ---
        public const float NH3AqPerH2SO4 = NH3GasPerH2SO4 / NitrogenChemistryElements.AmmoniaWaterMassFrac;
        public const float WaterOutPerH2SO4NH3Aq = (1f + NH3AqPerH2SO4) - AmmSulfatePerH2SO4;

        // --- SO3 + 2 NH3(aq, 25%) -> (NH4)2SO4(s) + Water (consumes 1 mol H2O from NH3(aq)) ---
        private const float MolesSO3PerKg = 1f / SulfurChemistryElements.MolarMassSO3;
        public const float NH3AqPerSO3 = (2f * MolesSO3PerKg * NitrogenChemistryElements.MolarMassNH3) / NitrogenChemistryElements.AmmoniaWaterMassFrac;
        public const float AmmSulfatePerSO3 = MolesSO3PerKg * NitrogenChemistryElements.MolarMassAmmoniumSulfate;
        public const float WaterOutPerSO3NH3Aq = (1f + NH3AqPerSO3) - AmmSulfatePerSO3;

        // --- NaOH(aq, 25.26%) + NH4Cl(s) -> NH3(aq, 25%) + Brine(30%) + Salt(s) (exact mass & water balance) ---
        public const float NH4ClPerNaOHAq = MolesNaOHPerKgSol * NitrogenChemistryElements.MolarMassNH4Cl;
        public const float NH3AqPerNaOHAq = (MolesNaOHPerKgSol * NitrogenChemistryElements.MolarMassNH3) / NitrogenChemistryElements.AmmoniaWaterMassFrac;
        private const float TotalWaterInNaOHAqNH4Cl = (1f - ChlorAlkaliElements.NaOHSolutionMassFrac) + MolesNaOHPerKgSol * SulfurChemistryElements.MolarMassH2O;
        private const float WaterLeftForBrine = TotalWaterInNaOHAqNH4Cl - NH3AqPerNaOHAq * (1f - NitrogenChemistryElements.AmmoniaWaterMassFrac);
        private const float NaClTotalPerNaOHAq = MolesNaOHPerKgSol * ChlorAlkaliElements.MolarMassNaCl;
        public const float BrinePerNaOHAqNH4Cl = WaterLeftForBrine / 0.70f;
        public const float SaltPrecipPerNaOHAqNH4Cl = NaClTotalPerNaOHAq - BrinePerNaOHAqNH4Cl * 0.30f;

        // --- 2 NaOH(aq, 25.26%) + (NH4)2SO4(s) -> Na2SO4(s) + 2 NH3(aq, 25%) + Water ---
        public const float AmmSulfatePerNaOHAq = 0.5f * MolesNaOHPerKgSol * NitrogenChemistryElements.MolarMassAmmoniumSulfate;
        public const float Na2SO4PerNaOHAqAmmSulfate = 0.5f * MolesNaOHPerKgSol * ChlorAlkaliElements.MolarMassNa2SO4;
        public const float WaterOutPerNaOHAqAmmSulfate = (1f + AmmSulfatePerNaOHAq) - Na2SO4PerNaOHAqAmmSulfate - NH3AqPerNaOHAq;

        // Exothermic reaction boosts (K, kept moderate to prevent runaway overheating)
        private const float NeutralizeHeatBoostK = 38f;
        private const float SO3NH3AqHeatBoostK = 80f;
        private const float GasSynthesisHeatBoostK = 35f;

        private const float MinMassKg = 0.0005f;
        private const float TickIntervalSec = 1.0f;

        private static float accumDt;
        private static readonly int[] DX = { 0, 1, -1, 0 };
        private static readonly int[] DY = { 1, 0, 0, -1 };

        private static float shcWater = 4.179f, waterMaxMass = 1000f;
        private static float shcDirtyWater = 4.179f;
        private static float shcNH3 = 2.175f;
        private static float shcNH3Aq = 4.28f;
        private static float shcHClGas = 0.799f;
        private static float shcHClAq = 3.20f;
        private static float shcH2SO4 = 1.42f;
        private static float shcNaOHAq = 3.60f;
        private static float shcSO3Gas = 0.633f, shcSO3Liq = 3.22f, shcSO3Solid = 1.20f;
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
            Element dw = ElementLoader.FindElementByHash(SimHashes.DirtyWater);
            if (dw != null) shcDirtyWater = dw.specificHeatCapacity;
            Element nh3 = ElementLoader.FindElementByHash(NitrogenChemistryElements.AmmoniaHash);
            if (nh3 != null) shcNH3 = nh3.specificHeatCapacity;
            Element nh3aq = ElementLoader.FindElementByHash(NitrogenChemistryElements.AmmoniaWaterHash);
            if (nh3aq != null) shcNH3Aq = nh3aq.specificHeatCapacity;
            Element hclg = ElementLoader.FindElementByHash(ChlorAlkaliElements.HydrogenChlorideHash);
            if (hclg != null) shcHClGas = hclg.specificHeatCapacity;
            Element hcla = ElementLoader.FindElementByHash(ChlorAlkaliElements.HydrochloricAcidHash);
            if (hcla != null) shcHClAq = hcla.specificHeatCapacity;
            Element h2so4 = ElementLoader.FindElementByHash(SulfurChemistryElements.SulfuricAcidHash);
            if (h2so4 != null) shcH2SO4 = h2so4.specificHeatCapacity;
            Element naoh = ElementLoader.FindElementByHash(ChlorAlkaliElements.SodiumHydroxideSolutionHash);
            if (naoh != null) shcNaOHAq = naoh.specificHeatCapacity;
            Element so3g = ElementLoader.FindElementByHash(SulfurChemistryElements.SulfurTrioxideHash);
            if (so3g != null) shcSO3Gas = so3g.specificHeatCapacity;
            Element so3l = ElementLoader.FindElementByHash(SulfurChemistryElements.LiquidSulfurTrioxideHash);
            if (so3l != null) shcSO3Liq = so3l.specificHeatCapacity;
            Element so3s = ElementLoader.FindElementByHash(SulfurChemistryElements.SolidSulfurTrioxideHash);
            if (so3s != null) shcSO3Solid = so3s.specificHeatCapacity;
            shcReady = true;
        }

        public static void Tick(float dt)
        {
            if (dt <= 0f || !ChemistryTickLock.IsReady() || Game.Instance == null || Grid.CellCount <= 0) return;
            accumDt += dt;
            if (accumDt < TickIntervalSec) return;
            accumDt %= TickIntervalSec;

            if (!SulfurChemistryElements.EnsureIndices()
                || !ChlorAlkaliElements.EnsureIndices()
                || !CalciumCarbonateElements.EnsureIndices()
                || !NitrogenChemistryElements.EnsureIndices())
            {
                return;
            }
            EnsureShc();
            ChemistryTickLock.EnsureFrame();

            int width = Grid.WidthInCells;
            int height = Grid.HeightInCells;
            int cellCount = Grid.CellCount;
            bool prevSuppress = SimMessages_AddRemoveSubstance_SemiPermeableTile_Patch.SuppressRedirect;
            SimMessages_AddRemoveSubstance_SemiPermeableTile_Patch.SuppressRedirect = true;
            try
            {

            ushort suspDwIdx = NitrogenChemistryElements.SuspendedDirtyWaterIdx;
            ushort nh3Idx = NitrogenChemistryElements.AmmoniaIdx;
            ushort nh3AqIdx = NitrogenChemistryElements.AmmoniaWaterIdx;
            ushort nh4ClIdx = NitrogenChemistryElements.AmmoniumChlorideIdx;
            ushort nh42SO4Idx = NitrogenChemistryElements.AmmoniumSulfateIdx;
            ushort waterIdx = SulfurChemistryElements.WaterIdx;
            ushort dirtyWaterIdx = SulfurChemistryElements.DirtyWaterIdx;
            ushort hclGasIdx = ChlorAlkaliElements.HydrogenChlorideIdx;
            ushort hclAqIdx = ChlorAlkaliElements.HydrochloricAcidIdx;
            ushort h2so4Idx = SulfurChemistryElements.SulfuricAcidIdx;
            ushort so3GasIdx = SulfurChemistryElements.SulfurTrioxideIdx;
            ushort so3LiqIdx = SulfurChemistryElements.LiquidSulfurTrioxideIdx;
            ushort so3SolidIdx = SulfurChemistryElements.SolidSulfurTrioxideIdx;
            ushort naohAqIdx = ChlorAlkaliElements.SodiumHydroxideSolutionIdx;

            for (int cell = 0; cell < cellCount; cell++)
            {
                if (ChemistryTickLock.IsCellLocked(cell) || ChemistryTickLock.HasPendingLiquid(cell)) continue;
                ushort idx = Grid.ElementIdx[cell];
                float mass = Grid.Mass[cell];
                if (mass <= MinMassKg) continue;

                // 1. SuspendedDirtyWater >= 104 °C -> 60% Steam + 20% Urea + 20% Dirt
                if (idx == suspDwIdx)
                {
                    if (Grid.Temperature[cell] >= NitrogenChemistryElements.SuspendedDirtyWaterBoilTempK)
                    {
                        DecomposeSuspendedDirtyWater(cell, mass, Grid.Temperature[cell]);
                    }
                    continue;
                }

                // 2. AmmoniaWater >= 100 °C -> 25% NH3 + 75% Steam; else react with adjacent HCl/H2SO4/SO3
                if (idx == nh3AqIdx)
                {
                    float temp = Grid.Temperature[cell];
                    if (temp >= NitrogenChemistryElements.AmmoniaWaterDecompTempK)
                    {
                        DecomposeAmmoniaWater(cell, mass, temp);
                        continue;
                    }
                    if (TryReactAmmoniaWaterWithNeighbors(cell, mass, temp, width, height, hclGasIdx, hclAqIdx, h2so4Idx, so3GasIdx, so3LiqIdx))
                    {
                        continue;
                    }
                    continue;
                }

                // 3. NH3(g) + H2O(l) / HCl(g) / HCl(aq) / H2SO4(l)
                if (idx == nh3Idx)
                {
                    TryReactAmmoniaGasWithNeighbors(cell, mass, Grid.Temperature[cell], width, height, waterIdx, dirtyWaterIdx, hclGasIdx, hclAqIdx, h2so4Idx);
                    continue;
                }

                // 4. Solid tile NH4Cl: >= 338 °C -> HCl + NH3; else check adjacent NaOH(aq)
                if (idx == nh4ClIdx)
                {
                    float temp = Grid.Temperature[cell];
                    if (temp >= NitrogenChemistryElements.NH4ClDecompTempK)
                    {
                        DecomposeNH4ClTile(cell, mass, temp);
                        continue;
                    }
                    TryReactSolidSaltTileWithNaOHAq(cell, mass, temp, width, height, naohAqIdx, isSulfate: false);
                    continue;
                }

                // 5. Solid tile (NH4)2SO4: check adjacent NaOH(aq)
                if (idx == nh42SO4Idx)
                {
                    TryReactSolidSaltTileWithNaOHAq(cell, mass, Grid.Temperature[cell], width, height, naohAqIdx, isSulfate: true);
                    continue;
                }

                // 6. Solid tile SO3 + adjacent AmmoniaWater
                if (idx == so3SolidIdx)
                {
                    TryReactSO3TileWithAmmoniaWater(cell, mass, Grid.Temperature[cell], width, height, nh3AqIdx);
                }
            }
            }
            finally
            {
                SimMessages_AddRemoveSubstance_SemiPermeableTile_Patch.SuppressRedirect = prevSuppress;
            }
        }

        private static void SpawnSolid(int cell, SimHashes hash, float mass, float temp, byte dIdx = byte.MaxValue, int dCount = 0)
        {
            if (mass <= MinMassKg) return;
            Element elem = ElementLoader.FindElementByHash(hash);
            if (elem != null && elem.substance != null)
            {
                elem.substance.SpawnResource(Grid.CellToPosCCC(cell, Grid.SceneLayer.Ore), mass, temp, dIdx, dCount);
            }
        }

        private static void DecomposeSuspendedDirtyWater(int cell, float mass, float temp)
        {
            float steamMass = mass * NitrogenChemistryElements.SuspendedDirtyWaterSteamFrac;
            float ureaMass = mass * NitrogenChemistryElements.SuspendedDirtyWaterUreaFrac;
            float dirtMass = Mathf.Max(0f, mass - steamMass - ureaMass);
            byte dIdx = Grid.DiseaseIdx[cell];
            int dCount = Grid.DiseaseCount[cell];

            SimMessages.ReplaceElement(cell, SimHashes.Steam, CellEventLogger.Instance.ReceiveElementChanged,
                steamMass, temp, dIdx, 0);
            SpawnSolid(cell, NitrogenChemistryElements.UreaHash, ureaMass, temp, byte.MaxValue, 0);
            SpawnSolid(cell, SimHashes.Dirt, dirtMass, temp, dCount > 0 ? dIdx : byte.MaxValue, dCount);
            ChemistryTickLock.LockCell(cell);
        }

        private static void DecomposeAmmoniaWater(int cell, float mass, float temp)
        {
            float nh3Mass = mass * NitrogenChemistryElements.AmmoniaWaterMassFrac;
            float steamMass = mass - nh3Mass;

            SimMessages.ReplaceElement(cell, SimHashes.Steam, CellEventLogger.Instance.ReceiveElementChanged,
                steamMass, temp, byte.MaxValue, 0);
            SimMessages.AddRemoveSubstance(cell, NitrogenChemistryElements.AmmoniaHash, CellEventLogger.Instance.ExhaustSimUpdate,
                nh3Mass, temp, byte.MaxValue, 0);
            ChemistryTickLock.LockCell(cell);
        }

        private static void DecomposeNH4ClTile(int cell, float mass, float temp)
        {
            float hclMass = mass * HClFracInNH4Cl;
            float nh3Mass = mass - hclMass;

            SimMessages.ReplaceElement(cell, ChlorAlkaliElements.HydrogenChlorideHash, CellEventLogger.Instance.ReceiveElementChanged,
                hclMass, temp, byte.MaxValue, 0);
            SimMessages.AddRemoveSubstance(cell, NitrogenChemistryElements.AmmoniaHash, CellEventLogger.Instance.ExhaustSimUpdate,
                nh3Mass, temp, byte.MaxValue, 0);
            ChemistryTickLock.LockCell(cell);
        }

        private static void TryReactAmmoniaGasWithNeighbors(
            int nh3Cell, float nh3Mass, float nh3Temp, int width, int height,
            ushort waterIdx, ushort dirtyWaterIdx, ushort hclGasIdx, ushort hclAqIdx, ushort h2so4Idx)
        {
            int cx = nh3Cell % width;
            int cy = nh3Cell / width;

            for (int d = 0; d < 4; d++)
            {
                int nx = cx + DX[d];
                int ny = cy + DY[d];
                if (nx < 0 || ny < 0 || nx >= width || ny >= height) continue;
                int nCell = ny * width + nx;
                if (ChemistryTickLock.IsCellLocked(nCell) || ChemistryTickLock.HasPendingLiquid(nCell)) continue;

                ushort nIdx = Grid.ElementIdx[nCell];
                float nMass = Grid.Mass[nCell];
                if (nMass <= MinMassKg) continue;
                float nTemp = Grid.Temperature[nCell];

                // A. NH3(g) + H2O / Polluted Water (l) -> AmmoniaWater(25%) (< 100 °C)
                // User rule: water excess => NH3 cell becomes AmmoniaWater, water cell keeps leftover liquid;
                //            NH3 excess   => water cell becomes AmmoniaWater, NH3 cell stays NH3.
                bool isDirty = nIdx == dirtyWaterIdx;
                if ((nIdx == waterIdx || isDirty) && !SemiPermeableTileManager.IsSemiPermeableTile(nCell))
                {
                    float effWater = isDirty ? nMass * SulfurChemistryReactions.DirtyWaterWaterFrac : nMass;
                    float maxNH3ForWater = effWater * NH3PerWater;
                    bool waterExcess = maxNH3ForWater >= nh3Mass - MinMassKg;
                    float usedNH3 = waterExcess ? nh3Mass : maxNH3ForWater;
                    float usedWater = usedNH3 * WaterPerNH3;
                    float usedLiq = isDirty ? usedWater / SulfurChemistryReactions.DirtyWaterWaterFrac : usedWater;
                    if (usedNH3 <= MinMassKg || usedWater <= MinMassKg) continue;

                    float mixTemp = SulfurChemistryReactions.CalculateMixedTemperature(
                        usedLiq, isDirty ? shcDirtyWater : shcWater, nTemp, usedNH3, shcNH3, nh3Temp);
                    if (mixTemp >= NitrogenChemistryElements.AmmoniaWaterDecompTempK) continue;

                    float prodMass = usedWater + usedNH3;
                    SimHashes liqHash = isDirty ? SimHashes.DirtyWater : SimHashes.Water;
                    byte wDiseaseIdx = Grid.DiseaseIdx[nCell];
                    int wDiseaseCount = Grid.DiseaseCount[nCell];
                    int keptDisease = waterExcess ? Mathf.RoundToInt(wDiseaseCount * Mathf.Clamp01((nMass - usedLiq) / nMass)) : 0;
                    int movedDisease = wDiseaseCount - keptDisease;

                    if (waterExcess)
                    {
                        float remLiq = nMass - usedLiq;
                        SimMessages.ReplaceElement(nh3Cell, NitrogenChemistryElements.AmmoniaWaterHash, CellEventLogger.Instance.ReceiveElementChanged,
                            prodMass, mixTemp, wDiseaseIdx, movedDisease);
                        if (remLiq > MinMassKg)
                        {
                            SimMessages.ReplaceElement(nCell, liqHash, CellEventLogger.Instance.ReceiveElementChanged,
                                remLiq, nTemp, wDiseaseIdx, keptDisease);
                        }
                        else
                        {
                            SimMessages.ReplaceElement(nCell, SimHashes.Vacuum, CellEventLogger.Instance.ReceiveElementChanged, 0f, nTemp, byte.MaxValue, 0);
                        }
                    }
                    else
                    {
                        float remNH3 = nh3Mass - usedNH3;
                        SimMessages.ReplaceElement(nCell, NitrogenChemistryElements.AmmoniaWaterHash, CellEventLogger.Instance.ReceiveElementChanged,
                            prodMass, mixTemp, wDiseaseIdx, wDiseaseCount);
                        if (remNH3 > MinMassKg)
                        {
                            SimMessages.ReplaceElement(nh3Cell, NitrogenChemistryElements.AmmoniaHash, CellEventLogger.Instance.ReceiveElementChanged,
                                remNH3, nh3Temp, byte.MaxValue, 0);
                        }
                        else
                        {
                            SimMessages.ReplaceElement(nh3Cell, SimHashes.Vacuum, CellEventLogger.Instance.ReceiveElementChanged, 0f, nh3Temp, byte.MaxValue, 0);
                        }
                    }
                    if (isDirty)
                    {
                        SulfurChemistryReactions.SpawnDirtFromDirtyWater(nCell, usedLiq, mixTemp);
                    }
                    ChemistryTickLock.LockCell(nh3Cell);
                    ChemistryTickLock.LockCell(nCell);
                    return;
                }

                // B. NH3(g) + HCl(g) -> NH4Cl(s) (< 338 °C)
                if (nIdx == hclGasIdx)
                {
                    float maxHCl = nh3Mass * HClGasPerNH3;
                    float usedHCl = Mathf.Min(nMass, maxHCl);
                    float usedNH3 = usedHCl * NH3PerHClGas;
                    if (usedHCl <= MinMassKg || usedNH3 <= MinMassKg) continue;

                    float outTemp = SulfurChemistryReactions.CalculateMixedTemperature(usedNH3, shcNH3, nh3Temp, usedHCl, shcHClGas, nTemp) + GasSynthesisHeatBoostK;
                    if (outTemp >= NitrogenChemistryElements.NH4ClDecompTempK) continue;

                    float remNH3 = nh3Mass - usedNH3;
                    float remHCl = nMass - usedHCl;
                    float solidMass = usedNH3 + usedHCl;

                    ReplaceOrVacuum(nh3Cell, NitrogenChemistryElements.AmmoniaHash, remNH3, nh3Temp);
                    ReplaceOrVacuum(nCell, ChlorAlkaliElements.HydrogenChlorideHash, remHCl, nTemp);
                    SpawnSolid(nh3Cell, NitrogenChemistryElements.AmmoniumChlorideHash, solidMass, outTemp);
                    ChemistryTickLock.LockCell(nh3Cell);
                    ChemistryTickLock.LockCell(nCell);
                    return;
                }

                // C. NH3(g) + HCl(aq) -> NH4Cl(s) + Water
                if (nIdx == hclAqIdx && !SemiPermeableTileManager.IsSemiPermeableTile(nCell))
                {
                    float maxNH3 = nMass * NH3GasPerHClAq;
                    float usedNH3 = Mathf.Min(nh3Mass, maxNH3);
                    float usedAcid = usedNH3 / NH3GasPerHClAq;
                    if (usedNH3 <= MinMassKg || usedAcid <= MinMassKg) continue;

                    float outTemp = SulfurChemistryReactions.CalculateMixedTemperature(usedAcid, shcHClAq, nTemp, usedNH3, shcNH3, nh3Temp) + NeutralizeHeatBoostK;
                    float solidMass = usedAcid * NH4ClPerHClAq;
                    float waterMass = usedAcid * WaterOutPerHClAqNH3;
                    float remAcid = nMass - usedAcid;
                    float remNH3 = nh3Mass - usedNH3;

                    ReplaceOrVacuum(nh3Cell, NitrogenChemistryElements.AmmoniaHash, remNH3, nh3Temp);
                    if (remAcid > MinMassKg)
                    {
                        SimMessages.ReplaceElement(nCell, ChlorAlkaliElements.HydrochloricAcidHash, CellEventLogger.Instance.ReceiveElementChanged,
                            remAcid, nTemp, byte.MaxValue, 0);
                        SimMessages.AddRemoveSubstance(nCell, SimHashes.Water, CellEventLogger.Instance.ExhaustSimUpdate,
                            waterMass, outTemp, byte.MaxValue, 0);
                    }
                    else
                    {
                        SimMessages.ReplaceElement(nCell, SimHashes.Water, CellEventLogger.Instance.ReceiveElementChanged,
                            waterMass, outTemp, byte.MaxValue, 0);
                    }
                    SpawnSolid(nCell, NitrogenChemistryElements.AmmoniumChlorideHash, solidMass, outTemp);
                    ChemistryTickLock.LockCell(nh3Cell);
                    ChemistryTickLock.LockCell(nCell);
                    return;
                }

                // D. 2 NH3(g) + H2SO4 -> (NH4)2SO4(s)
                if (nIdx == h2so4Idx && !SemiPermeableTileManager.IsSemiPermeableTile(nCell))
                {
                    float maxNH3 = nMass * NH3GasPerH2SO4;
                    float usedNH3 = Mathf.Min(nh3Mass, maxNH3);
                    float usedAcid = usedNH3 / NH3GasPerH2SO4;
                    if (usedNH3 <= MinMassKg || usedAcid <= MinMassKg) continue;

                    float outTemp = SulfurChemistryReactions.CalculateMixedTemperature(usedAcid, shcH2SO4, nTemp, usedNH3, shcNH3, nh3Temp) + NeutralizeHeatBoostK;
                    float solidMass = usedAcid * AmmSulfatePerH2SO4;
                    float remAcid = nMass - usedAcid;
                    float remNH3 = nh3Mass - usedNH3;

                    ReplaceOrVacuum(nh3Cell, NitrogenChemistryElements.AmmoniaHash, remNH3, nh3Temp);
                    ReplaceOrVacuum(nCell, SulfurChemistryElements.SulfuricAcidHash, remAcid, nTemp);
                    SpawnSolid(nCell, NitrogenChemistryElements.AmmoniumSulfateHash, solidMass, outTemp);
                    ChemistryTickLock.LockCell(nh3Cell);
                    ChemistryTickLock.LockCell(nCell);
                    return;
                }
            }
        }

        private static bool TryReactAmmoniaWaterWithNeighbors(
            int baseCell, float baseMass, float baseTemp, int width, int height,
            ushort hclGasIdx, ushort hclAqIdx, ushort h2so4Idx, ushort so3GasIdx, ushort so3LiqIdx)
        {
            int cx = baseCell % width;
            int cy = baseCell / width;

            for (int d = 0; d < 4; d++)
            {
                int nx = cx + DX[d];
                int ny = cy + DY[d];
                if (nx < 0 || ny < 0 || nx >= width || ny >= height) continue;
                int nCell = ny * width + nx;
                if (ChemistryTickLock.IsCellLocked(nCell) || ChemistryTickLock.HasPendingLiquid(nCell)) continue;

                ushort nIdx = Grid.ElementIdx[nCell];
                float nMass = Grid.Mass[nCell];
                if (nMass <= MinMassKg) continue;
                float nTemp = Grid.Temperature[nCell];

                // A. NH3(aq) + HCl(g) -> NH4Cl(s) + Water
                if (nIdx == hclGasIdx && !SemiPermeableTileManager.IsSemiPermeableTile(baseCell))
                {
                    float maxHCl = baseMass * HClGasPerNH3Aq;
                    float usedHCl = Mathf.Min(nMass, maxHCl);
                    float usedNH3Aq = usedHCl / HClGasPerNH3Aq;
                    if (usedHCl <= MinMassKg || usedNH3Aq <= MinMassKg) continue;

                    float outTemp = SulfurChemistryReactions.CalculateMixedTemperature(usedNH3Aq, shcNH3Aq, baseTemp, usedHCl, shcHClGas, nTemp) + NeutralizeHeatBoostK;
                    float solidMass = usedNH3Aq * NH4ClPerNH3AqHClGas;
                    float waterMass = usedNH3Aq * WaterOutPerNH3AqHClGas;
                    float remBase = baseMass - usedNH3Aq;
                    float remHCl = nMass - usedHCl;

                    ReplaceOrVacuum(nCell, ChlorAlkaliElements.HydrogenChlorideHash, remHCl, nTemp);
                    if (remBase > MinMassKg)
                    {
                        SimMessages.ReplaceElement(baseCell, NitrogenChemistryElements.AmmoniaWaterHash, CellEventLogger.Instance.ReceiveElementChanged,
                            remBase, baseTemp, byte.MaxValue, 0);
                        SimMessages.AddRemoveSubstance(baseCell, SimHashes.Water, CellEventLogger.Instance.ExhaustSimUpdate,
                            waterMass, outTemp, byte.MaxValue, 0);
                    }
                    else
                    {
                        SimMessages.ReplaceElement(baseCell, SimHashes.Water, CellEventLogger.Instance.ReceiveElementChanged,
                            waterMass, outTemp, byte.MaxValue, 0);
                    }
                    SpawnSolid(baseCell, NitrogenChemistryElements.AmmoniumChlorideHash, solidMass, outTemp);
                    ChemistryTickLock.LockCell(baseCell);
                    ChemistryTickLock.LockCell(nCell);
                    return true;
                }

                // B. NH3(aq) + HCl(aq) -> NH4Cl(s) + Water
                if (nIdx == hclAqIdx)
                {
                    float maxNH3Aq = nMass * NH3AqPerHClAq;
                    float usedNH3Aq = Mathf.Min(baseMass, maxNH3Aq);
                    float usedAcid = usedNH3Aq / NH3AqPerHClAq;
                    if (usedNH3Aq <= MinMassKg || usedAcid <= MinMassKg) continue;

                    float outTemp = SulfurChemistryReactions.CalculateMixedTemperature(usedNH3Aq, shcNH3Aq, baseTemp, usedAcid, shcHClAq, nTemp) + NeutralizeHeatBoostK;
                    float solidMass = usedAcid * NH4ClPerHClAq;
                    float waterMass = usedAcid * WaterOutPerHClAqNH3Aq;
                    float remBase = baseMass - usedNH3Aq;
                    float remAcid = nMass - usedAcid;

                    if (remBase <= MinMassKg && remAcid <= MinMassKg)
                    {
                        float w1 = waterMass * 0.5f;
                        SimMessages.ReplaceElement(baseCell, SimHashes.Water, CellEventLogger.Instance.ReceiveElementChanged, w1, outTemp, byte.MaxValue, 0);
                        SimMessages.ReplaceElement(nCell, SimHashes.Water, CellEventLogger.Instance.ReceiveElementChanged, waterMass - w1, outTemp, byte.MaxValue, 0);
                    }
                    else if (remBase <= MinMassKg)
                    {
                        SimMessages.ReplaceElement(baseCell, SimHashes.Water, CellEventLogger.Instance.ReceiveElementChanged, waterMass, outTemp, byte.MaxValue, 0);
                        SimMessages.ReplaceElement(nCell, ChlorAlkaliElements.HydrochloricAcidHash, CellEventLogger.Instance.ReceiveElementChanged, remAcid, nTemp, byte.MaxValue, 0);
                    }
                    else
                    {
                        SimMessages.ReplaceElement(baseCell, NitrogenChemistryElements.AmmoniaWaterHash, CellEventLogger.Instance.ReceiveElementChanged, remBase, baseTemp, byte.MaxValue, 0);
                        SimMessages.ReplaceElement(nCell, SimHashes.Water, CellEventLogger.Instance.ReceiveElementChanged, waterMass, outTemp, byte.MaxValue, 0);
                    }
                    SpawnSolid(baseCell, NitrogenChemistryElements.AmmoniumChlorideHash, solidMass, outTemp);
                    ChemistryTickLock.LockCell(baseCell);
                    ChemistryTickLock.LockCell(nCell);
                    return true;
                }

                // C. 2 NH3(aq) + H2SO4 -> (NH4)2SO4(s) + Water
                if (nIdx == h2so4Idx)
                {
                    float maxNH3Aq = nMass * NH3AqPerH2SO4;
                    float usedNH3Aq = Mathf.Min(baseMass, maxNH3Aq);
                    float usedAcid = usedNH3Aq / NH3AqPerH2SO4;
                    if (usedNH3Aq <= MinMassKg || usedAcid <= MinMassKg) continue;

                    float outTemp = SulfurChemistryReactions.CalculateMixedTemperature(usedNH3Aq, shcNH3Aq, baseTemp, usedAcid, shcH2SO4, nTemp) + NeutralizeHeatBoostK;
                    float solidMass = usedAcid * AmmSulfatePerH2SO4;
                    float waterMass = usedAcid * WaterOutPerH2SO4NH3Aq;
                    float remBase = baseMass - usedNH3Aq;
                    float remAcid = nMass - usedAcid;

                    if (remBase <= MinMassKg && remAcid <= MinMassKg)
                    {
                        float w1 = waterMass * 0.5f;
                        SimMessages.ReplaceElement(baseCell, SimHashes.Water, CellEventLogger.Instance.ReceiveElementChanged, w1, outTemp, byte.MaxValue, 0);
                        SimMessages.ReplaceElement(nCell, SimHashes.Water, CellEventLogger.Instance.ReceiveElementChanged, waterMass - w1, outTemp, byte.MaxValue, 0);
                    }
                    else if (remBase <= MinMassKg)
                    {
                        SimMessages.ReplaceElement(baseCell, SimHashes.Water, CellEventLogger.Instance.ReceiveElementChanged, waterMass, outTemp, byte.MaxValue, 0);
                        SimMessages.ReplaceElement(nCell, SulfurChemistryElements.SulfuricAcidHash, CellEventLogger.Instance.ReceiveElementChanged, remAcid, nTemp, byte.MaxValue, 0);
                    }
                    else
                    {
                        SimMessages.ReplaceElement(baseCell, NitrogenChemistryElements.AmmoniaWaterHash, CellEventLogger.Instance.ReceiveElementChanged, remBase, baseTemp, byte.MaxValue, 0);
                        SimMessages.ReplaceElement(nCell, SimHashes.Water, CellEventLogger.Instance.ReceiveElementChanged, waterMass, outTemp, byte.MaxValue, 0);
                    }
                    SpawnSolid(baseCell, NitrogenChemistryElements.AmmoniumSulfateHash, solidMass, outTemp);
                    ChemistryTickLock.LockCell(baseCell);
                    ChemistryTickLock.LockCell(nCell);
                    return true;
                }

                // D. SO3(g/l) + 2 NH3(aq) -> (NH4)2SO4(s) + Water
                if ((nIdx == so3GasIdx || nIdx == so3LiqIdx) && !(nIdx == so3GasIdx && SemiPermeableTileManager.IsSemiPermeableTile(baseCell)))
                {
                    float maxSO3 = baseMass / NH3AqPerSO3;
                    float usedSO3 = Mathf.Min(nMass, maxSO3);
                    float usedNH3Aq = usedSO3 * NH3AqPerSO3;
                    if (usedSO3 <= MinMassKg || usedNH3Aq <= MinMassKg) continue;

                    float shcSO3 = nIdx == so3GasIdx ? shcSO3Gas : shcSO3Liq;
                    SimHashes so3Hash = nIdx == so3GasIdx ? SulfurChemistryElements.SulfurTrioxideHash : SulfurChemistryElements.LiquidSulfurTrioxideHash;
                    float outTemp = SulfurChemistryReactions.CalculateMixedTemperature(usedNH3Aq, shcNH3Aq, baseTemp, usedSO3, shcSO3, nTemp) + SO3NH3AqHeatBoostK;
                    float solidMass = usedSO3 * AmmSulfatePerSO3;
                    float waterMass = usedSO3 * WaterOutPerSO3NH3Aq;
                    float remBase = baseMass - usedNH3Aq;
                    float remSO3 = nMass - usedSO3;

                    ReplaceOrVacuum(nCell, so3Hash, remSO3, nTemp);
                    if (remBase > MinMassKg)
                    {
                        SimMessages.ReplaceElement(baseCell, NitrogenChemistryElements.AmmoniaWaterHash, CellEventLogger.Instance.ReceiveElementChanged, remBase, baseTemp, byte.MaxValue, 0);
                        SimMessages.AddRemoveSubstance(baseCell, SimHashes.Water, CellEventLogger.Instance.ExhaustSimUpdate, waterMass, outTemp, byte.MaxValue, 0);
                    }
                    else
                    {
                        SimMessages.ReplaceElement(baseCell, SimHashes.Water, CellEventLogger.Instance.ReceiveElementChanged, waterMass, outTemp, byte.MaxValue, 0);
                    }
                    SpawnSolid(baseCell, NitrogenChemistryElements.AmmoniumSulfateHash, solidMass, outTemp);
                    ChemistryTickLock.LockCell(baseCell);
                    ChemistryTickLock.LockCell(nCell);
                    return true;
                }
            }
            return false;
        }

        private static void TryReactSO3TileWithAmmoniaWater(int tileCell, float tileMass, float tileTemp, int width, int height, ushort nh3AqIdx)
        {
            int cx = tileCell % width;
            int cy = tileCell / width;

            for (int d = 0; d < 4; d++)
            {
                int nx = cx + DX[d];
                int ny = cy + DY[d];
                if (nx < 0 || ny < 0 || nx >= width || ny >= height) continue;
                int nCell = ny * width + nx;
                if (ChemistryTickLock.IsCellLocked(nCell) || ChemistryTickLock.HasPendingLiquid(nCell)) continue;
                if (Grid.ElementIdx[nCell] != nh3AqIdx) continue;
                float nMass = Grid.Mass[nCell];
                if (nMass <= MinMassKg) continue;
                float nTemp = Grid.Temperature[nCell];

                float usedSO3 = Mathf.Min(tileMass, nMass / NH3AqPerSO3);
                float usedNH3Aq = usedSO3 * NH3AqPerSO3;
                if (usedSO3 <= MinMassKg || usedNH3Aq <= MinMassKg) continue;

                float outTemp = SulfurChemistryReactions.CalculateMixedTemperature(usedNH3Aq, shcNH3Aq, nTemp, usedSO3, shcSO3Solid, tileTemp) + SO3NH3AqHeatBoostK;
                float solidMass = usedSO3 * AmmSulfatePerSO3;
                float waterMass = usedSO3 * WaterOutPerSO3NH3Aq;
                float remTile = tileMass - usedSO3;
                float remNH3Aq = nMass - usedNH3Aq;

                ReplaceOrVacuum(tileCell, SulfurChemistryElements.SolidSulfurTrioxideHash, remTile, tileTemp);
                if (remNH3Aq > MinMassKg)
                {
                    SimMessages.ReplaceElement(nCell, NitrogenChemistryElements.AmmoniaWaterHash, CellEventLogger.Instance.ReceiveElementChanged, remNH3Aq, nTemp, byte.MaxValue, 0);
                    SimMessages.AddRemoveSubstance(nCell, SimHashes.Water, CellEventLogger.Instance.ExhaustSimUpdate, waterMass, outTemp, byte.MaxValue, 0);
                }
                else
                {
                    SimMessages.ReplaceElement(nCell, SimHashes.Water, CellEventLogger.Instance.ReceiveElementChanged, waterMass, outTemp, byte.MaxValue, 0);
                }
                SpawnSolid(nCell, NitrogenChemistryElements.AmmoniumSulfateHash, solidMass, outTemp);
                ChemistryTickLock.LockCell(tileCell);
                ChemistryTickLock.LockCell(nCell);
                return;
            }
        }

        private static void TryReactSolidSaltTileWithNaOHAq(int tileCell, float tileMass, float tileTemp, int width, int height, ushort naohAqIdx, bool isSulfate)
        {
            int cx = tileCell % width;
            int cy = tileCell / width;

            for (int d = 0; d < 4; d++)
            {
                int nx = cx + DX[d];
                int ny = cy + DY[d];
                if (nx < 0 || ny < 0 || nx >= width || ny >= height) continue;
                int nCell = ny * width + nx;
                if (ChemistryTickLock.IsCellLocked(nCell) || ChemistryTickLock.HasPendingLiquid(nCell)) continue;
                if (Grid.ElementIdx[nCell] != naohAqIdx) continue;
                float liqMass = Grid.Mass[nCell];
                if (liqMass <= MinMassKg) continue;
                float liqTemp = Grid.Temperature[nCell];

                float saltPerLiq = isSulfate ? AmmSulfatePerNaOHAq : NH4ClPerNaOHAq;
                float usedSalt = Mathf.Min(tileMass, liqMass * saltPerLiq);
                float usedLiq = usedSalt / saltPerLiq;
                if (usedSalt <= MinMassKg || usedLiq <= MinMassKg) continue;

                float remSalt = tileMass - usedSalt;
                float remLiq = liqMass - usedLiq;
                float outTemp = liqTemp;
                SimHashes saltHash = isSulfate ? NitrogenChemistryElements.AmmoniumSulfateHash : NitrogenChemistryElements.AmmoniumChlorideHash;

                ReplaceOrVacuum(tileCell, saltHash, remSalt, tileTemp);
                if (remLiq > MinMassKg)
                {
                    SimMessages.ReplaceElement(nCell, ChlorAlkaliElements.SodiumHydroxideSolutionHash, CellEventLogger.Instance.ReceiveElementChanged, remLiq, liqTemp, byte.MaxValue, 0);
                }
                else
                {
                    SimMessages.ReplaceElement(nCell, SimHashes.Vacuum, CellEventLogger.Instance.ReceiveElementChanged, 0f, liqTemp, byte.MaxValue, 0);
                }

                float nh3AqMass = usedLiq * NH3AqPerNaOHAq;
                if (!isSulfate)
                {
                    float brineMass = usedLiq * BrinePerNaOHAqNH4Cl;
                    float saltPrecip = usedLiq * SaltPrecipPerNaOHAqNH4Cl;
                    SimMessages.AddRemoveSubstance(nCell, NitrogenChemistryElements.AmmoniaWaterHash, CellEventLogger.Instance.ExhaustSimUpdate, nh3AqMass, outTemp, byte.MaxValue, 0);
                    SimMessages.AddRemoveSubstance(nCell, SimHashes.Brine, CellEventLogger.Instance.ExhaustSimUpdate, brineMass, outTemp, byte.MaxValue, 0);
                    SpawnSolid(nCell, SimHashes.Salt, saltPrecip, outTemp);
                }
                else
                {
                    float na2so4Mass = usedLiq * Na2SO4PerNaOHAqAmmSulfate;
                    float waterMass = usedLiq * WaterOutPerNaOHAqAmmSulfate;
                    SimMessages.AddRemoveSubstance(nCell, NitrogenChemistryElements.AmmoniaWaterHash, CellEventLogger.Instance.ExhaustSimUpdate, nh3AqMass, outTemp, byte.MaxValue, 0);
                    SimMessages.AddRemoveSubstance(nCell, SimHashes.Water, CellEventLogger.Instance.ExhaustSimUpdate, waterMass, outTemp, byte.MaxValue, 0);
                    SpawnSolid(nCell, ChlorAlkaliElements.SodiumSulfateHash, na2so4Mass, outTemp);
                }

                ChemistryTickLock.LockCell(tileCell);
                ChemistryTickLock.LockCell(nCell);
                return;
            }
        }

        internal static bool TryReactDebris(PrimaryElement pe, int cell)
        {
            if (pe == null || pe.Mass <= MinMassKg || !Grid.IsValidCell(cell)) return false;
            EnsureShc();

            SimHashes hash = pe.ElementID;
            // 1. NH4Cl debris >= 338 °C -> HCl(g) + NH3(g)
            if (hash == NitrogenChemistryElements.AmmoniumChlorideHash && pe.Temperature >= NitrogenChemistryElements.NH4ClDecompTempK)
            {
                float m = pe.Mass;
                float t = pe.Temperature;
                SimMessages.AddRemoveSubstance(cell, ChlorAlkaliElements.HydrogenChlorideHash, CellEventLogger.Instance.ExhaustSimUpdate, m * HClFracInNH4Cl, t, byte.MaxValue, 0);
                SimMessages.AddRemoveSubstance(cell, NitrogenChemistryElements.AmmoniaHash, CellEventLogger.Instance.ExhaustSimUpdate, m * NH3FracInNH4Cl, t, byte.MaxValue, 0);
                pe.Mass = 0f;
                return true;
            }

            // 2. Check self + 4 orthogonal neighbors for reacting liquid
            int width = Grid.WidthInCells;
            int height = Grid.HeightInCells;
            int cx = cell % width;
            int cy = cell / width;

            for (int d = 0; d < 5; d++)
            {
                int nx = d == 0 ? cx : cx + DX[d - 1];
                int ny = d == 0 ? cy : cy + DY[d - 1];
                if (nx < 0 || ny < 0 || nx >= width || ny >= height) continue;
                int nCell = ny * width + nx;
                if (ChemistryTickLock.IsCellLocked(nCell) || ChemistryTickLock.HasPendingLiquid(nCell)) continue;
                ushort nIdx = Grid.ElementIdx[nCell];
                float liqMass = Grid.Mass[nCell];
                if (liqMass <= MinMassKg) continue;
                float liqTemp = Grid.Temperature[nCell];

                if (hash == SulfurChemistryElements.SolidSulfurTrioxideHash && nIdx == NitrogenChemistryElements.AmmoniaWaterIdx)
                {
                    float usedSO3 = Mathf.Min(pe.Mass, liqMass / NH3AqPerSO3);
                    float usedNH3Aq = usedSO3 * NH3AqPerSO3;
                    if (usedSO3 <= MinMassKg || usedNH3Aq <= MinMassKg) continue;

                    float outTemp = SulfurChemistryReactions.CalculateMixedTemperature(usedNH3Aq, shcNH3Aq, liqTemp, usedSO3, shcSO3Solid, pe.Temperature) + SO3NH3AqHeatBoostK;
                    float remLiq = liqMass - usedNH3Aq;
                    ReplaceOrVacuum(nCell, NitrogenChemistryElements.AmmoniaWaterHash, remLiq, liqTemp);
                    SimMessages.AddRemoveSubstance(nCell, SimHashes.Water, CellEventLogger.Instance.ExhaustSimUpdate, usedSO3 * WaterOutPerSO3NH3Aq, outTemp, byte.MaxValue, 0);
                    SpawnSolid(nCell, NitrogenChemistryElements.AmmoniumSulfateHash, usedSO3 * AmmSulfatePerSO3, outTemp);
                    pe.Mass -= usedSO3;
                    ChemistryTickLock.LockCell(nCell);
                    return true;
                }

                if ((hash == NitrogenChemistryElements.AmmoniumChlorideHash || hash == NitrogenChemistryElements.AmmoniumSulfateHash)
                    && nIdx == ChlorAlkaliElements.SodiumHydroxideSolutionIdx)
                {
                    bool isSulfate = hash == NitrogenChemistryElements.AmmoniumSulfateHash;
                    float saltPerLiq = isSulfate ? AmmSulfatePerNaOHAq : NH4ClPerNaOHAq;
                    float usedSalt = Mathf.Min(pe.Mass, liqMass * saltPerLiq);
                    float usedLiq = usedSalt / saltPerLiq;
                    if (usedSalt <= MinMassKg || usedLiq <= MinMassKg) continue;

                    float remLiq = liqMass - usedLiq;
                    ReplaceOrVacuum(nCell, ChlorAlkaliElements.SodiumHydroxideSolutionHash, remLiq, liqTemp);
                    SimMessages.AddRemoveSubstance(nCell, NitrogenChemistryElements.AmmoniaWaterHash, CellEventLogger.Instance.ExhaustSimUpdate, usedLiq * NH3AqPerNaOHAq, liqTemp, byte.MaxValue, 0);
                    if (!isSulfate)
                    {
                        SimMessages.AddRemoveSubstance(nCell, SimHashes.Brine, CellEventLogger.Instance.ExhaustSimUpdate, usedLiq * BrinePerNaOHAqNH4Cl, liqTemp, byte.MaxValue, 0);
                        SpawnSolid(nCell, SimHashes.Salt, usedLiq * SaltPrecipPerNaOHAqNH4Cl, liqTemp);
                    }
                    else
                    {
                        SimMessages.AddRemoveSubstance(nCell, SimHashes.Water, CellEventLogger.Instance.ExhaustSimUpdate, usedLiq * WaterOutPerNaOHAqAmmSulfate, liqTemp, byte.MaxValue, 0);
                        SpawnSolid(nCell, ChlorAlkaliElements.SodiumSulfateHash, usedLiq * Na2SO4PerNaOHAqAmmSulfate, liqTemp);
                    }
                    pe.Mass -= usedSalt;
                    ChemistryTickLock.LockCell(nCell);
                    return true;
                }
            }
            return false;
        }

        private static void ReplaceOrVacuum(int cell, SimHashes hash, float remMass, float temp)
        {
            if (remMass > MinMassKg)
            {
                SimMessages.ReplaceElement(cell, hash, CellEventLogger.Instance.ReceiveElementChanged, remMass, temp, byte.MaxValue, 0);
            }
            else
            {
                SimMessages.ReplaceElement(cell, SimHashes.Vacuum, CellEventLogger.Instance.ReceiveElementChanged, 0f, temp, byte.MaxValue, 0);
            }
        }
    }

    public class NitrogenDebrisMonitor : KMonoBehaviour, ISim1000ms
    {
        [MyCmpGet] private PrimaryElement primaryElement = null;
        [MyCmpGet] private Pickupable pickupable = null;

        public void Sim1000ms(float dt)
        {
            if (!ChemistryTickLock.IsReady() || primaryElement == null || primaryElement.Mass <= 0.0005f) return;
            if (pickupable != null && pickupable.storage != null) return;
            if (!SulfurChemistryElements.EnsureIndices() || !ChlorAlkaliElements.EnsureIndices() || !NitrogenChemistryElements.EnsureIndices()) return;

            int cell = Grid.PosToCell(gameObject);
            if (!Grid.IsValidCell(cell)) return;

            if (NitrogenChemistryReactions.TryReactDebris(primaryElement, cell) && primaryElement.Mass <= 0.0005f)
            {
                Util.KDestroyGameObject(gameObject);
            }
        }
    }

    [HarmonyPatch(typeof(GeneratedOre), nameof(GeneratedOre.LoadGeneratedOre))]
    public static class GeneratedOre_LoadGeneratedOre_Nitrogen_Patch
    {
        public static void Postfix()
        {
            Tag[] tags =
            {
                NitrogenChemistryElements.AmmoniumChlorideTag,
                NitrogenChemistryElements.AmmoniumSulfateTag,
                SulfurChemistryElements.SolidSulfurTrioxideTag
            };
            for (int i = 0; i < tags.Length; i++)
            {
                GameObject prefab = Assets.GetPrefab(tags[i]);
                if (prefab != null)
                {
                    prefab.AddOrGet<NitrogenDebrisMonitor>();
                }
            }
        }
    }

    [HarmonyPatch(typeof(Game), "SimEveryTick")]
    public static class Game_SimEveryTick_NitrogenChem_Patch
    {
        public static void Postfix(float dt)
        {
            NitrogenChemistryReactions.Tick(dt);
        }
    }
}
