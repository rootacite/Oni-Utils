using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace OniUtils
{
    /// <summary>
    /// 1-game-second simulation pass for sulfur chemistry contact reactions and thermal decompositions:
    ///   1. SO2(g) + H2O(l) -> H2SO3(l)        when mixed temp &lt; 100 °C (373.15 K)
    ///   2. H2SO3(l) -> H2O(g) + SO2(g)        when temp &gt;= 100 °C (373.15 K)
    ///   3. 2 H2SO3(l) + O2(g) -> 2 H2SO4(l)   on adjacent contact
    ///   4. H2SO4(l) -> SO3(g) + H2O(g)        when temp &gt;= 600 °C (873.15 K) and space allows
    ///   5. SO3(g/l/s, tiles, debris &amp; bottles) + H2O(l) -> H2SO4(l) + heat
    ///      (real ΔH; skipped if resulting sulfuric acid would exceed 600 °C)
    ///
    /// Also provides stoichiometric helpers shared by submerged Gas Vent absorption.
    /// </summary>
    public static class SulfurChemistryReactions
    {
        // Stoichiometric mass ratios
        public const float WaterPerSO2 = SulfurChemistryElements.MolarMassH2O / SulfurChemistryElements.MolarMassSO2;       // ~0.28121
        public const float SO2PerWater = SulfurChemistryElements.MolarMassSO2 / SulfurChemistryElements.MolarMassH2O;       // ~3.55609
        public const float H2SO3SteamFrac = SulfurChemistryElements.MolarMassH2O / SulfurChemistryElements.MolarMassH2SO3;  // ~0.21949
        public const float H2SO3SO2Frac = SulfurChemistryElements.MolarMassSO2 / SulfurChemistryElements.MolarMassH2SO3;    // ~0.78051

        // 2 H2SO3 + O2 -> 2 H2SO4
        public const float H2SO3MassCoeff = 2f * SulfurChemistryElements.MolarMassH2SO3;                                    // 164.15856
        public const float H2SO4MassCoeff = 2f * SulfurChemistryElements.MolarMassH2SO4;                                    // 196.158
        public const float O2PerH2SO3 = SulfurChemistryElements.MolarMassO2 / H2SO3MassCoeff;                               // ~0.19493
        public const float H2SO3PerO2 = H2SO3MassCoeff / SulfurChemistryElements.MolarMassO2;                               // ~5.13012

        // H2SO4 -> SO3(g) + H2O(steam)
        public const float H2SO4DecompSO3Frac = SulfurChemistryElements.MolarMassSO3 / SulfurChemistryElements.MolarMassH2SO4;     // ~0.81632
        public const float H2SO4DecompSteamFrac = SulfurChemistryElements.MolarMassH2O / SulfurChemistryElements.MolarMassH2SO4;   // ~0.18368

        // SO3 + H2O(l) -> H2SO4(l)
        public const float WaterPerSO3 = SulfurChemistryElements.MolarMassH2O / SulfurChemistryElements.MolarMassSO3;              // ~0.22501
        public const float SO3PerWater = SulfurChemistryElements.MolarMassSO3 / SulfurChemistryElements.MolarMassH2O;              // ~4.44421

        // Real hydration enthalpies (kJ/mol -> kDTU per kg SO3 reacted; 1 kJ == 1 kDTU in ONI)
        // SO3(g) + H2O(l) -> H2SO4(l): -132.5 kJ/mol -> 1655 kDTU/kg
        // SO3(l) + H2O(l) -> H2SO4(l):  -87.2 kJ/mol -> 1089 kDTU/kg
        // SO3(s) + H2O(l) -> H2SO4(l):  -73.7 kJ/mol ->  921 kDTU/kg
        public const float SO3HydrationHeatGasKDTUPerKg = 132.5f / (SulfurChemistryElements.MolarMassSO3 * 0.001f);
        public const float SO3HydrationHeatLiquidKDTUPerKg = 87.2f / (SulfurChemistryElements.MolarMassSO3 * 0.001f);
        public const float SO3HydrationHeatSolidKDTUPerKg = 73.7f / (SulfurChemistryElements.MolarMassSO3 * 0.001f);

        // Polluted Water dry-matter ratio (matches GermFilter: 5% Dirt / 95% H2O by mass).
        public const float DirtyWaterDryMatterFrac = 0.05f;
        public const float DirtyWaterWaterFrac = 1f - DirtyWaterDryMatterFrac;

        public static void SpawnDirtFromDirtyWater(int cell, float dirtyWaterMass, float temp)
        {
            float dirtMass = dirtyWaterMass * DirtyWaterDryMatterFrac;
            if (dirtMass <= MinReactMassKg)
            {
                return;
            }
            Element dirt = ElementLoader.FindElementByHash(SimHashes.Dirt);
            if (dirt == null || dirt.substance == null)
            {
                return;
            }
            dirt.substance.SpawnResource(Grid.CellToPosCCC(cell, Grid.SceneLayer.Ore), dirtMass, temp, byte.MaxValue, 0);
        }

        private const float MinReactMassKg = 0.0005f;
        private const float TickIntervalSec = 1.0f;

        private static float accumDt;

        private static readonly int[] NeighborDX = { 0, 1, -1, 0 };
        private static readonly int[] NeighborDY = { 1, 0, 0, -1 };

        // Specific heat capacity & maxMass cache (avoid ElementLoader lookups inside tight loop)
        private static float shcSO2 = 0.622f;
        private static float shcSO3Gas = 0.633f;
        private static float shcSO3Liquid = 3.22f;
        private static float shcSO3Solid = 1.20f;
        private static float shcWater = 4.179f;
        private static float waterMaxMass = 1000f;
        private static float shcDirtyWater = 4.179f;
        private static float dirtyWaterMaxMass = 1000f;
        private static float shcH2SO3 = 1.40f;
        private static float h2so3MaxMass = 1000f;
        private static float shcH2SO4 = 1.42f;
        private static float shcO2 = 1.005f;
        private static bool shcReady;

        public static void Reset()
        {
            accumDt = 0f;
            shcReady = false;
        }

        private static void EnsureShc()
        {
            if (shcReady) return;
            Element so2 = ElementLoader.FindElementByHash(SulfurChemistryElements.SulfurDioxideHash);
            Element so3g = ElementLoader.FindElementByHash(SulfurChemistryElements.SulfurTrioxideHash);
            Element so3l = ElementLoader.FindElementByHash(SulfurChemistryElements.LiquidSulfurTrioxideHash);
            Element so3s = ElementLoader.FindElementByHash(SulfurChemistryElements.SolidSulfurTrioxideHash);
            Element water = ElementLoader.FindElementByHash(SimHashes.Water);
            Element h2so3 = ElementLoader.FindElementByHash(SulfurChemistryElements.SulfurousAcidHash);
            Element h2so4 = ElementLoader.FindElementByHash(SulfurChemistryElements.SulfuricAcidHash);
            Element o2 = ElementLoader.FindElementByHash(SimHashes.Oxygen);
            Element dirtyWater = ElementLoader.FindElementByHash(SimHashes.DirtyWater);
            if (so2 != null) shcSO2 = so2.specificHeatCapacity;
            if (so3g != null) shcSO3Gas = so3g.specificHeatCapacity;
            if (so3l != null) shcSO3Liquid = so3l.specificHeatCapacity;
            if (so3s != null) shcSO3Solid = so3s.specificHeatCapacity;
            if (water != null)
            {
                shcWater = water.specificHeatCapacity;
                waterMaxMass = water.maxMass;
            }
            if (dirtyWater != null)
            {
                shcDirtyWater = dirtyWater.specificHeatCapacity;
                dirtyWaterMaxMass = dirtyWater.maxMass;
            }
            if (h2so3 != null)
            {
                shcH2SO3 = h2so3.specificHeatCapacity;
                h2so3MaxMass = h2so3.maxMass;
            }
            if (h2so4 != null) shcH2SO4 = h2so4.specificHeatCapacity;
            if (o2 != null) shcO2 = o2.specificHeatCapacity;
            shcReady = true;
        }

        public static bool GetSO3HydrationParams(SimHashes hash, out float shc, out float heatKDTUPerKg)
        {
            EnsureShc();
            if (hash == SulfurChemistryElements.SulfurTrioxideHash)
            {
                shc = shcSO3Gas;
                heatKDTUPerKg = SO3HydrationHeatGasKDTUPerKg;
                return true;
            }
            if (hash == SulfurChemistryElements.LiquidSulfurTrioxideHash)
            {
                shc = shcSO3Liquid;
                heatKDTUPerKg = SO3HydrationHeatLiquidKDTUPerKg;
                return true;
            }
            if (hash == SulfurChemistryElements.SolidSulfurTrioxideHash)
            {
                shc = shcSO3Solid;
                heatKDTUPerKg = SO3HydrationHeatSolidKDTUPerKg;
                return true;
            }
            shc = 0f;
            heatKDTUPerKg = 0f;
            return false;
        }

        /// <summary>
        /// Computes post-hydration temperature (including real ΔH).
        /// When water is in excess, heat is shared with the remaining water in the same water cell;
        /// when water is limiting, all heat enters the newly formed sulfuric acid.
        /// Returns false if the resulting sulfuric acid would exceed 600 °C.
        /// </summary>
        public static bool TryComputeSO3HydrationTemp(
            float usedSO3, float shcSO3, float so3Temp, float heatKDTUPerKg,
            float usedWater, float remWater, float waterTemp,
            out float outTempK)
        {
            EnsureShc();
            float acidMass = usedSO3 + usedWater;
            float qExo = usedSO3 * heatKDTUPerKg;
            if (remWater > MinReactMassKg)
            {
                float totalWater = usedWater + remWater;
                float baseMix = CalculateMixedTemperature(totalWater, shcWater, waterTemp, usedSO3, shcSO3, so3Temp);
                float totalCap = acidMass * shcH2SO4 + remWater * shcWater;
                outTempK = baseMix + qExo / Mathf.Max(0.001f, totalCap);
            }
            else
            {
                float baseMix = CalculateMixedTemperature(usedWater, shcWater, waterTemp, usedSO3, shcSO3, so3Temp);
                float totalCap = acidMass * shcH2SO4;
                outTempK = baseMix + qExo / Mathf.Max(0.001f, totalCap);
            }
            return outTempK <= SulfurChemistryElements.H2SO4DecompTempK;
        }

        public static float CalculateMixedTemperature(float m1, float shc1, float t1, float m2, float shc2, float t2)
        {
            float c1 = m1 * shc1;
            float c2 = m2 * shc2;
            float totalC = c1 + c2;
            if (totalC <= 0f)
            {
                return (t1 + t2) * 0.5f;
            }
            return (c1 * t1 + c2 * t2) / totalC;
        }

        public static void Tick(float dt)
        {
            if (!ChemistryTickLock.IsReady() || Game.Instance == null || Grid.CellCount <= 0 || !Grid.IsValidCell(0))
            {
                return;
            }
            if (!SulfurChemistryElements.EnsureIndices())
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

            bool prevSuppress = SimMessages_AddRemoveSubstance_SemiPermeableTile_Patch.SuppressRedirect;
            SimMessages_AddRemoveSubstance_SemiPermeableTile_Patch.SuppressRedirect = true;
            try
            {
                RunReactionPass();
            }
            finally
            {
                SimMessages_AddRemoveSubstance_SemiPermeableTile_Patch.SuppressRedirect = prevSuppress;
            }
        }

        private static void RunReactionPass()
        {
            int count = Grid.CellCount;
            ChemistryTickLock.EnsureFrame();

            ushort so2Idx = SulfurChemistryElements.SulfurDioxideIdx;
            ushort so3Idx = SulfurChemistryElements.SulfurTrioxideIdx;
            ushort lso3Idx = SulfurChemistryElements.LiquidSulfurTrioxideIdx;
            ushort sso3Idx = SulfurChemistryElements.SolidSulfurTrioxideIdx;
            ushort h2so3Idx = SulfurChemistryElements.SulfurousAcidIdx;
            ushort h2so4Idx = SulfurChemistryElements.SulfuricAcidIdx;
            ushort waterIdx = SulfurChemistryElements.WaterIdx;
            ushort dirtyWaterIdx = SulfurChemistryElements.DirtyWaterIdx;
            ushort o2Idx = SulfurChemistryElements.OxygenIdx;
            ushort steamIdx = SulfurChemistryElements.SteamIdx;
            ushort vacIdx = SulfurChemistryElements.VacuumIdx;

            int width = Grid.WidthInCells;
            int height = Grid.HeightInCells;

            for (int cell = 0; cell < count; cell++)
            {
                ushort idx = Grid.ElementIdx[cell];
                if (idx != so2Idx && idx != so3Idx && idx != lso3Idx && idx != sso3Idx && idx != h2so3Idx && idx != h2so4Idx)
                {
                    continue;
                }
                if (ChemistryTickLock.IsCellLocked(cell))
                {
                    continue;
                }
                float mass = Grid.Mass[cell];
                if (mass < MinReactMassKg)
                {
                    continue;
                }
                float temp = Grid.Temperature[cell];
                int cx = cell % width;
                int cy = cell / width;

                if (idx == so2Idx)
                {
                    float availGas = ChemistryTickLock.GetAvailableGasMass(cell);
                    if (availGas < MinReactMassKg || availGas < mass - MinReactMassKg)
                    {
                        continue;
                    }
                    TryReactSO2WithAdjacentWater(cell, cx, cy, width, height, mass, temp, waterIdx, dirtyWaterIdx, so2Idx, h2so3Idx);
                }
                else if (idx == so3Idx || idx == lso3Idx || idx == sso3Idx)
                {
                    if (idx == so3Idx)
                    {
                        float availGas = ChemistryTickLock.GetAvailableGasMass(cell);
                        if (availGas < MinReactMassKg || availGas < mass - MinReactMassKg)
                        {
                            continue;
                        }
                    }
                    else if (idx == lso3Idx && ChemistryTickLock.HasPendingLiquid(cell))
                    {
                        continue;
                    }
                    SimHashes so3Hash = idx == so3Idx
                        ? SulfurChemistryElements.SulfurTrioxideHash
                        : (idx == lso3Idx ? SulfurChemistryElements.LiquidSulfurTrioxideHash : SulfurChemistryElements.SolidSulfurTrioxideHash);
                    float shc = idx == so3Idx ? shcSO3Gas : (idx == lso3Idx ? shcSO3Liquid : shcSO3Solid);
                    float heatPerKg = idx == so3Idx
                        ? SO3HydrationHeatGasKDTUPerKg
                        : (idx == lso3Idx ? SO3HydrationHeatLiquidKDTUPerKg : SO3HydrationHeatSolidKDTUPerKg);
                    TryReactSO3WithAdjacentWater(cell, cx, cy, width, height, mass, temp, waterIdx, dirtyWaterIdx, so3Hash, shc, heatPerKg);
                }
                else if (idx == h2so3Idx)
                {
                    if (ChemistryTickLock.HasPendingLiquid(cell))
                    {
                        continue;
                    }
                    if (temp >= SulfurChemistryElements.H2SO3DecompTempK)
                    {
                        TryDecomposeH2SO3(cell, cx, cy, width, height, mass, temp, vacIdx, so2Idx, steamIdx);
                    }
                    else
                    {
                        TryReactH2SO3WithAdjacentOxygen(cell, cx, cy, width, height, mass, temp, o2Idx, h2so3Idx, h2so4Idx);
                    }
                }
                else if (idx == h2so4Idx && temp >= SulfurChemistryElements.H2SO4DecompTempK)
                {
                    TryDecomposeH2SO4(cell, cx, cy, width, height, mass, temp, vacIdx, so3Idx, steamIdx);
                }
            }
        }

        private static bool TryReactSO2WithAdjacentWater(
            int so2Cell, int cx, int cy, int width, int height,
            float so2Mass, float so2Temp,
            ushort waterIdx, ushort dirtyWaterIdx, ushort so2Idx, ushort h2so3Idx)
        {
            for (int d = 0; d < 4; d++)
            {
                int nx = cx + NeighborDX[d];
                int ny = cy + NeighborDY[d];
                if (nx < 0 || ny < 0 || nx >= width || ny >= height)
                {
                    continue;
                }
                int waterCell = ny * width + nx;
                if (ChemistryTickLock.IsCellLocked(waterCell) || ChemistryTickLock.HasPendingLiquid(waterCell) || SemiPermeableTileManager.IsSemiPermeableTile(waterCell))
                {
                    continue;
                }
                ushort liquidIdx = Grid.ElementIdx[waterCell];
                bool isDirty = liquidIdx == dirtyWaterIdx;
                if ((!isDirty && liquidIdx != waterIdx) || Grid.Mass[waterCell] < MinReactMassKg)
                {
                    continue;
                }

                float waterMass = Grid.Mass[waterCell];
                float waterTemp = Grid.Temperature[waterCell];
                float liqShc = isDirty ? shcDirtyWater : shcWater;
                float effWater = isDirty ? waterMass * DirtyWaterWaterFrac : waterMass;
                float mixedTemp = CalculateMixedTemperature(waterMass, liqShc, waterTemp, so2Mass, shcSO2, so2Temp);
                if (mixedTemp >= SulfurChemistryElements.H2SO3DecompTempK)
                {
                    continue;
                }

                float needWater = so2Mass * WaterPerSO2;
                float needSO2 = effWater * SO2PerWater;
                float liqMaxMass = isDirty ? dirtyWaterMaxMass : waterMaxMass;
                SimHashes liqHash = isDirty ? SimHashes.DirtyWater : SimHashes.Water;
                byte diseaseIdx = Grid.DiseaseIdx[waterCell];
                int diseaseCount = Grid.DiseaseCount[waterCell];

                if (effWater > needWater + MinReactMassKg)
                {
                    // Liquid excess: original liquid cell becomes SulfurousAcid.
                    // Remaining liquid merges into adjacent same-liquid cells first, else moves into the SO2 cell.
                    float acidMass = so2Mass + needWater;
                    float usedLiq = isDirty ? needWater / DirtyWaterWaterFrac : needWater;
                    float remLiq = waterMass - usedLiq;
                    int acidDisease = Mathf.RoundToInt(diseaseCount * Mathf.Clamp01(usedLiq / waterMass));
                    int remDiseaseTotal = diseaseCount - acidDisease;

                    SimMessages.ReplaceElement(waterCell, SulfurChemistryElements.SulfurousAcidHash, CellEventLogger.Instance.ReceiveElementChanged,
                        acidMass, mixedTemp, acidDisease > 0 ? diseaseIdx : byte.MaxValue, acidDisease);
                    if (isDirty)
                    {
                        SpawnDirtFromDirtyWater(waterCell, usedLiq, mixedTemp);
                    }

                    float leftLiq = remLiq;
                    int leftDisease = remDiseaseTotal;
                    int wx = waterCell % width;
                    int wy = waterCell / width;

                    for (int nd = 0; nd < 4 && leftLiq > MinReactMassKg; nd++)
                    {
                        int nnx = wx + NeighborDX[nd];
                        int nny = wy + NeighborDY[nd];
                        if (nnx < 0 || nny < 0 || nnx >= width || nny >= height)
                        {
                            continue;
                        }
                        int nCell = nny * width + nnx;
                        if (nCell == waterCell || nCell == so2Cell || ChemistryTickLock.IsCellLocked(nCell) || Grid.Solid[nCell])
                        {
                            continue;
                        }
                        if (Grid.ElementIdx[nCell] != liquidIdx)
                        {
                            continue;
                        }

                        float alreadyAdded = ChemistryTickLock.GetPendingLiquidAdd(nCell);
                        float availCap = liqMaxMass - (Grid.Mass[nCell] + alreadyAdded);
                        if (availCap <= MinReactMassKg)
                        {
                            continue;
                        }

                        float moveLiq = Mathf.Min(leftLiq, availCap);
                        int moveDisease = leftDisease > 0 ? Mathf.RoundToInt(leftDisease * (moveLiq / leftLiq)) : 0;

                        SimMessages.AddRemoveSubstance(nCell, liqHash, CellEventLogger.Instance.ExhaustSimUpdate,
                            moveLiq, waterTemp, moveDisease > 0 ? diseaseIdx : byte.MaxValue, moveDisease);
                        ChemistryTickLock.RecordPendingLiquidAdd(nCell, moveLiq);

                        leftLiq -= moveLiq;
                        leftDisease -= moveDisease;
                    }

                    if (leftLiq > MinReactMassKg)
                    {
                        SimMessages.ReplaceElement(so2Cell, liqHash, CellEventLogger.Instance.ReceiveElementChanged,
                            leftLiq, waterTemp, leftDisease > 0 ? diseaseIdx : byte.MaxValue, leftDisease);
                    }
                    else
                    {
                        SimMessages.ReplaceElement(so2Cell, SimHashes.Vacuum, CellEventLogger.Instance.ReceiveElementChanged,
                            0f, 0f, byte.MaxValue, 0);
                    }
                }
                else if (so2Mass > needSO2 + MinReactMassKg)
                {
                    // SO2 excess: liquid cell becomes SulfurousAcid, SO2 cell remains SO2.
                    float acidMass = effWater + needSO2;
                    float remSO2 = so2Mass - needSO2;

                    SimMessages.ReplaceElement(waterCell, SulfurChemistryElements.SulfurousAcidHash, CellEventLogger.Instance.ReceiveElementChanged,
                        acidMass, mixedTemp, diseaseCount > 0 ? diseaseIdx : byte.MaxValue, diseaseCount);
                    if (isDirty)
                    {
                        SpawnDirtFromDirtyWater(waterCell, waterMass, mixedTemp);
                    }
                    SimMessages.ReplaceElement(so2Cell, SulfurChemistryElements.SulfurDioxideHash, CellEventLogger.Instance.ReceiveElementChanged,
                        remSO2, so2Temp, byte.MaxValue, 0);
                }
                else
                {
                    // Exact stoichiometric match: liquid cell becomes SulfurousAcid, SO2 cell clears to Vacuum.
                    float acidMass = effWater + so2Mass;
                    SimMessages.ReplaceElement(waterCell, SulfurChemistryElements.SulfurousAcidHash, CellEventLogger.Instance.ReceiveElementChanged,
                        acidMass, mixedTemp, diseaseCount > 0 ? diseaseIdx : byte.MaxValue, diseaseCount);
                    if (isDirty)
                    {
                        SpawnDirtFromDirtyWater(waterCell, waterMass, mixedTemp);
                    }
                    SimMessages.ReplaceElement(so2Cell, SimHashes.Vacuum, CellEventLogger.Instance.ReceiveElementChanged,
                        0f, 0f, byte.MaxValue, 0);
                }

                ChemistryTickLock.LockCell(so2Cell);
                ChemistryTickLock.LockCell(waterCell);
                return true;
            }
            return false;
        }

        private static bool TryReactSO3WithAdjacentWater(
            int so3Cell, int cx, int cy, int width, int height,
            float so3Mass, float so3Temp,
            ushort waterIdx, ushort dirtyWaterIdx, SimHashes so3Hash, float shcSO3, float heatKDTUPerKg)
        {
            for (int d = 0; d < 4; d++)
            {
                int nx = cx + NeighborDX[d];
                int ny = cy + NeighborDY[d];
                if (nx < 0 || ny < 0 || nx >= width || ny >= height)
                {
                    continue;
                }
                int waterCell = ny * width + nx;
                if (ChemistryTickLock.IsCellLocked(waterCell) || ChemistryTickLock.HasPendingLiquid(waterCell) || SemiPermeableTileManager.IsSemiPermeableTile(waterCell))
                {
                    continue;
                }
                ushort liquidIdx = Grid.ElementIdx[waterCell];
                bool isDirty = liquidIdx == dirtyWaterIdx;
                if ((!isDirty && liquidIdx != waterIdx) || Grid.Mass[waterCell] < MinReactMassKg)
                {
                    continue;
                }

                float waterMass = Grid.Mass[waterCell];
                float waterTemp = Grid.Temperature[waterCell];
                float effWater = isDirty ? waterMass * DirtyWaterWaterFrac : waterMass;
                float needWater = so3Mass * WaterPerSO3;
                float needSO3 = effWater * SO3PerWater;

                float usedSO3 = Mathf.Min(so3Mass, needSO3);
                float usedWater = Mathf.Min(effWater, needWater);
                float usedLiq = isDirty ? usedWater / DirtyWaterWaterFrac : usedWater;
                float remLiq = Mathf.Max(0f, waterMass - usedLiq);
                float remEffWater = isDirty ? remLiq * DirtyWaterWaterFrac : remLiq;
                if (usedSO3 < MinReactMassKg || usedWater < MinReactMassKg)
                {
                    continue;
                }

                if (!TryComputeSO3HydrationTemp(usedSO3, shcSO3, so3Temp, heatKDTUPerKg, usedWater, remEffWater, waterTemp, out float outTemp))
                {
                    continue;
                }

                float liqMaxMass = isDirty ? dirtyWaterMaxMass : waterMaxMass;
                SimHashes liqHash = isDirty ? SimHashes.DirtyWater : SimHashes.Water;
                byte diseaseIdx = Grid.DiseaseIdx[waterCell];
                int diseaseCount = Grid.DiseaseCount[waterCell];

                if (effWater > needWater + MinReactMassKg)
                {
                    // Liquid excess: original liquid cell becomes SulfuricAcid.
                    // Remaining liquid merges into adjacent same-liquid cells first (carrying outTemp to conserve exotherm);
                    // any unmerged remainder moves into the original SO3 cell (else SO3 cell becomes Vacuum).
                    float acidMass = so3Mass + needWater;
                    float usedLiqExcess = isDirty ? needWater / DirtyWaterWaterFrac : needWater;
                    float remLiqExcess = waterMass - usedLiqExcess;
                    int acidDisease = Mathf.RoundToInt(diseaseCount * Mathf.Clamp01(usedLiqExcess / waterMass));
                    int remDiseaseTotal = diseaseCount - acidDisease;

                    SimMessages.ReplaceElement(waterCell, SulfurChemistryElements.SulfuricAcidHash, CellEventLogger.Instance.ReceiveElementChanged,
                        acidMass, outTemp, acidDisease > 0 ? diseaseIdx : byte.MaxValue, acidDisease);
                    if (isDirty)
                    {
                        SpawnDirtFromDirtyWater(waterCell, usedLiqExcess, outTemp);
                    }

                    float leftLiq = remLiqExcess;
                    int leftDisease = remDiseaseTotal;
                    int wx = waterCell % width;
                    int wy = waterCell / width;

                    for (int nd = 0; nd < 4 && leftLiq > MinReactMassKg; nd++)
                    {
                        int nnx = wx + NeighborDX[nd];
                        int nny = wy + NeighborDY[nd];
                        if (nnx < 0 || nny < 0 || nnx >= width || nny >= height)
                        {
                            continue;
                        }
                        int nCell = nny * width + nnx;
                        if (nCell == waterCell || nCell == so3Cell || ChemistryTickLock.IsCellLocked(nCell) || Grid.Solid[nCell])
                        {
                            continue;
                        }
                        if (Grid.ElementIdx[nCell] != liquidIdx)
                        {
                            continue;
                        }

                        float alreadyAdded = ChemistryTickLock.GetPendingLiquidAdd(nCell);
                        float availCap = liqMaxMass - (Grid.Mass[nCell] + alreadyAdded);
                        if (availCap <= MinReactMassKg)
                        {
                            continue;
                        }

                        float moveLiq = Mathf.Min(leftLiq, availCap);
                        int moveDisease = leftDisease > 0 ? Mathf.RoundToInt(leftDisease * (moveLiq / leftLiq)) : 0;

                        SimMessages.AddRemoveSubstance(nCell, liqHash, CellEventLogger.Instance.ExhaustSimUpdate,
                            moveLiq, outTemp, moveDisease > 0 ? diseaseIdx : byte.MaxValue, moveDisease);
                        ChemistryTickLock.RecordPendingLiquidAdd(nCell, moveLiq);

                        leftLiq -= moveLiq;
                        leftDisease -= moveDisease;
                    }

                    if (leftLiq > MinReactMassKg)
                    {
                        SimMessages.ReplaceElement(so3Cell, liqHash, CellEventLogger.Instance.ReceiveElementChanged,
                            leftLiq, outTemp, leftDisease > 0 ? diseaseIdx : byte.MaxValue, leftDisease);
                    }
                    else
                    {
                        SimMessages.ReplaceElement(so3Cell, SimHashes.Vacuum, CellEventLogger.Instance.ReceiveElementChanged,
                            0f, 0f, byte.MaxValue, 0);
                    }
                }
                else if (so3Mass > needSO3 + MinReactMassKg)
                {
                    // SO3 excess: liquid cell becomes SulfuricAcid, SO3 cell retains remaining SO3.
                    float acidMass = effWater + needSO3;
                    float remSO3 = so3Mass - needSO3;

                    SimMessages.ReplaceElement(waterCell, SulfurChemistryElements.SulfuricAcidHash, CellEventLogger.Instance.ReceiveElementChanged,
                        acidMass, outTemp, diseaseCount > 0 ? diseaseIdx : byte.MaxValue, diseaseCount);
                    if (isDirty)
                    {
                        SpawnDirtFromDirtyWater(waterCell, waterMass, outTemp);
                    }
                    SimMessages.ReplaceElement(so3Cell, so3Hash, CellEventLogger.Instance.ReceiveElementChanged,
                        remSO3, so3Temp, byte.MaxValue, 0);
                }
                else
                {
                    // Exact match: liquid cell becomes SulfuricAcid, SO3 cell clears to Vacuum.
                    float acidMass = effWater + so3Mass;
                    SimMessages.ReplaceElement(waterCell, SulfurChemistryElements.SulfuricAcidHash, CellEventLogger.Instance.ReceiveElementChanged,
                        acidMass, outTemp, diseaseCount > 0 ? diseaseIdx : byte.MaxValue, diseaseCount);
                    if (isDirty)
                    {
                        SpawnDirtFromDirtyWater(waterCell, waterMass, outTemp);
                    }
                    SimMessages.ReplaceElement(so3Cell, SimHashes.Vacuum, CellEventLogger.Instance.ReceiveElementChanged,
                        0f, 0f, byte.MaxValue, 0);
                }

                ChemistryTickLock.LockCell(so3Cell);
                ChemistryTickLock.LockCell(waterCell);
                return true;
            }
            return false;
        }

        private static bool TryReactH2SO3WithAdjacentOxygen(
            int acidCell, int cx, int cy, int width, int height,
            float acidMass, float acidTemp,
            ushort o2Idx, ushort h2so3Idx, ushort h2so4Idx)
        {
            if (SemiPermeableTileManager.IsSemiPermeableTile(acidCell))
            {
                return false;
            }
            for (int d = 0; d < 4; d++)
            {
                int nx = cx + NeighborDX[d];
                int ny = cy + NeighborDY[d];
                if (nx < 0 || ny < 0 || nx >= width || ny >= height)
                {
                    continue;
                }
                int o2Cell = ny * width + nx;
                if (ChemistryTickLock.IsCellLocked(o2Cell))
                {
                    continue;
                }
                if (Grid.ElementIdx[o2Cell] != o2Idx || Grid.Mass[o2Cell] < MinReactMassKg)
                {
                    continue;
                }

                float o2Mass = Grid.Mass[o2Cell];
                float availO2 = ChemistryTickLock.GetAvailableGasMass(o2Cell);
                if (availO2 < MinReactMassKg || availO2 < o2Mass - MinReactMassKg)
                {
                    continue;
                }
                float o2Temp = Grid.Temperature[o2Cell];
                float mixedTemp = CalculateMixedTemperature(acidMass, shcH2SO3, acidTemp, o2Mass, shcO2, o2Temp);

                float needO2 = acidMass * O2PerH2SO3;
                float needAcid = o2Mass * H2SO3PerO2;
                byte diseaseIdx = Grid.DiseaseIdx[acidCell];
                int diseaseCount = Grid.DiseaseCount[acidCell];

                if (acidMass > needAcid + MinReactMassKg)
                {
                    // SulfurousAcid excess: original acid cell becomes SulfuricAcid.
                    // Remaining H2SO3 tries to merge into OTHER adjacent H2SO3 cells first;
                    // any unmerged remainder moves into the original O2 cell (else O2 cell becomes Vacuum).
                    float sulfuricMass = o2Mass + needAcid;
                    float remAcid = acidMass - needAcid;
                    int sulfuricDisease = Mathf.RoundToInt(diseaseCount * (needAcid / acidMass));
                    int remDiseaseTotal = diseaseCount - sulfuricDisease;

                    SimMessages.ReplaceElement(acidCell, SulfurChemistryElements.SulfuricAcidHash, CellEventLogger.Instance.ReceiveElementChanged,
                        sulfuricMass, mixedTemp, diseaseIdx, sulfuricDisease);

                    float leftAcid = remAcid;
                    int leftDisease = remDiseaseTotal;
                    int ax = acidCell % width;
                    int ay = acidCell / width;

                    for (int nd = 0; nd < 4 && leftAcid > MinReactMassKg; nd++)
                    {
                        int nnx = ax + NeighborDX[nd];
                        int nny = ay + NeighborDY[nd];
                        if (nnx < 0 || nny < 0 || nnx >= width || nny >= height)
                        {
                            continue;
                        }
                        int nCell = nny * width + nnx;
                        if (nCell == acidCell || nCell == o2Cell || ChemistryTickLock.IsCellLocked(nCell) || Grid.Solid[nCell])
                        {
                            continue;
                        }
                        if (Grid.ElementIdx[nCell] != h2so3Idx)
                        {
                            continue;
                        }

                        float alreadyAdded = ChemistryTickLock.GetPendingLiquidAdd(nCell);
                        float availCap = h2so3MaxMass - (Grid.Mass[nCell] + alreadyAdded);
                        if (availCap <= MinReactMassKg)
                        {
                            continue;
                        }

                        float moveAcid = Mathf.Min(leftAcid, availCap);
                        int moveDisease = leftDisease > 0 ? Mathf.RoundToInt(leftDisease * (moveAcid / leftAcid)) : 0;

                        SimMessages.AddRemoveSubstance(nCell, SulfurChemistryElements.SulfurousAcidHash, CellEventLogger.Instance.ExhaustSimUpdate,
                            moveAcid, acidTemp, diseaseIdx, moveDisease);
                        ChemistryTickLock.RecordPendingLiquidAdd(nCell, moveAcid);

                        leftAcid -= moveAcid;
                        leftDisease -= moveDisease;
                    }

                    if (leftAcid > MinReactMassKg)
                    {
                        SimMessages.ReplaceElement(o2Cell, SulfurChemistryElements.SulfurousAcidHash, CellEventLogger.Instance.ReceiveElementChanged,
                            leftAcid, acidTemp, diseaseIdx, leftDisease);
                    }
                    else
                    {
                        SimMessages.ReplaceElement(o2Cell, SimHashes.Vacuum, CellEventLogger.Instance.ReceiveElementChanged,
                            0f, 0f, byte.MaxValue, 0);
                    }
                }
                else if (o2Mass > needO2 + MinReactMassKg)
                {
                    // Oxygen excess: acid cell becomes SulfuricAcid, O2 cell stays Oxygen.
                    float sulfuricMass = acidMass + needO2;
                    float remO2 = o2Mass - needO2;

                    SimMessages.ReplaceElement(acidCell, SulfurChemistryElements.SulfuricAcidHash, CellEventLogger.Instance.ReceiveElementChanged,
                        sulfuricMass, mixedTemp, diseaseIdx, diseaseCount);
                    SimMessages.ReplaceElement(o2Cell, SimHashes.Oxygen, CellEventLogger.Instance.ReceiveElementChanged,
                        remO2, o2Temp, byte.MaxValue, 0);
                }
                else
                {
                    float sulfuricMass = acidMass + o2Mass;
                    SimMessages.ReplaceElement(acidCell, SulfurChemistryElements.SulfuricAcidHash, CellEventLogger.Instance.ReceiveElementChanged,
                        sulfuricMass, mixedTemp, diseaseIdx, diseaseCount);
                    SimMessages.ReplaceElement(o2Cell, SimHashes.Vacuum, CellEventLogger.Instance.ReceiveElementChanged,
                        0f, 0f, byte.MaxValue, 0);
                }

                ChemistryTickLock.LockCell(acidCell);
                ChemistryTickLock.LockCell(o2Cell);
                return true;
            }
            return false;
        }

        private static bool TryDecomposeH2SO3(
            int cell, int cx, int cy, int width, int height,
            float mass, float temp,
            ushort vacIdx, ushort so2Idx, ushort steamIdx)
        {
            int so2Target = -1;
            int steamTarget = -1;

            // Prefer vacuum or matching SO2 cell for SO2 output (order: up, left, right, down)
            for (int d = 0; d < 4; d++)
            {
                int nx = cx + NeighborDX[d];
                int ny = cy + NeighborDY[d];
                if (nx < 0 || ny < 0 || nx >= width || ny >= height)
                {
                    continue;
                }
                int nCell = ny * width + nx;
                if (ChemistryTickLock.IsCellLocked(nCell) || Grid.Solid[nCell])
                {
                    continue;
                }
                ushort nIdx = Grid.ElementIdx[nCell];
                if (nIdx == vacIdx || nIdx == so2Idx)
                {
                    so2Target = nCell;
                    steamTarget = cell;
                    break;
                }
                if (nIdx == steamIdx && steamTarget == -1)
                {
                    steamTarget = nCell;
                }
            }

            if (so2Target == -1 && steamTarget != -1)
            {
                so2Target = cell;
            }

            // Fallback: any adjacent gas cell so hot surface H2SO3 can still release its gas without deleting mass
            if (so2Target == -1)
            {
                for (int d = 0; d < 4; d++)
                {
                    int nx = cx + NeighborDX[d];
                    int ny = cy + NeighborDY[d];
                    if (nx < 0 || ny < 0 || nx >= width || ny >= height)
                    {
                        continue;
                    }
                    int nCell = ny * width + nx;
                    if (ChemistryTickLock.IsCellLocked(nCell) || Grid.Solid[nCell])
                    {
                        continue;
                    }
                    if (Grid.Element[nCell] != null && Grid.Element[nCell].IsGas)
                    {
                        so2Target = nCell;
                        steamTarget = cell;
                        break;
                    }
                }
            }

            if (so2Target == -1 || steamTarget == -1)
            {
                return false;
            }

            float steamMass = mass * H2SO3SteamFrac;
            float so2Mass = mass - steamMass;

            if (steamTarget == cell)
            {
                SimMessages.ReplaceElement(cell, SimHashes.Steam, CellEventLogger.Instance.ReceiveElementChanged,
                    steamMass, temp, byte.MaxValue, 0);
                SimMessages.AddRemoveSubstance(so2Target, SulfurChemistryElements.SulfurDioxideHash, CellEventLogger.Instance.ExhaustSimUpdate,
                    so2Mass, temp, byte.MaxValue, 0);
            }
            else
            {
                SimMessages.ReplaceElement(cell, SulfurChemistryElements.SulfurDioxideHash, CellEventLogger.Instance.ReceiveElementChanged,
                    so2Mass, temp, byte.MaxValue, 0);
                SimMessages.AddRemoveSubstance(steamTarget, SimHashes.Steam, CellEventLogger.Instance.ExhaustSimUpdate,
                    steamMass, temp, byte.MaxValue, 0);
            }

            ChemistryTickLock.LockCell(cell);
            ChemistryTickLock.LockCell(so2Target);
            ChemistryTickLock.LockCell(steamTarget);
            return true;
        }

        private static bool TryDecomposeH2SO4(
            int cell, int cx, int cy, int width, int height,
            float mass, float temp,
            ushort vacIdx, ushort so3Idx, ushort steamIdx)
        {
            int so3Target = -1;
            int steamTarget = -1;

            // Prefer vacuum or matching SO3 cell for SO3 output (order: up, left, right, down)
            for (int d = 0; d < 4; d++)
            {
                int nx = cx + NeighborDX[d];
                int ny = cy + NeighborDY[d];
                if (nx < 0 || ny < 0 || nx >= width || ny >= height)
                {
                    continue;
                }
                int nCell = ny * width + nx;
                if (ChemistryTickLock.IsCellLocked(nCell) || Grid.Solid[nCell])
                {
                    continue;
                }
                ushort nIdx = Grid.ElementIdx[nCell];
                if (nIdx == vacIdx || nIdx == so3Idx)
                {
                    so3Target = nCell;
                    steamTarget = cell;
                    break;
                }
                if (nIdx == steamIdx && steamTarget == -1)
                {
                    steamTarget = nCell;
                }
            }

            if (so3Target == -1 && steamTarget != -1)
            {
                so3Target = cell;
            }

            // Fallback: any adjacent gas cell so hot surface H2SO4 can still decompose without deleting mass
            if (so3Target == -1)
            {
                for (int d = 0; d < 4; d++)
                {
                    int nx = cx + NeighborDX[d];
                    int ny = cy + NeighborDY[d];
                    if (nx < 0 || ny < 0 || nx >= width || ny >= height)
                    {
                        continue;
                    }
                    int nCell = ny * width + nx;
                    if (ChemistryTickLock.IsCellLocked(nCell) || Grid.Solid[nCell])
                    {
                        continue;
                    }
                    if (Grid.Element[nCell] != null && Grid.Element[nCell].IsGas)
                    {
                        so3Target = nCell;
                        steamTarget = cell;
                        break;
                    }
                }
            }

            if (so3Target == -1 || steamTarget == -1)
            {
                return false;
            }

            float so3Mass = mass * H2SO4DecompSO3Frac;
            float steamMass = mass - so3Mass;

            if (steamTarget == cell)
            {
                SimMessages.ReplaceElement(cell, SimHashes.Steam, CellEventLogger.Instance.ReceiveElementChanged,
                    steamMass, temp, byte.MaxValue, 0);
                SimMessages.AddRemoveSubstance(so3Target, SulfurChemistryElements.SulfurTrioxideHash, CellEventLogger.Instance.ExhaustSimUpdate,
                    so3Mass, temp, byte.MaxValue, 0);
            }
            else
            {
                SimMessages.ReplaceElement(cell, SulfurChemistryElements.SulfurTrioxideHash, CellEventLogger.Instance.ReceiveElementChanged,
                    so3Mass, temp, byte.MaxValue, 0);
                SimMessages.AddRemoveSubstance(steamTarget, SimHashes.Steam, CellEventLogger.Instance.ExhaustSimUpdate,
                    steamMass, temp, byte.MaxValue, 0);
            }

            ChemistryTickLock.LockCell(cell);
            ChemistryTickLock.LockCell(so3Target);
            ChemistryTickLock.LockCell(steamTarget);
            return true;
        }
    }

    /// <summary>
    /// Attached to SO3 solid debris chunks, liquid bottles, and gas canisters so all packaged forms
    /// react exothermically with liquid Water in their own cell or 4-way adjacent cells.
    /// </summary>
    public class SulfurTrioxideAbsorptionMonitor : KMonoBehaviour, ISim1000ms
    {
        [MyCmpGet]
        private PrimaryElement primaryElement = null;

        [MyCmpGet]
        private Pickupable pickupable = null;

        private const float MaxAbsorbRateKgPerSec = 5f;
        private const float MinMassKg = 0.0005f;

        private static readonly int[] CheckDX = { 0, 0, 1, -1, 0 };
        private static readonly int[] CheckDY = { 0, 1, 0, 0, -1 };

        public void Sim1000ms(float dt)
        {
            if (!ChemistryTickLock.IsReady() || primaryElement == null || primaryElement.Mass <= MinMassKg || !SulfurChemistryElements.EnsureIndices())
            {
                return;
            }
            if (pickupable != null && pickupable.storage != null)
            {
                return;
            }
            if (!SulfurChemistryReactions.GetSO3HydrationParams(primaryElement.ElementID, out float shcSO3, out float heatKDTUPerKg))
            {
                return;
            }

            int rootCell = Grid.PosToCell(transform.position);
            if (!Grid.IsValidCell(rootCell))
            {
                return;
            }

            int width = Grid.WidthInCells;
            int height = Grid.HeightInCells;
            int rx = rootCell % width;
            int ry = rootCell / width;
            ushort waterIdx = SulfurChemistryElements.WaterIdx;

            float maxReactSO3 = Mathf.Min(primaryElement.Mass, MaxAbsorbRateKgPerSec * dt);
            float so3Temp = primaryElement.Temperature;

            for (int d = 0; d < CheckDX.Length; d++)
            {
                int nx = rx + CheckDX[d];
                int ny = ry + CheckDY[d];
                if (nx < 0 || ny < 0 || nx >= width || ny >= height)
                {
                    continue;
                }
                int waterCell = ny * width + nx;
                if (ChemistryTickLock.IsCellLocked(waterCell) || ChemistryTickLock.HasPendingLiquid(waterCell))
                {
                    continue;
                }
                int cellIdx = Grid.ElementIdx[waterCell];
                bool isDirty = cellIdx == SulfurChemistryElements.DirtyWaterIdx;
                if ((!isDirty && cellIdx != waterIdx) || Grid.Mass[waterCell] < MinMassKg)
                {
                    continue;
                }

                float waterMass = Grid.Mass[waterCell];
                float waterTemp = Grid.Temperature[waterCell];
                float effWater = isDirty ? waterMass * SulfurChemistryReactions.DirtyWaterWaterFrac : waterMass;
                float needSO3 = effWater * SulfurChemistryReactions.SO3PerWater;
                float usedSO3 = Mathf.Min(maxReactSO3, needSO3);
                float usedWater = usedSO3 * SulfurChemistryReactions.WaterPerSO3;
                float usedLiq = isDirty ? usedWater / SulfurChemistryReactions.DirtyWaterWaterFrac : usedWater;
                float remLiq = Mathf.Max(0f, waterMass - usedLiq);
                float remEffWater = isDirty ? remLiq * SulfurChemistryReactions.DirtyWaterWaterFrac : remLiq;
                if (usedSO3 < MinMassKg || usedWater < MinMassKg)
                {
                    continue;
                }

                if (!SulfurChemistryReactions.TryComputeSO3HydrationTemp(
                    usedSO3, shcSO3, so3Temp, heatKDTUPerKg, usedWater, remEffWater, waterTemp, out float outTemp))
                {
                    continue;
                }

                float acidMass = usedSO3 + usedWater;
                SimHashes liqHash = isDirty ? SimHashes.DirtyWater : SimHashes.Water;
                byte dIdx = Grid.DiseaseIdx[waterCell];
                int dCount = Grid.DiseaseCount[waterCell];

                if (remLiq > MinMassKg)
                {
                    int acidDisease = dCount > 0 ? Mathf.RoundToInt(dCount * Mathf.Clamp01(usedLiq / waterMass)) : 0;
                    int remDisease = dCount - acidDisease;

                    SimMessages.ReplaceElement(waterCell, liqHash, CellEventLogger.Instance.ReceiveElementChanged,
                        remLiq, outTemp, remDisease > 0 ? dIdx : byte.MaxValue, remDisease);
                    if (isDirty)
                    {
                        SulfurChemistryReactions.SpawnDirtFromDirtyWater(waterCell, usedLiq, outTemp);
                    }

                    if (FallingWater.instance != null)
                    {
                        FallingWater.instance.AddParticle(waterCell, SulfurChemistryElements.SulfuricAcidIdx, acidMass, outTemp,
                            acidDisease > 0 ? dIdx : byte.MaxValue, acidDisease, skip_sound: true);
                    }
                    else
                    {
                        SimMessages.AddRemoveSubstance(waterCell, SulfurChemistryElements.SulfuricAcidHash, CellEventLogger.Instance.ExhaustSimUpdate,
                            acidMass, outTemp, acidDisease > 0 ? dIdx : byte.MaxValue, acidDisease);
                    }
                }
                else
                {
                    SimMessages.ReplaceElement(waterCell, SulfurChemistryElements.SulfuricAcidHash, CellEventLogger.Instance.ReceiveElementChanged,
                        acidMass, outTemp, dCount > 0 ? dIdx : byte.MaxValue, dCount);
                    if (isDirty)
                    {
                        SulfurChemistryReactions.SpawnDirtFromDirtyWater(waterCell, usedLiq, outTemp);
                    }
                }

                ChemistryTickLock.LockCell(waterCell);
                primaryElement.Mass -= usedSO3;
                if (primaryElement.Mass <= MinMassKg)
                {
                    Util.KDestroyGameObject(gameObject);
                }
                return;
            }
        }
    }

    [HarmonyPatch(typeof(GeneratedOre), nameof(GeneratedOre.LoadGeneratedOre))]
    public static class GeneratedOre_LoadGeneratedOre_SulfurTrioxide_Patch
    {
        public static void Postfix()
        {
            Tag[] tags =
            {
                SulfurChemistryElements.SulfurTrioxideTag,
                SulfurChemistryElements.LiquidSulfurTrioxideTag,
                SulfurChemistryElements.SolidSulfurTrioxideTag
            };
            for (int i = 0; i < tags.Length; i++)
            {
                GameObject prefab = Assets.GetPrefab(tags[i]);
                if (prefab != null)
                {
                    prefab.AddOrGet<SulfurTrioxideAbsorptionMonitor>();
                }
            }
        }
    }

    [HarmonyPatch(typeof(Game), "SimEveryTick")]
    public static class Game_SimEveryTick_SulfurChem_Patch
    {
        public static void Postfix(float dt)
        {
            SulfurChemistryReactions.Tick(dt);
        }
    }
}
