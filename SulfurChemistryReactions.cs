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
    ///   4. 2 H2SO4(l) -> 2 SO2(g) + 2 H2O(g) + O2(g)  when temp &gt;= 600 °C (873.15 K) and space allows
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

        // 2 H2SO4 -> 2 SO2 + 2 H2O(steam) + O2
        public const float H2SO4DecompSO2Frac = (2f * SulfurChemistryElements.MolarMassSO2) / H2SO4MassCoeff;               // ~0.65319
        public const float H2SO4DecompSteamFrac = (2f * SulfurChemistryElements.MolarMassH2O) / H2SO4MassCoeff;             // ~0.18368
        public const float H2SO4DecompO2Frac = SulfurChemistryElements.MolarMassO2 / H2SO4MassCoeff;                        // ~0.16313

        private const float MinReactMassKg = 0.0005f;
        private const float TickIntervalSec = 1.0f;

        private static float accumDt;

        private static readonly int[] NeighborDX = { 0, 1, -1, 0 };
        private static readonly int[] NeighborDY = { 1, 0, 0, -1 };

        // Specific heat capacity & maxMass cache (avoid ElementLoader lookups inside tight loop)
        private static float shcSO2 = 0.622f;
        private static float shcWater = 4.179f;
        private static float waterMaxMass = 1000f;
        private static float shcH2SO3 = 1.40f;
        private static float h2so3MaxMass = 1000f;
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
            Element water = ElementLoader.FindElementByHash(SimHashes.Water);
            Element h2so3 = ElementLoader.FindElementByHash(SulfurChemistryElements.SulfurousAcidHash);
            Element o2 = ElementLoader.FindElementByHash(SimHashes.Oxygen);
            if (so2 != null) shcSO2 = so2.specificHeatCapacity;
            if (water != null)
            {
                shcWater = water.specificHeatCapacity;
                waterMaxMass = water.maxMass;
            }
            if (h2so3 != null)
            {
                shcH2SO3 = h2so3.specificHeatCapacity;
                h2so3MaxMass = h2so3.maxMass;
            }
            if (o2 != null) shcO2 = o2.specificHeatCapacity;
            shcReady = true;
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
            if (Game.Instance == null || Grid.CellCount <= 0 || !Grid.IsValidCell(0))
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

            RunReactionPass();
        }

        private static void RunReactionPass()
        {
            int count = Grid.CellCount;
            ChemistryTickLock.EnsureFrame();

            ushort so2Idx = SulfurChemistryElements.SulfurDioxideIdx;
            ushort h2so3Idx = SulfurChemistryElements.SulfurousAcidIdx;
            ushort h2so4Idx = SulfurChemistryElements.SulfuricAcidIdx;
            ushort waterIdx = SulfurChemistryElements.WaterIdx;
            ushort o2Idx = SulfurChemistryElements.OxygenIdx;
            ushort steamIdx = SulfurChemistryElements.SteamIdx;
            ushort vacIdx = SulfurChemistryElements.VacuumIdx;

            int width = Grid.WidthInCells;
            int height = Grid.HeightInCells;

            for (int cell = 0; cell < count; cell++)
            {
                ushort idx = Grid.ElementIdx[cell];
                if (idx != so2Idx && idx != h2so3Idx && idx != h2so4Idx)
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
                    TryReactSO2WithAdjacentWater(cell, cx, cy, width, height, mass, temp, waterIdx, so2Idx, h2so3Idx);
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
                    TryDecomposeH2SO4(cell, cx, cy, width, height, mass, temp, vacIdx, so2Idx, steamIdx, o2Idx);
                }
            }
        }

        private static bool TryReactSO2WithAdjacentWater(
            int so2Cell, int cx, int cy, int width, int height,
            float so2Mass, float so2Temp,
            ushort waterIdx, ushort so2Idx, ushort h2so3Idx)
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
                if (ChemistryTickLock.IsCellLocked(waterCell) || ChemistryTickLock.HasPendingLiquid(waterCell))
                {
                    continue;
                }
                if (Grid.ElementIdx[waterCell] != waterIdx || Grid.Mass[waterCell] < MinReactMassKg)
                {
                    continue;
                }

                float waterMass = Grid.Mass[waterCell];
                float waterTemp = Grid.Temperature[waterCell];
                float mixedTemp = CalculateMixedTemperature(waterMass, shcWater, waterTemp, so2Mass, shcSO2, so2Temp);
                if (mixedTemp >= SulfurChemistryElements.H2SO3DecompTempK)
                {
                    continue;
                }

                float needWater = so2Mass * WaterPerSO2;
                float needSO2 = waterMass * SO2PerWater;
                byte diseaseIdx = Grid.DiseaseIdx[waterCell];
                int diseaseCount = Grid.DiseaseCount[waterCell];

                if (waterMass > needWater + MinReactMassKg)
                {
                    // Water excess: original water cell becomes SulfurousAcid.
                    // Remaining water tries to merge into OTHER adjacent Water cells first;
                    // any unmerged remainder moves into the original SO2 cell (else SO2 cell becomes Vacuum).
                    float acidMass = so2Mass + needWater;
                    float remWater = waterMass - needWater;
                    int acidDisease = Mathf.RoundToInt(diseaseCount * (needWater / waterMass));
                    int remDiseaseTotal = diseaseCount - acidDisease;

                    SimMessages.ReplaceElement(waterCell, SulfurChemistryElements.SulfurousAcidHash, CellEventLogger.Instance.ReceiveElementChanged,
                        acidMass, mixedTemp, diseaseIdx, acidDisease);

                    float leftWater = remWater;
                    int leftDisease = remDiseaseTotal;
                    int wx = waterCell % width;
                    int wy = waterCell / width;

                    for (int nd = 0; nd < 4 && leftWater > MinReactMassKg; nd++)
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
                        if (Grid.ElementIdx[nCell] != waterIdx)
                        {
                            continue;
                        }

                        float alreadyAdded = ChemistryTickLock.GetPendingLiquidAdd(nCell);
                        float availCap = waterMaxMass - (Grid.Mass[nCell] + alreadyAdded);
                        if (availCap <= MinReactMassKg)
                        {
                            continue;
                        }

                        float moveWater = Mathf.Min(leftWater, availCap);
                        int moveDisease = leftDisease > 0 ? Mathf.RoundToInt(leftDisease * (moveWater / leftWater)) : 0;

                        SimMessages.AddRemoveSubstance(nCell, SimHashes.Water, CellEventLogger.Instance.ExhaustSimUpdate,
                            moveWater, waterTemp, diseaseIdx, moveDisease);
                        ChemistryTickLock.RecordPendingLiquidAdd(nCell, moveWater);

                        leftWater -= moveWater;
                        leftDisease -= moveDisease;
                    }

                    if (leftWater > MinReactMassKg)
                    {
                        SimMessages.ReplaceElement(so2Cell, SimHashes.Water, CellEventLogger.Instance.ReceiveElementChanged,
                            leftWater, waterTemp, diseaseIdx, leftDisease);
                    }
                    else
                    {
                        SimMessages.ReplaceElement(so2Cell, SimHashes.Vacuum, CellEventLogger.Instance.ReceiveElementChanged,
                            0f, 0f, byte.MaxValue, 0);
                    }
                }
                else if (so2Mass > needSO2 + MinReactMassKg)
                {
                    // SO2 excess: water cell becomes SulfurousAcid, SO2 cell remains SO2.
                    float acidMass = waterMass + needSO2;
                    float remSO2 = so2Mass - needSO2;

                    SimMessages.ReplaceElement(waterCell, SulfurChemistryElements.SulfurousAcidHash, CellEventLogger.Instance.ReceiveElementChanged,
                        acidMass, mixedTemp, diseaseIdx, diseaseCount);
                    SimMessages.ReplaceElement(so2Cell, SulfurChemistryElements.SulfurDioxideHash, CellEventLogger.Instance.ReceiveElementChanged,
                        remSO2, so2Temp, byte.MaxValue, 0);
                }
                else
                {
                    // Exact stoichiometric match: liquid cell becomes SulfurousAcid, SO2 cell clears to Vacuum.
                    float acidMass = waterMass + so2Mass;
                    SimMessages.ReplaceElement(waterCell, SulfurChemistryElements.SulfurousAcidHash, CellEventLogger.Instance.ReceiveElementChanged,
                        acidMass, mixedTemp, diseaseIdx, diseaseCount);
                    SimMessages.ReplaceElement(so2Cell, SimHashes.Vacuum, CellEventLogger.Instance.ReceiveElementChanged,
                        0f, 0f, byte.MaxValue, 0);
                }

                ChemistryTickLock.LockCell(so2Cell);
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
            ushort vacIdx, ushort so2Idx, ushort steamIdx, ushort o2Idx)
        {
            // Collect 3 distinct compatible cells: self is freed to hold one product;
            // we need 2 other neighbor cells (Vacuum or matching gas for the other 2 products).
            int steamTarget = -1;
            int o2Target = -1;
            int so2Target = -1;

            int vac1 = -1;
            int vac2 = -1;
            int vac3 = -1;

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
                if (nIdx == steamIdx && steamTarget == -1) steamTarget = nCell;
                else if (nIdx == o2Idx && o2Target == -1) o2Target = nCell;
                else if (nIdx == so2Idx && so2Target == -1) so2Target = nCell;
                else if (nIdx == vacIdx)
                {
                    if (vac1 == -1) vac1 = nCell;
                    else if (vac2 == -1) vac2 = nCell;
                    else if (vac3 == -1) vac3 = nCell;
                }
            }

            // Fill missing slots from available vacuum neighbors, then from self.
            int usedSelfFor = -1; // 0 = SO2, 1 = Steam, 2 = O2

            int nextVac = 0;
            int TakeVac()
            {
                if (nextVac == 0 && vac1 != -1) { nextVac = 1; return vac1; }
                if (nextVac <= 1 && vac2 != -1) { nextVac = 2; return vac2; }
                if (nextVac <= 2 && vac3 != -1) { nextVac = 3; return vac3; }
                return -1;
            }

            if (so2Target == -1)
            {
                so2Target = TakeVac();
                if (so2Target == -1 && usedSelfFor == -1) { so2Target = cell; usedSelfFor = 0; }
            }
            if (steamTarget == -1)
            {
                steamTarget = TakeVac();
                if (steamTarget == -1 && usedSelfFor == -1) { steamTarget = cell; usedSelfFor = 1; }
            }
            if (o2Target == -1)
            {
                o2Target = TakeVac();
                if (o2Target == -1 && usedSelfFor == -1) { o2Target = cell; usedSelfFor = 2; }
            }

            if (so2Target == -1 || steamTarget == -1 || o2Target == -1)
            {
                // Not enough space (vacuum or mergeable gas cells) around this cell.
                return false;
            }

            float so2Mass = mass * H2SO4DecompSO2Frac;
            float steamMass = mass * H2SO4DecompSteamFrac;
            float o2Mass = mass - so2Mass - steamMass;

            if (usedSelfFor == -1)
            {
                SimMessages.ReplaceElement(cell, SimHashes.Vacuum, CellEventLogger.Instance.ReceiveElementChanged,
                    0f, 0f, byte.MaxValue, 0);
            }
            else if (usedSelfFor == 0)
            {
                SimMessages.ReplaceElement(cell, SulfurChemistryElements.SulfurDioxideHash, CellEventLogger.Instance.ReceiveElementChanged,
                    so2Mass, temp, byte.MaxValue, 0);
            }
            else if (usedSelfFor == 1)
            {
                SimMessages.ReplaceElement(cell, SimHashes.Steam, CellEventLogger.Instance.ReceiveElementChanged,
                    steamMass, temp, byte.MaxValue, 0);
            }
            else
            {
                SimMessages.ReplaceElement(cell, SimHashes.Oxygen, CellEventLogger.Instance.ReceiveElementChanged,
                    o2Mass, temp, byte.MaxValue, 0);
            }

            if (so2Target != cell)
            {
                SimMessages.AddRemoveSubstance(so2Target, SulfurChemistryElements.SulfurDioxideHash, CellEventLogger.Instance.ExhaustSimUpdate,
                    so2Mass, temp, byte.MaxValue, 0);
                ChemistryTickLock.LockCell(so2Target);
            }
            if (steamTarget != cell)
            {
                SimMessages.AddRemoveSubstance(steamTarget, SimHashes.Steam, CellEventLogger.Instance.ExhaustSimUpdate,
                    steamMass, temp, byte.MaxValue, 0);
                ChemistryTickLock.LockCell(steamTarget);
            }
            if (o2Target != cell)
            {
                SimMessages.AddRemoveSubstance(o2Target, SimHashes.Oxygen, CellEventLogger.Instance.ExhaustSimUpdate,
                    o2Mass, temp, byte.MaxValue, 0);
                ChemistryTickLock.LockCell(o2Target);
            }

            ChemistryTickLock.LockCell(cell);
            return true;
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
