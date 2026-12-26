using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

namespace OniUtils
{
    /// <summary>
    /// Handles Sort (Priority Linking) mode state, world-space task/edge picking,
    /// drag-and-click DAG edge creation, cycle rejection feedback, and edge deletion.
    /// </summary>
    public static class PrioritySortController
    {
        public static bool IsActive { get; private set; }
        public static int SelectedSourceId { get; private set; } = KPrefabID.InvalidInstanceID;
        public static bool IsDraggingLink { get; private set; }
        public static bool IsCtrlGroupMode { get; private set; }
        public static bool IsDraggingGroup { get; private set; }
        public static bool IsCtrlHeld => Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
        public static bool IsShiftHeld => Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
        public static int HoveredNodeId { get; private set; } = KPrefabID.InvalidInstanceID;
        public static Vector3 CurrentCursorWorldPos { get; private set; }

        public static bool HasHoveredEdge { get; private set; }
        public static DagUnit HoveredEdgeFromUnit { get; private set; } = DagUnit.Invalid;
        public static DagUnit HoveredEdgeToUnit { get; private set; } = DagUnit.Invalid;

        public static Vector3 ErrorFlashFromWorld { get; private set; }
        public static Vector3 ErrorFlashToWorld { get; private set; }
        public static float ErrorFlashEndTime { get; private set; }
        public static bool HasErrorFlash => Time.unscaledTime < ErrorFlashEndTime;

        private static readonly List<DagNodeVisual> scratchNodes = new List<DagNodeVisual>();
        private static readonly List<DagEdgeVisual> scratchEdges = new List<DagEdgeVisual>();
        private static readonly List<DagGroupVisual> scratchGroups = new List<DagGroupVisual>();
        private static readonly List<RaycastResult> uiRaycastResults = new List<RaycastResult>();
        private static int lastLeftDownFrame = -1;
        private static int lastLeftUpFrame = -1;

        public static void EnterSortMode()
        {
            if (PrioritizeTool.Instance == null
                || PlayerController.Instance == null
                || PlayerController.Instance.ActiveTool != PrioritizeTool.Instance)
            {
                return;
            }

            if (IsActive)
            {
                return;
            }

            PrioritizeTool.Instance.CancelDragging();
            if (PrioritizeTool.Instance.visualizer != null)
            {
                PrioritizeTool.Instance.visualizer.SetActive(false);
            }

            IsActive = true;
            ClearTransientSelection();
            PlayUiSound("HUD_Click");
            PriorityStatsPanel.RefreshSortState();
            PriorityOverlayView.RequestRedraw();
        }

        public static void ExitSortMode(bool playSound = false)
        {
            bool wasActive = IsActive;
            IsActive = false;
            ClearTransientSelection();

            if (wasActive && PrioritizeTool.Instance != null
                && PlayerController.Instance != null
                && PlayerController.Instance.ActiveTool == PrioritizeTool.Instance
                && PrioritizeTool.Instance.visualizer != null)
            {
                PrioritizeTool.Instance.visualizer.SetActive(PrioritizeTool.Instance.hasFocus);
            }

            if (wasActive && playSound)
            {
                PlayUiSound("Tile_Cancel");
            }

            PriorityStatsPanel.RefreshSortState();
            PriorityOverlayView.RequestRedraw();
        }

        public static void ToggleSortMode()
        {
            if (IsActive)
            {
                ExitSortMode(playSound: true);
            }
            else
            {
                EnterSortMode();
            }
        }

        public static void Reset()
        {
            IsActive = false;
            ClearTransientSelection();
            ErrorFlashEndTime = 0f;
            PrioritySortHotkeyHelper.Reset();
        }

        public static void OnActiveWorldChanged()
        {
            ClearTransientSelection();
        }

