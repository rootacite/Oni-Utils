using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace OniUtils
{
    public enum WireFamily
    {
        Unknown,
        Standard,
        HeavyWatt,
        Conductive,
        HeavyWattConductive,
        Insulated
    }

    public struct WireBridgeSpan
    {
        public WireUtilityNetworkLink Link;
        public int CellA;
        public int CellB;
        public WireFamily Family;
    }

    /// <summary>
    /// Result of a "directly connected" walk over the physical power-wire graph.
    /// Wires connect through each other, wire bridges / joint plates and circuit switches
    /// (regardless of switch state). Transformers are endpoints, never traversed.
    /// </summary>
    public sealed class WireNetworkResult
    {
        public readonly Dictionary<int, Wire> Wires = new Dictionary<int, Wire>();
        public readonly Dictionary<int, WireFamily> WireFamilies = new Dictionary<int, WireFamily>();
        public readonly List<WireBridgeSpan> Bridges = new List<WireBridgeSpan>();
        public readonly List<CircuitSwitch> Switches = new List<CircuitSwitch>();
        public readonly Dictionary<WireFamily, int> WireCountsByFamily = new Dictionary<WireFamily, int>();
        public readonly Dictionary<WireFamily, int> BridgeCountsByFamily = new Dictionary<WireFamily, int>();
        public readonly List<WireFamily> DistinctFamilies = new List<WireFamily>();
        public WireFamily SeedFamily = WireFamily.Unknown;
        public WireFamily WeakestFamily = WireFamily.Unknown;
        public WireFamily DominantFamily = WireFamily.Unknown;
        public bool HasMixedFamilies => DistinctFamilies.Count > 1;

        public void Clear()
        {
            Wires.Clear();
            WireFamilies.Clear();
            Bridges.Clear();
            Switches.Clear();
            WireCountsByFamily.Clear();
            BridgeCountsByFamily.Clear();
            DistinctFamilies.Clear();
            SeedFamily = WireFamily.Unknown;
            WeakestFamily = WireFamily.Unknown;
            DominantFamily = WireFamily.Unknown;
        }

        public int GetWireCount(WireFamily family)
        {
            return WireCountsByFamily.TryGetValue(family, out int count) ? count : 0;
        }

        public int GetBridgeCount(WireFamily family)
        {
            return BridgeCountsByFamily.TryGetValue(family, out int count) ? count : 0;
        }

        public int GetFamilyTotalCount(WireFamily family)
        {
            return GetWireCount(family) + GetBridgeCount(family);
        }

        public static int GetFamilyWattageOrder(WireFamily family)
        {
            switch (family)
            {
                case WireFamily.Standard: return 1000;
                case WireFamily.Conductive: return 2000;
                case WireFamily.Insulated: return 4000;
                case WireFamily.HeavyWatt: return 20000;
                case WireFamily.HeavyWattConductive: return 50000;
                default: return 0;
            }
        }

        public static string GetFamilyWattageText(WireFamily family)
        {
            switch (family)
            {
                case WireFamily.Standard: return "1kW";
                case WireFamily.Conductive: return "2kW";
                case WireFamily.Insulated: return "4kW";
                case WireFamily.HeavyWatt: return "20kW";
                case WireFamily.HeavyWattConductive: return "50kW";
                default: return string.Empty;
            }
        }

        public void ComputeFamilyStats()
        {
            WireCountsByFamily.Clear();
            BridgeCountsByFamily.Clear();
            DistinctFamilies.Clear();
            WeakestFamily = WireFamily.Unknown;
            DominantFamily = WireFamily.Unknown;

            foreach (WireFamily f in WireFamilies.Values)
            {
                WireCountsByFamily[f] = GetWireCount(f) + 1;
            }
            for (int i = 0; i < Bridges.Count; i++)
            {
                WireFamily f = Bridges[i].Family;
                BridgeCountsByFamily[f] = GetBridgeCount(f) + 1;
            }

            foreach (WireFamily f in WireCountsByFamily.Keys)
            {
                if (GetFamilyTotalCount(f) > 0 && !DistinctFamilies.Contains(f))
                {
                    DistinctFamilies.Add(f);
                }
            }
            foreach (WireFamily f in BridgeCountsByFamily.Keys)
            {
                if (GetFamilyTotalCount(f) > 0 && !DistinctFamilies.Contains(f))
                {
                    DistinctFamilies.Add(f);
                }
            }

            DistinctFamilies.Sort((a, b) =>
            {
                int cmp = GetFamilyWattageOrder(a).CompareTo(GetFamilyWattageOrder(b));
                return cmp != 0 ? cmp : ((int)a).CompareTo((int)b);
            });

            if (DistinctFamilies.Count > 0)
            {
                WireFamily weakest = DistinctFamilies[0];
                for (int i = 0; i < DistinctFamilies.Count; i++)
                {
                    if (DistinctFamilies[i] != WireFamily.Unknown)
                    {
                        weakest = DistinctFamilies[i];
                        break;
                    }
                }
                WeakestFamily = weakest;

                WireFamily dominant = DistinctFamilies[0];
                int bestCount = GetFamilyTotalCount(dominant);
                int bestWatt = GetFamilyWattageOrder(dominant);
                for (int i = 1; i < DistinctFamilies.Count; i++)
                {
                    WireFamily f = DistinctFamilies[i];
                    int cnt = GetFamilyTotalCount(f);
                    int watt = GetFamilyWattageOrder(f);
                    if (cnt > bestCount || (cnt == bestCount && watt > bestWatt))
                    {
                        dominant = f;
                        bestCount = cnt;
                        bestWatt = watt;
                    }
                }
                DominantFamily = dominant;
            }
        }

        public void CollectMixedOutlierPositions(List<Vector3> outPositions)
        {
            outPositions.Clear();
            if (!HasMixedFamilies) return;

            foreach (KeyValuePair<int, Wire> kv in Wires)
            {
                if (kv.Value == null) continue;
                WireFamily fam = WireFamilies.TryGetValue(kv.Key, out WireFamily f) ? f : WireFamily.Unknown;
                if (fam != DominantFamily)
                {
                    outPositions.Add(Grid.CellToPosCCC(kv.Key, Grid.SceneLayer.Wires));
                }
            }

            for (int i = 0; i < Bridges.Count; i++)
            {
                WireBridgeSpan span = Bridges[i];
                if (span.Link == null || span.Family == DominantFamily) continue;
                if (Grid.IsValidCell(span.CellA) && Grid.IsValidCell(span.CellB))
                {
                    Vector3 pa = Grid.CellToPosCCC(span.CellA, Grid.SceneLayer.Wires);
                    Vector3 pb = Grid.CellToPosCCC(span.CellB, Grid.SceneLayer.Wires);
                    outPositions.Add((pa + pb) * 0.5f);
                }
                else
                {
                    outPositions.Add(span.Link.transform.position);
                }
            }
        }

        public int PartCount => Wires.Count + Bridges.Count + Switches.Count;

        public List<GameObject> SnapshotParts()
        {
            var list = new List<GameObject>(PartCount);
            foreach (Wire w in Wires.Values)
            {
                if (w != null) list.Add(w.gameObject);
            }
            for (int i = 0; i < Bridges.Count; i++)
            {
                if (Bridges[i].Link != null) list.Add(Bridges[i].Link.gameObject);
            }
            for (int i = 0; i < Switches.Count; i++)
            {
                if (Switches[i] != null) list.Add(Switches[i].gameObject);
            }
            return list;
        }
    }

    public static class WireNetworkGraph
    {
        private static readonly Dictionary<int, List<WireUtilityNetworkLink>> linkIndex = new Dictionary<int, List<WireUtilityNetworkLink>>();
        private static readonly Dictionary<string, List<Tag>> prefabValidMaterials = new Dictionary<string, List<Tag>>();
        private static bool linkIndexDirty = true;
        private static readonly Queue<int> queue = new Queue<int>();
        private static readonly HashSet<int> seenLinks = new HashSet<int>();
        private static readonly HashSet<int> seenSwitches = new HashSet<int>();

        public static void MarkDirty()
        {
            linkIndexDirty = true;
        }

        public static void Reset()
        {
            linkIndex.Clear();
            prefabValidMaterials.Clear();
            linkIndexDirty = true;
            WireInPlaceUpgradeManager.Reset();
        }

        public static bool TryGetWireRole(GameObject go, out bool isBridge)
        {
            isBridge = false;
            if (go == null) return false;
            if (go.GetComponent<Wire>() != null) return true;
            if (go.GetComponent<WireUtilityNetworkLink>() != null)
            {
                isBridge = true;
                return true;
            }
            return false;
        }

        public static WireFamily GetFamily(GameObject go)
        {
            if (go == null) return WireFamily.Unknown;
            KPrefabID kpid = go.GetComponent<KPrefabID>();
            string id = kpid != null ? kpid.PrefabTag.Name : string.Empty;
            switch (id)
            {
                case "Wire":
                case "WireBridge":
                    return WireFamily.Standard;
                case "HighWattageWire":
                case "WireBridgeHighWattage":
                    return WireFamily.HeavyWatt;
                case "WireRefined":
                case "WireRefinedBridge":
                    return WireFamily.Conductive;
                case "WireRefinedHighWattage":
                case "WireRefinedBridgeHighWattage":
                    return WireFamily.HeavyWattConductive;
                case "WireRubber":
                case "WireRubberBridge":
                    return WireFamily.Insulated;
            }

            // Modded wires: fall back to wattage rating.
            Wire.WattageRating rating = Wire.WattageRating.Max1000;
            Wire wire = go.GetComponent<Wire>();
            if (wire != null) rating = wire.MaxWattageRating;
            else
            {
                WireUtilityNetworkLink link = go.GetComponent<WireUtilityNetworkLink>();
                if (link == null) return WireFamily.Unknown;
                rating = link.maxWattageRating;
            }
            switch (rating)
            {
                case Wire.WattageRating.Max500:
                case Wire.WattageRating.Max1000:
                    return WireFamily.Standard;
                case Wire.WattageRating.Max2000:
                case Wire.WattageRating.Max4000:
                    return WireFamily.Conductive;
                case Wire.WattageRating.Max20000:
                    return WireFamily.HeavyWatt;
                case Wire.WattageRating.Max50000:
                    return WireFamily.HeavyWattConductive;
                default:
                    return WireFamily.Unknown;
            }
        }

        public static bool IsWirePart(GameObject go)
        {
            if (go == null) return false;
            if (go.GetComponent<Wire>() != null) return true;
            WireUtilityNetworkLink link = go.GetComponent<WireUtilityNetworkLink>();
            if (link != null && !link.visualizeOnly) return true;
            CircuitSwitch sw = go.GetComponent<CircuitSwitch>();
            return sw != null && sw.objectLayer == ObjectLayer.Wire;
        }

        public static bool TryGetValidMaterials(BuildingDef def, out Tag primaryCategory, out List<Tag> materials)
        {
            primaryCategory = Tag.Invalid;
            materials = null;
            if (def == null) return false;
            Recipe recipe = def.CraftRecipe;
            if (recipe == null || recipe.Ingredients == null || recipe.Ingredients.Count == 0) return false;
            primaryCategory = recipe.Ingredients[0].tag;
            string key = def.PrefabID;
            if (!prefabValidMaterials.TryGetValue(key, out materials))
            {
                materials = MaterialSelector.GetValidMaterials(primaryCategory);
                prefabValidMaterials[key] = materials;
            }
            return materials != null && materials.Count > 0;
        }

        public static bool CanRebuildWith(GameObject part, Tag material, out Reconstructable rc, out Building building)
        {
            rc = null;
            building = null;
            if (part == null || !material.IsValid) return false;
            rc = part.GetComponent<Reconstructable>();
            if (rc == null || !rc.AllowReconstruct || rc.ReconstructRequested) return false;
            building = part.GetComponent<Building>();
            if (building == null || building.Def == null) return false;

            PrimaryElement pe = part.GetComponent<PrimaryElement>();
            if (pe != null && pe.Element != null && pe.Element.tag == material) return false;

            if (!IsTechUnlocked(building.Def)) return false;
            return TryGetValidMaterials(building.Def, out Tag _, out List<Tag> mats) && mats.Contains(material);
        }

        public static bool IsTechUnlocked(BuildingDef def)
        {
            if (def == null) return false;
            return Db.Get().TechItems.IsTechItemComplete(def.PrefabID)
                || DebugHandler.InstantBuildMode
                || (Game.Instance != null && Game.Instance.SandboxModeActive);
        }

        private static void EnsureLinkIndex()
        {
            if (!linkIndexDirty) return;
            linkIndexDirty = false;
            linkIndex.Clear();
            foreach (BuildingComplete bc in Components.BuildingCompletes.Items)
            {
                if (bc == null) continue;
                WireUtilityNetworkLink link = bc.GetComponent<WireUtilityNetworkLink>();
                if (link == null || link.visualizeOnly) continue;
                link.GetCells(out int c1, out int c2);
                AddToIndex(c1, link);
                if (c2 != c1) AddToIndex(c2, link);
            }
        }

        private static void AddToIndex(int cell, WireUtilityNetworkLink link)
        {
            if (!Grid.IsValidCell(cell)) return;
            if (!linkIndex.TryGetValue(cell, out List<WireUtilityNetworkLink> list))
            {
                list = new List<WireUtilityNetworkLink>(1);
                linkIndex[cell] = list;
            }
            list.Add(link);
        }

        private static Wire GetWireAt(int cell)
        {
            if (!Grid.IsValidCell(cell)) return null;
            GameObject go = Grid.Objects[cell, (int)ObjectLayer.Wire];
            return go != null ? go.GetComponent<Wire>() : null;
        }

        public static bool TryCollect(GameObject start, WireNetworkResult result)
        {
            result.Clear();
            if (start == null || Game.Instance == null) return false;

            EnsureLinkIndex();
            queue.Clear();
            seenLinks.Clear();
            seenSwitches.Clear();

            result.SeedFamily = GetFamily(start);

            Wire startWire = start.GetComponent<Wire>();
            WireUtilityNetworkLink startLink = start.GetComponent<WireUtilityNetworkLink>();
            CircuitSwitch startSwitch = start.GetComponent<CircuitSwitch>();

            if (startWire != null)
            {
                queue.Enqueue(Grid.PosToCell(startWire));
            }
            else if (startLink != null && !startLink.visualizeOnly)
            {
                AddLink(startLink, result);
            }
            else if (startSwitch != null && startSwitch.objectLayer == ObjectLayer.Wire)
            {
                int cell = Grid.PosToCell(startSwitch);
                AddSwitch(startSwitch, result);
                queue.Enqueue(cell);
                Wire under = GetWireAt(cell);
                if (under != null) result.SeedFamily = GetFamily(under.gameObject);
            }
            else
            {
                return false;
            }

            while (queue.Count > 0)
            {
                int cell = queue.Dequeue();
                if (result.Wires.ContainsKey(cell)) continue;
                Wire wire = GetWireAt(cell);
                if (wire == null) continue;

                result.Wires[cell] = wire;
                result.WireFamilies[cell] = GetFamily(wire.gameObject);

                UtilityConnections conns = wire.GetWireConnections();
                if ((conns & UtilityConnections.Left) != 0) TryEnqueueWire(Grid.CellLeft(cell), result);
                if ((conns & UtilityConnections.Right) != 0) TryEnqueueWire(Grid.CellRight(cell), result);
                if ((conns & UtilityConnections.Up) != 0) TryEnqueueWire(Grid.CellAbove(cell), result);
                if ((conns & UtilityConnections.Down) != 0) TryEnqueueWire(Grid.CellBelow(cell), result);

                if (linkIndex.TryGetValue(cell, out List<WireUtilityNetworkLink> links))
                {
                    for (int i = 0; i < links.Count; i++)
                    {
                        if (links[i] != null) AddLink(links[i], result);
                    }
                }

                GameObject bgo = Grid.Objects[cell, (int)ObjectLayer.Building];
                if (bgo != null)
                {
                    CircuitSwitch sw = bgo.GetComponent<CircuitSwitch>();
                    if (sw != null && sw.objectLayer == ObjectLayer.Wire && Grid.PosToCell(sw) == cell)
                    {
                        AddSwitch(sw, result);
                    }
                }
            }

            result.ComputeFamilyStats();
            return result.PartCount > 0;
        }

        private static void TryEnqueueWire(int cell, WireNetworkResult result)
        {
            if (Grid.IsValidCell(cell) && !result.Wires.ContainsKey(cell) && GetWireAt(cell) != null)
            {
                queue.Enqueue(cell);
            }
        }

        private static void AddLink(WireUtilityNetworkLink link, WireNetworkResult result)
        {
            if (!seenLinks.Add(link.GetInstanceID())) return;
            link.GetCells(out int c1, out int c2);
            result.Bridges.Add(new WireBridgeSpan
            {
                Link = link,
                CellA = c1,
                CellB = c2,
                Family = GetFamily(link.gameObject)
            });
            if (Grid.IsValidCell(c1)) queue.Enqueue(c1);
            if (Grid.IsValidCell(c2)) queue.Enqueue(c2);
        }

        private static void AddSwitch(CircuitSwitch sw, WireNetworkResult result)
        {
            if (!seenSwitches.Add(sw.GetInstanceID())) return;
            result.Switches.Add(sw);
        }
    }

    /// <summary>
    /// Follows the current selection while the Power overlay is active and keeps
    /// the "directly connected" wire set up to date.
    /// </summary>
    public static class WireNetworkTracker
    {
        private static readonly WireNetworkResult current = new WireNetworkResult();
        private static int lastSelectedId;
        private static bool dirty = true;
        private static float nextRefreshTime;
        private static float lastRefreshTime = -10f;
        private static Game listenerGame;

        public static bool HasSelection { get; private set; }
        public static WireNetworkResult Current => current;

        public static void MarkDirty()
        {
            dirty = true;
            WireNetworkGraph.MarkDirty();
        }

        public static void Reset()
        {
            current.Clear();
            HasSelection = false;
            lastSelectedId = 0;
            dirty = true;
            listenerGame = null;
            WireNetworkGraph.Reset();
        }

        private static void EnsureListener()
        {
            Game game = Game.Instance;
            if (game == null || game == listenerGame || game.electricalConduitSystem == null) return;
            listenerGame = game;
            game.electricalConduitSystem.AddNetworksRebuiltListener(OnNetworksRebuilt);
        }

        private static void OnNetworksRebuilt(IList<UtilityNetwork> networks, ICollection<int> roots)
        {
            // Wire add/remove or switch toggles: re-walk, but the bridge index stays valid.
            dirty = true;
        }

        public static void UpdateForPowerOverlay()
        {
            EnsureListener();
            KSelectable selected = SelectTool.Instance != null ? SelectTool.Instance.selected : null;
            GameObject go = selected != null ? selected.gameObject : null;
            int selId = go != null ? go.GetInstanceID() : 0;

            float now = Time.unscaledTime;
            bool needRefresh = selId != lastSelectedId
                || (dirty && now - lastRefreshTime >= 0.25f)
                || now >= nextRefreshTime;
            if (needRefresh)
            {
                lastSelectedId = selId;
                dirty = false;
                lastRefreshTime = now;
                nextRefreshTime = now + 2f;
                HasSelection = go != null && WireNetworkGraph.IsWirePart(go) && WireNetworkGraph.TryCollect(go, current);
                if (!HasSelection) current.Clear();
            }

            if (HasSelection)
            {
                WireNetworkOverlayView.Show();
                if (needRefresh) WireRebuildPanel.Refresh(go, current);
            }
            else
            {
                WireNetworkOverlayView.Hide();
                WireRebuildPanel.OnTrackerCleared();
            }
        }

        public static void ForceRefreshNow()
        {
            if (SelectTool.Instance == null) return;
            KSelectable selected = SelectTool.Instance.selected;
            GameObject go = selected != null ? selected.gameObject : null;
            if (go == null) return;
            WireNetworkGraph.TryCollect(go, current);
            if (current.PartCount > 0)
            {
                HasSelection = true;
                lastSelectedId = go.GetInstanceID();
                WireRebuildPanel.Refresh(go, current);
            }
            else
            {
                HasSelection = false;
                WireNetworkOverlayView.Hide();
                WireRebuildPanel.OnTrackerCleared();
            }
        }

        public static void OnOverlayDisabled()
        {
            HasSelection = false;
            lastSelectedId = 0;
            current.Clear();
            WireNetworkOverlayView.Hide();
            WireRebuildPanel.OnTrackerCleared();
        }
    }

    /// <summary>
    /// Breathing dash-dot outline over every directly-connected wire / bridge / switch,
    /// color-coded by wire family.
    /// </summary>
    public static class WireNetworkOverlayView
    {
        private static GameObject root;
        private static RectTransform overlayRect;
        private static Canvas overlayCanvas;
        private static WireNetworkGraphic graphic;

        public static Color GetFamilyColor(WireFamily family)
        {
            switch (family)
            {
                case WireFamily.Standard: return new Color(0.82f, 0.93f, 1.00f, 1f);
                case WireFamily.HeavyWatt: return new Color(1.00f, 0.56f, 0.20f, 1f);
                case WireFamily.Conductive: return new Color(0.42f, 1.00f, 0.55f, 1f);
                case WireFamily.HeavyWattConductive: return new Color(1.00f, 0.42f, 0.78f, 1f);
                case WireFamily.Insulated: return new Color(0.72f, 0.56f, 1.00f, 1f);
                default: return new Color(1.00f, 0.92f, 0.35f, 1f);
            }
        }

        public static string GetFamilyDisplayName(WireFamily family)
        {
            switch (family)
            {
                case WireFamily.Standard: return "普通电线";
                case WireFamily.HeavyWatt: return "高负荷电线";
                case WireFamily.Conductive: return "导线";
                case WireFamily.HeavyWattConductive: return "高负荷导线";
                case WireFamily.Insulated: return "绝缘导线";
                default: return "电线";
            }
        }

        public static void Show()
        {
            EnsureCreated();
            if (root != null && !root.activeSelf)
            {
                root.SetActive(true);
                root.transform.SetAsFirstSibling();
            }
        }

        public static void Hide()
        {
            if (root != null && root.activeSelf) root.SetActive(false);
        }

        public static void Destroy()
        {
            if (root != null) Object.Destroy(root);
            root = null;
            overlayRect = null;
            overlayCanvas = null;
            graphic = null;
        }

        private static void EnsureCreated()
        {
            if (root != null) return;
            if (GameScreenManager.Instance == null || GameScreenManager.Instance.ssOverlayCanvas == null) return;

            GameObject canvasGo = GameScreenManager.Instance.ssOverlayCanvas;
            overlayCanvas = canvasGo.GetComponent<Canvas>();

            root = new GameObject("OniUtils_WireNetworkOverlay", typeof(RectTransform), typeof(CanvasRenderer), typeof(WireNetworkGraphic), typeof(WireNetworkUpdater));
            root.transform.SetParent(canvasGo.transform, false);
            root.transform.SetAsFirstSibling();
            overlayRect = root.GetComponent<RectTransform>();
            overlayRect.anchorMin = Vector2.zero;
            overlayRect.anchorMax = Vector2.one;
            overlayRect.offsetMin = Vector2.zero;
            overlayRect.offsetMax = Vector2.zero;
            graphic = root.GetComponent<WireNetworkGraphic>();
            graphic.raycastTarget = false;
            root.SetActive(false);
        }

        private static bool TryWorldToLocal(Vector3 worldPos, out Vector2 localPos)
        {
            localPos = Vector2.zero;
            Camera cam = Camera.main;
            if (cam == null || overlayRect == null) return false;
            Vector3 screenPos = cam.WorldToScreenPoint(worldPos);
            if (screenPos.z < 0f) return false;
            Camera uiCam = (overlayCanvas != null && overlayCanvas.renderMode != RenderMode.ScreenSpaceOverlay) ? overlayCanvas.worldCamera : null;
            return RectTransformUtility.ScreenPointToLocalPointInRectangle(overlayRect, screenPos, uiCam, out localPos);
        }

        private sealed class WireNetworkUpdater : MonoBehaviour
        {
            private void Update()
            {
                if (WireNetworkTracker.HasSelection && graphic != null)
                {
                    graphic.SetVerticesDirty();
                }
            }
        }

        private sealed class WireNetworkGraphic : MaskableGraphic
        {
            private static readonly Color DarkOutline = new Color(0.02f, 0.03f, 0.05f, 0.80f);
            private static readonly Color SwitchColor = new Color(1f, 1f, 1f, 1f);
            private static readonly Color BottleneckWarnColor = new Color(1.00f, 0.34f, 0.30f, 1f);
            private static readonly Color MixedWarnColor = new Color(1.00f, 0.72f, 0.22f, 1f);

            private float tilePx;
            private float stroke;
            private float alpha;

            protected override void OnPopulateMesh(VertexHelper vh)
            {
                vh.Clear();
                if (!WireNetworkTracker.HasSelection || Camera.main == null || overlayRect == null) return;

                WireNetworkResult r = WireNetworkTracker.Current;

                Grid.GetVisibleExtents(out Vector2I visMin, out Vector2I visMax);
                int minX = visMin.x - 1, maxX = visMax.x + 1, minY = visMin.y - 1, maxY = visMax.y + 1;

                tilePx = 32f;
                if (TryWorldToLocal(Vector3.zero, out Vector2 p0) && TryWorldToLocal(new Vector3(1f, 0f, 0f), out Vector2 p1))
                {
                    tilePx = Mathf.Max(6f, Vector2.Distance(p0, p1));
                }

                // Breathing: ~1.8 s period on alpha + subtle stroke swell.
                float breath = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * (Mathf.PI * 2f / 1.8f));
                alpha = Mathf.Lerp(0.30f, 1.0f, breath);
                stroke = Mathf.Clamp(tilePx * 0.075f, 1.2f, 3.2f) * Mathf.Lerp(0.85f, 1.15f, breath);

                bool hasMixed = r.HasMixedFamilies;
                float warnPulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * (Mathf.PI * 2f / 0.9f));
                float warnAlpha = Mathf.Lerp(0.45f, 1.0f, warnPulse);

                foreach (KeyValuePair<int, Wire> kv in r.Wires)
                {
                    int cell = kv.Key;
                    Grid.CellToXY(cell, out int cx, out int cy);
                    if (cx < minX || cx > maxX || cy < minY || cy > maxY) continue;
                    if (kv.Value == null) continue;

                    UtilityConnections conns = kv.Value.GetWireConnections();
                    WireFamily fam = r.WireFamilies.TryGetValue(cell, out WireFamily f) ? f : WireFamily.Unknown;
                    if (!TryWorldToLocal(Grid.CellToPosCCC(cell, Grid.SceneLayer.Wires), out Vector2 a)) continue;

                    bool any = false;
                    if ((conns & UtilityConnections.Right) != 0) any |= DrawEdge(vh, r, a, cell, Grid.CellRight(cell), fam);
                    if ((conns & UtilityConnections.Up) != 0) any |= DrawEdge(vh, r, a, cell, Grid.CellAbove(cell), fam);
                    if ((conns & (UtilityConnections.Left | UtilityConnections.Down)) != 0) any = true;
                    if (!any)
                    {
                        DrawDot(vh, a, stroke * 2.2f, WithAlpha(GetFamilyColor(fam)));
                    }

                    if (hasMixed && fam != r.DominantFamily)
                    {
                        Color warnColor = fam == r.WeakestFamily ? BottleneckWarnColor : MixedWarnColor;
                        warnColor.a = warnAlpha;
                        DrawWarningDiamond(vh, a, tilePx * 0.44f, warnColor, stroke * 1.15f);
                    }
                }

                for (int i = 0; i < r.Bridges.Count; i++)
                {
                    WireBridgeSpan span = r.Bridges[i];
                    if (span.Link == null) continue;
                    Grid.CellToXY(span.CellA, out int ax, out int ay);
                    Grid.CellToXY(span.CellB, out int bx, out int by);
                    if (Mathf.Max(ax, bx) < minX || Mathf.Min(ax, bx) > maxX || Mathf.Max(ay, by) < minY || Mathf.Min(ay, by) > maxY) continue;
                    if (!TryWorldToLocal(Grid.CellToPosCCC(span.CellA, Grid.SceneLayer.Wires), out Vector2 a)
                        || !TryWorldToLocal(Grid.CellToPosCCC(span.CellB, Grid.SceneLayer.Wires), out Vector2 b)) continue;

                    Vector2 perp = (b - a).sqrMagnitude > 0.01f ? new Vector2(-(b - a).y, (b - a).x).normalized : Vector2.up;
                    float off = tilePx * 0.14f;
                    Color c = WithAlpha(GetFamilyColor(span.Family));
                    DrawDashDot(vh, a + perp * off, b + perp * off, c, stroke * 1.05f);
                    DrawDashDot(vh, a - perp * off, b - perp * off, c, stroke * 1.05f);
                    DrawDot(vh, a, stroke * 2.4f, c);
                    DrawDot(vh, b, stroke * 2.4f, c);

                    if (hasMixed && span.Family != r.DominantFamily)
                    {
                        Color warnColor = span.Family == r.WeakestFamily ? BottleneckWarnColor : MixedWarnColor;
                        warnColor.a = warnAlpha;
                        DrawWarningDiamond(vh, (a + b) * 0.5f, tilePx * 0.52f, warnColor, stroke * 1.15f);
                    }
                }

                for (int i = 0; i < r.Switches.Count; i++)
                {
                    CircuitSwitch sw = r.Switches[i];
                    if (sw == null) continue;
                    int cell = Grid.PosToCell(sw);
                    Grid.CellToXY(cell, out int cx, out int cy);
                    if (cx < minX || cx > maxX || cy < minY || cy > maxY) continue;
                    if (!TryWorldToLocal(Grid.CellToPosCCC(cell, Grid.SceneLayer.Wires), out Vector2 c)) continue;
                    float h = tilePx * 0.42f;
                    Color col = WithAlpha(SwitchColor);
                    Vector2 tl = c + new Vector2(-h, h), tr = c + new Vector2(h, h), br = c + new Vector2(h, -h), bl = c + new Vector2(-h, -h);
                    DrawDashDot(vh, tl, tr, col, stroke);
                    DrawDashDot(vh, tr, br, col, stroke);
                    DrawDashDot(vh, br, bl, col, stroke);
                    DrawDashDot(vh, bl, tl, col, stroke);
                }
            }

            private Color WithAlpha(Color c)
            {
                c.a = alpha;
                return c;
            }

            private bool DrawEdge(VertexHelper vh, WireNetworkResult r, Vector2 a, int cell, int next, WireFamily fam)
            {
                if (!r.Wires.ContainsKey(next)) return false;
                if (!TryWorldToLocal(Grid.CellToPosCCC(next, Grid.SceneLayer.Wires), out Vector2 b)) return true;
                WireFamily nf = r.WireFamilies.TryGetValue(next, out WireFamily f) ? f : WireFamily.Unknown;
                if (nf == fam)
                {
                    DrawDashDot(vh, a, b, WithAlpha(GetFamilyColor(fam)), stroke);
                }
                else
                {
                    Vector2 mid = (a + b) * 0.5f;
                    DrawDashDot(vh, a, mid, WithAlpha(GetFamilyColor(fam)), stroke);
                    DrawDashDot(vh, mid, b, WithAlpha(GetFamilyColor(nf)), stroke);
                }
                return true;
            }

            /// <summary>Dash-dot pattern, two periods per tile: [dash][gap][dot][gap].</summary>
            private void DrawDashDot(VertexHelper vh, Vector2 a, Vector2 b, Color color, float width)
            {
                Vector2 delta = b - a;
                float len = delta.magnitude;
                if (len < 1f) return;
                Vector2 dir = delta / len;
                float period = Mathf.Max(8f, tilePx * 0.5f);
                float dashLen = period * 0.48f;
                float dotLen = Mathf.Max(width * 1.1f, period * 0.08f);
                float dotStart = period * 0.70f;
                Color outline = DarkOutline;
                outline.a *= color.a;

                for (float s = 0f; s < len; s += period)
                {
                    float d0 = s, d1 = Mathf.Min(len, s + dashLen);
                    AddSegment(vh, a + dir * d0, a + dir * d1, width + 2f, outline);
                    AddSegment(vh, a + dir * d0, a + dir * d1, width, color);

                    float t0 = s + dotStart;
                    if (t0 < len)
                    {
                        float t1 = Mathf.Min(len, t0 + dotLen);
                        AddSegment(vh, a + dir * t0, a + dir * t1, width + 2f, outline);
                        AddSegment(vh, a + dir * t0, a + dir * t1, width, color);
                    }
                }
            }

            private static void DrawWarningDiamond(VertexHelper vh, Vector2 center, float radius, Color color, float width)
            {
                Color outline = DarkOutline;
                outline.a *= color.a;
                Vector2 top = center + new Vector2(0f, radius);
                Vector2 right = center + new Vector2(radius, 0f);
                Vector2 bottom = center + new Vector2(0f, -radius);
                Vector2 left = center + new Vector2(-radius, 0f);
                AddSegment(vh, top, right, width + 2f, outline);
                AddSegment(vh, right, bottom, width + 2f, outline);
                AddSegment(vh, bottom, left, width + 2f, outline);
                AddSegment(vh, left, top, width + 2f, outline);
                AddSegment(vh, top, right, width, color);
                AddSegment(vh, right, bottom, width, color);
                AddSegment(vh, bottom, left, width, color);
                AddSegment(vh, left, top, width, color);
            }

            private static void DrawDot(VertexHelper vh, Vector2 c, float size, Color color)
            {
                Color outline = DarkOutline;
                outline.a *= color.a;
                AddSquare(vh, c, size * 0.5f + 1f, outline);
                AddSquare(vh, c, size * 0.5f, color);
            }

            private static void AddSquare(VertexHelper vh, Vector2 c, float h, Color color)
            {
                int idx = vh.currentVertCount;
                vh.AddVert(c + new Vector2(-h, -h), color, Vector2.zero);
                vh.AddVert(c + new Vector2(-h, h), color, Vector2.zero);
                vh.AddVert(c + new Vector2(h, h), color, Vector2.zero);
                vh.AddVert(c + new Vector2(h, -h), color, Vector2.zero);
                vh.AddTriangle(idx, idx + 1, idx + 2);
                vh.AddTriangle(idx, idx + 2, idx + 3);
            }

            private static void AddSegment(VertexHelper vh, Vector2 a, Vector2 b, float width, Color color)
            {
                Vector2 dir = b - a;
                float len = dir.magnitude;
                if (len < 0.001f) return;
                Vector2 n = new Vector2(-dir.y / len, dir.x / len) * (width * 0.5f);
                int idx = vh.currentVertCount;
                vh.AddVert(a - n, color, Vector2.zero);
                vh.AddVert(a + n, color, Vector2.zero);
                vh.AddVert(b + n, color, Vector2.zero);
                vh.AddVert(b - n, color, Vector2.zero);
                vh.AddTriangle(idx, idx + 1, idx + 2);
                vh.AddTriangle(idx, idx + 2, idx + 3);
            }
        }
    }

    [HarmonyPatch(typeof(OverlayModes.Power), nameof(OverlayModes.Power.Update))]
    internal static class OverlayModes_Power_Update_WireNetworkPatch
    {
        private static void Postfix()
        {
            WireNetworkTracker.UpdateForPowerOverlay();
        }
    }

    [HarmonyPatch(typeof(OverlayModes.Power), nameof(OverlayModes.Power.Disable))]
    internal static class OverlayModes_Power_Disable_WireNetworkPatch
    {
        private static void Postfix()
        {
            WireNetworkTracker.OnOverlayDisabled();
        }
    }

    [HarmonyPatch(typeof(UtilityNetworkLink), "OnSpawn")]
    internal static class UtilityNetworkLink_OnSpawn_WireNetworkPatch
    {
        private static void Postfix(UtilityNetworkLink __instance)
        {
            if (__instance is WireUtilityNetworkLink) WireNetworkTracker.MarkDirty();
        }
    }

    [HarmonyPatch(typeof(UtilityNetworkLink), "OnCleanUp")]
    internal static class UtilityNetworkLink_OnCleanUp_WireNetworkPatch
    {
        private static void Postfix(UtilityNetworkLink __instance)
        {
            if (__instance is WireUtilityNetworkLink) WireNetworkTracker.MarkDirty();
        }
    }
}
