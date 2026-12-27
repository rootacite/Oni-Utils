using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using Database;
using HarmonyLib;
using Klei.AI;
using UnityEngine;

namespace OniUtils
{
    /// <summary>
    /// Enhances the vanilla Disease Overlay (F9) so that any cell containing germs on ANY object
    /// (grid gas/liquid/solid, loose debris/pickupables, tiles/buildings, conduit/rail contents,
    /// plants, critters, or duplicants) is tinted with the dominant germ's color.
    /// Opacity scales logarithmically with germ count with a clearly visible minimum floor.
    /// </summary>
    internal static class DiseaseOverlayEnhanced
    {
        private const float RefreshIntervalSeconds = 0.25f;
        private const float MinVisibleAlpha = 0.30f; // Clearly visible even at 1 germ
        private const float MaxVisibleAlpha = 0.96f; // Strong tint at 1,000,000+ germs
        private const float MaxLogCount = 6f;        // log10(1,000,000)

        private const ulong EmptyPacked = (ulong)byte.MaxValue << 32;

        // Filter layer IDs shown as checkboxes in the native Disease Overlay legend panel.
        public const string FilterGas = "ONIUTILS_GERM_GAS";
        public const string FilterLiquid = "ONIUTILS_GERM_LIQUID";
        public const string FilterSolidTile = "ONIUTILS_GERM_SOLIDTILE";
        public const string FilterBuildings = "ONIUTILS_GERM_BUILDINGS";
        public const string FilterDebris = "ONIUTILS_GERM_DEBRIS";
        public const string FilterCreaturesAndPlants = "ONIUTILS_GERM_BIO";
        // Conduit filters reuse vanilla FILTERLAYERS keys so native legend localization & pipeline visuals stay aligned.
        public static readonly string FilterLiquidPipes = ToolParameterMenu.FILTERLAYERS.LIQUIDCONDUIT;
        public static readonly string FilterGasPipes = ToolParameterMenu.FILTERLAYERS.GASCONDUIT;
        public static readonly string FilterSolidPipes = ToolParameterMenu.FILTERLAYERS.SOLIDCONDUIT;

        // Active filter flags (default: everything ON except pipes/rails).
        private static bool showGas = true;
        private static bool showLiquid = true;
        private static bool showSolidTile = true;
        private static bool showBuildings = true;
        private static bool showDebris = true;
        private static bool showBio = true;
        private static bool showLiquidPipes = false;
        private static bool showGasPipes = false;
        private static bool showSolidPipes = false;

        public static void RegisterFilterStrings()
        {
            RegisterFilterString(FilterGas, "气体", "显示空气与气体格中的病菌。");
            RegisterFilterString(FilterLiquid, "液体", "显示液体格中的病菌。");
            RegisterFilterString(FilterSolidTile, "自然方块", "显示天然固体方块中的病菌。");
            RegisterFilterString(FilterBuildings, "建筑与砖块", "显示已建成砖块、门、机器与背景墙表面的病菌。");
            RegisterFilterString(FilterDebris, "物品碎片", "显示地面碎片、食物、尸体、储物箱与手持物品上的病菌。");
            RegisterFilterString(FilterCreaturesAndPlants, "植物与生物", "显示植物、作物、小动物与复制人身上的病菌。");
        }

        private static void RegisterFilterString(string key, string name, string tooltip)
        {
            Strings.Add($"STRINGS.UI.TOOLS.FILTERLAYERS.{key}.NAME", name);
            Strings.Add($"STRINGS.UI.TOOLS.FILTERLAYERS.{key}.TOOLTIP", tooltip);
        }

