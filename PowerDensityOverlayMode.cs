using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace OniUtils
{
    /// <summary>
    /// Computes spatial power dissipation density and renders it inside the vanilla F2 Power Overlay.
    /// </summary>
    public static class PowerDensityHeatmap
    {
        private const float HeatmapRadius = 6f;
        private const float RefreshIntervalSeconds = 0.35f;

        private static float[] cellWattsBuffer;
        private static float[] scratchBuffer;
        private static float nextRefreshTime;

        private static readonly Color BaseBackgroundColor = Color.black;
        private static readonly Color LowColor = new Color(0.08f, 0.35f, 0.85f, 1f);
        private static readonly Color MildColor = new Color(0.15f, 0.80f, 0.42f, 1f);
        private static readonly Color MediumColor = new Color(0.98f, 0.82f, 0.12f, 1f);
        private static readonly Color HighColor = new Color(1.00f, 0.42f, 0.08f, 1f);
        private static readonly Color ExtremeColor = new Color(1.00f, 0.08f, 0.12f, 1f);

        public static void ForceRefresh()
        {
            RebuildHeatmap();
            nextRefreshTime = Time.unscaledTime + RefreshIntervalSeconds;
        }

        public static void UpdateIfNeeded()
        {
            if (Time.unscaledTime >= nextRefreshTime)
            {
                RebuildHeatmap();
                nextRefreshTime = Time.unscaledTime + RefreshIntervalSeconds;
            }
        }

        public static void RebuildHeatmap()
        {
            if (Grid.CellCount <= 0)
            {
                return;
            }

            if (scratchBuffer == null || scratchBuffer.Length != Grid.CellCount)
            {
                scratchBuffer = new float[Grid.CellCount];
            }
            else
            {
                Array.Clear(scratchBuffer, 0, scratchBuffer.Length);
            }

            if (ClusterManager.Instance == null)
            {
                return;
            }

            int activeWorldId = ClusterManager.Instance.activeWorldId;
            int radiusInt = Mathf.CeilToInt(HeatmapRadius);

            var consumers = Components.EnergyConsumers.Items;
            for (int i = 0; i < consumers.Count; i++)
            {
                EnergyConsumer consumer = consumers[i];
                if (consumer == null || consumer.WattsUsed <= 0.01f)
                {
                    continue;
                }

                if (consumer.gameObject.GetMyWorldId() != activeWorldId)
                {
                    continue;
                }

                StampConsumerWatts(consumer.transform.position, consumer.WattsUsed, activeWorldId, radiusInt);
            }

            var batteries = Components.Batteries.Items;
            for (int i = 0; i < batteries.Count; i++)
            {
                Battery bat = batteries[i];
                if (bat == null || bat.powerTransformer == null || bat.WattsUsed <= 0.01f)
                {
                    continue;
                }

                if (bat.gameObject.GetMyWorldId() != activeWorldId)
                {
                    continue;
                }

                StampConsumerWatts(bat.transform.position, bat.WattsUsed, activeWorldId, radiusInt);
            }

            if (cellWattsBuffer == null || cellWattsBuffer.Length != scratchBuffer.Length)
            {
                cellWattsBuffer = new float[scratchBuffer.Length];
            }
            Array.Copy(scratchBuffer, cellWattsBuffer, scratchBuffer.Length);
        }

        private static void StampConsumerWatts(Vector3 worldPos, float watts, int activeWorldId, int radiusInt)
        {
            int centerCell = Grid.PosToCell(worldPos);
            if (!Grid.IsValidCell(centerCell))
            {
                return;
            }

            Grid.CellToXY(centerCell, out int cx, out int cy);
            for (int dy = -radiusInt; dy <= radiusInt; dy++)
            {
                int ny = cy + dy;
                if (ny < 0 || ny >= Grid.HeightInCells) continue;

                for (int dx = -radiusInt; dx <= radiusInt; dx++)
                {
                    int nx = cx + dx;
                    if (nx < 0 || nx >= Grid.WidthInCells) continue;

                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    if (dist > HeatmapRadius) continue;

                    int targetCell = Grid.XYToCell(nx, ny);
                    if (!Grid.IsValidCell(targetCell) || Grid.WorldIdx[targetCell] != activeWorldId)
                    {
                        continue;
                    }

                    float falloff = 1f - (dist / HeatmapRadius);
                    float weight = falloff * falloff;
                    scratchBuffer[targetCell] += watts * weight;
                }
            }
        }

        public static Color GetCellColour(SimDebugView instance, int cell)
        {
            if (!Grid.IsValidCell(cell))
            {
                return Color.black;
            }

            if (PropertyTextures.IsFogOfWarEnabled && Grid.Visible[cell] == 0)
            {
                return Color.black;
            }

            if (cellWattsBuffer == null || cell >= cellWattsBuffer.Length)
            {
                return BaseBackgroundColor;
            }

            float watts = cellWattsBuffer[cell];
            if (watts <= 1f)
            {
                return BaseBackgroundColor;
            }
            if (watts < 150f)
            {
                return Color.Lerp(BaseBackgroundColor, LowColor, watts / 150f);
            }
            if (watts < 450f)
            {
                return Color.Lerp(LowColor, MildColor, (watts - 150f) / 300f);
            }
            if (watts < 900f)
            {
                return Color.Lerp(MildColor, MediumColor, (watts - 450f) / 450f);
            }
            if (watts < 1500f)
            {
                return Color.Lerp(MediumColor, HighColor, (watts - 900f) / 600f);
            }
            return Color.Lerp(HighColor, ExtremeColor, Mathf.Clamp01((watts - 1500f) / 900f));
        }

        public static void ClearCache()
        {
            cellWattsBuffer = null;
            scratchBuffer = null;
        }
    }

    [HarmonyPatch(typeof(SimDebugView), "OnPrefabInit")]
    internal static class SimDebugView_OnPrefabInit_Patch
    {
        private static readonly MethodInfo SetDefaultBilinearMethod =
            AccessTools.Method(typeof(SimDebugView), "SetDefaultBilinear");

        private static void Postfix(
            Dictionary<HashedString, Func<SimDebugView, int, Color>> ___getColourFuncs,
            Dictionary<HashedString, Action<SimDebugView, Texture>> ___dataUpdateFuncs)
        {
            if (___getColourFuncs != null)
            {
                ___getColourFuncs[OverlayModes.Power.ID] = PowerDensityHeatmap.GetCellColour;
            }

            if (___dataUpdateFuncs != null && SetDefaultBilinearMethod != null)
            {
                var del = (Action<SimDebugView, Texture>)Delegate.CreateDelegate(
                    typeof(Action<SimDebugView, Texture>),
                    SetDefaultBilinearMethod);
                ___dataUpdateFuncs[OverlayModes.Power.ID] = del;
            }
        }
    }

    [HarmonyPatch(typeof(OverlayModes.Power), nameof(OverlayModes.Power.Enable))]
    internal static class OverlayModes_Power_Enable_Patch
    {
        private static void Postfix()
        {
            PowerDensityHeatmap.ForceRefresh();
        }
    }

    [HarmonyPatch(typeof(OverlayModes.Power), nameof(OverlayModes.Power.Update))]
    internal static class OverlayModes_Power_Update_Patch
    {
        private static void Postfix()
        {
            PowerDensityHeatmap.UpdateIfNeeded();
        }
    }
}
