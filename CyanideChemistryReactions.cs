using HarmonyLib;
using UnityEngine;

namespace OniUtils
{
    /// <summary>
    /// 1-game-second natural reaction pass for the cyanide chain:
    ///   HCN(g) + NaOH(aq, 25.26 wt%) -&gt; NaCN(s, debris) + Water(l)
    /// Exact mass balance per 1 kg NaOH(25.26%):
    ///   molesNaOH = 0.2526 / 39.997
    ///   HCN       = molesNaOH * 27.0253  (~0.17068 kg)
    ///   NaCN(s)   = molesNaOH * 49.0072  (~0.30950 kg)
    ///   Water     = 1 + HCN - NaCN       (~0.86117 kg)
    /// </summary>
    public static class CyanideChemistryReactions
    {
        private const float MolesNaOHPerKgSol = ChlorAlkaliElements.NaOHSolutionMassFrac / ChlorAlkaliElements.MolarMassNaOH;
        public const float HCNPerNaOHAq = MolesNaOHPerKgSol * CyanideChemistryElements.MolarMassHCN;          // ~0.17068
        public const float NaOHAqPerHCN = 1f / HCNPerNaOHAq;                                                  // ~5.85899
        public const float NaCNPerNaOHAq = MolesNaOHPerKgSol * CyanideChemistryElements.MolarMassNaCN;        // ~0.30950
        public const float WaterOutPerNaOHAqHCN = (1f + HCNPerNaOHAq) - NaCNPerNaOHAq;                        // ~0.86117

        // Molecular furnace: CH4 + NH3 -> HCN + 3 H2 (exact mass balance)
        public const float NH3PerCH4 = NitrogenChemistryElements.MolarMassNH3 / CyanideChemistryElements.MolarMassCH4;
        public const float HCNPerCH4 = CyanideChemistryElements.MolarMassHCN / CyanideChemistryElements.MolarMassCH4;
        public const float H2PerCH4 = (3f * CyanideChemistryElements.MolarMassH2) / CyanideChemistryElements.MolarMassCH4;

        private const float NeutralizeHeatBoostK = 28f;
        private const float MinMassKg = 0.0005f;
        private const float TickIntervalSec = 1.0f;

        private static float accumDt;
        private static readonly int[] DX = { 0, 1, -1, 0 };
        private static readonly int[] DY = { 1, 0, 0, -1 };

        private static float shcNaOHAq = 3.60f;
        private static float shcHCN = 1.33f;
        private static bool shcReady;

        public static void Reset()
        {
            accumDt = 0f;
            shcReady = false;
        }

        private static void EnsureShc()
        {
            if (shcReady) return;
            Element naoh = ElementLoader.FindElementByHash(ChlorAlkaliElements.SodiumHydroxideSolutionHash);
            if (naoh != null) shcNaOHAq = naoh.specificHeatCapacity;
            Element hcn = ElementLoader.FindElementByHash(CyanideChemistryElements.HydrogenCyanideHash);
            if (hcn != null) shcHCN = hcn.specificHeatCapacity;
            shcReady = true;
        }