        public static ToolParameterMenu.ToggleData[] BuildFilterToggles()
        {
            return new ToolParameterMenu.ToggleData[]
            {
                new ToolParameterMenu.ToggleData(FilterGas, showGas ? ToolParameterMenu.ToggleState.On : ToolParameterMenu.ToggleState.Off, isToggleInclusive: true),
                new ToolParameterMenu.ToggleData(FilterLiquid, showLiquid ? ToolParameterMenu.ToggleState.On : ToolParameterMenu.ToggleState.Off, isToggleInclusive: true),
                new ToolParameterMenu.ToggleData(FilterSolidTile, showSolidTile ? ToolParameterMenu.ToggleState.On : ToolParameterMenu.ToggleState.Off, isToggleInclusive: true),
                new ToolParameterMenu.ToggleData(FilterBuildings, showBuildings ? ToolParameterMenu.ToggleState.On : ToolParameterMenu.ToggleState.Off, isToggleInclusive: true),
                new ToolParameterMenu.ToggleData(FilterDebris, showDebris ? ToolParameterMenu.ToggleState.On : ToolParameterMenu.ToggleState.Off, isToggleInclusive: true),
                new ToolParameterMenu.ToggleData(FilterCreaturesAndPlants, showBio ? ToolParameterMenu.ToggleState.On : ToolParameterMenu.ToggleState.Off, isToggleInclusive: true),
                new ToolParameterMenu.ToggleData(FilterLiquidPipes, showLiquidPipes ? ToolParameterMenu.ToggleState.On : ToolParameterMenu.ToggleState.Off, isToggleInclusive: true),
                new ToolParameterMenu.ToggleData(FilterGasPipes, showGasPipes ? ToolParameterMenu.ToggleState.On : ToolParameterMenu.ToggleState.Off, isToggleInclusive: true),
                new ToolParameterMenu.ToggleData(FilterSolidPipes, showSolidPipes ? ToolParameterMenu.ToggleState.On : ToolParameterMenu.ToggleState.Off, isToggleInclusive: true),
            };
        }

        public static void ApplyFilters(ToolParameterMenu.ToggleData[] toggles)
        {
            if (toggles == null)
            {
                return;
            }

            showGas = IsFilterOn(toggles, FilterGas, showGas);
            showLiquid = IsFilterOn(toggles, FilterLiquid, showLiquid);
            showSolidTile = IsFilterOn(toggles, FilterSolidTile, showSolidTile);
            showBuildings = IsFilterOn(toggles, FilterBuildings, showBuildings);
            showDebris = IsFilterOn(toggles, FilterDebris, showDebris);
            showBio = IsFilterOn(toggles, FilterCreaturesAndPlants, showBio);
            showLiquidPipes = IsFilterOn(toggles, FilterLiquidPipes, showLiquidPipes);
            showGasPipes = IsFilterOn(toggles, FilterGasPipes, showGasPipes);
            showSolidPipes = IsFilterOn(toggles, FilterSolidPipes, showSolidPipes);

            if (Game.Instance != null)
            {
                Game.Instance.showLiquidConduitDisease = showLiquidPipes;
                Game.Instance.showGasConduitDisease = showGasPipes;
            }

            ForceRefresh();
        }

        private static bool IsFilterOn(ToolParameterMenu.ToggleData[] toggles, string name, bool fallback)
        {
            for (int i = 0; i < toggles.Length; i++)
            {
                if (toggles[i] != null && toggles[i].name == name)
                {
                    return toggles[i].IsOn;
                }
            }
            return fallback;
        }

        // Double-buffered packed (idx << 32 | count) array for lock-free reads from SimDebugView worker threads.
        private static ulong[] displayBuffer;
        private static ulong[] writeBuffer;
        private static Color[] cachedDiseaseColours;
        private static float nextRefreshTime;

        // Reusable conflict map for the rare cells containing more than one distinct disease type.
        private static readonly Dictionary<int, Dictionary<byte, long>> ConflictBuckets =
            new Dictionary<int, Dictionary<byte, long>>();
        private static readonly HashSet<int> SeenInstanceIds = new HashSet<int>();

