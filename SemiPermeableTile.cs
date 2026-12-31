using System.Collections.Generic;
using HarmonyLib;
using TUNING;
using UnityEngine;

namespace OniUtils
{
    /// <summary>
    /// Semi-Permeable Tile ("半透砖"):
    ///   - Allows liquids to overlap and flow through freely (setLiquidImpermeable = false, doReplaceElement = false).
    ///   - Strictly blocks gases (setGasImpermeable = true) and prevents direct gas-liquid reactions on its liquid.
    ///   - Built from 50 kg Refined Metal + 50 kg Plastic under Base -> tiles.
    ///   - Buildings that spill liquids directly (Electrolyzer, Generators, Exhausts, ElementConverters)
    ///     preferentially deposit liquid into a semi-permeable tile directly beneath them.
    /// </summary>
    public static class SemiPermeableTileManager
    {
        private static readonly HashSet<int> tileCells = new HashSet<int>();
        private static readonly Dictionary<int, SemiPermeableTileMarker> markers = new Dictionary<int, SemiPermeableTileMarker>();

        public static bool IsSemiPermeableTile(int cell)
        {
            return tileCells.Count > 0 && tileCells.Contains(cell);
        }

        public static bool HasNearbySemiPermeableTile(int cell, int radius = 1)
        {
            if (tileCells.Count == 0 || !Grid.IsValidCell(cell)) return false;
            int w = Grid.WidthInCells;
            int h = Grid.HeightInCells;
            int cx = cell % w;
            int cy = cell / w;
            for (int dy = -radius; dy <= radius; dy++)
            {
                int ny = cy + dy;
                if (ny < 0 || ny >= h) continue;
                int row = ny * w;
                for (int dx = -radius; dx <= radius; dx++)
                {
                    int nx = cx + dx;
                    if (nx < 0 || nx >= w) continue;
                    if (tileCells.Contains(row + nx)) return true;
                }
            }
            return false;
        }

        public static string DescribeNearbySemiPermeableTiles(int cellA, int cellB, int radius = 1)
        {
            if (tileCells.Count == 0) return "none";
            HashSet<int> found = new HashSet<int>();
            int w = Grid.WidthInCells;
            int h = Grid.HeightInCells;
            void Scan(int c)
            {
                if (!Grid.IsValidCell(c)) return;
                int cx = c % w;
                int cy = c / w;
                for (int dy = -radius; dy <= radius; dy++)
                {
                    int ny = cy + dy;
                    if (ny < 0 || ny >= h) continue;
                    int row = ny * w;
                    for (int dx = -radius; dx <= radius; dx++)
                    {
                        int nx = cx + dx;
                        if (nx < 0 || nx >= w) continue;
                        int nc = row + nx;
                        if (tileCells.Contains(nc)) found.Add(nc);
                    }
                }
            }
            Scan(cellA);
            Scan(cellB);
            if (found.Count == 0) return "none";
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            foreach (int nc in found)
            {
                if (sb.Length > 0) sb.Append("; ");
                string elName = Grid.Element[nc] != null ? Grid.Element[nc].id.ToString() : "null";
                sb.Append($"({nc % w},{nc / w}):{elName}={Grid.Mass[nc]:F3}kg");
            }
            return sb.ToString();
        }

        public static void Register(int cell, SemiPermeableTileMarker marker = null)
        {
            if (Grid.IsValidCell(cell))
            {
                tileCells.Add(cell);
                if (marker != null) markers[cell] = marker;
                RefreshNeighborhood(cell);
            }
        }

        public static void Unregister(int cell)
        {
            tileCells.Remove(cell);
            markers.Remove(cell);
            RefreshNeighborhood(cell);
        }

        public static void RefreshNeighborhood(int centerCell)
        {
            if (!Grid.IsValidCell(centerCell)) return;
            int w = Grid.WidthInCells;
            int h = Grid.HeightInCells;
            int cx = centerCell % w;
            int cy = centerCell / w;
            for (int dy = -1; dy <= 1; dy++)
            {
                int ny = cy + dy;
                if (ny < 0 || ny >= h) continue;
                int row = ny * w;
                for (int dx = -1; dx <= 1; dx++)
                {
                    int nx = cx + dx;
                    if (nx < 0 || nx >= w) continue;
                    int nc = row + nx;
                    if (markers.TryGetValue(nc, out SemiPermeableTileMarker m) && m != null)
                    {
                        m.RefreshConnection();
                    }
                }
            }
        }