        public static void UpdateModifierState()
        {
            if (!IsActive)
            {
                return;
            }

            if (IsCtrlGroupMode && !IsDraggingGroup && !IsCtrlHeld)
            {
                IsCtrlGroupMode = false;
                SelectedSourceId = KPrefabID.InvalidInstanceID;
                PriorityOverlayView.RequestRedraw();
            }

            // ONI's PlayerController only dispatches OnLeftClickDown/Up for MouseLeft (Modifier.None)
            // and ShiftMouseLeft (Modifier.Shift); Ctrl+Mouse0 has no binding and is dropped upstream.
            if (IsCtrlHeld
                && !IsShiftHeld
                && Input.GetMouseButtonDown(0)
                && KInputManager.isFocused
                && PrioritizeTool.Instance != null
                && PrioritizeTool.Instance.enabled
                && PlayerController.Instance != null
                && PlayerController.Instance.ActiveTool == PrioritizeTool.Instance
                && !IsPointerOverUi())
            {
                OnLeftClickDown(PlayerController.GetCursorPos(KInputManager.GetMousePos()));
            }

            if ((IsDraggingLink || IsDraggingGroup) && (Input.GetMouseButtonUp(0) || !Input.GetMouseButton(0)))
            {
                OnLeftClickUp(PlayerController.GetCursorPos(KInputManager.GetMousePos()));
            }
        }

        private static bool IsPointerOverUi()
        {
            UnityEngine.EventSystems.EventSystem current = UnityEngine.EventSystems.EventSystem.current;
            if (current == null)
            {
                return false;
            }

            uiRaycastResults.Clear();
            PointerEventData eventData = new PointerEventData(current)
            {
                position = KInputManager.GetMousePos()
            };
            current.RaycastAll(eventData, uiRaycastResults);
            return uiRaycastResults.Count > 0;
        }

        /// <summary>
        /// Handles Right-Click (non-drag) or Escape while Sort Mode is active.
        /// First cancels any pending link/group source; otherwise exits Sort Mode without leaving PrioritizeTool.
        /// </summary>
        public static void TryHandleCancelInput()
        {
            if (!IsActive)
            {
                return;
            }

            if (IsDraggingLink || IsDraggingGroup || IsCtrlGroupMode || SelectedSourceId != KPrefabID.InvalidInstanceID)
            {
                IsDraggingLink = false;
                IsDraggingGroup = false;
                IsCtrlGroupMode = false;
                SelectedSourceId = KPrefabID.InvalidInstanceID;
                PlayUiSound("Tile_Cancel");
                PriorityOverlayView.RequestRedraw();
                return;
            }

            ExitSortMode(playSound: true);
        }

        public static void OnMouseMove(Vector3 cursorWorldPos)
        {
            if (!IsActive)
            {
                return;
            }

            CurrentCursorWorldPos = cursorWorldPos;
            HoveredNodeId = PickTaskAtWorldPos(cursorWorldPos);
            HasHoveredEdge = false;
            HoveredEdgeFromUnit = DagUnit.Invalid;
            HoveredEdgeToUnit = DagUnit.Invalid;

            if (IsDraggingGroup)
            {
                if (SelectedSourceId == KPrefabID.InvalidInstanceID)
                {
                    if (HoveredNodeId != KPrefabID.InvalidInstanceID)
                    {
                        SelectedSourceId = HoveredNodeId;
                        PlayUiSound("HUD_Click");
                    }
                }
                else if (HoveredNodeId != KPrefabID.InvalidInstanceID && HoveredNodeId != SelectedSourceId)
                {
                    DagGroupResult res = AttemptGroup(SelectedSourceId, HoveredNodeId, silentIfAlreadyGrouped: true);
                    if (res == DagGroupResult.Grouped || res == DagGroupResult.AlreadySameGroup)
                    {
                        SelectedSourceId = HoveredNodeId;
                    }
                }
                PriorityOverlayView.RequestRedraw();
                return;
            }

            if (!IsDraggingLink && !IsCtrlGroupMode && SelectedSourceId == KPrefabID.InvalidInstanceID)
            {
                bool shiftHeld = IsShiftHeld;
                if (shiftHeld || HoveredNodeId == KPrefabID.InvalidInstanceID)
                {
                    if (TryPickEdgeAtScreenPos(KInputManager.GetMousePos(), 10f, out DagUnit fromUnit, out DagUnit toUnit))
                    {
                        HasHoveredEdge = true;
                        HoveredEdgeFromUnit = fromUnit;
                        HoveredEdgeToUnit = toUnit;
                    }
                }
            }

            PriorityOverlayView.RequestRedraw();
        }