        private static readonly AccessTools.FieldRef<ConduitFlow.SOAInfo, List<int>> ConduitCellsRef =
            AccessTools.FieldRefAccess<ConduitFlow.SOAInfo, List<int>>("cells");
        private static readonly Action<SimDebugView, Texture> VanillaSetDisease = CreateVanillaSetDiseaseDelegate();

        private static Action<SimDebugView, Texture> CreateVanillaSetDiseaseDelegate()
        {
            MethodInfo method = AccessTools.Method(typeof(SimDebugView), "SetDisease");
            if (method == null)
            {
                return null;
            }
            return (Action<SimDebugView, Texture>)Delegate.CreateDelegate(
                typeof(Action<SimDebugView, Texture>),
                method);
        }

        public static void ForceRefresh()
        {
            RebuildOverlay();
            nextRefreshTime = Time.unscaledTime + RefreshIntervalSeconds;
        }

        public static void UpdateIfNeeded()
        {
            if (Time.unscaledTime >= nextRefreshTime)
            {
                RebuildOverlay();
                nextRefreshTime = Time.unscaledTime + RefreshIntervalSeconds;
            }
        }

        public static void ClearCache()
        {
            Interlocked.Exchange(ref displayBuffer, null);
            writeBuffer = null;
            cachedDiseaseColours = null;
            ConflictBuckets.Clear();
            SeenInstanceIds.Clear();
            nextRefreshTime = 0f;
        }

        public static void SetDiseasePoint(SimDebugView instance, Texture texture)
        {
            VanillaSetDisease?.Invoke(instance, texture);

            if (texture != null)
            {
                // Crisp per-cell tint so single contaminated debris/tile cells don't smear across clean neighbors.
                texture.filterMode = FilterMode.Point;
            }
        }

        public static Color GetCellColour(SimDebugView instance, int cell)
        {
            if (!Grid.IsValidCell(cell))
            {
                return new Color(0f, 0f, 0f, 0f);
            }

            if (PropertyTextures.IsFogOfWarEnabled && Grid.Visible[cell] == 0)
            {
                return new Color(0f, 0f, 0f, 0f);
            }

            ulong[] buf = Volatile.Read(ref displayBuffer);
            if (buf == null || cell >= buf.Length)
            {
                return new Color(0f, 0f, 0f, 0f);
            }

            ulong packed = buf[cell];
            byte diseaseIdx = (byte)((packed >> 32) & 0xFF);
            int count = (int)(packed & 0xFFFFFFFFUL);
            if (diseaseIdx == byte.MaxValue || count <= 0)
            {
                return new Color(0f, 0f, 0f, 0f);
            }

            Color[] colours = Volatile.Read(ref cachedDiseaseColours);
            if (colours == null || diseaseIdx >= colours.Length)
            {
                return new Color(0f, 0f, 0f, 0f);
            }

            Color result = colours[diseaseIdx];
            float t = Mathf.Clamp01(Mathf.Log10(count) / MaxLogCount);
            result.a = Mathf.Lerp(MinVisibleAlpha, MaxVisibleAlpha, t);
            return result;
        }