        public static int ComputeBlobMask(int cell)
        {
            if (!Grid.IsValidCell(cell)) return 0;
            int w = Grid.WidthInCells;
            int h = Grid.HeightInCells;
            int cx = cell % w;
            int cy = cell / w;
            bool Has(int dx, int dy)
            {
                int nx = cx + dx;
                int ny = cy + dy;
                return nx >= 0 && ny >= 0 && nx < w && ny < h && tileCells.Contains(ny * w + nx);
            }
            bool n = Has(0, 1);
            bool e = Has(1, 0);
            bool s = Has(0, -1);
            bool wl = Has(-1, 0);
            int mask = (n ? 1 : 0) | (e ? 2 : 0) | (s ? 4 : 0) | (wl ? 8 : 0);
            if (n && e && Has(1, 1)) mask |= 16;
            if (s && e && Has(1, -1)) mask |= 32;
            if (s && wl && Has(-1, -1)) mask |= 64;
            if (n && wl && Has(-1, 1)) mask |= 128;
            return mask;
        }

        public static void Reset()
        {
            tileCells.Clear();
            markers.Clear();
        }

        public static bool CanAcceptLiquid(int cell, SimHashes liquidHash)
        {
            if (!Grid.IsValidCell(cell)) return false;
            Element existing = Grid.Element[cell];
            if (existing == null) return true;
            if (existing.id == SimHashes.Vacuum || existing.IsGas) return true;
            return existing.IsLiquid && existing.id == liquidHash;
        }

        /// <summary>
        /// If a liquid is emitted directly above a semi-permeable tile that can accept it
        /// (vacuum, gas, or same liquid), redirects the emission into that tile cell.
        /// </summary>
        public static int RedirectLiquidEmitCell(int emitCell, SimHashes liquidHash)
        {
            if (tileCells.Count == 0 || !Grid.IsValidCell(emitCell))
            {
                return emitCell;
            }
            if (tileCells.Contains(emitCell) && CanAcceptLiquid(emitCell, liquidHash))
            {
                return emitCell;
            }
            int below = Grid.CellBelow(emitCell);
            if (tileCells.Contains(below) && CanAcceptLiquid(below, liquidHash))
            {
                return below;
            }
            return emitCell;
        }

        /// <summary>
        /// Multi-tile building helper (e.g. 2-wide Electrolyzer): checks cells directly below
        /// the building's footprint from left to right and returns the first compatible semi-permeable tile.
        /// </summary>
        public static int RedirectBuildingWideLiquidEmitCell(int baseCell, int width, SimHashes liquidHash)
        {
            if (tileCells.Count == 0 || !Grid.IsValidCell(baseCell))
            {
                return baseCell;
            }
            for (int dx = 0; dx < width; dx++)
            {
                int footCell = Grid.OffsetCell(baseCell, new CellOffset(dx, 0));
                int below = Grid.CellBelow(footCell);
                if (tileCells.Contains(below) && CanAcceptLiquid(below, liquidHash))
                {
                    return below;
                }
            }
            for (int dx = 0; dx < width; dx++)
            {
                int footCell = Grid.OffsetCell(baseCell, new CellOffset(dx, 0));
                if (tileCells.Contains(footCell) && CanAcceptLiquid(footCell, liquidHash))
                {
                    return footCell;
                }
            }
            return baseCell;
        }
    }

    public class SemiPermeableTileMarker : KMonoBehaviour
    {
        [MyCmpGet] private KBatchedAnimController animController = null;
        private int registeredCell = -1;

        protected override void OnSpawn()
        {
            base.OnSpawn();
            registeredCell = Grid.PosToCell(transform.GetPosition());
            SemiPermeableTileManager.Register(registeredCell, this);
        }