        public static void OnLeftClickDown(Vector3 cursorWorldPos)
        {
            if (!IsActive || Time.frameCount == lastLeftDownFrame)
            {
                return;
            }

            lastLeftDownFrame = Time.frameCount;

            CurrentCursorWorldPos = cursorWorldPos;
            HoveredNodeId = PickTaskAtWorldPos(cursorWorldPos);

            if (IsShiftHeld)
            {
                if (HoveredNodeId != KPrefabID.InvalidInstanceID)
                {
                    Vector3 fxPos = cursorWorldPos;
                    PriorityDagManager.TryGetNodeWorldGeometry(HoveredNodeId, out fxPos, out _, out _);

                    if (PriorityDagManager.TryGetGroupId(HoveredNodeId, out int groupId))
                    {
                        if (PriorityDagManager.DissolveGroup(groupId))
                        {
                            PlayUiSound("Tile_Cancel");
                            SpawnStatusPopFx(fxPos, "已解除分组");
                        }
                    }
                    else
                    {
                        int removed = PriorityDagManager.RemoveNode(HoveredNodeId);
                        if (removed > 0)
                        {
                            PlayUiSound("Tile_Cancel");
                            SpawnStatusPopFx(fxPos, "已清空任务连线");
                        }
                    }

                    SelectedSourceId = KPrefabID.InvalidInstanceID;
                    IsDraggingLink = false;
                    IsDraggingGroup = false;
                    IsCtrlGroupMode = false;
                    PriorityOverlayView.RequestRedraw();
                    return;
                }

                if (TryPickEdgeAtScreenPos(KInputManager.GetMousePos(), 10f, out DagUnit ef, out DagUnit et))
                {
                    PriorityDagManager.RemoveUnitEdge(ef, et);
                    PlayUiSound("Tile_Cancel");
                    SpawnStatusPopFx(cursorWorldPos, "已断开连线");
                    PriorityOverlayView.RequestRedraw();
                    return;
                }
                return;
            }

            if (IsCtrlHeld)
            {
                if (HoveredNodeId != KPrefabID.InvalidInstanceID)
                {
                    if (IsCtrlGroupMode && SelectedSourceId != KPrefabID.InvalidInstanceID && SelectedSourceId != HoveredNodeId)
                    {
                        DagGroupResult res = AttemptGroup(SelectedSourceId, HoveredNodeId, silentIfAlreadyGrouped: false);
                        if (res == DagGroupResult.Grouped || res == DagGroupResult.AlreadySameGroup)
                        {
                            SelectedSourceId = HoveredNodeId;
                        }
                        IsDraggingGroup = true;
                        IsDraggingLink = false;
                    }
                    else
                    {
                        SelectedSourceId = HoveredNodeId;
                        IsCtrlGroupMode = true;
                        IsDraggingGroup = true;
                        IsDraggingLink = false;
                        PlayUiSound("HUD_Click");
                    }

                    PriorityOverlayView.RequestRedraw();
                    return;
                }

                SelectedSourceId = KPrefabID.InvalidInstanceID;
                IsCtrlGroupMode = true;
                IsDraggingGroup = true;
                IsDraggingLink = false;
                PriorityOverlayView.RequestRedraw();
                return;
            }

            if (IsCtrlGroupMode)
            {
                IsCtrlGroupMode = false;
                IsDraggingGroup = false;
                SelectedSourceId = KPrefabID.InvalidInstanceID;
            }

            if (SelectedSourceId != KPrefabID.InvalidInstanceID)
            {
                if (HoveredNodeId != KPrefabID.InvalidInstanceID && HoveredNodeId != SelectedSourceId)
                {
                    AttemptLink(SelectedSourceId, HoveredNodeId);
                    SelectedSourceId = KPrefabID.InvalidInstanceID;
                    IsDraggingLink = false;
                    PriorityOverlayView.RequestRedraw();
                    return;
                }

                SelectedSourceId = KPrefabID.InvalidInstanceID;
                IsDraggingLink = false;
                PlayUiSound("Tile_Cancel");
                PriorityOverlayView.RequestRedraw();
                return;
            }

            if (HoveredNodeId != KPrefabID.InvalidInstanceID)
            {
                SelectedSourceId = HoveredNodeId;
                IsDraggingLink = true;
                PlayUiSound("HUD_Click");
                PriorityOverlayView.RequestRedraw();
                return;
            }

            if (TryPickEdgeAtScreenPos(KInputManager.GetMousePos(), 10f, out DagUnit edgeFrom, out DagUnit edgeTo))
            {
                PriorityDagManager.RemoveUnitEdge(edgeFrom, edgeTo);
                PlayUiSound("Tile_Cancel");
                SpawnStatusPopFx(cursorWorldPos, "已断开连线");
                PriorityOverlayView.RequestRedraw();
            }
        }