        private static void RebuildOverlay()
        {
            if (Grid.CellCount <= 0 || ClusterManager.Instance == null || Game.Instance == null)
            {
                return;
            }

            RefreshDiseaseColourCache();

            WorldContainer activeWorld = ClusterManager.Instance.activeWorld;
            if (activeWorld == null)
            {
                return;
            }

            int activeWorldId = activeWorld.id;
            int cellCount = Grid.CellCount;

            if (writeBuffer == null || writeBuffer.Length != cellCount)
            {
                writeBuffer = new ulong[cellCount];
            }

            for (int i = 0; i < cellCount; i++)
            {
                writeBuffer[i] = EmptyPacked;
            }

            ConflictBuckets.Clear();
            SeenInstanceIds.Clear();

            // 1. Grid elements (gas / liquid / natural solid tiles) + plant layer within active world bounds.
            if (showGas || showLiquid || showSolidTile || showBio)
            {
                ScanGridAndPlants(activeWorld, activeWorldId);
            }

            // 2. Solid conduit (shipping rail) contents — always collect instance IDs so disabled rail items
            //    don't leak back in via the Pickupables scan when Debris is enabled.
            if (showSolidPipes || showDebris)
            {
                ScanSolidConduitFlow(activeWorldId, showSolidPipes);
            }

            // 3. Liquid & gas conduit contents.
            if (showLiquidPipes)
            {
                ScanFluidConduitFlow(Game.Instance.liquidConduitFlow, activeWorldId);
            }
            if (showGasPipes)
            {
                ScanFluidConduitFlow(Game.Instance.gasConduitFlow, activeWorldId);
            }

            // 4. All completed buildings (tiles, doors, machines, storage bins, wires, bridges, backwalls).
            if (showBuildings)
            {
                ScanBuildings(activeWorldId);
            }

            // 5. Loose debris, food, corpses, critters, stored items, carried items.
            if (showDebris)
            {
                ScanPickupables(activeWorldId);
            }

            // 6. Living duplicants, bionic duplicants, critters, robots.
            if (showBio)
            {
                ScanBrains(activeWorldId);
            }

            // 7. Cultivated crops (in case any aren't in ObjectLayer.Plants lookup at PosToCell).
            if (showBio)
            {
                ScanCrops(activeWorldId);
            }

            ResolveConflicts();

            ulong[] previous = Interlocked.Exchange(ref displayBuffer, writeBuffer);
            writeBuffer = previous;
        }

        private static void RefreshDiseaseColourCache()
        {
            if (Db.Get() == null || Db.Get().Diseases == null || GlobalAssets.Instance == null || GlobalAssets.Instance.colorSet == null)
            {
                return;
            }

            Diseases diseases = Db.Get().Diseases;
            int count = diseases.Count;
            Color[] current = Volatile.Read(ref cachedDiseaseColours);
            if (current == null || current.Length != count)
            {
                current = new Color[count];
            }

            ColorSet colorSet = GlobalAssets.Instance.colorSet;
            for (int i = 0; i < count; i++)
            {
                Color c = colorSet.GetColorByName(diseases[i].overlayColourName);
                c.a = 1f;
                current[i] = c;
            }

            Volatile.Write(ref cachedDiseaseColours, current);
        }

        private static void ScanGridAndPlants(WorldContainer activeWorld, int activeWorldId)
        {
            Vector2I offset = activeWorld.WorldOffset;
            Vector2I size = activeWorld.WorldSize;
            int minX = Mathf.Max(0, offset.x);
            int maxX = Mathf.Min(Grid.WidthInCells, offset.x + size.x);
            int minY = Mathf.Max(0, offset.y);
            int maxY = Mathf.Min(Grid.HeightInCells, offset.y + size.y);

            for (int y = minY; y < maxY; y++)
            {
                int rowStart = y * Grid.WidthInCells;
                for (int x = minX; x < maxX; x++)
                {
                    int cell = rowStart + x;
                    if (Grid.WorldIdx[cell] != activeWorldId)
                    {
                        continue;
                    }

                    byte idx = Grid.DiseaseIdx[cell];
                    int count = Grid.DiseaseCount[cell];
                    if (idx != byte.MaxValue && count > 0)
                    {
                        Element el = Grid.Element[cell];
                        if (el != null)
                        {
                            bool match = (el.IsGas && showGas)
                                || (el.IsLiquid && showLiquid)
                                || (el.IsSolid && showSolidTile);
                            if (match)
                            {
                                Accumulate(cell, idx, count);
                            }
                        }
                    }

                    if (showBio)
                    {
                        GameObject plantObj = Grid.Objects[cell, (int)ObjectLayer.Plants];
                        if (plantObj != null)
                        {
                            PrimaryElement pe = plantObj.GetComponent<PrimaryElement>();
                            if (pe != null && pe.DiseaseIdx != byte.MaxValue && pe.DiseaseCount > 0)
                            {
                                if (SeenInstanceIds.Add(plantObj.GetInstanceID()))
                                {
                                    Accumulate(cell, pe.DiseaseIdx, pe.DiseaseCount);
                                }
                            }
                        }
                    }
                }
            }
        }