        protected override void OnCleanUp()
        {
            if (registeredCell >= 0)
            {
                SemiPermeableTileManager.Unregister(registeredCell);
                registeredCell = -1;
            }
            base.OnCleanUp();
        }

        public void RefreshConnection()
        {
            if (animController == null || registeredCell < 0) return;
            int mask = SemiPermeableTileManager.ComputeBlobMask(registeredCell);
            string clip = "blob_" + mask;
            if (animController.HasAnimation(clip))
            {
                animController.Play(clip, KAnim.PlayMode.Paused);
            }
        }
    }

    public class SemiPermeableTileConfig : IBuildingConfig
    {
        public const string ID = "OniUtils_SemiPermeableTile";

        public static void RegisterStrings()
        {
            string name = STRINGS.UI.FormatAsLink("半透砖", ID);
            string desc = "允许液体自由渗透并重叠于砖内，同时完全阻隔气体通行的复合薄膜砖块。";
            string effect = "内部液体不会与相邻气体发生直接化学反应。\n电解器及其他直接排出液体的建筑若建于半透砖上方，排出的液体将优先直接注入半透砖内部。";

            Strings.Add("STRINGS.BUILDINGS.PREFABS.ONIUTILS_SEMIPERMEABLETILE.NAME", name);
            Strings.Add("STRINGS.BUILDINGS.PREFABS.ONIUTILS_SEMIPERMEABLETILE.DESC", desc);
            Strings.Add("STRINGS.BUILDINGS.PREFABS.ONIUTILS_SEMIPERMEABLETILE.EFFECT", effect);
        }

        public override BuildingDef CreateBuildingDef()
        {
            BuildingDef def = BuildingTemplates.CreateBuildingDef(
                ID,
                width: 1,
                height: 1,
                anim: "oniutils_semipermeabletile_kanim",
                hitpoints: 100,
                construction_time: 30f,
                construction_mass: new[] { 50f, 50f },
                construction_materials: new[] { "RefinedMetal", "Plastic" },
                melting_point: 1600f,
                build_location_rule: BuildLocationRule.Tile,
                decor: DECOR.PENALTY.TIER0,
                noise: NOISE_POLLUTION.NONE);

            BuildingTemplates.CreateFoundationTileDef(def);
            def.Floodable = false;
            def.Entombable = false;
            def.Overheatable = false;
            def.UseStructureTemperature = false;
            def.AudioCategory = "Metal";
            def.AudioSize = "small";
            def.BaseTimeUntilRepair = -1f;
            def.SceneLayer = Grid.SceneLayer.TileMain;
            def.isKAnimTile = false;
            def.ConstructionOffsetFilter = BuildingDef.ConstructionOffsetFilter_OneDown;
            def.AddSearchTerms(STRINGS.SEARCH_TERMS.TILE);
            return def;
        }

        public override void ConfigureBuildingTemplate(GameObject go, Tag prefab_tag)
        {
            GeneratedBuildings.MakeBuildingAlwaysOperational(go);
            BuildingConfigManager.Instance.IgnoreDefaultKComponent(typeof(RequiresFoundation), prefab_tag);

            SimCellOccupier occ = go.AddOrGet<SimCellOccupier>();
            occ.doReplaceElement = false;
            occ.setGasImpermeable = true;
            occ.setLiquidImpermeable = false;
            occ.setTransparent = true;

            go.AddOrGet<TileTemperature>();
            go.AddOrGet<BuildingHP>().destroyOnDamaged = true;
            go.AddOrGet<SemiPermeableTileMarker>();
        }

        public override void DoPostConfigureComplete(GameObject go)
        {
            GeneratedBuildings.RemoveLoopingSounds(go);
            go.GetComponent<KPrefabID>().AddTag(GameTags.FloorTiles);
            go.AddComponent<SimTemperatureTransfer>();
            go.AddComponent<ZoneTile>();
        }
    }

