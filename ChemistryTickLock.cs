using System;
using System.Collections.Generic;
using UnityEngine;

namespace OniUtils
{
    /// <summary>
    /// Shared per-frame lock and reservation ledger for sulfur chemistry, chlor-alkali reactions,
    /// submerged gas vents, Aerosol Scrubber gas sampling, and Sodium Sulfite oxidation.
    /// Prevents same-frame double-spending when SimMessages changes have not yet updated Grid arrays.
    /// </summary>
    public static class ChemistryTickLock
    {
        private static int lastFrame = -1;
        private static int stamp;
        private static int[] cellStamp;
        private static readonly Dictionary<int, float> pendingLiquidAdd = new Dictionary<int, float>();
        private static readonly Dictionary<int, float> pendingGasConsume = new Dictionary<int, float>();

        // Post-load grace period (game simulation seconds) so SemiPermeableTile markers and Grid finish settling
        // before any open-world chemical reactions run.
        public const float LoadGraceSeconds = 3.0f;
        private static float graceElapsed;

        public static bool IsReady()
        {
            return graceElapsed >= LoadGraceSeconds;
        }

        public static void AdvanceGrace(float dt)
        {
            if (dt > 0f && graceElapsed < LoadGraceSeconds)
            {
                graceElapsed += dt;
            }
        }

        public static void EnsureFrame()
        {
            int count = Grid.CellCount;
            if (count <= 0)
            {
                return;
            }

            if (cellStamp == null || cellStamp.Length != count)
            {
                cellStamp = new int[count];
                stamp = 0;
                lastFrame = -1;
            }

            int frame = Time.frameCount;
            if (frame != lastFrame)
            {
                lastFrame = frame;
                stamp++;
                if (stamp == int.MaxValue)
                {
                    Array.Clear(cellStamp, 0, cellStamp.Length);
                    stamp = 1;
                }
                pendingLiquidAdd.Clear();
                pendingGasConsume.Clear();
            }
        }

        public static void Reset()
        {
            lastFrame = -1;
            stamp = 0;
            cellStamp = null;
            pendingLiquidAdd.Clear();
            pendingGasConsume.Clear();
            graceElapsed = 0f;
        }

        public static bool IsCellLocked(int cell)
        {
            EnsureFrame();
            return cell < 0 || cellStamp == null || cell >= cellStamp.Length || cellStamp[cell] == stamp;
        }

        public static void LockCell(int cell)
        {
            EnsureFrame();
            if (cell >= 0 && cellStamp != null && cell < cellStamp.Length)
            {
                cellStamp[cell] = stamp;
            }
        }

        public static bool HasPendingLiquid(int cell)
        {
            EnsureFrame();
            return pendingLiquidAdd.ContainsKey(cell);
        }

        public static float GetPendingLiquidAdd(int cell)
        {
            EnsureFrame();
            return pendingLiquidAdd.TryGetValue(cell, out float v) ? v : 0f;
        }

        public static void RecordPendingLiquidAdd(int cell, float mass)
        {
            if (mass <= 0f)
            {
                return;
            }
            EnsureFrame();
            pendingLiquidAdd.TryGetValue(cell, out float cur);
            pendingLiquidAdd[cell] = cur + mass;
        }

        public static float GetAvailableGasMass(int cell)
        {
            EnsureFrame();
            if (!Grid.IsValidCell(cell) || IsCellLocked(cell))
            {
                return 0f;
            }
            float used = pendingGasConsume.TryGetValue(cell, out float v) ? v : 0f;
            return Mathf.Max(0f, Grid.Mass[cell] - used);
        }

        public static void ReserveGasConsume(int cell, float mass)
        {
            if (mass <= 0f)
            {
                return;
            }
            EnsureFrame();
            pendingGasConsume.TryGetValue(cell, out float cur);
            pendingGasConsume[cell] = cur + mass;
        }
    }

    [HarmonyLib.HarmonyPatch(typeof(Game), "SimEveryTick")]
    public static class Game_SimEveryTick_ChemistryGrace_Patch
    {
        public static void Prefix(float dt)
        {
            ChemistryTickLock.AdvanceGrace(dt);
        }
    }

    [HarmonyLib.HarmonyPatch(typeof(Game), "OnSpawn")]
    public static class Game_OnSpawn_ChemistryGrace_Patch
    {
        public static void Postfix()
        {
            ChemistryTickLock.Reset();
        }
    }
}