        private static void ScanSolidConduitFlow(int activeWorldId, bool accumulate)
        {
            SolidConduitFlow flow = Game.Instance.solidConduitFlow;
            if (flow == null)
            {
                return;
            }

            SolidConduitFlow.SOAInfo soaInfo = flow.GetSOAInfo();
            if (soaInfo == null || soaInfo.Cells == null)
            {
                return;
            }

            List<int> cells = soaInfo.Cells;
            for (int i = 0; i < cells.Count; i++)
            {
                int cell = cells[i];
                if (!Grid.IsValidCell(cell) || Grid.WorldIdx[cell] != activeWorldId)
                {
                    continue;
                }

                SolidConduitFlow.ConduitContents contents = flow.GetContents(cell);
                if (!contents.pickupableHandle.IsValid())
                {
                    continue;
                }

                Pickupable p = flow.GetPickupable(contents.pickupableHandle);
                if (p == null)
                {
                    continue;
                }

                PrimaryElement pe = p.PrimaryElement;
                if (pe == null || pe.DiseaseIdx == byte.MaxValue || pe.DiseaseCount <= 0)
                {
                    continue;
                }

                if (SeenInstanceIds.Add(p.gameObject.GetInstanceID()) && accumulate)
                {
                    Accumulate(cell, pe.DiseaseIdx, pe.DiseaseCount);
                }
            }
        }

        private static void ScanFluidConduitFlow(ConduitFlow flow, int activeWorldId)
        {
            if (flow == null || flow.soaInfo == null || ConduitCellsRef == null)
            {
                return;
            }

            List<int> cells = ConduitCellsRef(flow.soaInfo);
            if (cells == null)
            {
                return;
            }
            for (int i = 0; i < cells.Count; i++)
            {
                int cell = cells[i];
                if (!Grid.IsValidCell(cell) || Grid.WorldIdx[cell] != activeWorldId)
                {
                    continue;
                }

                ConduitFlow.ConduitContents contents = flow.GetContents(cell);
                if (contents.diseaseIdx != byte.MaxValue && contents.diseaseCount > 0)
                {
                    Accumulate(cell, contents.diseaseIdx, contents.diseaseCount);
                }
            }
        }

        private static void ScanBuildings(int activeWorldId)
        {
            var buildings = Components.BuildingCompletes.Items;
            for (int i = 0; i < buildings.Count; i++)
            {
                BuildingComplete building = buildings[i];
                if (building == null || building.gameObject == null)
                {
                    continue;
                }

                PrimaryElement pe = building.primaryElement;
                if (pe == null || pe.DiseaseIdx == byte.MaxValue || pe.DiseaseCount <= 0)
                {
                    continue;
                }

                if (building.gameObject.GetMyWorldId() != activeWorldId)
                {
                    continue;
                }

                int[] placementCells = building.PlacementCells;
                if (placementCells != null && placementCells.Length > 0)
                {
                    for (int c = 0; c < placementCells.Length; c++)
                    {
                        int cell = placementCells[c];
                        if (Grid.IsValidCell(cell) && Grid.WorldIdx[cell] == activeWorldId)
                        {
                            Accumulate(cell, pe.DiseaseIdx, pe.DiseaseCount);
                        }
                    }
                }
                else
                {
                    int cell = Grid.PosToCell(building.transform.GetPosition());
                    if (Grid.IsValidCell(cell) && Grid.WorldIdx[cell] == activeWorldId)
                    {
                        Accumulate(cell, pe.DiseaseIdx, pe.DiseaseCount);
                    }
                }
            }
        }