        public static void Tick(float dt)
        {
            if (dt <= 0f || !ChemistryTickLock.IsReady() || Game.Instance == null || Grid.CellCount <= 0) return;
            accumDt += dt;
            if (accumDt < TickIntervalSec) return;
            accumDt %= TickIntervalSec;

            if (!ChlorAlkaliElements.EnsureIndices() || !CyanideChemistryElements.EnsureIndices())
            {
                return;
            }
            EnsureShc();
            ChemistryTickLock.EnsureFrame();

            int width = Grid.WidthInCells;
            int height = Grid.HeightInCells;
            int cellCount = Grid.CellCount;
            ushort hcnIdx = CyanideChemistryElements.HydrogenCyanideIdx;
            ushort naohAqIdx = ChlorAlkaliElements.SodiumHydroxideSolutionIdx;

            bool prevSuppress = SimMessages_AddRemoveSubstance_SemiPermeableTile_Patch.SuppressRedirect;
            SimMessages_AddRemoveSubstance_SemiPermeableTile_Patch.SuppressRedirect = true;
            try
            {
            for (int cell = 0; cell < cellCount; cell++)
            {
                if (Grid.ElementIdx[cell] != hcnIdx) continue;
                if (ChemistryTickLock.IsCellLocked(cell) || ChemistryTickLock.HasPendingLiquid(cell)) continue;
                float hcnMass = Grid.Mass[cell];
                if (hcnMass <= MinMassKg) continue;
                float hcnTemp = Grid.Temperature[cell];

                int cx = cell % width;
                int cy = cell / width;
                for (int d = 0; d < 4; d++)
                {
                    int nx = cx + DX[d];
                    int ny = cy + DY[d];
                    if (nx < 0 || ny < 0 || nx >= width || ny >= height) continue;
                    int nCell = ny * width + nx;
                    if (Grid.ElementIdx[nCell] != naohAqIdx || SemiPermeableTileManager.IsSemiPermeableTile(nCell)) continue;
                    if (ChemistryTickLock.IsCellLocked(nCell) || ChemistryTickLock.HasPendingLiquid(nCell)) continue;

                    float naohMass = Grid.Mass[nCell];
                    if (naohMass <= MinMassKg) continue;
                    float naohTemp = Grid.Temperature[nCell];

                    float maxHcn = naohMass * HCNPerNaOHAq;
                    float usedHcn = Mathf.Min(hcnMass, maxHcn);
                    float usedNaoh = usedHcn * NaOHAqPerHCN;
                    if (usedHcn <= MinMassKg || usedNaoh <= MinMassKg) continue;

                    float outTemp = SulfurChemistryReactions.CalculateMixedTemperature(usedNaoh, shcNaOHAq, naohTemp, usedHcn, shcHCN, hcnTemp) + NeutralizeHeatBoostK;
                    float remHcn = hcnMass - usedHcn;
                    float remNaoh = naohMass - usedNaoh;
                    float nacnMass = usedNaoh * NaCNPerNaOHAq;
                    float waterMass = usedNaoh * WaterOutPerNaOHAqHCN;

                    if (remHcn > MinMassKg)
                    {
                        SimMessages.ReplaceElement(cell, CyanideChemistryElements.HydrogenCyanideHash, CellEventLogger.Instance.ReceiveElementChanged, remHcn, hcnTemp, byte.MaxValue, 0);
                    }
                    else
                    {
                        SimMessages.ReplaceElement(cell, SimHashes.Vacuum, CellEventLogger.Instance.ReceiveElementChanged, 0f, hcnTemp, byte.MaxValue, 0);
                    }

                    if (remNaoh > MinMassKg)
                    {
                        SimMessages.ReplaceElement(nCell, ChlorAlkaliElements.SodiumHydroxideSolutionHash, CellEventLogger.Instance.ReceiveElementChanged, remNaoh, naohTemp, byte.MaxValue, 0);
                        SimMessages.AddRemoveSubstance(nCell, SimHashes.Water, CellEventLogger.Instance.ExhaustSimUpdate, waterMass, outTemp, byte.MaxValue, 0);
                    }
                    else
                    {
                        SimMessages.ReplaceElement(nCell, SimHashes.Water, CellEventLogger.Instance.ReceiveElementChanged, waterMass, outTemp, byte.MaxValue, 0);
                    }

                    Element nacnElem = ElementLoader.FindElementByHash(CyanideChemistryElements.SodiumCyanideHash);
                    if (nacnElem != null && nacnElem.substance != null && nacnMass > MinMassKg)
                    {
                        nacnElem.substance.SpawnResource(Grid.CellToPosCCC(nCell, Grid.SceneLayer.Ore), nacnMass, outTemp, byte.MaxValue, 0);
                    }

                    ChemistryTickLock.LockCell(cell);
                    ChemistryTickLock.LockCell(nCell);
                    break;
                }
            }
            }
            finally
            {
                SimMessages_AddRemoveSubstance_SemiPermeableTile_Patch.SuppressRedirect = prevSuppress;
            }
        }
    }

    [HarmonyPatch(typeof(Game), "SimEveryTick")]
    public static class Game_SimEveryTick_CyanideChem_Patch
    {
        public static void Postfix(float dt)
        {
            CyanideChemistryReactions.Tick(dt);
        }
    }
}