    [HarmonyPatch(typeof(GeneratedBuildings), nameof(GeneratedBuildings.LoadGeneratedBuildings))]
    public static class GeneratedBuildings_LoadGeneratedBuildings_SemiPermeableTile_Patch
    {
        public static void Prefix()
        {
            SemiPermeableTileConfig.RegisterStrings();
            ModUtil.AddBuildingToPlanScreen("Base", SemiPermeableTileConfig.ID, "tiles", "MeshTile");
        }
    }

    [HarmonyPatch(typeof(Db), nameof(Db.Initialize))]
    public static class Db_Initialize_SemiPermeableTile_Patch
    {
        public static void Postfix()
        {
            Tech tech = Db.Get().Techs.TryGet("PressureManagement");
            if (tech != null && !tech.unlockedItemIDs.Contains(SemiPermeableTileConfig.ID))
            {
                tech.unlockedItemIDs.Add(SemiPermeableTileConfig.ID);
            }
        }
    }

    /// <summary>
    /// Redirects falling liquid droplets (Natural Gas / Petroleum Generators, Exhaust vents, etc.)
    /// directly into a compatible semi-permeable tile underneath the emission cell.
    /// </summary>
    [HarmonyPatch(typeof(FallingWater), nameof(FallingWater.AddParticle), new[]
    {
        typeof(int), typeof(ushort), typeof(float), typeof(float), typeof(byte), typeof(int),
        typeof(bool), typeof(bool), typeof(bool), typeof(bool)
    })]
    public static class FallingWater_AddParticle_SemiPermeableTile_Patch
    {
        public static bool Prefix(int cell, ushort elementIdx, float base_mass, float temperature, byte disease_idx, int base_disease_count)
        {
            if (SimMessages_AddRemoveSubstance_SemiPermeableTile_Patch.SuppressRedirect || base_mass <= 0f || elementIdx >= ElementLoader.elements.Count)
            {
                return true;
            }
            Element elem = ElementLoader.elements[elementIdx];
            if (elem == null || !elem.IsLiquid)
            {
                return true;
            }
            int target = SemiPermeableTileManager.RedirectLiquidEmitCell(cell, elem.id);
            if (target == cell)
            {
                return true;
            }

            bool prev = SimMessages_AddRemoveSubstance_SemiPermeableTile_Patch.SuppressRedirect;
            SimMessages_AddRemoveSubstance_SemiPermeableTile_Patch.SuppressRedirect = true;
            try
            {
                SimMessages.AddRemoveSubstance(target, elem.id, CellEventLogger.Instance.ExhaustSimUpdate, base_mass, temperature, disease_idx, base_disease_count);
            }
            finally
            {
                SimMessages_AddRemoveSubstance_SemiPermeableTile_Patch.SuppressRedirect = prev;
            }
            return false;
        }
    }

    /// <summary>
    /// Redirects direct world liquid emissions from building converters (storeOutput == false)
    /// and Exhaust.EmitLiquid into a semi-permeable tile directly underneath.
    /// </summary>
    [HarmonyPatch(typeof(SimMessages), nameof(SimMessages.AddRemoveSubstance), new[]
    {
        typeof(int), typeof(SimHashes), typeof(CellAddRemoveSubstanceEvent),
        typeof(float), typeof(float), typeof(byte), typeof(int), typeof(bool), typeof(int)
    })]
    public static class SimMessages_AddRemoveSubstance_SemiPermeableTile_Patch
    {
        public static bool SuppressRedirect;

        public static void Prefix(ref int gameCell, SimHashes new_element, CellAddRemoveSubstanceEvent ev, float mass)
        {
            if (SuppressRedirect || mass <= 0f || ev == null)
            {
                return;
            }
            // Match building emission events only (excludes world chemistry, phase transitions, etc.)
            if (ev != CellEventLogger.Instance.ExhaustSimUpdate && ev != CellEventLogger.Instance.OxygenModifierSimUpdate)
            {
                return;
            }
            Element elem = ElementLoader.FindElementByHash(new_element);
            if (elem == null || !elem.IsLiquid)
            {
                return;
            }
            gameCell = SemiPermeableTileManager.RedirectLiquidEmitCell(gameCell, new_element);
        }
    }
}