        private static void ScanPickupables(int activeWorldId)
        {
            var pickupables = Components.Pickupables.Items;
            for (int i = 0; i < pickupables.Count; i++)
            {
                Pickupable p = pickupables[i];
                if (p == null || p.gameObject == null)
                {
                    continue;
                }

                PrimaryElement pe = p.PrimaryElement;
                if (pe == null || pe.DiseaseIdx == byte.MaxValue || pe.DiseaseCount <= 0)
                {
                    continue;
                }

                if (!showBio && p.GetComponent<Brain>() != null)
                {
                    continue;
                }

                if (!SeenInstanceIds.Add(p.gameObject.GetInstanceID()))
                {
                    continue;
                }

                if (p.gameObject.GetMyWorldId() != activeWorldId)
                {
                    continue;
                }

                int cell = Grid.PosToCell(p.transform.GetPosition());
                if (Grid.IsValidCell(cell) && Grid.WorldIdx[cell] == activeWorldId)
                {
                    Accumulate(cell, pe.DiseaseIdx, pe.DiseaseCount);
                }
            }
        }

        private static void ScanBrains(int activeWorldId)
        {
            var brains = Components.Brains.Items;
            for (int i = 0; i < brains.Count; i++)
            {
                Brain brain = brains[i];
                if (brain == null || brain.gameObject == null)
                {
                    continue;
                }

                PrimaryElement pe = brain.GetComponent<PrimaryElement>();
                if (pe == null || pe.DiseaseIdx == byte.MaxValue || pe.DiseaseCount <= 0)
                {
                    continue;
                }

                if (!SeenInstanceIds.Add(brain.gameObject.GetInstanceID()))
                {
                    continue;
                }

                if (brain.gameObject.GetMyWorldId() != activeWorldId)
                {
                    continue;
                }

                int cell = Grid.PosToCell(brain.transform.GetPosition());
                if (Grid.IsValidCell(cell) && Grid.WorldIdx[cell] == activeWorldId)
                {
                    Accumulate(cell, pe.DiseaseIdx, pe.DiseaseCount);
                }
            }
        }

        private static void ScanCrops(int activeWorldId)
        {
            var crops = Components.Crops.Items;
            for (int i = 0; i < crops.Count; i++)
            {
                Crop crop = crops[i];
                if (crop == null || crop.gameObject == null)
                {
                    continue;
                }

                PrimaryElement pe = crop.GetComponent<PrimaryElement>();
                if (pe == null || pe.DiseaseIdx == byte.MaxValue || pe.DiseaseCount <= 0)
                {
                    continue;
                }

                if (!SeenInstanceIds.Add(crop.gameObject.GetInstanceID()))
                {
                    continue;
                }

                if (crop.gameObject.GetMyWorldId() != activeWorldId)
                {
                    continue;
                }

                int cell = Grid.PosToCell(crop.transform.GetPosition());
                if (Grid.IsValidCell(cell) && Grid.WorldIdx[cell] == activeWorldId)
                {
                    Accumulate(cell, pe.DiseaseIdx, pe.DiseaseCount);
                }
            }
        }