        public static void OnLeftClickUp(Vector3 cursorWorldPos)
        {
            if (!IsActive || Time.frameCount == lastLeftUpFrame)
            {
                return;
            }

            lastLeftUpFrame = Time.frameCount;

            if (IsDraggingGroup)
            {
                IsDraggingGroup = false;
                CurrentCursorWorldPos = cursorWorldPos;
                if (!IsCtrlHeld || SelectedSourceId == KPrefabID.InvalidInstanceID)
                {
                    IsCtrlGroupMode = false;
                    SelectedSourceId = KPrefabID.InvalidInstanceID;
                }
                PriorityOverlayView.RequestRedraw();
                return;
            }

            if (!IsDraggingLink)
            {
                return;
            }

            IsDraggingLink = false;
            CurrentCursorWorldPos = cursorWorldPos;
            int targetId = PickTaskAtWorldPos(cursorWorldPos);

            if (targetId != KPrefabID.InvalidInstanceID && targetId != SelectedSourceId)
            {
                AttemptLink(SelectedSourceId, targetId);
                SelectedSourceId = KPrefabID.InvalidInstanceID;
                PriorityOverlayView.RequestRedraw();
                return;
            }

            if (targetId == SelectedSourceId)
            {
                // Keep source selected so the player can Click-A, pan camera, then Click-B.
                PriorityOverlayView.RequestRedraw();
                return;
            }

            // Released on empty space: cancel only if dragged away from the source node.
            if (PriorityDagManager.TryGetNodeWorldGeometry(SelectedSourceId, out Vector3 srcCenter, out _, out _))
            {
                float dist = Vector2.Distance(new Vector2(srcCenter.x, srcCenter.y), new Vector2(cursorWorldPos.x, cursorWorldPos.y));
                if (dist > 0.5f)
                {
                    SelectedSourceId = KPrefabID.InvalidInstanceID;
                }
            }
            else
            {
                SelectedSourceId = KPrefabID.InvalidInstanceID;
            }

            PriorityOverlayView.RequestRedraw();
        }

        private static DagGroupResult AttemptGroup(int nodeA, int nodeB, bool silentIfAlreadyGrouped)
        {
            Vector3 fromWorld = CurrentCursorWorldPos;
            Vector3 toWorld = CurrentCursorWorldPos;
            PriorityDagManager.TryGetNodeWorldGeometry(nodeA, out fromWorld, out _, out _);
            PriorityDagManager.TryGetNodeWorldGeometry(nodeB, out toWorld, out _, out _);

            DagGroupResult result = PriorityDagManager.TryGroupNodes(nodeA, nodeB);
            switch (result)
            {
                case DagGroupResult.Grouped:
                    PriorityScreen.PlayPriorityConfirmSound(new PrioritySetting(PriorityScreen.PriorityClass.basic, 5));
                    SpawnStatusPopFx(toWorld, "已加入分组");
                    break;
                case DagGroupResult.AlreadySameGroup:
                    if (!silentIfAlreadyGrouped)
                    {
                        PlayUiSound("Negative");
                        SpawnStatusPopFx(toWorld, "已在同一分组");
                    }
                    break;
                case DagGroupResult.CycleDetected:
                    PlayUiSound("Negative");
                    ErrorFlashFromWorld = fromWorld;
                    ErrorFlashToWorld = toWorld;
                    ErrorFlashEndTime = Time.unscaledTime + 0.65f;
                    SpawnStatusPopFx(toWorld, "存在依赖路径，合并将形成环路!");
                    break;
                case DagGroupResult.CrossWorld:
                    PlayUiSound("Negative");
                    SpawnStatusPopFx(toWorld, "不能跨小行星分组");
                    break;
                default:
                    if (!silentIfAlreadyGrouped)
                    {
                        PlayUiSound("Negative");
                    }
                    break;
            }

            return result;
        }

