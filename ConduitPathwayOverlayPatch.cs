using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace OniUtils
{
    public enum PathwayRestrictedTool
    {
        None,
        Deconstruct,
        EmptyPipe
    }

    public struct BridgeArrowLink
    {
        public int FromCell;
        public int ToCell;
    }

    /// <summary>
    /// Tracks the currently selected liquid/gas pipe-class object while in a Conduit Overlay mode,
    /// performs BFS across connected networks and liquid/gas pass-through buildings
    /// (bridges, conduction panels, valves, filters, overflows, preferential flows,
    /// conditioners, reservoirs, and metal refinery coolant loops),
    /// and drives both dimming of unconnected pipes/packets and continuous flow-direction arrows.
    /// </summary>
    public static class ConduitPathwayTracker
    {
        private static readonly HashSet<UtilityNetwork> connectedNetworks = new HashSet<UtilityNetwork>();
        private static readonly HashSet<int> connectedCells = new HashSet<int>();
        private static readonly List<BridgeArrowLink> connectedBridges = new List<BridgeArrowLink>();
        private static readonly HashSet<int> connectedBridgeIds = new HashSet<int>();

        private static readonly Queue<int> bfsQueue = new Queue<int>();
        private static readonly HashSet<int> visitedBridgeIds = new HashSet<int>();
        private static readonly List<int> pinnedSeedCells = new List<int>();
        private static readonly List<int> scratchSeedCells = new List<int>(8);

        private static bool isPinned;
        private static int pinnedWorldId = -1;
        private static int lastSelectedInstanceId;
        private static HashedString lastModeId = OverlayModes.None.ID;
        private static bool dirty = true;

        public static bool HasActiveSelection { get; private set; }
        public static ConduitType ActiveType { get; private set; } = ConduitType.None;
        public static HashedString ActiveModeId { get; private set; } = OverlayModes.None.ID;
        public static HashSet<UtilityNetwork> ConnectedNetworks => connectedNetworks;
        public static HashSet<int> ConnectedCells => connectedCells;
        public static List<BridgeArrowLink> ConnectedBridges => connectedBridges;

        public static bool IsCellConnected(int cell)
        {
            return connectedCells.Contains(cell);
        }

        public static bool IsBridgeConnected(GameObject go)
        {
            return go != null && connectedBridgeIds.Contains(go.GetInstanceID());
        }

        public static bool IsPathwayToolRestrictedForCurrentOverlay()
        {
            return HasActiveSelection
                && OverlayScreen.Instance != null
                && OverlayScreen.Instance.mode == ActiveModeId
                && (ActiveModeId == OverlayModes.LiquidConduits.ID || ActiveModeId == OverlayModes.GasConduits.ID);
        }

        public static bool IsPathwayTarget(GameObject go)
        {
            if (!HasActiveSelection || go == null)
            {
                return false;
            }

            if (go.TryGetComponent<Conduit>(out Conduit conduit) && conduit.type == ActiveType)
            {
                return connectedCells.Contains(Grid.PosToCell(conduit));
            }

            if (go.TryGetComponent<ConduitBridge>(out ConduitBridge bridge) && bridge.type == ActiveType)
            {
                return connectedBridgeIds.Contains(go.GetInstanceID());
            }

            return false;
        }

        public static void MarkDirty()
        {
            dirty = true;
        }

        public static void RefreshSelection()
        {
            dirty = true;
        }

        public static void Reset()
        {
            HasActiveSelection = false;
            isPinned = false;
            pinnedWorldId = -1;
            ActiveType = ConduitType.None;
            ActiveModeId = OverlayModes.None.ID;
            lastSelectedInstanceId = 0;
            lastModeId = OverlayModes.None.ID;
            connectedNetworks.Clear();
            connectedCells.Clear();
            connectedBridges.Clear();
            connectedBridgeIds.Clear();
            pinnedSeedCells.Clear();
            dirty = true;
            ConduitFlowOverlayView.Hide();
        }

        public static void DismissCurrentPin()
        {
            Reset();
            if (SelectTool.Instance != null && SelectTool.Instance.selected != null)
            {
                SelectTool.Instance.Select(null);
            }
        }

        public static void PinFromTarget(GameObject go, HashedString modeId, ConduitType modeType)
        {
            if (go == null || !TryExtractSeedCells(go, modeType, scratchSeedCells) || scratchSeedCells.Count == 0)
            {
                Reset();
                return;
            }

            isPinned = true;
            ActiveModeId = modeId;
            ActiveType = modeType;
            lastModeId = modeId;
            lastSelectedInstanceId = go.GetInstanceID();
            pinnedWorldId = ClusterManager.Instance != null ? ClusterManager.Instance.activeWorldId : -1;
            dirty = false;

            RebuildPathwayFromSeeds(scratchSeedCells, modeType, filterLiveOnly: false);
        }

        public static void OnSelectToolWorldClick(KSelectable selected)
        {
            if (OverlayScreen.Instance == null)
            {
                return;
            }

            HashedString modeId = OverlayScreen.Instance.mode;
            bool isLiquid = modeId == OverlayModes.LiquidConduits.ID;
            bool isGas = modeId == OverlayModes.GasConduits.ID;
            if (!isLiquid && !isGas)
            {
                return;
            }

            ConduitType modeType = isLiquid ? ConduitType.Liquid : ConduitType.Gas;
            if (selected != null && selected.gameObject != null && TryExtractSeedCells(selected.gameObject, modeType, scratchSeedCells) && scratchSeedCells.Count > 0)
            {
                PinFromTarget(selected.gameObject, modeId, modeType);
            }
            else
            {
                Reset();
            }
        }

        public static void UpdateForMode(HashedString modeId)
        {
            bool isLiquid = modeId == OverlayModes.LiquidConduits.ID;
            bool isGas = modeId == OverlayModes.GasConduits.ID;
            if (!isLiquid && !isGas)
            {
                if (HasActiveSelection || isPinned)
                {
                    Reset();
                }
                return;
            }

            ConduitType modeType = isLiquid ? ConduitType.Liquid : ConduitType.Gas;
            int activeWorld = ClusterManager.Instance != null ? ClusterManager.Instance.activeWorldId : -1;

            if (isPinned && (modeId != lastModeId || (pinnedWorldId >= 0 && activeWorld != pinnedWorldId)))
            {
                Reset();
            }

            KSelectable selected = SelectTool.Instance != null ? SelectTool.Instance.selected : null;
            int selId = selected != null && selected.gameObject != null ? selected.gameObject.GetInstanceID() : 0;

            if (selected != null && selected.gameObject != null && selId != lastSelectedInstanceId)
            {
                if (TryExtractSeedCells(selected.gameObject, modeType, scratchSeedCells) && scratchSeedCells.Count > 0)
                {
                    PinFromTarget(selected.gameObject, modeId, modeType);
                    return;
                }
                lastSelectedInstanceId = selId;
            }

            if (!isPinned)
            {
                HasActiveSelection = false;
                lastModeId = modeId;
                dirty = false;
                ConduitFlowOverlayView.Hide();
                return;
            }

            if (!dirty && modeId == lastModeId)
            {
                return;
            }

            dirty = false;
            lastModeId = modeId;
            RebuildPathwayFromSeeds(pinnedSeedCells, modeType, filterLiveOnly: true);
        }

        private static void RebuildPathwayFromSeeds(List<int> seeds, ConduitType modeType, bool filterLiveOnly)
        {
            IUtilityNetworkMgr mgr = Conduit.GetNetworkManager(modeType);
            ConduitFlow flow = Conduit.GetFlowManager(modeType);
            if (mgr == null || flow == null)
            {
                Reset();
                return;
            }

            int connLayer = (modeType == ConduitType.Liquid || modeType == ConduitType.Gas)
                ? (int)Grid.GetObjectLayerForConduitType(modeType)
                : -1;

            connectedNetworks.Clear();
            connectedCells.Clear();
            connectedBridges.Clear();
            connectedBridgeIds.Clear();

            List<int> liveSeeds = new List<int>(seeds.Count);
            for (int i = 0; i < seeds.Count; i++)
            {
                int c = seeds[i];
                if (!Grid.IsValidCell(c))
                {
                    continue;
                }

                if (!filterLiveOnly || IsLivePathwayCell(c, modeType, mgr, flow, connLayer))
                {
                    liveSeeds.Add(c);
                }
            }

            if (liveSeeds.Count == 0)
            {
                Reset();
                return;
            }

            TraceConnectedPathway(liveSeeds, modeType, mgr, flow);

            pinnedSeedCells.Clear();
            foreach (int c in connectedCells)
            {
                if (IsLivePathwayCell(c, modeType, mgr, flow, connLayer))
                {
                    pinnedSeedCells.Add(c);
                }
            }

            if (connectedCells.Count > 0)
            {
                HasActiveSelection = true;
                ConduitFlowOverlayView.Show();
                ConduitFlowOverlayView.RefreshBanner();
            }
            else
            {
                Reset();
            }
        }

        private static bool IsLivePathwayCell(int cell, ConduitType activeType, IUtilityNetworkMgr mgr, ConduitFlow flow, int connLayer)
        {
            if (!Grid.IsValidCell(cell))
            {
                return false;
            }

            if (flow.HasConduit(cell))
            {
                return true;
            }

            GameObject endpointGo = null;
            object endpoint = mgr.GetEndpoint(cell);
            if (endpoint is FlowUtilityNetwork.NetworkItem ni && ni.GameObject != null)
            {
                endpointGo = ni.GameObject;
                if (IsPortAtCell(endpointGo, cell, activeType))
                {
                    return true;
                }
            }

            if (connLayer >= 0)
            {
                GameObject layerGo = Grid.Objects[cell, connLayer];
                if (layerGo != null && layerGo != endpointGo && IsPortAtCell(layerGo, cell, activeType))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsPortAtCell(GameObject go, int cell, ConduitType activeType)
        {
            if (!TryGetPassThroughPorts(go, activeType, out int inCell, out int outCell, out int secCell, out _))
            {
                return false;
            }

            return cell == inCell || cell == outCell || (Grid.IsValidCell(secCell) && cell == secCell);
        }

        private static bool TryGetPassThroughPorts(
            GameObject go,
            ConduitType activeType,
            out int inCell,
            out int outCell,
            out int secondaryCell,
            out bool secondaryIsInput)
        {
            inCell = Grid.InvalidCell;
            outCell = Grid.InvalidCell;
            secondaryCell = Grid.InvalidCell;
            secondaryIsInput = false;

            if (go == null || !go.TryGetComponent<Building>(out Building bldg) || bldg.Def == null)
            {
                return false;
            }

            if (go.GetComponent<BuildingComplete>() == null)
            {
                return false;
            }

            bool matched = false;

            if (go.TryGetComponent<ConduitBridge>(out ConduitBridge bridge) && bridge.type == activeType)
            {
                matched = true;
            }
            else if (go.GetSMI<ContactConductivePipeBridge.Instance>() is ContactConductivePipeBridge.Instance ccpb && ccpb.type == activeType)
            {
                matched = true;
            }
            else if (go.TryGetComponent<ValveBase>(out ValveBase valve) && valve.conduitType == activeType)
            {
                matched = true;
            }
            else if (go.TryGetComponent<LimitValve>(out LimitValve limitValve) && limitValve.conduitType == activeType)
            {
                matched = true;
            }
            else if (go.TryGetComponent<ConduitOverflow>(out ConduitOverflow overflow) && overflow.portInfo.conduitType == activeType)
            {
                matched = true;
                secondaryCell = Grid.OffsetCell(Grid.PosToCell(bldg), bldg.GetRotatedOffset(overflow.portInfo.offset));
                secondaryIsInput = false;
            }
            else if (go.TryGetComponent<ConduitPreferentialFlow>(out ConduitPreferentialFlow pref) && pref.portInfo.conduitType == activeType)
            {
                matched = true;
                secondaryCell = Grid.OffsetCell(Grid.PosToCell(bldg), bldg.GetRotatedOffset(pref.portInfo.offset));
                secondaryIsInput = true;
            }
            else if (go.TryGetComponent<ElementFilter>(out ElementFilter filter) && filter.portInfo.conduitType == activeType)
            {
                matched = true;
                secondaryCell = Grid.OffsetCell(Grid.PosToCell(bldg), bldg.GetRotatedOffset(filter.portInfo.offset));
                secondaryIsInput = false;
            }
            else if (go.TryGetComponent<AirConditioner>(out _) && bldg.Def.InputConduitType == activeType && bldg.Def.OutputConduitType == activeType)
            {
                matched = true;
            }
            else if (go.TryGetComponent<Reservoir>(out _) && bldg.Def.InputConduitType == activeType && bldg.Def.OutputConduitType == activeType)
            {
                matched = true;
            }
            else if (go.TryGetComponent<LiquidCooledRefinery>(out _) && bldg.Def.InputConduitType == activeType && bldg.Def.OutputConduitType == activeType)
            {
                matched = true;
            }

            if (!matched)
            {
                return false;
            }

            inCell = bldg.GetUtilityInputCell();
            outCell = bldg.GetUtilityOutputCell();
            return true;
        }

        private static bool TryExtractSeedCells(GameObject go, ConduitType activeType, List<int> outCells)
        {
            outCells.Clear();

            if (go.TryGetComponent<Conduit>(out Conduit conduit) && conduit.type == activeType)
            {
                int c = Grid.PosToCell(conduit);
                if (Grid.IsValidCell(c)) outCells.Add(c);
                return outCells.Count > 0;
            }

            if (TryGetPassThroughPorts(go, activeType, out int inCell, out int outCell, out int secCell, out _))
            {
                if (Grid.IsValidCell(inCell) && !outCells.Contains(inCell)) outCells.Add(inCell);
                if (Grid.IsValidCell(outCell) && !outCells.Contains(outCell)) outCells.Add(outCell);
                if (Grid.IsValidCell(secCell) && !outCells.Contains(secCell)) outCells.Add(secCell);
                return outCells.Count > 0;
            }

            if (go.TryGetComponent<ConduitSensor>(out ConduitSensor sensor) && sensor.conduitType == activeType)
            {
                int c = Grid.PosToCell(sensor);
                if (Grid.IsValidCell(c)) outCells.Add(c);
                return outCells.Count > 0;
            }

            return false;
        }

        private static void TraceConnectedPathway(
            List<int> seedCells,
            ConduitType activeType,
            IUtilityNetworkMgr mgr,
            ConduitFlow flow)
        {
            bfsQueue.Clear();
            visitedBridgeIds.Clear();

            int connLayer = -1;
            if (activeType == ConduitType.Liquid || activeType == ConduitType.Gas)
            {
                connLayer = (int)Grid.GetObjectLayerForConduitType(activeType);
            }

            for (int i = 0; i < seedCells.Count; i++)
            {
                int cell = seedCells[i];
                if (Grid.IsValidCell(cell) && connectedCells.Add(cell))
                {
                    bfsQueue.Enqueue(cell);
                }
            }

            while (bfsQueue.Count > 0)
            {
                int cell = bfsQueue.Dequeue();
                UtilityNetwork net = mgr.GetNetworkForCell(cell);
                if (net != null)
                {
                    connectedNetworks.Add(net);
                }

                UtilityConnections conn = mgr.GetConnections(cell, is_physical_building: false);
                TryEnqueueNeighbor(conn, UtilityConnections.Right, Grid.CellRight(cell));
                TryEnqueueNeighbor(conn, UtilityConnections.Left, Grid.CellLeft(cell));
                TryEnqueueNeighbor(conn, UtilityConnections.Up, Grid.CellAbove(cell));
                TryEnqueueNeighbor(conn, UtilityConnections.Down, Grid.CellBelow(cell));

                GameObject endpointGo = null;
                object endpoint = mgr.GetEndpoint(cell);
                if (endpoint is FlowUtilityNetwork.NetworkItem ni && ni.GameObject != null)
                {
                    endpointGo = ni.GameObject;
                    TryTraversePassThroughBuilding(endpointGo, cell, activeType, flow);
                }

                if (connLayer >= 0)
                {
                    GameObject layerGo = Grid.Objects[cell, connLayer];
                    if (layerGo != null && layerGo != endpointGo)
                    {
                        TryTraversePassThroughBuilding(layerGo, cell, activeType, flow);
                    }
                }
            }
        }

        private static void TryEnqueueNeighbor(UtilityConnections conn, UtilityConnections flag, int nextCell)
        {
            if ((conn & flag) != 0 && Grid.IsValidCell(nextCell) && connectedCells.Add(nextCell))
            {
                bfsQueue.Enqueue(nextCell);
            }
        }

        private static void TryTraversePassThroughBuilding(GameObject go, int sourceCell, ConduitType activeType, ConduitFlow flow)
        {
            if (!TryGetPassThroughPorts(go, activeType, out int inCell, out int outCell, out int secCell, out bool secIsInput))
            {
                return;
            }

            // Ensure we entered via an actual port cell, not a perpendicular pipe crossing a 3-wide bridge's middle tile.
            bool atPort = sourceCell == inCell
                || sourceCell == outCell
                || (Grid.IsValidCell(secCell) && sourceCell == secCell);
            if (!atPort)
            {
                return;
            }

            if (!visitedBridgeIds.Add(go.GetInstanceID()))
            {
                return;
            }

            if (go.TryGetComponent<ConduitBridge>(out ConduitBridge bridge) && bridge.type == activeType)
            {
                connectedBridgeIds.Add(go.GetInstanceID());
            }

            bool hasIn = Grid.IsValidCell(inCell) && flow.HasConduit(inCell);
            bool hasOut = Grid.IsValidCell(outCell) && flow.HasConduit(outCell);
            bool hasSec = Grid.IsValidCell(secCell) && flow.HasConduit(secCell);

            if (hasIn && connectedCells.Add(inCell))
            {
                bfsQueue.Enqueue(inCell);
            }
            if (hasOut && connectedCells.Add(outCell))
            {
                bfsQueue.Enqueue(outCell);
            }
            if (hasSec && connectedCells.Add(secCell))
            {
                bfsQueue.Enqueue(secCell);
            }

            if (hasIn && hasOut && inCell != outCell)
            {
                connectedBridges.Add(new BridgeArrowLink { FromCell = inCell, ToCell = outCell });
            }

            if (hasSec)
            {
                if (secIsInput)
                {
                    if (hasOut && secCell != outCell)
                    {
                        connectedBridges.Add(new BridgeArrowLink { FromCell = secCell, ToCell = outCell });
                    }
                }
                else
                {
                    if (hasIn && inCell != secCell)
                    {
                        connectedBridges.Add(new BridgeArrowLink { FromCell = inCell, ToCell = secCell });
                    }
                }
            }
        }
    }

    /// <summary>
    /// Full-screen non-raycasting overlay that draws animated continuous flow-direction chevrons
    /// along the currently selected conduit pathway.
    /// </summary>
    public static class ConduitFlowOverlayView
    {
        private static GameObject root;
        private static RectTransform overlayRect;
        private static Canvas overlayCanvas;
        private static ConduitFlowGraphic graphic;

        private static GameObject bannerRoot;
        private static RectTransform bannerRect;
        private static RectTransform bannerDotRect;
        private static RectTransform bannerLabelRect;
        private static RectTransform exitBtnRect;
        private static Image bannerDot;
        private static Outline bannerOutline;
        private static TextMeshProUGUI bannerLabel;
        private static TextMeshProUGUI exitLabel;
        private static TMP_FontAsset fontHint;

        private static PathwayRestrictedTool lastBannerTool = PathwayRestrictedTool.None;
        private static ConduitType lastBannerType = ConduitType.None;
        private static int lastBannerCount = -1;

        private static readonly Color BannerBg = new Color(0.118f, 0.114f, 0.145f, 0.94f);
        private static readonly Color DeconstructAccent = new Color(0.92f, 0.36f, 0.36f, 0.95f);
        private static readonly Color EmptyPipeAccent = new Color(0.98f, 0.58f, 0.18f, 0.95f);
        private static readonly Color LiquidAccent = new Color(0.28f, 0.74f, 0.88f, 0.92f);
        private static readonly Color GasAccent = new Color(0.92f, 0.74f, 0.30f, 0.92f);
        private static readonly Color ExitBtnNormal = new Color(0.369f, 0.220f, 0.314f, 1f);
        private static readonly Color ExitBtnHover = new Color(0.471f, 0.290f, 0.400f, 1f);
        private static readonly Color ExitBtnPressed = new Color(0.290f, 0.169f, 0.247f, 1f);

        public static void SetFontHint(TMP_FontAsset font)
        {
            fontHint = font;
            if (font != null)
            {
                if (bannerLabel != null) bannerLabel.font = font;
                if (exitLabel != null) exitLabel.font = font;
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
            if (bannerRoot != null && !bannerRoot.activeSelf)
            {
                bannerRoot.SetActive(true);
            }
            RefreshBanner(force: true);
            if (graphic != null)
            {
                graphic.SetVerticesDirty();
            }
        }

        public static void Hide()
        {
            if (root != null && root.activeSelf)
            {
                root.SetActive(false);
            }
            if (bannerRoot != null && bannerRoot.activeSelf)
            {
                bannerRoot.SetActive(false);
            }
            lastBannerCount = -1;
        }

        public static void Destroy()
        {
            if (root != null)
            {
                Object.Destroy(root);
                root = null;
            }
            if (bannerRoot != null)
            {
                Object.Destroy(bannerRoot);
                bannerRoot = null;
            }
            overlayRect = null;
            overlayCanvas = null;
            graphic = null;
            bannerRect = null;
            bannerDotRect = null;
            bannerLabelRect = null;
            exitBtnRect = null;
            bannerDot = null;
            bannerOutline = null;
            bannerLabel = null;
            exitLabel = null;
            lastBannerCount = -1;
        }

        public static void RefreshBanner(bool force = false)
        {
            if (bannerRoot == null || bannerLabel == null || !ConduitPathwayTracker.HasActiveSelection)
            {
                return;
            }

            PathwayRestrictedTool restrictedTool = PathwayRestrictedTool.None;
            if (PlayerController.Instance != null)
            {
                InterfaceTool activeTool = PlayerController.Instance.ActiveTool;
                if (activeTool != null && DeconstructTool.Instance != null && activeTool == DeconstructTool.Instance)
                {
                    restrictedTool = PathwayRestrictedTool.Deconstruct;
                }
                else if (activeTool != null && EmptyPipeTool.Instance != null && activeTool == EmptyPipeTool.Instance)
                {
                    restrictedTool = PathwayRestrictedTool.EmptyPipe;
                }
            }
            ConduitType activeType = ConduitPathwayTracker.ActiveType;
            int count = ConduitPathwayTracker.ConnectedCells.Count;

            if (!force
                && restrictedTool == lastBannerTool
                && activeType == lastBannerType
                && count == lastBannerCount)
            {
                return;
            }

            lastBannerTool = restrictedTool;
            lastBannerType = activeType;
            lastBannerCount = count;

            string typeText = activeType == ConduitType.Liquid ? "液体" : "气体";
            Color accent = restrictedTool switch
            {
                PathwayRestrictedTool.Deconstruct => DeconstructAccent,
                PathwayRestrictedTool.EmptyPipe => EmptyPipeAccent,
                _ => (activeType == ConduitType.Liquid ? LiquidAccent : GasAccent)
            };

            if (bannerDot != null) bannerDot.color = accent;
            if (bannerOutline != null) bannerOutline.effectColor = accent;

            bannerLabel.text = restrictedTool switch
            {
                PathwayRestrictedTool.Deconstruct => $"单通路拆除保护 · 仅拆除当前{typeText}通路的管道与管桥 ({count} 格)",
                PathwayRestrictedTool.EmptyPipe => $"单通路清空保护 · 仅清空当前{typeText}通路的管道 ({count} 格)",
                _ => $"单通路视图 · {typeText}通路已锁定 ({count} 格)"
            };

            if (bannerRect != null && bannerDotRect != null && bannerLabelRect != null && exitBtnRect != null)
            {
                const float padX = 10f;
                const float gap = 8f;
                const float dotSize = 8f;
                const float btnW = 46f;
                float textW = Mathf.Ceil(bannerLabel.GetPreferredValues(bannerLabel.text).x);
                float totalW = padX + dotSize + gap + textW + gap + btnW + padX;

                bannerRect.sizeDelta = new Vector2(totalW, 30f);
                bannerDotRect.anchoredPosition = new Vector2(padX, 0f);
                bannerLabelRect.anchoredPosition = new Vector2(padX + dotSize + gap, 0f);
                bannerLabelRect.sizeDelta = new Vector2(textW + 2f, 22f);
                exitBtnRect.anchoredPosition = new Vector2(totalW - padX - btnW, 0f);
            }
        }

        private static void EnsureCreated()
        {
            if (GameScreenManager.Instance == null || GameScreenManager.Instance.ssOverlayCanvas == null)
            {
                return;
            }

            GameObject canvasGo = GameScreenManager.Instance.ssOverlayCanvas;
            overlayCanvas = canvasGo.GetComponent<Canvas>();

            if (root == null)
            {
                root = new GameObject("OniUtils_ConduitFlowOverlay", typeof(RectTransform), typeof(CanvasRenderer), typeof(ConduitFlowGraphic), typeof(ConduitFlowUpdater));
                root.transform.SetParent(canvasGo.transform, false);
                root.transform.SetAsFirstSibling();

                overlayRect = root.GetComponent<RectTransform>();
                overlayRect.anchorMin = Vector2.zero;
                overlayRect.anchorMax = Vector2.one;
                overlayRect.offsetMin = Vector2.zero;
                overlayRect.offsetMax = Vector2.zero;

                graphic = root.GetComponent<ConduitFlowGraphic>();
                graphic.raycastTarget = false;
                root.SetActive(false);
            }

            if (bannerRoot == null)
            {
                bannerRoot = new GameObject(
                    "OniUtils_ConduitPathwayBanner",
                    typeof(RectTransform),
                    typeof(Image),
                    typeof(Outline));
                bannerRoot.transform.SetParent(canvasGo.transform, false);

                bannerRect = bannerRoot.GetComponent<RectTransform>();
                bannerRect.anchorMin = new Vector2(0.5f, 1f);
                bannerRect.anchorMax = new Vector2(0.5f, 1f);
                bannerRect.pivot = new Vector2(0.5f, 1f);
                bannerRect.anchoredPosition = new Vector2(0f, -68f);
                bannerRect.sizeDelta = new Vector2(280f, 30f);

                Image bg = bannerRoot.GetComponent<Image>();
                bg.color = BannerBg;
                bg.raycastTarget = true;

                bannerOutline = bannerRoot.GetComponent<Outline>();
                bannerOutline.effectColor = LiquidAccent;
                bannerOutline.effectDistance = new Vector2(1f, -1f);

                GameObject dotGo = new GameObject("Dot", typeof(RectTransform), typeof(Image));
                dotGo.transform.SetParent(bannerRoot.transform, false);
                bannerDotRect = dotGo.GetComponent<RectTransform>();
                bannerDotRect.anchorMin = new Vector2(0f, 0.5f);
                bannerDotRect.anchorMax = new Vector2(0f, 0.5f);
                bannerDotRect.pivot = new Vector2(0f, 0.5f);
                bannerDotRect.sizeDelta = new Vector2(8f, 8f);
                bannerDot = dotGo.GetComponent<Image>();
                bannerDot.color = LiquidAccent;
                bannerDot.raycastTarget = false;

                GameObject labelGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
                labelGo.transform.SetParent(bannerRoot.transform, false);
                bannerLabelRect = labelGo.GetComponent<RectTransform>();
                bannerLabelRect.anchorMin = new Vector2(0f, 0.5f);
                bannerLabelRect.anchorMax = new Vector2(0f, 0.5f);
                bannerLabelRect.pivot = new Vector2(0f, 0.5f);
                bannerLabelRect.sizeDelta = new Vector2(180f, 22f);
                bannerLabel = labelGo.GetComponent<TextMeshProUGUI>();
                if (fontHint != null) bannerLabel.font = fontHint;
                bannerLabel.fontSize = 13f;
                bannerLabel.color = new Color(0.95f, 0.95f, 0.98f, 1f);
                bannerLabel.alignment = TextAlignmentOptions.MidlineLeft;
                bannerLabel.textWrappingMode = TextWrappingModes.NoWrap;
                bannerLabel.raycastTarget = false;

                GameObject btnGo = new GameObject("ExitButton", typeof(RectTransform), typeof(Image), typeof(Button));
                btnGo.transform.SetParent(bannerRoot.transform, false);
                exitBtnRect = btnGo.GetComponent<RectTransform>();
                exitBtnRect.anchorMin = new Vector2(0f, 0.5f);
                exitBtnRect.anchorMax = new Vector2(0f, 0.5f);
                exitBtnRect.pivot = new Vector2(0f, 0.5f);
                exitBtnRect.sizeDelta = new Vector2(46f, 22f);

                Image btnImg = btnGo.GetComponent<Image>();
                btnImg.color = Color.white;
                btnImg.raycastTarget = true;

                Button btn = btnGo.GetComponent<Button>();
                btn.targetGraphic = btnImg;
                ColorBlock cb = btn.colors;
                cb.normalColor = ExitBtnNormal;
                cb.highlightedColor = ExitBtnHover;
                cb.pressedColor = ExitBtnPressed;
                cb.selectedColor = ExitBtnNormal;
                cb.colorMultiplier = 1f;
                cb.fadeDuration = 0.08f;
                btn.colors = cb;
                btn.onClick.AddListener(ConduitPathwayTracker.DismissCurrentPin);

                GameObject btnTextGo = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
                btnTextGo.transform.SetParent(btnGo.transform, false);
                RectTransform btnTextRt = btnTextGo.GetComponent<RectTransform>();
                btnTextRt.anchorMin = Vector2.zero;
                btnTextRt.anchorMax = Vector2.one;
                btnTextRt.offsetMin = Vector2.zero;
                btnTextRt.offsetMax = Vector2.zero;

                exitLabel = btnTextGo.GetComponent<TextMeshProUGUI>();
                if (fontHint != null) exitLabel.font = fontHint;
                exitLabel.text = "退出";
                exitLabel.fontSize = 12f;
                exitLabel.color = Color.white;
                exitLabel.alignment = TextAlignmentOptions.Center;
                exitLabel.textWrappingMode = TextWrappingModes.NoWrap;
                exitLabel.raycastTarget = false;

                bannerRoot.SetActive(false);
            }
        }

        private static bool TryWorldToLocal(Vector3 worldPos, out Vector2 localPos)
        {
            localPos = Vector2.zero;
            Camera cam = Camera.main;
            if (cam == null || overlayRect == null)
            {
                return false;
            }

            Vector3 screenPos = cam.WorldToScreenPoint(worldPos);
            if (screenPos.z < 0f)
            {
                return false;
            }

            Camera uiCam = (overlayCanvas != null && overlayCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
                ? overlayCanvas.worldCamera
                : null;
            return RectTransformUtility.ScreenPointToLocalPointInRectangle(overlayRect, screenPos, uiCam, out localPos);
        }

        private sealed class ConduitFlowUpdater : MonoBehaviour
        {
            private void Update()
            {
                if (ConduitPathwayTracker.HasActiveSelection)
                {
                    if (graphic != null)
                    {
                        graphic.SetVerticesDirty();
                    }
                    RefreshBanner();
                }
            }
        }

        private sealed class ConduitFlowGraphic : MaskableGraphic
        {
            private static readonly Color LiquidArrowColor = new Color(0.76f, 0.98f, 1.00f, 0.96f);
            private static readonly Color GasArrowColor = new Color(1.00f, 0.96f, 0.62f, 0.96f);
            private static readonly Color DarkOutline = new Color(0.03f, 0.05f, 0.08f, 0.85f);

            protected override void OnPopulateMesh(VertexHelper vh)
            {
                vh.Clear();

                if (!ConduitPathwayTracker.HasActiveSelection || Camera.main == null || overlayRect == null)
                {
                    return;
                }

                ConduitType activeType = ConduitPathwayTracker.ActiveType;
                ConduitFlow flow = Conduit.GetFlowManager(activeType);
                IUtilityNetworkMgr mgr = Conduit.GetNetworkManager(activeType);
                if (flow == null || mgr == null)
                {
                    return;
                }

                Grid.GetVisibleExtents(out Vector2I visMin, out Vector2I visMax);
                int minX = visMin.x - 1;
                int maxX = visMax.x + 1;
                int minY = visMin.y - 1;
                int maxY = visMax.y + 1;

                // Estimate screen-space tile size for crisp zoom scaling.
                float tilePx = 32f;
                if (TryWorldToLocal(Vector3.zero, out Vector2 p0) && TryWorldToLocal(new Vector3(1f, 0f, 0f), out Vector2 p1))
                {
                    tilePx = Mathf.Max(8f, Vector2.Distance(p0, p1));
                }

                float wingLen = Mathf.Clamp(tilePx * 0.24f, 3.2f, 10.5f);
                float stroke = Mathf.Clamp(tilePx * 0.085f, 1.4f, 3.4f);
                float phase = (Time.unscaledTime * 1.35f) % 1f;
                Color arrowColor = activeType == ConduitType.Liquid ? LiquidArrowColor : GasArrowColor;

                HashSet<int> cells = ConduitPathwayTracker.ConnectedCells;
                foreach (int cell in cells)
                {
                    Grid.CellToXY(cell, out int cx, out int cy);
                    if (cx < minX || cx > maxX || cy < minY || cy > maxY)
                    {
                        continue;
                    }

                    ConduitFlow.Conduit conduit = flow.GetConduit(cell);
                    if (conduit.idx == ConduitFlow.Conduit.Invalid.idx)
                    {
                        continue;
                    }

                    ConduitFlow.FlowDirections dirs = conduit.GetPermittedFlowDirections(flow);
                    if (dirs == ConduitFlow.FlowDirections.None)
                    {
                        dirs = conduit.GetLastFlowInfo(flow).direction;
                    }

                    if (dirs == ConduitFlow.FlowDirections.None)
                    {
                        continue;
                    }

                    UtilityConnections conn = mgr.GetConnections(cell, is_physical_building: false);
                    Vector3 fromWorld = Grid.CellToPosCCC(cell, Grid.SceneLayer.Building);
                    if (!TryWorldToLocal(fromWorld, out Vector2 fromLocal))
                    {
                        continue;
                    }

                    DrawDirIfConnected(vh, cell, fromLocal, dirs, conn, ConduitFlow.FlowDirections.Right, UtilityConnections.Right, phase, wingLen, stroke, arrowColor);
                    DrawDirIfConnected(vh, cell, fromLocal, dirs, conn, ConduitFlow.FlowDirections.Left, UtilityConnections.Left, phase, wingLen, stroke, arrowColor);
                    DrawDirIfConnected(vh, cell, fromLocal, dirs, conn, ConduitFlow.FlowDirections.Up, UtilityConnections.Up, phase, wingLen, stroke, arrowColor);
                    DrawDirIfConnected(vh, cell, fromLocal, dirs, conn, ConduitFlow.FlowDirections.Down, UtilityConnections.Down, phase, wingLen, stroke, arrowColor);
                }

                List<BridgeArrowLink> bridges = ConduitPathwayTracker.ConnectedBridges;
                for (int i = 0; i < bridges.Count; i++)
                {
                    BridgeArrowLink link = bridges[i];
                    Grid.CellToXY(link.FromCell, out int fx, out int fy);
                    Grid.CellToXY(link.ToCell, out int tx, out int ty);
                    if (Mathf.Max(fx, tx) < minX || Mathf.Min(fx, tx) > maxX || Mathf.Max(fy, ty) < minY || Mathf.Min(fy, ty) > maxY)
                    {
                        continue;
                    }

                    if (!TryWorldToLocal(Grid.CellToPosCCC(link.FromCell, Grid.SceneLayer.Building), out Vector2 a)
                        || !TryWorldToLocal(Grid.CellToPosCCC(link.ToCell, Grid.SceneLayer.Building), out Vector2 b))
                    {
                        continue;
                    }

                    Vector2 delta = b - a;
                    float dist = delta.magnitude;
                    if (dist < 4f)
                    {
                        continue;
                    }

                    Vector2 dir = delta / dist;
                    int segs = Mathf.Max(2, Mathf.RoundToInt(dist / Mathf.Max(14f, tilePx * 0.5f)));
                    for (int s = 0; s < segs; s++)
                    {
                        float t = ((s + phase) / segs) % 1f;
                        Vector2 pos = Vector2.Lerp(a, b, t);
                        DrawChevron(vh, pos, dir, wingLen * 0.92f, stroke, arrowColor);
                    }
                }
            }

            private static void DrawDirIfConnected(
                VertexHelper vh,
                int cell,
                Vector2 fromLocal,
                ConduitFlow.FlowDirections dirs,
                UtilityConnections conn,
                ConduitFlow.FlowDirections dirBit,
                UtilityConnections connBit,
                float phase,
                float wingLen,
                float stroke,
                Color arrowColor)
            {
                if ((dirs & dirBit) == 0 || (conn & connBit) == 0)
                {
                    return;
                }

                int nextCell = ConduitFlow.GetCellFromDirection(cell, dirBit);
                if (!Grid.IsValidCell(nextCell))
                {
                    return;
                }

                if (!TryWorldToLocal(Grid.CellToPosCCC(nextCell, Grid.SceneLayer.Building), out Vector2 toLocal))
                {
                    return;
                }

                Vector2 delta = toLocal - fromLocal;
                float dist = delta.magnitude;
                if (dist < 4f)
                {
                    return;
                }

                Vector2 dir = delta / dist;
                float t0 = phase;
                float t1 = (phase + 0.5f) % 1f;
                DrawChevron(vh, Vector2.Lerp(fromLocal, toLocal, t0), dir, wingLen, stroke, arrowColor);
                DrawChevron(vh, Vector2.Lerp(fromLocal, toLocal, t1), dir, wingLen, stroke, arrowColor);
            }

            private static void DrawChevron(VertexHelper vh, Vector2 tip, Vector2 dir, float wingLen, float stroke, Color color)
            {
                Vector2 perp = new Vector2(-dir.y, dir.x);
                Vector2 back = -dir * wingLen;
                Vector2 w1 = tip + back + perp * (wingLen * 0.72f);
                Vector2 w2 = tip + back - perp * (wingLen * 0.72f);

                // Outer dark outline
                AddLineSegment(vh, w1, tip, stroke + 2.2f, DarkOutline);
                AddLineSegment(vh, w2, tip, stroke + 2.2f, DarkOutline);

                // Bright foreground chevron
                AddLineSegment(vh, w1, tip, stroke, color);
                AddLineSegment(vh, w2, tip, stroke, color);
            }

            private static void AddLineSegment(VertexHelper vh, Vector2 a, Vector2 b, float width, Color color)
            {
                Vector2 dir = b - a;
                float len = dir.magnitude;
                if (len < 0.001f)
                {
                    return;
                }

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

    [HarmonyPatch(typeof(OverlayModes.ConduitMode), nameof(OverlayModes.ConduitMode.Update))]
    public static class OverlayModes_ConduitMode_Update_PathwayPatch
    {
        private static readonly FieldInfo LayerTargetsField =
            AccessTools.Field(typeof(OverlayModes.ConduitMode), "layerTargets");

        public static void Postfix(OverlayModes.ConduitMode __instance)
        {
            if (__instance == null)
            {
                return;
            }

            HashedString modeId = __instance.ViewMode();
            ConduitPathwayTracker.UpdateForMode(modeId);

            if (!ConduitPathwayTracker.HasActiveSelection || ConduitPathwayTracker.ActiveModeId != modeId)
            {
                return;
            }

            if (LayerTargetsField == null)
            {
                return;
            }

            HybridListHashSet<SaveLoadRoot> layerTargets = LayerTargetsField.GetValue(__instance) as HybridListHashSet<SaveLoadRoot>;
            if (layerTargets == null)
            {
                return;
            }

            HashSet<UtilityNetwork> connectedNets = ConduitPathwayTracker.ConnectedNetworks;
            List<SaveLoadRoot> items = layerTargets.AsList();
            for (int i = 0; i < items.Count; i++)
            {
                SaveLoadRoot root = items[i];
                if (root == null)
                {
                    continue;
                }

                IBridgedNetworkItem bni = root.GetComponent<IBridgedNetworkItem>();
                if (bni == null)
                {
                    continue;
                }

                KBatchedAnimController kbac = root.GetComponent<KBatchedAnimController>();
                if (kbac == null)
                {
                    continue;
                }

                Color32 tint = kbac.TintColour;
                if (bni.IsConnectedToNetworks(connectedNets) || ConduitPathwayTracker.IsBridgeConnected(root.gameObject))
                {
                    tint.r = (byte)Mathf.Min(255, Mathf.RoundToInt(tint.r * 1.15f));
                    tint.g = (byte)Mathf.Min(255, Mathf.RoundToInt(tint.g * 1.15f));
                    tint.b = (byte)Mathf.Min(255, Mathf.RoundToInt(tint.b * 1.15f));
                }
                else
                {
                    tint.r = (byte)Mathf.RoundToInt(tint.r * 0.18f);
                    tint.g = (byte)Mathf.RoundToInt(tint.g * 0.18f);
                    tint.b = (byte)Mathf.RoundToInt(tint.b * 0.18f);
                }

                kbac.TintColour = tint;
            }
        }
    }

    [HarmonyPatch(typeof(OverlayModes.ConduitMode), nameof(OverlayModes.ConduitMode.Disable))]
    public static class OverlayModes_ConduitMode_Disable_PathwayPatch
    {
        public static void Postfix()
        {
            ConduitPathwayTracker.Reset();
        }
    }

    [HarmonyPatch(typeof(OverlayScreen), nameof(OverlayScreen.ToggleOverlay))]
    public static class OverlayScreen_ToggleOverlay_PathwayPatch
    {
        public static void Postfix(HashedString newMode)
        {
            if (newMode != OverlayModes.LiquidConduits.ID && newMode != OverlayModes.GasConduits.ID)
            {
                ConduitPathwayTracker.Reset();
            }
            else
            {
                ConduitPathwayTracker.MarkDirty();
            }
        }
    }

    [HarmonyPatch(typeof(ConduitFlow), "OnUtilityNetworksRebuilt")]
    public static class ConduitFlow_OnUtilityNetworksRebuilt_PathwayPatch
    {
        public static void Postfix()
        {
            ConduitPathwayTracker.MarkDirty();
        }
    }

    [HarmonyPatch(typeof(ConduitBridge), "OnSpawn")]
    public static class ConduitBridge_OnSpawn_PathwayPatch
    {
        public static void Postfix()
        {
            ConduitPathwayTracker.MarkDirty();
        }
    }

    [HarmonyPatch(typeof(ConduitBridge), "OnCleanUp")]
    public static class ConduitBridge_OnCleanUp_PathwayPatch
    {
        public static void Postfix()
        {
            ConduitPathwayTracker.MarkDirty();
        }
    }

    [HarmonyPatch(typeof(SelectTool), nameof(SelectTool.OnLeftClickDown))]
    public static class SelectTool_OnLeftClickDown_PathwayPatch
    {
        public static void Postfix(SelectTool __instance)
        {
            ConduitPathwayTracker.OnSelectToolWorldClick(__instance != null ? __instance.selected : null);
        }
    }

    [HarmonyPatch(typeof(DetailsScreen), nameof(DetailsScreen.DeselectAndClose))]
    public static class DetailsScreen_DeselectAndClose_PathwayPatch
    {
        public static void Postfix()
        {
            if (ConduitPathwayTracker.HasActiveSelection)
            {
                ConduitPathwayTracker.Reset();
            }
        }
    }

    [HarmonyPatch(typeof(DeconstructTool), nameof(DeconstructTool.DeconstructCell))]
    public static class DeconstructTool_DeconstructCell_PathwayRestrictPatch
    {
        public static bool Prefix(DeconstructTool __instance, int cell)
        {
            if (!ConduitPathwayTracker.IsPathwayToolRestrictedForCurrentOverlay())
            {
                return true;
            }

            for (int i = 0; i < 45; i++)
            {
                GameObject go = Grid.Objects[cell, i];
                if (go == null)
                {
                    continue;
                }

                if (!ConduitPathwayTracker.IsPathwayTarget(go))
                {
                    continue;
                }

                string filterLayer = __instance.GetFilterLayerFromGameObject(go);
                if (!__instance.IsActiveLayer(filterLayer))
                {
                    continue;
                }

                go.Trigger(-790448070);
                Prioritizable prioritizable = go.GetComponent<Prioritizable>();
                if (prioritizable != null && ToolMenu.Instance != null && ToolMenu.Instance.PriorityScreen != null)
                {
                    prioritizable.SetMasterPriority(ToolMenu.Instance.PriorityScreen.GetLastSelectedPriority());
                }
            }

            return false;
        }
    }

    [HarmonyPatch(typeof(EmptyPipeTool), "OnDragTool", new[] { typeof(int), typeof(int) })]
    public static class EmptyPipeTool_OnDragTool_PathwayRestrictPatch
    {
        public static bool Prefix(EmptyPipeTool __instance, int cell, int distFromOrigin)
        {
            if (!ConduitPathwayTracker.IsPathwayToolRestrictedForCurrentOverlay())
            {
                return true;
            }

            for (int i = 0; i < 45; i++)
            {
                if (!__instance.IsActiveLayer((ObjectLayer)i))
                {
                    continue;
                }

                GameObject go = Grid.Objects[cell, i];
                if (go == null)
                {
                    continue;
                }

                if (!ConduitPathwayTracker.IsPathwayTarget(go))
                {
                    continue;
                }

                IEmptyConduitWorkable workable = go.GetComponent<IEmptyConduitWorkable>();
                if (ReferenceEquals(workable, null) || (workable is UnityEngine.Object unityWorkable && unityWorkable == null))
                {
                    continue;
                }

                if (DebugHandler.InstantBuildMode)
                {
                    workable.EmptyContents();
                    continue;
                }

                workable.MarkForEmptying();
                Prioritizable prioritizable = go.GetComponent<Prioritizable>();
                if (prioritizable != null && ToolMenu.Instance != null && ToolMenu.Instance.PriorityScreen != null)
                {
                    prioritizable.SetMasterPriority(ToolMenu.Instance.PriorityScreen.GetLastSelectedPriority());
                }
            }

            return false;
        }
    }

    [HarmonyPatch(typeof(ConduitFlowVisualizer), "RenderMesh")]
    public static class ConduitFlowVisualizer_RenderMesh_DimPatch
    {
        private static readonly FieldInfo FlowManagerField =
            AccessTools.Field(typeof(ConduitFlowVisualizer), "flowManager");

        internal static bool RenderingDimActive;

        public static void Prefix(ConduitFlowVisualizer __instance)
        {
            RenderingDimActive = false;
            if (!ConduitPathwayTracker.HasActiveSelection || FlowManagerField == null || __instance == null)
            {
                return;
            }

            if (FlowManagerField.GetValue(__instance) is ConduitFlow flow)
            {
                RenderingDimActive = flow.conduitType == ConduitPathwayTracker.ActiveType;
            }
        }

        public static void Postfix()
        {
            RenderingDimActive = false;
        }
    }

    [HarmonyPatch]
    public static class ConduitFlowMesh_AddQuad_DimPatch
    {
        public static MethodBase TargetMethod()
        {
            System.Type meshType = AccessTools.Inner(typeof(ConduitFlowVisualizer), "ConduitFlowMesh");
            return meshType != null ? AccessTools.Method(meshType, "AddQuad") : null;
        }

        public static void Prefix(Vector2 pos, ref Color32 color)
        {
            if (!ConduitFlowVisualizer_RenderMesh_DimPatch.RenderingDimActive)
            {
                return;
            }

            int cell = Grid.XYToCell(Mathf.RoundToInt(pos.x), Mathf.RoundToInt(pos.y));
            if (!ConduitPathwayTracker.IsCellConnected(cell))
            {
                color.r = (byte)(color.r * 0.20f);
                color.g = (byte)(color.g * 0.20f);
                color.b = (byte)(color.b * 0.20f);
                color.a = (byte)(color.a * 0.38f);
            }
        }
    }
}