        private static void Accumulate(int cell, byte diseaseIdx, int count)
        {
            if (diseaseIdx == byte.MaxValue || count <= 0 || cell < 0 || cell >= writeBuffer.Length)
            {
                return;
            }

            if (ConflictBuckets.TryGetValue(cell, out Dictionary<byte, long> bucket))
            {
                if (bucket.TryGetValue(diseaseIdx, out long existingSum))
                {
                    bucket[diseaseIdx] = existingSum + count;
                }
                else
                {
                    bucket[diseaseIdx] = count;
                }
                return;
            }

            ulong current = writeBuffer[cell];
            byte curIdx = (byte)((current >> 32) & 0xFF);
            int curCount = (int)(current & 0xFFFFFFFFUL);

            if (curIdx == byte.MaxValue || curCount <= 0)
            {
                writeBuffer[cell] = Pack(diseaseIdx, count);
                return;
            }

            if (curIdx == diseaseIdx)
            {
                long sum = (long)curCount + count;
                writeBuffer[cell] = Pack(diseaseIdx, sum > int.MaxValue ? int.MaxValue : (int)sum);
                return;
            }

            // Different disease type encountered in the same cell: spill to conflict bucket.
            var newBucket = new Dictionary<byte, long>(2)
            {
                [curIdx] = curCount,
                [diseaseIdx] = count
            };
            ConflictBuckets[cell] = newBucket;
        }

        private static void ResolveConflicts()
        {
            if (ConflictBuckets.Count == 0)
            {
                return;
            }

            foreach (var kv in ConflictBuckets)
            {
                int cell = kv.Key;
                byte bestIdx = byte.MaxValue;
                long bestCount = 0;

                foreach (var entry in kv.Value)
                {
                    if (entry.Value > bestCount)
                    {
                        bestIdx = entry.Key;
                        bestCount = entry.Value;
                    }
                }

                if (bestIdx != byte.MaxValue && bestCount > 0)
                {
                    int clamped = bestCount > int.MaxValue ? int.MaxValue : (int)bestCount;
                    writeBuffer[cell] = Pack(bestIdx, clamped);
                }
            }
        }

        private static ulong Pack(byte diseaseIdx, int count)
        {
            return ((ulong)diseaseIdx << 32) | (uint)count;
        }
    }

    [HarmonyPatch(typeof(SimDebugView), "OnPrefabInit")]
    internal static class SimDebugView_OnPrefabInit_DiseasePatch
    {
        private static void Postfix(
            Dictionary<HashedString, Func<SimDebugView, int, Color>> ___getColourFuncs,
            Dictionary<HashedString, Action<SimDebugView, Texture>> ___dataUpdateFuncs)
        {
            if (___getColourFuncs != null)
            {
                ___getColourFuncs[OverlayModes.Disease.ID] = DiseaseOverlayEnhanced.GetCellColour;
            }

            if (___dataUpdateFuncs != null)
            {
                ___dataUpdateFuncs[OverlayModes.Disease.ID] = DiseaseOverlayEnhanced.SetDiseasePoint;
            }
        }
    }

    [HarmonyPatch(typeof(OverlayModes.Disease), nameof(OverlayModes.Disease.CreateDefaultFilters))]
    internal static class OverlayModes_Disease_CreateDefaultFilters_Patch
    {
        private static void Postfix(ref ToolParameterMenu.ToggleData[] __result)
        {
            __result = DiseaseOverlayEnhanced.BuildFilterToggles();
        }
    }

    [HarmonyPatch(typeof(OverlayModes.Disease), nameof(OverlayModes.Disease.OnFiltersChanged))]
    internal static class OverlayModes_Disease_OnFiltersChanged_Patch
    {
        private static void Postfix(OverlayModes.Disease __instance)
        {
            if (__instance != null)
            {
                DiseaseOverlayEnhanced.ApplyFilters(__instance.legendFilters);
            }
        }
    }

    [HarmonyPatch(typeof(OverlayModes.Disease), nameof(OverlayModes.Disease.Enable))]
    internal static class OverlayModes_Disease_Enable_Patch
    {
        private static void Postfix()
        {
            DiseaseOverlayEnhanced.ForceRefresh();
        }
    }

    [HarmonyPatch(typeof(OverlayModes.Disease), nameof(OverlayModes.Disease.Update))]
    internal static class OverlayModes_Disease_Update_Patch
    {
        private static void Postfix()
        {
            DiseaseOverlayEnhanced.UpdateIfNeeded();
        }
    }
}