        private static void AttemptLink(int fromId, int toId)
        {
            Vector3 fromWorld = CurrentCursorWorldPos;
            Vector3 toWorld = CurrentCursorWorldPos;
            PriorityDagManager.TryGetNodeWorldGeometry(fromId, out fromWorld, out _, out _);
            PriorityDagManager.TryGetNodeWorldGeometry(toId, out toWorld, out _, out _);

            DagAddResult result = PriorityDagManager.TryAddEdge(fromId, toId);
            switch (result)
            {
                case DagAddResult.Added:
                    PriorityScreen.PlayPriorityConfirmSound(new PrioritySetting(PriorityScreen.PriorityClass.basic, 7));
                    SpawnStatusPopFx(toWorld, "已连线");
                    break;
                case DagAddResult.CycleDetected:
                    PlayUiSound("Negative");
                    ErrorFlashFromWorld = fromWorld;
                    ErrorFlashToWorld = toWorld;
                    ErrorFlashEndTime = Time.unscaledTime + 0.65f;
                    SpawnStatusPopFx(toWorld, "检测到环路，无法连接!");
                    break;
                case DagAddResult.SelfLoop:
                    PlayUiSound("Negative");
                    SpawnStatusPopFx(toWorld, fromId == toId ? "不能连接自身" : "同组任务无需连线");
                    break;
                case DagAddResult.Duplicate:
                    PlayUiSound("Negative");
                    SpawnStatusPopFx(toWorld, "连线已存在");
                    break;
                case DagAddResult.CrossWorld:
                    PlayUiSound("Negative");
                    SpawnStatusPopFx(toWorld, "不能跨小行星连线");
                    break;
                default:
                    PlayUiSound("Negative");
                    break;
            }
        }

        public static int PickTaskAtWorldPos(Vector3 worldPos)
        {
            if (ClusterManager.Instance == null || Components.Prioritizables == null || PrioritizeTool.Instance == null)
            {
                return KPrefabID.InvalidInstanceID;
            }

            int activeWorldId = ClusterManager.Instance.activeWorldId;
            PrioritizeTool tool = PrioritizeTool.Instance;

            int bestId = KPrefabID.InvalidInstanceID;
            bool bestIsPlacer = false;
            float bestDistSqr = float.MaxValue;

            List<Prioritizable> items = Components.Prioritizables.Items;
            for (int i = 0; i < items.Count; i++)
            {
                Prioritizable p = items[i];
                if (p == null || !p.showIcon || !p.IsPrioritizable())
                {
                    continue;
                }

                if (p.GetMyWorldId() != activeWorldId)
                {
                    continue;
                }

                if (p.GetComponent<MinionIdentity>() != null)
                {
                    continue;
                }

                int cell = Grid.PosToCell(p);
                if (!Grid.IsValidCell(cell) || !Grid.IsVisible(cell))
                {
                    continue;
                }

                KPrefabID pid = p.GetComponent<KPrefabID>();
                if (pid == null || pid.InstanceID == KPrefabID.InvalidInstanceID)
                {
                    continue;
                }

                if (!tool.IsActiveLayer(tool.GetFilterLayerFromGameObject(p.gameObject)))
                {
                    continue;
                }

                PriorityStatsAnalyzer.GetTaskWorldGeometry(p, cell, out Vector3 center, out Vector3 min, out Vector3 max);

                const float pad = 0.15f;
                bool insideBounds = worldPos.x >= min.x - pad && worldPos.x <= max.x + pad
                    && worldPos.y >= min.y - pad && worldPos.y <= max.y + pad;

                float dx = worldPos.x - center.x;
                float dy = worldPos.y - center.y;
                float distSqr = dx * dx + dy * dy;

                if (!insideBounds && distSqr > 0.75f * 0.75f)
                {
                    continue;
                }

                bool isPlacer = IsOrderPlacer(p);
                if (bestId == KPrefabID.InvalidInstanceID
                    || (isPlacer && !bestIsPlacer)
                    || (isPlacer == bestIsPlacer && distSqr < bestDistSqr))
                {
                    bestId = pid.InstanceID;
                    bestIsPlacer = isPlacer;
                    bestDistSqr = distSqr;
                }
            }

            return bestId;
        }

