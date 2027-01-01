using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace OniUtils
{
    /// <summary>
    /// 1-game-second simulation pass for chlor-alkali reactions, sterilizations, decompositions,
    /// exothermic acid-base neutralizations, and Sodium Sulfite debris oxidation:
    ///   1. Cl2 + H2O -> ChlorineWater (18% relaxed solubility, mixed temp &lt; 80 °C)
    ///   2. ChlorineWater >= 80 °C -> Cl2 + Water
    ///   3. ChlorineWater sterilization: clears all germs in self, kills 50% in 4-way adjacent cells
    ///   4. HCl(g) + H2O -> HydrochloricAcid (20.2% azeotrope, mixed temp &lt; 110 °C)
    ///   5. HydrochloricAcid >= 110 °C -> HCl(g) + Steam
    ///   6. SodiumHydroxideSolution >= 112 °C -> Steam + solid NaOH debris
    ///   7. Exothermic acid-base neutralizations with NaOH(aq):
    ///        - HCl(aq)  + NaOH(aq) -> Brine + heat
    ///        - H2SO4    + NaOH(aq) -> Water + Na2SO4 debris + heat
    ///        - H2SO3    + NaOH(aq) -> Water + Na2SO3 debris + heat
    ///   8. SodiumSulfite debris absorbs adjacent Oxygen -> SodiumSulfate debris
    /// </summary>
    public static class ChlorAlkaliReactions
    {
        // Cl2 + H2O (18% relaxed: 1 kg H2O + 0.18 kg Cl2 -> 1.18 kg ChlorineWater)
        public const float Cl2PerWater = ChlorAlkaliElements.ChlorineWaterSolubility;
        public const float WaterPerCl2 = 1f / ChlorAlkaliElements.ChlorineWaterSolubility;
        public const float ClWaterCl2Frac = Cl2PerWater / (1f + Cl2PerWater); // ~0.15254

        // HCl(g) + H2O (20.2 wt% azeotrope: 1 kg H2O + 0.25313 kg HCl -> 1.25313 kg HCl(aq))
        public const float HClPerWater = ChlorAlkaliElements.HClSolutionMassFrac / (1f - ChlorAlkaliElements.HClSolutionMassFrac);
        public const float WaterPerHCl = 1f / HClPerWater;

        // Acid-base neutralizations per 1 kg acid with 25.26 wt% NaOH(aq)
        // HCl(20.2%) + NaOH(25.26%) -> Brine (1 g NaOHaq neutralizes 1.140 g HClaq)
        public const float HClAqPerNaOHAq = (ChlorAlkaliElements.NaOHSolutionMassFrac / ChlorAlkaliElements.MolarMassNaOH)
            / (ChlorAlkaliElements.HClSolutionMassFrac / ChlorAlkaliElements.MolarMassHCl); // ~1.1399
        public const float NaOHAqPerHClAq = 1f / HClAqPerNaOHAq;                            // ~0.8773

        // H2SO4(100%) + 2 NaOH(25.26%) -> Na2SO4(s) + 2 H2O (matches H2SO4 synthesis stoichiometry)
        public const float NaOHAqPerH2SO4 = (2f / SulfurChemistryElements.MolarMassH2SO4)
            / (ChlorAlkaliElements.NaOHSolutionMassFrac / ChlorAlkaliElements.MolarMassNaOH); // ~3.2291
        public const float Na2SO4PerH2SO4 = ChlorAlkaliElements.MolarMassNa2SO4 / SulfurChemistryElements.MolarMassH2SO4; // ~1.4482

        // H2SO3 + 2 NaOH(25.26%) -> Na2SO3(s) + 2 H2O
        public const float NaOHAqPerH2SO3 = (2f / SulfurChemistryElements.MolarMassH2SO3)
            / (ChlorAlkaliElements.NaOHSolutionMassFrac / ChlorAlkaliElements.MolarMassNaOH); // ~3.8594
        public const float Na2SO3PerH2SO3 = (1f / SulfurChemistryElements.MolarMassH2SO3) * ChlorAlkaliElements.MolarMassNa2SO3; // ~1.5356

        // 2 Na2SO3 + O2 -> 2 Na2SO4
        public const float O2PerNa2SO3 = SulfurChemistryElements.MolarMassO2 / (2f * ChlorAlkaliElements.MolarMassNa2SO3); // ~0.12694

        // Cl2 + H2SO3 -> 2 HCl(g) + SO3(l) (exact mass & atom balance; liquid SO3 bursts pipes outside 16.9~44.9 °C)
        public const float Cl2PerH2SO3 = ChlorAlkaliElements.MolarMassCl2 / SulfurChemistryElements.MolarMassH2SO3;        // ~0.86387
        public const float H2SO3PerCl2 = 1f / Cl2PerH2SO3;                                                                  // ~1.15758
        public const float SO3PerH2SO3Cl2 = SulfurChemistryElements.MolarMassSO3 / SulfurChemistryElements.MolarMassH2SO3;  // ~0.97544
        public const float HClPerH2SO3Cl2 = (2f * ChlorAlkaliElements.MolarMassHCl) / SulfurChemistryElements.MolarMassH2SO3; // ~0.88843

        // Cl2 + 2 NaOH(25.26%) -> Brine(30% NaCl) + Water + BleachStone(Cl-capped to 0.5 * Cl2 consumed)
        public const float Cl2PerNaOHAq = (0.5f * ChlorAlkaliElements.NaOHSolutionMassFrac / ChlorAlkaliElements.MolarMassNaOH)
            * ChlorAlkaliElements.MolarMassCl2;                                                                              // ~0.22390
        public const float NaOHAqPerCl2 = 1f / Cl2PerNaOHAq;                                                                // ~4.4662
        public const float BleachPerNaOHAqCl2 = 0.5f * Cl2PerNaOHAq;                                                        // ~0.11195
        public const float NaClFormedPerNaOHAqCl2 = (0.5f * ChlorAlkaliElements.NaOHSolutionMassFrac / ChlorAlkaliElements.MolarMassNaOH)
            * ChlorAlkaliElements.MolarMassNaCl;                                                                             // ~0.18455
        public const float BrinePerNaOHAqCl2 = NaClFormedPerNaOHAqCl2 / 0.30f;                                              // ~0.61517
        public const float WaterTotalPerNaOHAqCl2 = (1f - ChlorAlkaliElements.NaOHSolutionMassFrac)
            + (0.5f * ChlorAlkaliElements.NaOHSolutionMassFrac / ChlorAlkaliElements.MolarMassNaOH) * SulfurChemistryElements.MolarMassH2O; // ~0.80429
        public const float WaterOutPerNaOHAqCl2 = WaterTotalPerNaOHAqCl2 - BrinePerNaOHAqCl2 * 0.70f;                       // ~0.37367

        // HCl(aq, 20.2%) + NaOH(25.26%) -> Brine(30% NaCl) + Water (exact mass, Na, Cl, H, O conservation)
        public const float BrinePerNaOHAqHClAq = ((ChlorAlkaliElements.NaOHSolutionMassFrac / ChlorAlkaliElements.MolarMassNaOH)
            * ChlorAlkaliElements.MolarMassNaCl) / 0.30f;                                                                    // ~1.23032
        public const float WaterPerNaOHAqHClAq = (1f + HClAqPerNaOHAq) - BrinePerNaOHAqHClAq;                               // ~0.90961

        // HCl(g) + NaOH(25.26%) -> Brine (EXACTLY 30.00% NaCl!) + heat
        public const float HClGasPerNaOHAq = (ChlorAlkaliElements.NaOHSolutionMassFrac / ChlorAlkaliElements.MolarMassNaOH)
            * ChlorAlkaliElements.MolarMassHCl;                                                                              // ~0.23027
        public const float NaOHAqPerHClGas = 1f / HClGasPerNaOHAq;                                                          // ~4.3427

        // Exothermic reaction temperature boosts (scaled reasonably around real ΔH / Cp)
        private const float HClNeutralizeHeatBoostK = 48f;
        private const float H2SO4NeutralizeHeatBoostK = 56f;
        private const float H2SO3NeutralizeHeatBoostK = 46f;

        private const float MinMassKg = 0.0005f;
        private const float TickIntervalSec = 1.0f;

        private static float accumDt;
        private static readonly int[] DX = { 0, 1, -1, 0 };
        private static readonly int[] DY = { 1, 0, 0, -1 };

        private static float shcWater = 4.179f, waterMaxMass = 1000f;
        private static float shcDirtyWater = 4.179f, dirtyWaterMaxMass = 1000f;
        private static float shcCl2 = 0.48f;
        private static float shcHClGas = 0.799f;
        private static float shcHClAq = 3.20f;
        private static float shcNaOHAq = 3.60f, naohAqMaxMass = 1280f;
        private static float shcH2SO4 = 1.42f;
        private static float shcH2SO3 = 1.40f, h2so3MaxMass = 1000f;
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
            if (dw != null) { shcDirtyWater = dw.specificHeatCapacity; dirtyWaterMaxMass = dw.maxMass; }
            Element cl = ElementLoader.FindElementByHash(SimHashes.ChlorineGas);
            if (cl != null) shcCl2 = cl.specificHeatCapacity;
            Element hclg = ElementLoader.FindElementByHash(ChlorAlkaliElements.HydrogenChlorideHash);
            if (hclg != null) shcHClGas = hclg.specificHeatCapacity;
            Element hcla = ElementLoader.FindElementByHash(ChlorAlkaliElements.HydrochloricAcidHash);
            if (hcla != null) shcHClAq = hcla.specificHeatCapacity;
            Element naoh = ElementLoader.FindElementByHash(ChlorAlkaliElements.SodiumHydroxideSolutionHash);
            if (naoh != null) { shcNaOHAq = naoh.specificHeatCapacity; naohAqMaxMass = naoh.maxMass; }
            Element h2so4 = ElementLoader.FindElementByHash(SulfurChemistryElements.SulfuricAcidHash);
            if (h2so4 != null) shcH2SO4 = h2so4.specificHeatCapacity;
            Element h2so3 = ElementLoader.FindElementByHash(SulfurChemistryElements.SulfurousAcidHash);
            if (h2so3 != null) { shcH2SO3 = h2so3.specificHeatCapacity; h2so3MaxMass = h2so3.maxMass; }
            shcReady = true;
        }

        public static void Tick(float dt)
        {
            if (!ChemistryTickLock.IsReady() || Game.Instance == null || Grid.CellCount <= 0 || !Grid.IsValidCell(0))
            {
                return;
            }
            if (!SulfurChemistryElements.EnsureIndices() || !ChlorAlkaliElements.EnsureIndices())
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

            ushort cl2Idx = ChlorAlkaliElements.ChlorineGasIdx;
            ushort clWaterIdx = ChlorAlkaliElements.ChlorineWaterIdx;
            ushort hclGasIdx = ChlorAlkaliElements.HydrogenChlorideIdx;
            ushort hclAqIdx = ChlorAlkaliElements.HydrochloricAcidIdx;
            ushort naohAqIdx = ChlorAlkaliElements.SodiumHydroxideSolutionIdx;
            ushort waterIdx = SulfurChemistryElements.WaterIdx;
            ushort h2so4Idx = SulfurChemistryElements.SulfuricAcidIdx;
            ushort h2so3Idx = SulfurChemistryElements.SulfurousAcidIdx;
            ushort vacIdx = SulfurChemistryElements.VacuumIdx;
            ushort steamIdx = SulfurChemistryElements.SteamIdx;

            bool prevSuppress = SimMessages_AddRemoveSubstance_SemiPermeableTile_Patch.SuppressRedirect;
            SimMessages_AddRemoveSubstance_SemiPermeableTile_Patch.SuppressRedirect = true;
            try
            {
            for (int cell = 0; cell < count; cell++)
            {
                ushort idx = Grid.ElementIdx[cell];
                if (idx != cl2Idx && idx != clWaterIdx && idx != hclGasIdx && idx != hclAqIdx && idx != naohAqIdx)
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

                if (idx == cl2Idx)
                {
                    float availGas = ChemistryTickLock.GetAvailableGasMass(cell);
                    if (availGas < MinMassKg || availGas < mass - MinMassKg)
                    {
                        continue;
                    }
                    if (!TryAbsorbGasIntoWater(cell, cx, cy, width, height, mass, temp,
                            waterIdx, shcCl2, Cl2PerWater, WaterPerCl2,
                            ChlorAlkaliElements.ChlorineWaterHash, SimHashes.ChlorineGas,
                            ChlorAlkaliElements.ChlorineWaterDecompTempK, allowDirtyWater: false)
                        && !TryReactCl2WithSulfurousAcid(cell, cx, cy, width, height, mass, temp, h2so3Idx, hclGasIdx, vacIdx)
                        && !TryReactCl2WithNaOHSolution(cell, cx, cy, width, height, mass, temp, naohAqIdx))
                    {
                        continue;
                    }
                }
                else if (idx == hclGasIdx)
                {
                    float availGas = ChemistryTickLock.GetAvailableGasMass(cell);
                    if (availGas < MinMassKg || availGas < mass - MinMassKg)
                    {
                        continue;
                    }
                    if (!TryAbsorbGasIntoWater(cell, cx, cy, width, height, mass, temp,
                            waterIdx, shcHClGas, HClPerWater, WaterPerHCl,
                            ChlorAlkaliElements.HydrochloricAcidHash, ChlorAlkaliElements.HydrogenChlorideHash,
                            ChlorAlkaliElements.HClDecompTempK, allowDirtyWater: true)
                        && !TryReactHClGasWithNaOHSolution(cell, cx, cy, width, height, mass, temp, naohAqIdx))
                    {
                        continue;
                    }
                }
                else if (idx == clWaterIdx)
                {
                    SterilizeAround(cell, cx, cy, width, height);
                    if (temp >= ChlorAlkaliElements.ChlorineWaterDecompTempK)
                    {
                        TryDecomposeChlorineWater(cell, cx, cy, width, height, mass, temp, vacIdx, cl2Idx, waterIdx);
                    }
                }
                else if (idx == hclAqIdx)
                {
                    if (temp >= ChlorAlkaliElements.HClDecompTempK)
                    {
                        TryDecomposeHClAq(cell, cx, cy, width, height, mass, temp, vacIdx, hclGasIdx, steamIdx);
                    }
                }
                else if (idx == naohAqIdx)
                {
                    if (ChemistryTickLock.HasPendingLiquid(cell))
                    {
                        continue;
                    }
                    if (temp >= ChlorAlkaliElements.NaOHSolutionBoilTempK)
                    {
                        DecomposeNaOHSolution(cell, mass, temp);
                    }
                    else
                    {
                        TryNeutralizeWithAdjacentAcid(cell, cx, cy, width, height, mass, temp, hclAqIdx, h2so4Idx, h2so3Idx);
                    }
                }
            }
            }
            finally
            {
                SimMessages_AddRemoveSubstance_SemiPermeableTile_Patch.SuppressRedirect = prevSuppress;
            }
        }

        private static void SterilizeAround(int cell, int cx, int cy, int width, int height)
        {
            // Clear 100% of germs inside chlorine water cell
            byte dIdx = Grid.DiseaseIdx[cell];
            int dCount = Grid.DiseaseCount[cell];
            if (dIdx != byte.MaxValue && dCount > 0)
            {
                SimMessages.ModifyDiseaseOnCell(cell, dIdx, -dCount);
            }

            // Kill 50% of germs in 4 orthogonal adjacent cells
            for (int d = 0; d < 4; d++)
            {
                int nx = cx + DX[d];
                int ny = cy + DY[d];
                if (nx < 0 || ny < 0 || nx >= width || ny >= height) continue;
                int nCell = ny * width + nx;
                byte ndIdx = Grid.DiseaseIdx[nCell];
                int ndCount = Grid.DiseaseCount[nCell];
                if (ndIdx != byte.MaxValue && ndCount > 0)
                {
                    int kill = Mathf.Max(1, ndCount / 2);
                    SimMessages.ModifyDiseaseOnCell(nCell, ndIdx, -kill);
                }
            }
        }

        private static bool DistributeExcessLiquid(
            int liqCell, int gasCell, int width, int height,
            ushort liqIdx, SimHashes liqHash, float liqMaxMass,
            float remLiq, float liqTemp, byte dIdx, int remDisease)
        {
            float left = remLiq;
            int leftDisease = remDisease;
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
                int mvD = leftDisease > 0 ? Mathf.RoundToInt(leftDisease * (move / left)) : 0;
                SimMessages.AddRemoveSubstance(nCell, liqHash, CellEventLogger.Instance.ExhaustSimUpdate,
                    move, liqTemp, mvD > 0 ? dIdx : byte.MaxValue, mvD);
                ChemistryTickLock.RecordPendingLiquidAdd(nCell, move);
                left -= move;
                leftDisease -= mvD;
            }

            if (left > MinMassKg)
            {
                SimMessages.ReplaceElement(gasCell, liqHash, CellEventLogger.Instance.ReceiveElementChanged,
                    left, liqTemp, leftDisease > 0 ? dIdx : byte.MaxValue, leftDisease);
                return false;
            }

            SimMessages.ReplaceElement(gasCell, SimHashes.Vacuum, CellEventLogger.Instance.ReceiveElementChanged,
                0f, 0f, byte.MaxValue, 0);
            return true;
        }

        private static bool TryReactHClGasWithNaOHSolution(
            int gasCell, int cx, int cy, int width, int height,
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
                float needBase = gasMass * NaOHAqPerHClGas;
                float needGas = baseMass * HClGasPerNaOHAq;

                float usedBase = Mathf.Min(baseMass, needBase);
                float usedGas = Mathf.Min(gasMass, needGas);
                if (usedBase < MinMassKg || usedGas < MinMassKg) continue;

                float brineMass = usedBase + usedGas;
                float outTemp = SulfurChemistryReactions.CalculateMixedTemperature(usedBase, shcNaOHAq, baseTemp, usedGas, shcHClGas, gasTemp)
                    + HClNeutralizeHeatBoostK * (usedBase / (baseMass + gasMass) * 2f);
                outTemp = Mathf.Min(outTemp, 370f);

                if (baseMass > needBase + MinMassKg)
                {
                    SimMessages.ReplaceElement(baseCell, SimHashes.Brine, CellEventLogger.Instance.ReceiveElementChanged,
                        brineMass, outTemp, byte.MaxValue, 0);
                    DistributeExcessLiquid(baseCell, gasCell, width, height,
                        naohAqIdx, ChlorAlkaliElements.SodiumHydroxideSolutionHash, naohAqMaxMass,
                        baseMass - needBase, baseTemp, byte.MaxValue, 0);
                }
                else if (gasMass > needGas + MinMassKg)
                {
                    SimMessages.ReplaceElement(baseCell, SimHashes.Brine, CellEventLogger.Instance.ReceiveElementChanged,
                        brineMass, outTemp, byte.MaxValue, 0);
                    SimMessages.ReplaceElement(gasCell, ChlorAlkaliElements.HydrogenChlorideHash, CellEventLogger.Instance.ReceiveElementChanged,
                        gasMass - needGas, gasTemp, byte.MaxValue, 0);
                }
                else
                {
                    SimMessages.ReplaceElement(baseCell, SimHashes.Brine, CellEventLogger.Instance.ReceiveElementChanged,
                        brineMass, outTemp, byte.MaxValue, 0);
                    SimMessages.ReplaceElement(gasCell, SimHashes.Vacuum, CellEventLogger.Instance.ReceiveElementChanged,
                        0f, 0f, byte.MaxValue, 0);
                }

                ChemistryTickLock.LockCell(gasCell);
                ChemistryTickLock.LockCell(baseCell);
                return true;
            }
            return false;
        }

        private static bool TryReactCl2WithNaOHSolution(
            int gasCell, int cx, int cy, int width, int height,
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
                float needBase = gasMass * NaOHAqPerCl2;
                float needGas = baseMass * Cl2PerNaOHAq;

                float usedBase = Mathf.Min(baseMass, needBase);
                float usedGas = Mathf.Min(gasMass, needGas);
                if (usedBase < MinMassKg || usedGas < MinMassKg) continue;

                // Strictly Cl-conserved: Brine is exact 30% NaCl, BleachStone capped at 0.5 * Cl2 consumed,
                // leftover water separated as pure Water.
                float brineMass = usedBase * BrinePerNaOHAqCl2;
                float waterOutMass = usedBase * WaterOutPerNaOHAqCl2;
                float bleachMass = usedBase * BleachPerNaOHAqCl2;
                float outTemp = SulfurChemistryReactions.CalculateMixedTemperature(usedBase, shcNaOHAq, baseTemp, usedGas, shcCl2, gasTemp);

                bool gasCellCleared;
                if (baseMass > needBase + MinMassKg)
                {
                    SimMessages.ReplaceElement(baseCell, SimHashes.Brine, CellEventLogger.Instance.ReceiveElementChanged,
                        brineMass, outTemp, byte.MaxValue, 0);
                    gasCellCleared = DistributeExcessLiquid(baseCell, gasCell, width, height,
                        naohAqIdx, ChlorAlkaliElements.SodiumHydroxideSolutionHash, naohAqMaxMass,
                        baseMass - needBase, baseTemp, byte.MaxValue, 0);
                }
                else if (gasMass > needGas + MinMassKg)
                {
                    SimMessages.ReplaceElement(baseCell, SimHashes.Brine, CellEventLogger.Instance.ReceiveElementChanged,
                        brineMass, outTemp, byte.MaxValue, 0);
                    SimMessages.ReplaceElement(gasCell, SimHashes.ChlorineGas, CellEventLogger.Instance.ReceiveElementChanged,
                        gasMass - needGas, gasTemp, byte.MaxValue, 0);
                    gasCellCleared = false;
                }
                else
                {
                    SimMessages.ReplaceElement(baseCell, SimHashes.Brine, CellEventLogger.Instance.ReceiveElementChanged,
                        brineMass, outTemp, byte.MaxValue, 0);
                    gasCellCleared = true;
                }

                if (waterOutMass > MinMassKg)
                {
                    if (gasCellCleared)
                    {
                        SimMessages.ReplaceElement(gasCell, SimHashes.Water, CellEventLogger.Instance.ReceiveElementChanged,
                            waterOutMass, outTemp, byte.MaxValue, 0);
                    }
                    else if (FallingWater.instance != null)
                    {
                        FallingWater.instance.AddParticle(baseCell, SulfurChemistryElements.WaterIdx, waterOutMass, outTemp, byte.MaxValue, 0, skip_sound: true);
                    }
                }
                else if (gasCellCleared && baseMass <= needBase + MinMassKg)
                {
                    SimMessages.ReplaceElement(gasCell, SimHashes.Vacuum, CellEventLogger.Instance.ReceiveElementChanged,
                        0f, 0f, byte.MaxValue, 0);
                }

                if (bleachMass > MinMassKg)
                {
                    Element bleachElem = ElementLoader.FindElementByHash(SimHashes.BleachStone);
                    if (bleachElem != null && bleachElem.substance != null)
                    {
                        bleachElem.substance.SpawnResource(Grid.CellToPosCCC(baseCell, Grid.SceneLayer.Ore), bleachMass, outTemp, byte.MaxValue, 0);
                    }
                }

                if (DebugHandler.enabled
                    && (SemiPermeableTileManager.HasNearbySemiPermeableTile(gasCell, 1)
                        || SemiPermeableTileManager.HasNearbySemiPermeableTile(baseCell, 1)))
                {
                    int gx = gasCell % width, gy = gasCell / width;
                    int bx = baseCell % width, by = baseCell / width;
                    string gElem = Grid.Element[gasCell] != null ? Grid.Element[gasCell].id.ToString() : "null";
                    string bElem = Grid.Element[baseCell] != null ? Grid.Element[baseCell].id.ToString() : "null";
                    string nearby = SemiPermeableTileManager.DescribeNearbySemiPermeableTiles(gasCell, baseCell, 1);
                    Debug.Log(
                        $"[Oni-Utils][SemiPermDebug] Cl2+NaOH(aq) reacted! " +
                        $"gasCell=({gx},{gy}) elem={gElem} mass={gasMass:F3}kg temp={gasTemp - 273.15f:F1}C semiPerm={SemiPermeableTileManager.IsSemiPermeableTile(gasCell)} | " +
                        $"baseCell=({bx},{by}) elem={bElem} mass={baseMass:F3}kg temp={baseTemp - 273.15f:F1}C semiPerm={SemiPermeableTileManager.IsSemiPermeableTile(baseCell)} pendingLiq={ChemistryTickLock.GetPendingLiquidAdd(baseCell):F3}kg | " +
                        $"usedGas={usedGas:F3} usedBase={usedBase:F3} -> brine={brineMass:F3} water={waterOutMass:F3} bleach={bleachMass:F3} gasCleared={gasCellCleared} | " +
                        $"nearbySemiPerm=[{nearby}]");
                }

                ChemistryTickLock.LockCell(gasCell);
                ChemistryTickLock.LockCell(baseCell);
                return true;
            }
            return false;
        }

        private static bool TryReactCl2WithSulfurousAcid(
            int gasCell, int cx, int cy, int width, int height,
            float gasMass, float gasTemp, ushort h2so3Idx, ushort hclGasIdx, ushort vacIdx)
        {
            for (int d = 0; d < 4; d++)
            {
                int nx = cx + DX[d];
                int ny = cy + DY[d];
                if (nx < 0 || ny < 0 || nx >= width || ny >= height) continue;
                int acidCell = ny * width + nx;
                if (ChemistryTickLock.IsCellLocked(acidCell) || ChemistryTickLock.HasPendingLiquid(acidCell) || SemiPermeableTileManager.IsSemiPermeableTile(acidCell)) continue;
                if (Grid.ElementIdx[acidCell] != h2so3Idx || Grid.Mass[acidCell] < MinMassKg) continue;

                float acidMass = Grid.Mass[acidCell];
                float acidTemp = Grid.Temperature[acidCell];
                float needAcid = gasMass * H2SO3PerCl2;
                float needGas = acidMass * Cl2PerH2SO3;

                float usedAcid = Mathf.Min(acidMass, needAcid);
                float usedGas = Mathf.Min(gasMass, needGas);
                if (usedAcid < MinMassKg || usedGas < MinMassKg) continue;

                // Cl2 + H2SO3 -> 2 HCl(g) + SO3(l); sim.dll natively freezes/boils SO3 outside 16.9~44.9 °C.
                float so3Mass = usedAcid * SO3PerH2SO3Cl2;
                float hclMass = (usedAcid + usedGas) - so3Mass;
                float outTemp = SulfurChemistryReactions.CalculateMixedTemperature(usedAcid, shcH2SO3, acidTemp, usedGas, shcCl2, gasTemp);

                if (acidMass > needAcid + MinMassKg)
                {
                    SimMessages.ReplaceElement(acidCell, SulfurChemistryElements.LiquidSulfurTrioxideHash, CellEventLogger.Instance.ReceiveElementChanged,
                        so3Mass, outTemp, byte.MaxValue, 0);
                    DistributeExcessLiquid(acidCell, gasCell, width, height,
                        h2so3Idx, SulfurChemistryElements.SulfurousAcidHash, h2so3MaxMass,
                        acidMass - needAcid, acidTemp, byte.MaxValue, 0);
                }
                else if (gasMass > needGas + MinMassKg)
                {
                    SimMessages.ReplaceElement(acidCell, SulfurChemistryElements.LiquidSulfurTrioxideHash, CellEventLogger.Instance.ReceiveElementChanged,
                        so3Mass, outTemp, byte.MaxValue, 0);
                    SimMessages.ReplaceElement(gasCell, SimHashes.ChlorineGas, CellEventLogger.Instance.ReceiveElementChanged,
                        gasMass - needGas, gasTemp, byte.MaxValue, 0);
                }
                else
                {
                    SimMessages.ReplaceElement(acidCell, SulfurChemistryElements.LiquidSulfurTrioxideHash, CellEventLogger.Instance.ReceiveElementChanged,
                        so3Mass, outTemp, byte.MaxValue, 0);
                    SimMessages.ReplaceElement(gasCell, SimHashes.Vacuum, CellEventLogger.Instance.ReceiveElementChanged,
                        0f, 0f, byte.MaxValue, 0);
                }

                int hclTarget = FindGasEmissionTarget(acidCell, nx, ny, width, height, vacIdx, hclGasIdx);
                if (hclTarget == -1) hclTarget = gasCell;

                if (hclMass > MinMassKg)
                {
                    SimMessages.AddRemoveSubstance(hclTarget, ChlorAlkaliElements.HydrogenChlorideHash, CellEventLogger.Instance.ExhaustSimUpdate,
                        hclMass, outTemp, byte.MaxValue, 0);
                    ChemistryTickLock.LockCell(hclTarget);
                }

                ChemistryTickLock.LockCell(gasCell);
                ChemistryTickLock.LockCell(acidCell);
                return true;
            }
            return false;
        }

        private static bool TryAbsorbGasIntoWater(
            int gasCell, int cx, int cy, int width, int height,
            float gasMass, float gasTemp,
            ushort waterIdx, float gasShc, float gasPerWater, float waterPerGas,
            SimHashes productHash, SimHashes gasHash, float maxTempK, bool allowDirtyWater)
        {
            for (int d = 0; d < 4; d++)
            {
                int nx = cx + DX[d];
                int ny = cy + DY[d];
                if (nx < 0 || ny < 0 || nx >= width || ny >= height) continue;
                int waterCell = ny * width + nx;
                if (ChemistryTickLock.IsCellLocked(waterCell) || ChemistryTickLock.HasPendingLiquid(waterCell) || SemiPermeableTileManager.IsSemiPermeableTile(waterCell)) continue;
                ushort cellIdx = Grid.ElementIdx[waterCell];
                bool isDirty = allowDirtyWater && cellIdx == SulfurChemistryElements.DirtyWaterIdx;
                if ((!isDirty && cellIdx != waterIdx) || Grid.Mass[waterCell] < MinMassKg) continue;

                float waterMass = Grid.Mass[waterCell];
                float waterTemp = Grid.Temperature[waterCell];
                float effWater = isDirty ? waterMass * SulfurChemistryReactions.DirtyWaterWaterFrac : waterMass;
                float mixedTemp = SulfurChemistryReactions.CalculateMixedTemperature(waterMass, isDirty ? shcDirtyWater : shcWater, waterTemp, gasMass, gasShc, gasTemp);
                if (mixedTemp >= maxTempK) continue;

                float needWater = gasMass * waterPerGas;
                float needGas = effWater * gasPerWater;
                SimHashes liqHash = isDirty ? SimHashes.DirtyWater : SimHashes.Water;
                float liqMaxMass = isDirty ? dirtyWaterMaxMass : waterMaxMass;
                byte dIdx = Grid.DiseaseIdx[waterCell];
                int dCount = Grid.DiseaseCount[waterCell];

                if (effWater > needWater + MinMassKg)
                {
                    // Liquid excess: original liquid cell becomes product liquid;
                    // leftover liquid merges into other adjacent same-liquid cells first, else moves into gasCell.
                    float prodMass = gasMass + needWater;
                    float usedLiq = isDirty ? needWater / SulfurChemistryReactions.DirtyWaterWaterFrac : needWater;
                    float remLiq = waterMass - usedLiq;
                    int prodDisease = productHash == ChlorAlkaliElements.ChlorineWaterHash
                        ? 0
                        : Mathf.RoundToInt(dCount * Mathf.Clamp01(usedLiq / waterMass));
                    int remDisease = productHash == ChlorAlkaliElements.ChlorineWaterHash ? 0 : (dCount - prodDisease);

                    SimMessages.ReplaceElement(waterCell, productHash, CellEventLogger.Instance.ReceiveElementChanged,
                        prodMass, mixedTemp, prodDisease > 0 ? dIdx : byte.MaxValue, prodDisease);
                    if (isDirty)
                    {
                        SulfurChemistryReactions.SpawnDirtFromDirtyWater(waterCell, usedLiq, mixedTemp);
                    }

                    DistributeExcessLiquid(waterCell, gasCell, width, height,
                        cellIdx, liqHash, liqMaxMass,
                        remLiq, waterTemp, dIdx, remDisease);
                }
                else if (gasMass > needGas + MinMassKg)
                {
                    float prodMass = effWater + needGas;
                    float remGas = gasMass - needGas;
                    SimMessages.ReplaceElement(waterCell, productHash, CellEventLogger.Instance.ReceiveElementChanged,
                        prodMass, mixedTemp, byte.MaxValue, 0);
                    if (isDirty)
                    {
                        SulfurChemistryReactions.SpawnDirtFromDirtyWater(waterCell, waterMass, mixedTemp);
                    }
                    SimMessages.ReplaceElement(gasCell, gasHash, CellEventLogger.Instance.ReceiveElementChanged,
                        remGas, gasTemp, byte.MaxValue, 0);
                }
                else
                {
                    float prodMass = effWater + gasMass;
                    SimMessages.ReplaceElement(waterCell, productHash, CellEventLogger.Instance.ReceiveElementChanged,
                        prodMass, mixedTemp, byte.MaxValue, 0);
                    if (isDirty)
                    {
                        SulfurChemistryReactions.SpawnDirtFromDirtyWater(waterCell, waterMass, mixedTemp);
                    }
                    SimMessages.ReplaceElement(gasCell, SimHashes.Vacuum, CellEventLogger.Instance.ReceiveElementChanged,
                        0f, 0f, byte.MaxValue, 0);
                }

                ChemistryTickLock.LockCell(gasCell);
                ChemistryTickLock.LockCell(waterCell);
                return true;
            }
            return false;
        }

        private static bool TryDecomposeChlorineWater(
            int cell, int cx, int cy, int width, int height,
            float mass, float temp, ushort vacIdx, ushort cl2Idx, ushort waterIdx)
        {
            int gasTarget = FindGasEmissionTarget(cell, cx, cy, width, height, vacIdx, cl2Idx);
            if (gasTarget == -1) return false;

            float cl2Mass = mass * ClWaterCl2Frac;
            float waterMass = mass - cl2Mass;

            SimMessages.ReplaceElement(cell, SimHashes.Water, CellEventLogger.Instance.ReceiveElementChanged,
                waterMass, temp, byte.MaxValue, 0);
            SimMessages.AddRemoveSubstance(gasTarget, SimHashes.ChlorineGas, CellEventLogger.Instance.ExhaustSimUpdate,
                cl2Mass, temp, byte.MaxValue, 0);

            ChemistryTickLock.LockCell(cell);
            ChemistryTickLock.LockCell(gasTarget);
            return true;
        }

        private static bool TryDecomposeHClAq(
            int cell, int cx, int cy, int width, int height,
            float mass, float temp, ushort vacIdx, ushort hclGasIdx, ushort steamIdx)
        {
            int hclTarget = FindGasEmissionTarget(cell, cx, cy, width, height, vacIdx, hclGasIdx);
            if (hclTarget == -1) return false;

            float hclMass = mass * ChlorAlkaliElements.HClSolutionMassFrac;
            float steamMass = mass - hclMass;

            SimMessages.ReplaceElement(cell, SimHashes.Steam, CellEventLogger.Instance.ReceiveElementChanged,
                steamMass, temp, byte.MaxValue, 0);
            SimMessages.AddRemoveSubstance(hclTarget, ChlorAlkaliElements.HydrogenChlorideHash, CellEventLogger.Instance.ExhaustSimUpdate,
                hclMass, temp, byte.MaxValue, 0);

            ChemistryTickLock.LockCell(cell);
            ChemistryTickLock.LockCell(hclTarget);
            return true;
        }

        private static void DecomposeNaOHSolution(int cell, float mass, float temp)
        {
            float naohMass = mass * ChlorAlkaliElements.NaOHSolutionMassFrac;
            float steamMass = mass - naohMass;

            SimMessages.ReplaceElement(cell, SimHashes.Steam, CellEventLogger.Instance.ReceiveElementChanged,
                steamMass, temp, byte.MaxValue, 0);

            Element naohElem = ElementLoader.FindElementByHash(ChlorAlkaliElements.SodiumHydroxideHash);
            if (naohElem != null && naohElem.substance != null && naohMass > MinMassKg)
            {
                naohElem.substance.SpawnResource(Grid.CellToPosCCC(cell, Grid.SceneLayer.Ore), naohMass, temp, byte.MaxValue, 0);
            }

            ChemistryTickLock.LockCell(cell);
        }

        private static int FindGasEmissionTarget(int cell, int cx, int cy, int width, int height, ushort vacIdx, ushort sameGasIdx)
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

        private static bool TryNeutralizeWithAdjacentAcid(
            int baseCell, int cx, int cy, int width, int height,
            float baseMass, float baseTemp,
            ushort hclAqIdx, ushort h2so4Idx, ushort h2so3Idx)
        {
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

                if (aIdx == hclAqIdx)
                {
                    float usedBase = Mathf.Min(baseMass, acidMass * NaOHAqPerHClAq);
                    float usedAcid = usedBase * HClAqPerNaOHAq;
                    if (usedBase < MinMassKg || usedAcid < MinMassKg) continue;

                    // Exact 30% Brine + leftover pure Water (conserves mass, Na, Cl, H, O).
                    float brineMass = usedBase * BrinePerNaOHAqHClAq;
                    float waterOutMass = (usedBase + usedAcid) - brineMass;
                    float outTemp = SulfurChemistryReactions.CalculateMixedTemperature(usedBase, shcNaOHAq, baseTemp, usedAcid, shcHClAq, acidTemp)
                        + HClNeutralizeHeatBoostK * (usedBase / (baseMass + acidMass) * 2f);
                    outTemp = Mathf.Min(outTemp, 370f); // exothermic without instant nuke

                    float remBase = baseMass - usedBase;
                    float remAcid = acidMass - usedAcid;

                    if (remBase <= MinMassKg && remAcid <= MinMassKg)
                    {
                        SimMessages.ReplaceElement(baseCell, SimHashes.Brine, CellEventLogger.Instance.ReceiveElementChanged,
                            brineMass, outTemp, byte.MaxValue, 0);
                        SimMessages.ReplaceElement(acidCell, SimHashes.Water, CellEventLogger.Instance.ReceiveElementChanged,
                            waterOutMass, outTemp, byte.MaxValue, 0);
                    }
                    else if (remBase > remAcid)
                    {
                        SimMessages.ReplaceElement(baseCell, ChlorAlkaliElements.SodiumHydroxideSolutionHash, CellEventLogger.Instance.ReceiveElementChanged,
                            remBase, baseTemp, byte.MaxValue, 0);
                        SimMessages.ReplaceElement(acidCell, SimHashes.Brine, CellEventLogger.Instance.ReceiveElementChanged,
                            brineMass, outTemp, byte.MaxValue, 0);
                        if (FallingWater.instance != null && waterOutMass > MinMassKg)
                        {
                            FallingWater.instance.AddParticle(acidCell, SulfurChemistryElements.WaterIdx, waterOutMass, outTemp, byte.MaxValue, 0, skip_sound: true);
                        }
                    }
                    else
                    {
                        SimMessages.ReplaceElement(baseCell, SimHashes.Brine, CellEventLogger.Instance.ReceiveElementChanged,
                            brineMass, outTemp, byte.MaxValue, 0);
                        SimMessages.ReplaceElement(acidCell, ChlorAlkaliElements.HydrochloricAcidHash, CellEventLogger.Instance.ReceiveElementChanged,
                            remAcid, acidTemp, byte.MaxValue, 0);
                        if (FallingWater.instance != null && waterOutMass > MinMassKg)
                        {
                            FallingWater.instance.AddParticle(baseCell, SulfurChemistryElements.WaterIdx, waterOutMass, outTemp, byte.MaxValue, 0, skip_sound: true);
                        }
                    }
                }
                else if (aIdx == h2so4Idx)
                {
                    float usedAcid = Mathf.Min(acidMass, baseMass / NaOHAqPerH2SO4);
                    float usedBase = usedAcid * NaOHAqPerH2SO4;
                    if (usedBase < MinMassKg || usedAcid < MinMassKg) continue;

                    float solidMass = usedAcid * Na2SO4PerH2SO4;
                    float waterMass = (usedBase + usedAcid) - solidMass;
                    float outTemp = SulfurChemistryReactions.CalculateMixedTemperature(usedBase, shcNaOHAq, baseTemp, usedAcid, shcH2SO4, acidTemp)
                        + H2SO4NeutralizeHeatBoostK * (usedAcid / (baseMass + acidMass) * 4f);
                    outTemp = Mathf.Min(outTemp, 370f);

                    ApplyNeutralizationOutcome(baseCell, acidCell, baseMass, usedBase, baseTemp, acidMass, usedAcid, acidTemp,
                        ChlorAlkaliElements.SodiumHydroxideSolutionHash, SulfurChemistryElements.SulfuricAcidHash,
                        SimHashes.Water, waterMass, outTemp, ChlorAlkaliElements.SodiumSulfateHash, solidMass);
                }
                else
                {
                    float usedAcid = Mathf.Min(acidMass, baseMass / NaOHAqPerH2SO3);
                    float usedBase = usedAcid * NaOHAqPerH2SO3;
                    if (usedBase < MinMassKg || usedAcid < MinMassKg) continue;

                    float solidMass = usedAcid * Na2SO3PerH2SO3;
                    float waterMass = (usedBase + usedAcid) - solidMass;
                    float outTemp = SulfurChemistryReactions.CalculateMixedTemperature(usedBase, shcNaOHAq, baseTemp, usedAcid, shcH2SO3, acidTemp)
                        + H2SO3NeutralizeHeatBoostK * (usedAcid / (baseMass + acidMass) * 4f);
                    outTemp = Mathf.Min(outTemp, 370f);

                    ApplyNeutralizationOutcome(baseCell, acidCell, baseMass, usedBase, baseTemp, acidMass, usedAcid, acidTemp,
                        ChlorAlkaliElements.SodiumHydroxideSolutionHash, SulfurChemistryElements.SulfurousAcidHash,
                        SimHashes.Water, waterMass, outTemp, ChlorAlkaliElements.SodiumSulfiteHash, solidMass);
                }

                ChemistryTickLock.LockCell(baseCell);
                ChemistryTickLock.LockCell(acidCell);
                return true;
            }
            return false;
        }

        private static void ApplyNeutralizationOutcome(
            int baseCell, int acidCell,
            float baseMass, float usedBase, float baseTemp,
            float acidMass, float usedAcid, float acidTemp,
            SimHashes baseHash, SimHashes acidHash,
            SimHashes liquidOutHash, float liquidOutMass, float outTemp,
            SimHashes solidOutHash, float solidOutMass)
        {
            float remBase = baseMass - usedBase;
            float remAcid = acidMass - usedAcid;

            if (remBase <= MinMassKg && remAcid <= MinMassKg)
            {
                SimMessages.ReplaceElement(baseCell, liquidOutHash, CellEventLogger.Instance.ReceiveElementChanged,
                    liquidOutMass, outTemp, byte.MaxValue, 0);
                SimMessages.ReplaceElement(acidCell, SimHashes.Vacuum, CellEventLogger.Instance.ReceiveElementChanged,
                    0f, 0f, byte.MaxValue, 0);
            }
            else if (remBase > remAcid)
            {
                SimMessages.ReplaceElement(baseCell, baseHash, CellEventLogger.Instance.ReceiveElementChanged,
                    remBase, baseTemp, byte.MaxValue, 0);
                SimMessages.ReplaceElement(acidCell, liquidOutHash, CellEventLogger.Instance.ReceiveElementChanged,
                    liquidOutMass, outTemp, byte.MaxValue, 0);
            }
            else
            {
                SimMessages.ReplaceElement(baseCell, liquidOutHash, CellEventLogger.Instance.ReceiveElementChanged,
                    liquidOutMass, outTemp, byte.MaxValue, 0);
                SimMessages.ReplaceElement(acidCell, acidHash, CellEventLogger.Instance.ReceiveElementChanged,
                    remAcid, acidTemp, byte.MaxValue, 0);
            }

            if (solidOutHash != SimHashes.Vacuum && solidOutMass > MinMassKg)
            {
                Element solidElem = ElementLoader.FindElementByHash(solidOutHash);
                if (solidElem != null && solidElem.substance != null)
                {
                    solidElem.substance.SpawnResource(Grid.CellToPosCCC(baseCell, Grid.SceneLayer.Ore), solidOutMass, outTemp, byte.MaxValue, 0);
                }
            }
        }
    }

    /// <summary>
    /// Attached to Sodium Sulfite (Na2SO3) debris prefab so chunks oxidize in Oxygen into Sodium Sulfate (Na2SO4).
    /// 2 Na2SO3 + O2 -> 2 Na2SO4
    /// </summary>
    public class SodiumSulfiteOxidationMonitor : KMonoBehaviour, ISim1000ms
    {
        [MyCmpGet]
        private PrimaryElement primaryElement = null;

        [MyCmpGet]
        private Pickupable pickupable = null;

        private const float MaxOxidationRateKgPerSec = 0.5f;

        public void Sim1000ms(float dt)
        {
            if (!ChemistryTickLock.IsReady() || primaryElement == null || primaryElement.Mass <= 0.001f || !SulfurChemistryElements.EnsureIndices())
            {
                return;
            }
            if (pickupable != null && pickupable.storage != null)
            {
                return;
            }

            int cell = Grid.PosToCell(transform.position);
            if (!Grid.IsValidCell(cell))
            {
                return;
            }
            ushort o2Idx = SulfurChemistryElements.OxygenIdx;
            if (Grid.ElementIdx[cell] != o2Idx || ChemistryTickLock.IsCellLocked(cell))
            {
                return;
            }

            float availO2 = ChemistryTickLock.GetAvailableGasMass(cell);
            if (availO2 < 0.001f)
            {
                return;
            }

            float maxReactSolid = Mathf.Min(primaryElement.Mass, MaxOxidationRateKgPerSec * dt);
            float needO2 = maxReactSolid * ChlorAlkaliReactions.O2PerNa2SO3;
            float usedO2 = Mathf.Min(availO2, needO2);
            float usedSolid = usedO2 / ChlorAlkaliReactions.O2PerNa2SO3;
            if (usedSolid < 0.0005f || usedO2 < 0.0001f)
            {
                return;
            }

            float outTemp = primaryElement.Temperature + 2f;
            float sulfateMass = usedSolid + usedO2;

            ChemistryTickLock.ReserveGasConsume(cell, usedO2);
            SimMessages.ConsumeMass(cell, SimHashes.Oxygen, usedO2, 1);

            Element sulfateElem = ElementLoader.FindElementByHash(ChlorAlkaliElements.SodiumSulfateHash);
            if (sulfateElem != null && sulfateElem.substance != null)
            {
                sulfateElem.substance.SpawnResource(transform.position, sulfateMass, outTemp, byte.MaxValue, 0);
            }

            primaryElement.Mass -= usedSolid;
            if (primaryElement.Mass <= 0.0005f)
            {
                Util.KDestroyGameObject(gameObject);
            }
        }
    }

    [HarmonyPatch(typeof(GeneratedOre), nameof(GeneratedOre.LoadGeneratedOre))]
    public static class GeneratedOre_LoadGeneratedOre_SodiumSulfite_Patch
    {
        public static void Postfix()
        {
            GameObject prefab = Assets.GetPrefab(ChlorAlkaliElements.SodiumSulfiteTag);
            if (prefab != null)
            {
                prefab.AddOrGet<SodiumSulfiteOxidationMonitor>();
            }
        }
    }

    [HarmonyPatch(typeof(Game), "SimEveryTick")]
    public static class Game_SimEveryTick_ChlorAlkali_Patch
    {
        public static void Postfix(float dt)
        {
            ChlorAlkaliReactions.Tick(dt);
        }
    }
}