        public static bool TryPickEdgeAtScreenPos(Vector2 screenPos, float thresholdPx, out DagUnit fromUnit, out DagUnit toUnit)
        {
            fromUnit = DagUnit.Invalid;
            toUnit = DagUnit.Invalid;

            if (ClusterManager.Instance == null || Camera.main == null)
            {
                return false;
            }

            PriorityDagManager.GetActiveWorldVisuals(ClusterManager.Instance.activeWorldId, scratchNodes, scratchEdges, scratchGroups);
            if (scratchEdges.Count == 0)
            {
                return false;
            }

            Vector2 cursorPickPos = screenPos;
            bool useLocal = PriorityOverlayView.TryScreenToLocal(screenPos, out Vector2 cursorLocal);
            if (useLocal)
            {
                cursorPickPos = cursorLocal;
            }

            Camera cam = Camera.main;
            float bestDistSqr = thresholdPx * thresholdPx;
            bool found = false;

            const int samples = 12;
            for (int i = 0; i < scratchEdges.Count; i++)
            {
                DagEdgeVisual edge = scratchEdges[i];
                Vector2 a;
                Vector2 b;

                if (useLocal)
                {
                    if (!PriorityOverlayView.TryWorldToLocal(edge.FromWorld, out a, out _)
                        || !PriorityOverlayView.TryWorldToLocal(edge.ToWorld, out b, out _))
                    {
                        continue;
                    }
                }
                else
                {
                    Vector3 sFrom3 = cam.WorldToScreenPoint(edge.FromWorld);
                    Vector3 sTo3 = cam.WorldToScreenPoint(edge.ToWorld);
                    if (sFrom3.z < 0f || sTo3.z < 0f)
                    {
                        continue;
                    }
                    a = new Vector2(sFrom3.x, sFrom3.y);
                    b = new Vector2(sTo3.x, sTo3.y);
                }

                Vector2 ctrl = ComputeEdgeControlPoint(a, b, 24f);

                Vector2 prev = a;
                for (int s = 1; s <= samples; s++)
                {
                    float t = s / (float)samples;
                    Vector2 cur = EvaluateQuadraticBezier(a, ctrl, b, t);
                    float dSqr = DistancePointToSegmentSqr(cursorPickPos, prev, cur);
                    if (dSqr < bestDistSqr)
                    {
                        bestDistSqr = dSqr;
                        fromUnit = edge.FromUnit;
                        toUnit = edge.ToUnit;
                        found = true;
                    }
                    prev = cur;
                }
            }

            return found;
        }

        internal static Vector2 ComputeEdgeControlPoint(Vector2 start, Vector2 end, float maxArch)
        {
            Vector2 delta = end - start;
            float dist = delta.magnitude;
            if (dist < 0.001f)
            {
                return (start + end) * 0.5f;
            }

            Vector2 perp = new Vector2(-delta.y / dist, delta.x / dist);
            float arch = Mathf.Min(maxArch, dist * 0.14f);
            return (start + end) * 0.5f + perp * arch;
        }

        internal static Vector2 EvaluateQuadraticBezier(Vector2 p0, Vector2 p1, Vector2 p2, float t)
        {
            float u = 1f - t;
            return u * u * p0 + 2f * u * t * p1 + t * t * p2;
        }

        private static float DistancePointToSegmentSqr(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float lenSqr = ab.sqrMagnitude;
            if (lenSqr < 0.0001f)
            {
                return (p - a).sqrMagnitude;
            }

            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / lenSqr);
            Vector2 proj = a + ab * t;
            return (p - proj).sqrMagnitude;
        }

        private static bool IsOrderPlacer(Prioritizable p)
        {
            if (p.GetComponent<Diggable>() != null
                || p.GetComponent<Constructable>() != null
                || p.GetComponent<Moppable>() != null
                || p.GetComponent<Clearable>() != null)
            {
                return true;
            }

            return (p.TryGetComponent<Deconstructable>(out Deconstructable dec) && dec.IsMarkedForDeconstruction())
                || (p.TryGetComponent<Demolishable>(out Demolishable dem) && dem.chore != null);
        }

        private static void ClearTransientSelection()
        {
            SelectedSourceId = KPrefabID.InvalidInstanceID;
            IsDraggingLink = false;
            IsCtrlGroupMode = false;
            IsDraggingGroup = false;
            HoveredNodeId = KPrefabID.InvalidInstanceID;
            HasHoveredEdge = false;
            HoveredEdgeFromUnit = DagUnit.Invalid;
            HoveredEdgeToUnit = DagUnit.Invalid;
        }

        private static void PlayUiSound(string soundName)
        {
            string sound = GlobalAssets.GetSound(soundName);
            if (!string.IsNullOrEmpty(sound))
            {
                KMonoBehaviour.PlaySound(sound);
            }
        }

        private static void SpawnStatusPopFx(Vector3 worldPos, string text)
        {
            if (PopFXManager.Instance == null)
            {
                return;
            }

            Sprite icon = PopFXManager.Instance.sprite_Plus;
            PopFXManager.Instance.SpawnFX(icon, text, null, worldPos, 1.4f, false, true);
        }
    }
}
