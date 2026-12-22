using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace OniUtils
{
    /// <summary>
    /// Renders on-screen priority tracking highlights, clustered clickable off-screen edge indicators,
    /// WCC-colored DAG visualization, and live Sort Mode linking previews on the overlay canvas.
    /// </summary>
    public static class PriorityOverlayView
    {
        private const int MaxEdgeIndicators = 24;
        private const int SectorCount = 24;

        private static GameObject root;
        private static RectTransform overlayRect;
        private static Canvas overlayCanvas;
        private static PriorityOverlayGraphic graphic;
        private static PriorityOverlayUpdater updater;
        private static TMP_FontAsset cachedFont;

        private static readonly List<EdgeIndicator> edgePool = new List<EdgeIndicator>();
        private static readonly List<DagNodeVisual> nodeBuffer = new List<DagNodeVisual>();
        private static readonly List<DagEdgeVisual> edgeBuffer = new List<DagEdgeVisual>();
        private static readonly List<DagGroupVisual> groupBuffer = new List<DagGroupVisual>();

        private static readonly List<OffscreenCluster> sectorClusters = new List<OffscreenCluster>(SectorCount);
        private static bool graphicDirty;

        public static bool IsVisible => root != null && root.activeSelf;

        private sealed class EdgeIndicator
        {
            public GameObject Root;
            public RectTransform Rect;
            public RectTransform ArrowPivot;
            public TriangleArrowGraphic ArrowGraphic;
            public Image BadgeBg;
            public TextMeshProUGUI BadgeText;
            public Button Button;
            public Vector3 TargetWorldPos;
        }

        private struct OffscreenCluster
        {
            public int Count;
            public Vector2 DirSum;
            public Vector3 RepresentativeWorldPos;
            public float BestDistSqr;
        }

        public static void SetFontHint(TMP_FontAsset font)
        {
            if (font != null)
            {
                cachedFont = font;
            }
        }

        public static void Show()
        {
            EnsureCreated();
            if (root != null)
            {
                root.SetActive(true);
                EnsureBehindStatsPanel();
                RequestRedraw();
            }
        }

        public static void Hide()
        {
            if (root != null)
            {
                root.SetActive(false);
            }

            for (int i = 0; i < edgePool.Count; i++)
            {
                if (edgePool[i].Root != null)
                {
                    edgePool[i].Root.SetActive(false);
                }
            }
        }

        public static void Destroy()
        {
            edgePool.Clear();
            nodeBuffer.Clear();
            edgeBuffer.Clear();
            groupBuffer.Clear();

            if (root != null)
            {
                UnityEngine.Object.Destroy(root);
                root = null;
            }

            overlayRect = null;
            overlayCanvas = null;
            graphic = null;
            updater = null;
        }

        public static void OnActiveWorldChanged()
        {
            RequestRedraw();
        }

        public static void RequestRedraw()
        {
            graphicDirty = true;
            if (graphic != null && root != null && root.activeInHierarchy)
            {
                graphic.SetVerticesDirty();
            }
        }

        internal static void EnsureBehindStatsPanel()
        {
            if (root == null)
            {
                return;
            }

            Transform panelT = PriorityStatsPanel.GetRootTransform();
            if (panelT != null && panelT.parent == root.transform.parent)
            {
                int panelIdx = panelT.GetSiblingIndex();
                int myIdx = root.transform.GetSiblingIndex();
                if (myIdx > panelIdx)
                {
                    root.transform.SetSiblingIndex(panelIdx);
                }
            }
        }

        internal static bool TryWorldToLocal(Vector3 worldPos, out Vector2 localPos, out Vector3 screenPos)
        {
            localPos = Vector2.zero;
            screenPos = Vector3.zero;

            Camera cam = Camera.main;
            if (cam == null || overlayRect == null)
            {
                return false;
            }

            screenPos = cam.WorldToScreenPoint(worldPos);
            if (screenPos.z < 0f)
            {
                return false;
            }

            Camera uiCam = GetUiCamera();
            return RectTransformUtility.ScreenPointToLocalPointInRectangle(overlayRect, screenPos, uiCam, out localPos);
        }

        internal static bool TryScreenToLocal(Vector2 screenPos, out Vector2 localPos)
        {
            localPos = Vector2.zero;
            if (overlayRect == null)
            {
                return false;
            }

            return RectTransformUtility.ScreenPointToLocalPointInRectangle(overlayRect, screenPos, GetUiCamera(), out localPos);
        }

        private static Camera GetUiCamera()
        {
            if (overlayCanvas == null || overlayCanvas.renderMode == RenderMode.ScreenSpaceOverlay)
            {
                return null;
            }
            return overlayCanvas.worldCamera;
        }

        private static void EnsureCreated()
        {
            if (root != null)
            {
                return;
            }

            if (GameScreenManager.Instance == null || GameScreenManager.Instance.ssOverlayCanvas == null)
            {
                return;
            }

            if (cachedFont == null)
            {
                LocText sample = UnityEngine.Object.FindFirstObjectByType<LocText>(FindObjectsInactive.Include);
                if (sample != null) cachedFont = sample.font;
            }

            GameObject canvasGo = GameScreenManager.Instance.ssOverlayCanvas;
            overlayCanvas = canvasGo.GetComponent<Canvas>();

            root = new GameObject("OniUtils_PriorityOverlay", typeof(RectTransform));
            root.transform.SetParent(canvasGo.transform, false);

            overlayRect = root.GetComponent<RectTransform>();
            overlayRect.anchorMin = Vector2.zero;
            overlayRect.anchorMax = Vector2.one;
            overlayRect.offsetMin = Vector2.zero;
            overlayRect.offsetMax = Vector2.zero;

            GameObject graphicGo = new GameObject("CanvasGraphic", typeof(RectTransform), typeof(CanvasRenderer), typeof(PriorityOverlayGraphic));
            graphicGo.transform.SetParent(root.transform, false);
            RectTransform gRt = graphicGo.GetComponent<RectTransform>();
            gRt.anchorMin = Vector2.zero;
            gRt.anchorMax = Vector2.one;
            gRt.offsetMin = Vector2.zero;
            gRt.offsetMax = Vector2.zero;

            graphic = graphicGo.GetComponent<PriorityOverlayGraphic>();
            graphic.raycastTarget = false;

            updater = root.AddComponent<PriorityOverlayUpdater>();

            BuildEdgeIndicatorPool();
            root.SetActive(false);
        }

        private static void BuildEdgeIndicatorPool()
        {
            edgePool.Clear();

            for (int i = 0; i < MaxEdgeIndicators; i++)
            {
                GameObject itemGo = new GameObject("EdgeIndicator_" + i, typeof(RectTransform), typeof(Image), typeof(Button));
                itemGo.transform.SetParent(root.transform, false);

                RectTransform rt = itemGo.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(0.5f, 0.5f);
                rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(38f, 38f);

                Image badgeBg = itemGo.GetComponent<Image>();
                badgeBg.color = new Color(0.08f, 0.10f, 0.14f, 0.90f);
                badgeBg.raycastTarget = true;

                // Rotating arrow container positioned cleanly around the badge
                GameObject arrowGo = new GameObject("Arrow", typeof(RectTransform), typeof(CanvasRenderer), typeof(TriangleArrowGraphic));
                arrowGo.transform.SetParent(itemGo.transform, false);
                RectTransform arrowRt = arrowGo.GetComponent<RectTransform>();
                arrowRt.anchorMin = new Vector2(0.5f, 0.5f);
                arrowRt.anchorMax = new Vector2(0.5f, 0.5f);
                arrowRt.pivot = new Vector2(0.5f, 0.5f);
                arrowRt.sizeDelta = new Vector2(56f, 56f);
                TriangleArrowGraphic arrowG = arrowGo.GetComponent<TriangleArrowGraphic>();
                arrowG.raycastTarget = false;

                // Compact count / priority label
                GameObject lblGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
                lblGo.transform.SetParent(itemGo.transform, false);
                RectTransform lRt = lblGo.GetComponent<RectTransform>();
                lRt.anchorMin = Vector2.zero;
                lRt.anchorMax = Vector2.one;
                lRt.offsetMin = Vector2.zero;
                lRt.offsetMax = Vector2.zero;

                TextMeshProUGUI tmp = lblGo.GetComponent<TextMeshProUGUI>();
                if (cachedFont != null) tmp.font = cachedFont;
                tmp.fontSize = 11.5f;
                tmp.fontStyle = FontStyles.Bold;
                tmp.alignment = TextAlignmentOptions.Center;
                tmp.color = Color.white;
                tmp.raycastTarget = false;

                EdgeIndicator ind = new EdgeIndicator
                {
                    Root = itemGo,
                    Rect = rt,
                    ArrowPivot = arrowRt,
                    ArrowGraphic = arrowG,
                    BadgeBg = badgeBg,
                    BadgeText = tmp,
                    Button = itemGo.GetComponent<Button>()
                };

                ind.Button.targetGraphic = badgeBg;
                EdgeIndicator captured = ind;
                ind.Button.onClick.AddListener(() =>
                {
                    if (CameraController.Instance != null)
                    {
                        CameraController.Instance.CameraGoTo(captured.TargetWorldPos, 2f, true);
                    }
                    string sound = GlobalAssets.GetSound("HUD_Click");
                    if (!string.IsNullOrEmpty(sound))
                    {
                        KMonoBehaviour.PlaySound(sound);
                    }
                });

                itemGo.SetActive(false);
                edgePool.Add(ind);
            }
        }

        private static void UpdateOffscreenIndicators(int activeWorldId, out int onScreenCount, out int offScreenCount)
        {
            onScreenCount = 0;
            offScreenCount = 0;

            for (int i = 0; i < edgePool.Count; i++)
            {
                edgePool[i].Root.SetActive(false);
            }

            if (!PriorityStatsPanel.HasActiveTracking || overlayRect == null || Camera.main == null)
            {
                return;
            }

            List<PriorityTaskEntry> tracked = PriorityStatsPanel.GetTrackedItems();
            if (tracked == null || tracked.Count == 0)
            {
                return;
            }

            sectorClusters.Clear();
            for (int i = 0; i < SectorCount; i++)
            {
                sectorClusters.Add(default);
            }

            Rect rect = overlayRect.rect;
            float left = rect.xMin + 44f;
            float right = rect.xMax - 44f;
            float bottom = rect.yMin + 96f;
            float top = rect.yMax - 72f;

            bool hasPanelRect = PriorityStatsPanel.TryGetPanelLocalBounds(overlayRect, out Rect panelLocal);
            Color accentColor = PriorityStatsPanel.TrackedPriority.Value.GetAccentColor();
            string shortLabel = PriorityStatsPanel.TrackedPriority.Value.GetShortLabel();
            string singleBadge = PriorityStatsPanel.TrackedPriority.Value.IsTopPriority ? shortLabel : "P" + shortLabel;

            for (int i = 0; i < tracked.Count; i++)
            {
                PriorityTaskEntry entry = tracked[i];
                if (entry.Prioritizable == null || entry.Prioritizable.GetMyWorldId() != activeWorldId)
                {
                    continue;
                }

                if (!TryWorldToLocal(entry.WorldCenter, out Vector2 localPos, out _))
                {
                    continue;
                }

                if (rect.Contains(localPos))
                {
                    onScreenCount++;
                    continue;
                }

                offScreenCount++;
                Vector2 dir = localPos.normalized;
                if (dir.sqrMagnitude < 0.0001f)
                {
                    dir = Vector2.right;
                }

                float angle = Mathf.Atan2(dir.y, dir.x); // -pi .. pi
                if (angle < 0f) angle += Mathf.PI * 2f;
                int sector = Mathf.Clamp(Mathf.FloorToInt(angle / (Mathf.PI * 2f) * SectorCount), 0, SectorCount - 1);

                OffscreenCluster cluster = sectorClusters[sector];
                cluster.Count++;
                cluster.DirSum += dir;

                float distSqr = localPos.sqrMagnitude;
                if (cluster.Count == 1 || distSqr < cluster.BestDistSqr)
                {
                    cluster.BestDistSqr = distSqr;
                    cluster.RepresentativeWorldPos = entry.WorldCenter;
                }
                sectorClusters[sector] = cluster;
            }

            int poolIdx = 0;
            for (int s = 0; s < SectorCount && poolIdx < edgePool.Count; s++)
            {
                OffscreenCluster cluster = sectorClusters[s];
                if (cluster.Count <= 0)
                {
                    continue;
                }

                Vector2 dir = cluster.DirSum.normalized;
                if (dir.sqrMagnitude < 0.0001f)
                {
                    continue;
                }

                Vector2 edgePos = IntersectRayWithRect(dir, left, right, bottom, top);

                // Keep indicators from hiding behind the right-side PriorityStatsPanel.
                if (hasPanelRect
                    && edgePos.y >= panelLocal.yMin - 24f
                    && edgePos.y <= panelLocal.yMax + 24f
                    && edgePos.x > panelLocal.xMin - 30f)
                {
                    edgePos.x = panelLocal.xMin - 30f;
                }

                EdgeIndicator ind = edgePool[poolIdx++];
                ind.TargetWorldPos = cluster.RepresentativeWorldPos;
                ind.Rect.anchoredPosition = edgePos;

                float deg = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
                ind.ArrowPivot.localRotation = Quaternion.Euler(0f, 0f, deg);
                ind.ArrowGraphic.ArrowColor = accentColor;
                ind.ArrowGraphic.SetVerticesDirty();

                ind.BadgeText.text = cluster.Count > 1 ? "×" + cluster.Count : singleBadge;
                ind.BadgeText.color = accentColor;
                ind.BadgeBg.color = new Color(0.08f, 0.10f, 0.14f, 0.92f);

                ind.Root.SetActive(true);
            }
        }

        private static Vector2 IntersectRayWithRect(Vector2 dir, float left, float right, float bottom, float top)
        {
            float tx = float.MaxValue;
            float ty = float.MaxValue;

            if (dir.x > 0.0001f) tx = right / dir.x;
            else if (dir.x < -0.0001f) tx = left / dir.x;

            if (dir.y > 0.0001f) ty = top / dir.y;
            else if (dir.y < -0.0001f) ty = bottom / dir.y;

            float t = Mathf.Min(tx, ty);
            if (t >= float.MaxValue * 0.5f)
            {
                t = 0f;
            }

            return new Vector2(
                Mathf.Clamp(dir.x * t, left, right),
                Mathf.Clamp(dir.y * t, bottom, top));
        }

        private sealed class PriorityOverlayUpdater : MonoBehaviour
        {
            private float nextStatsRefreshTime;
            private float nextPruneTime;

            private void Update()
            {
                if (ClusterManager.Instance == null || PrioritizeTool.Instance == null)
                {
                    return;
                }

                int activeWorldId = ClusterManager.Instance.activeWorldId;
                float now = Time.unscaledTime;

                if (now >= nextPruneTime)
                {
                    nextPruneTime = now + 0.5f;
                    PriorityDagManager.ValidateAndPruneNodes();
                }

                if (PriorityStatsPanel.NeedsRefresh || now >= nextStatsRefreshTime)
                {
                    nextStatsRefreshTime = now + 0.35f;
                    PriorityStatsPanel.RefreshNow();
                }

                PrioritySortController.UpdateModifierState();

                UpdateOffscreenIndicators(activeWorldId, out int onScreen, out int offScreen);
                PriorityStatsPanel.UpdateTrackingCounts(onScreen, offScreen);

                // Animate tracking pulses, DAG flow diamonds, group visuals, hover previews, or error flashes.
                bool shouldAnimate = graphicDirty
                    || PriorityStatsPanel.HasActiveTracking
                    || PriorityDagManager.TotalEdgeCount > 0
                    || PriorityDagManager.TotalGroupCount > 0
                    || PrioritySortController.IsActive
                    || PrioritySortController.HasErrorFlash;

                if (shouldAnimate && graphic != null)
                {
                    graphicDirty = false;
                    graphic.SetVerticesDirty();
                }
            }
        }

        private sealed class TriangleArrowGraphic : MaskableGraphic
        {
            public Color ArrowColor = Color.white;

            protected override void OnPopulateMesh(VertexHelper vh)
            {
                vh.Clear();
                float r = rectTransform.rect.width * 0.5f;
                // Outer dark backing pointer pointing right (+X)
                Vector2 tipOut = new Vector2(r + 2f, 0f);
                Vector2 topOut = new Vector2(r - 12f, 10.5f);
                Vector2 botOut = new Vector2(r - 12f, -10.5f);
                AddTriangle(vh, tipOut, topOut, botOut, new Color(0f, 0f, 0f, 0.85f));

                // Inner colored pointer
                Vector2 tip = new Vector2(r - 0.5f, 0f);
                Vector2 top = new Vector2(r - 10.5f, 7.5f);
                Vector2 bot = new Vector2(r - 10.5f, -7.5f);
                AddTriangle(vh, tip, top, bot, ArrowColor);
            }
        }

        private sealed class PriorityOverlayGraphic : MaskableGraphic
        {
            private const int CurveSegments = 12;
            private static readonly Color DarkOutline = new Color(0f, 0f, 0f, 0.72f);

            protected override void OnPopulateMesh(VertexHelper vh)
            {
                vh.Clear();

                if (ClusterManager.Instance == null || Camera.main == null || overlayRect == null)
                {
                    return;
                }

                int activeWorldId = ClusterManager.Instance.activeWorldId;
                Rect viewRect = overlayRect.rect;
                float now = Time.unscaledTime;

                // Pass 1: On-screen tracking highlights (ONI blueprint style)
                if (PriorityStatsPanel.HasActiveTracking)
                {
                    DrawTrackingHighlights(vh, activeWorldId, viewRect, now);
                }

                // Pass 2: WCC-colored DAG groups, edges, and nodes (always shown in Priority Management mode)
                PriorityDagManager.GetActiveWorldVisuals(activeWorldId, nodeBuffer, edgeBuffer, groupBuffer);
                if (groupBuffer.Count > 0)
                {
                    DrawDagGroups(vh, viewRect);
                }
                if (edgeBuffer.Count > 0 || nodeBuffer.Count > 0)
                {
                    DrawDagEdges(vh, viewRect, now);
                    DrawDagNodes(vh, viewRect);
                }

                // Pass 3: Sort Mode hover highlights, live link preview, and cycle error flash
                if (PrioritySortController.IsActive || PrioritySortController.HasErrorFlash)
                {
                    DrawSortModeOverlay(vh, now);
                }
            }

            private static void DrawTrackingHighlights(VertexHelper vh, int activeWorldId, Rect viewRect, float now)
            {
                List<PriorityTaskEntry> tracked = PriorityStatsPanel.GetTrackedItems();
                if (tracked == null || tracked.Count == 0)
                {
                    return;
                }

                float pulse = 0.5f + 0.5f * Mathf.Sin(now * 5.2f);
                Color accent = PriorityStatsPanel.TrackedPriority.Value.GetAccentColor();
                Color fillCol = new Color(accent.r, accent.g, accent.b, 0.10f + 0.12f * pulse);
                Color frameCol = new Color(accent.r, accent.g, accent.b, 0.52f + 0.25f * pulse);
                Color bracketCol = new Color(
                    Mathf.Lerp(accent.r, 1f, 0.18f),
                    Mathf.Lerp(accent.g, 1f, 0.18f),
                    Mathf.Lerp(accent.b, 1f, 0.18f),
                    0.95f);

                float expand = 1.5f + 2.5f * pulse;

                for (int i = 0; i < tracked.Count; i++)
                {
                    PriorityTaskEntry entry = tracked[i];
                    if (entry.Prioritizable == null || entry.Prioritizable.GetMyWorldId() != activeWorldId)
                    {
                        continue;
                    }

                    if (!TryWorldToLocal(entry.WorldMin, out Vector2 lMin, out _)
                        || !TryWorldToLocal(entry.WorldMax, out Vector2 lMax, out _))
                    {
                        continue;
                    }

                    float xMin = Mathf.Min(lMin.x, lMax.x);
                    float xMax = Mathf.Max(lMin.x, lMax.x);
                    float yMin = Mathf.Min(lMin.y, lMax.y);
                    float yMax = Mathf.Max(lMin.y, lMax.y);

                    Vector2 center = new Vector2((xMin + xMax) * 0.5f, (yMin + yMax) * 0.5f);
                    float halfW = Mathf.Max(13f, (xMax - xMin) * 0.5f);
                    float halfH = Mathf.Max(13f, (yMax - yMin) * 0.5f);

                    Rect box = new Rect(center.x - halfW, center.y - halfH, halfW * 2f, halfH * 2f);
                    if (!box.Overlaps(viewRect))
                    {
                        continue;
                    }

                    // Translucent inner fill
                    AddRect(vh, box.xMin, box.yMin, box.xMax, box.yMax, fillCol);

                    // Thin inner border
                    AddRectOutline(vh, box.xMin, box.yMin, box.xMax, box.yMax, 1.4f, frameCol);

                    // 4 crisp corner L-brackets with dark shadow backing
                    float bxMin = box.xMin - expand;
                    float bxMax = box.xMax + expand;
                    float byMin = box.yMin - expand;
                    float byMax = box.yMax + expand;
                    float armLen = Mathf.Clamp(Mathf.Min(halfW, halfH) * 0.55f, 7f, 16f);
                    AddCornerBrackets(vh, bxMin, byMin, bxMax, byMax, armLen, 2.8f, bracketCol, DarkOutline);
                }
            }

            private static void DrawDagGroups(VertexHelper vh, Rect viewRect)
            {
                bool isSort = PrioritySortController.IsActive;
                bool shiftHeld = isSort && PrioritySortController.IsShiftHeld;
                int hoverGroupId = 0;
                if (shiftHeld && PrioritySortController.HoveredNodeId != KPrefabID.InvalidInstanceID)
                {
                    PriorityDagManager.TryGetGroupId(PrioritySortController.HoveredNodeId, out hoverGroupId);
                }

                List<Vector2> centers = new List<Vector2>();
                for (int g = 0; g < groupBuffer.Count; g++)
                {
                    DagGroupVisual group = groupBuffer[g];
                    bool shiftHoverDissolve = shiftHeld && hoverGroupId == group.GroupId;
                    Color baseCol = shiftHoverDissolve ? new Color(1.00f, 0.28f, 0.32f, 1f) : group.WccColor;
                    Color fillCol = new Color(baseCol.r, baseCol.g, baseCol.b, shiftHoverDissolve ? 0.20f : 0.13f);
                    Color outlineCol = new Color(baseCol.r, baseCol.g, baseCol.b, 0.90f);

                    centers.Clear();
                    int count = group.MemberIds.Count;
                    for (int i = 0; i < count; i++)
                    {
                        if (!TryWorldToLocal(group.MemberCenters[i], out Vector2 c, out _))
                        {
                            continue;
                        }
                        centers.Add(c);

                        if (TryWorldToLocal(group.MemberMins[i], out Vector2 lMin, out _)
                            && TryWorldToLocal(group.MemberMaxs[i], out Vector2 lMax, out _))
                        {
                            float xMin = Mathf.Min(lMin.x, lMax.x);
                            float xMax = Mathf.Max(lMin.x, lMax.x);
                            float yMin = Mathf.Min(lMin.y, lMax.y);
                            float yMax = Mathf.Max(lMin.y, lMax.y);
                            Vector2 boxCenter = new Vector2((xMin + xMax) * 0.5f, (yMin + yMax) * 0.5f);
                            float hw = Mathf.Max(14f, (xMax - xMin) * 0.5f) + 2f;
                            float hh = Mathf.Max(14f, (yMax - yMin) * 0.5f) + 2f;

                            Rect box = new Rect(boxCenter.x - hw, boxCenter.y - hh, hw * 2f, hh * 2f);
                            if (box.Overlaps(viewRect))
                            {
                                AddRect(vh, box.xMin, box.yMin, box.xMax, box.yMax, fillCol);
                                AddRectOutline(vh, box.xMin, box.yMin, box.xMax, box.yMax, 1.8f, outlineCol);
                            }
                        }
                    }

                    // Greedy Prim MST dashed undirected connectors between group members (no arrowheads).
                    int n = centers.Count;
                    if (n < 2)
                    {
                        continue;
                    }

                    bool[] inTree = new bool[n];
                    float[] bestDist = new float[n];
                    int[] parent = new int[n];
                    for (int i = 0; i < n; i++)
                    {
                        bestDist[i] = float.MaxValue;
                        parent[i] = -1;
                    }

                    bestDist[0] = 0f;
                    for (int step = 0; step < n; step++)
                    {
                        int u = -1;
                        float uDist = float.MaxValue;
                        for (int i = 0; i < n; i++)
                        {
                            if (!inTree[i] && bestDist[i] < uDist)
                            {
                                uDist = bestDist[i];
                                u = i;
                            }
                        }

                        if (u == -1) break;
                        inTree[u] = true;

                        if (parent[u] != -1)
                        {
                            Vector2 a = centers[parent[u]];
                            Vector2 b = centers[u];
                            float minX = Mathf.Min(a.x, b.x) - 10f;
                            float maxX = Mathf.Max(a.x, b.x) + 10f;
                            float minY = Mathf.Min(a.y, b.y) - 10f;
                            float maxY = Mathf.Max(a.y, b.y) + 10f;
                            if (maxX >= viewRect.xMin && minX <= viewRect.xMax && maxY >= viewRect.yMin && minY <= viewRect.yMax)
                            {
                                DrawDashedLine(vh, a, b, shiftHoverDissolve ? 3.8f : 2.8f, 9f, 6f, outlineCol);
                            }
                        }

                        for (int v = 0; v < n; v++)
                        {
                            if (!inTree[v])
                            {
                                float dSqr = (centers[u] - centers[v]).sqrMagnitude;
                                if (dSqr < bestDist[v])
                                {
                                    bestDist[v] = dSqr;
                                    parent[v] = u;
                                }
                            }
                        }
                    }
                }
            }

            private static void DrawDashedLine(
                VertexHelper vh,
                Vector2 a,
                Vector2 b,
                float width,
                float dashLen,
                float gapLen,
                Color color)
            {
                Vector2 delta = b - a;
                float dist = delta.magnitude;
                if (dist < 1f)
                {
                    return;
                }

                Vector2 dir = delta / dist;
                float stride = dashLen + gapLen;
                for (float d = 0f; d < dist; d += stride)
                {
                    float end = Mathf.Min(dist, d + dashLen);
                    Vector2 p0 = a + dir * d;
                    Vector2 p1 = a + dir * end;
                    AddLineSegment(vh, p0, p1, width + 2f, DarkOutline);
                    AddLineSegment(vh, p0, p1, width, color);
                }
            }

            private static void DrawDagEdges(VertexHelper vh, Rect viewRect, float now)
            {
                bool hoveredAny = PrioritySortController.IsActive && PrioritySortController.HasHoveredEdge;
                DagUnit hoverFrom = PrioritySortController.HoveredEdgeFromUnit;
                DagUnit hoverTo = PrioritySortController.HoveredEdgeToUnit;

                for (int i = 0; i < edgeBuffer.Count; i++)
                {
                    DagEdgeVisual edge = edgeBuffer[i];
                    if (!TryWorldToLocal(edge.FromWorld, out Vector2 fromLocal, out _)
                        || !TryWorldToLocal(edge.ToWorld, out Vector2 toLocal, out _))
                    {
                        continue;
                    }

                    float minX = Mathf.Min(fromLocal.x, toLocal.x) - 40f;
                    float maxX = Mathf.Max(fromLocal.x, toLocal.x) + 40f;
                    float minY = Mathf.Min(fromLocal.y, toLocal.y) - 40f;
                    float maxY = Mathf.Max(fromLocal.y, toLocal.y) + 40f;
                    if (maxX < viewRect.xMin || minX > viewRect.xMax || maxY < viewRect.yMin || minY > viewRect.yMax)
                    {
                        continue;
                    }

                    bool isHovered = hoveredAny && edge.FromUnit == hoverFrom && edge.ToUnit == hoverTo;
                    Color shaftColor = isHovered ? new Color(1.00f, 0.25f, 0.30f, 1f) : edge.WccColor;
                    float shaftWidth = isHovered ? 4.6f : 3.2f;
                    float phase = ((edge.FromUnit.GetHashCode() * 73856093) ^ (edge.ToUnit.GetHashCode() * 19349663)) & 0xFF;
                    float flowT = (now * 0.65f + (phase / 255f)) % 1f;

                    DrawCurvedArrow(vh, fromLocal, toLocal, 13f, 13f, shaftWidth, shaftColor, flowT, true);
                }
            }

            private static void DrawDagNodes(VertexHelper vh, Rect viewRect)
            {
                for (int i = 0; i < nodeBuffer.Count; i++)
                {
                    DagNodeVisual node = nodeBuffer[i];
                    if (!TryWorldToLocal(node.WorldCenter, out Vector2 center, out _))
                    {
                        continue;
                    }

                    if (center.x < viewRect.xMin - 30f || center.x > viewRect.xMax + 30f
                        || center.y < viewRect.yMin - 30f || center.y > viewRect.yMax + 30f)
                    {
                        continue;
                    }

                    float radius = node.IsBlocked ? 15.5f : 13.5f;
                    float ringThick = node.IsBlocked ? 3.2f : 2.3f;

                    if (node.GroupId > 0)
                    {
                        // Distinct square double-frame badge for grouped tasks
                        float hs = radius - 1.5f;
                        AddRectOutline(vh, center.x - hs - 1.2f, center.y - hs - 1.2f, center.x + hs + 1.2f, center.y + hs + 1.2f, ringThick + 2.2f, DarkOutline);
                        AddRectOutline(vh, center.x - hs, center.y - hs, center.x + hs, center.y + hs, ringThick, node.WccColor);
                    }
                    else
                    {
                        // Dark backing ring + colored WCC ring for singleton tasks
                        AddRegularRing(vh, center, radius, ringThick + 2.4f, 12, DarkOutline);
                        AddRegularRing(vh, center, radius, ringThick, 12, node.WccColor);
                    }

                    // Blocked/waiting downstream task indicator: compact pause badge at top-right
                    if (node.IsBlocked)
                    {
                        Vector2 badgeCenter = center + new Vector2(radius * 0.72f, radius * 0.72f);
                        AddRect(vh, badgeCenter.x - 6f, badgeCenter.y - 6f, badgeCenter.x + 6f, badgeCenter.y + 6f, new Color(0.05f, 0.06f, 0.08f, 0.92f));
                        AddRectOutline(vh, badgeCenter.x - 6f, badgeCenter.y - 6f, badgeCenter.x + 6f, badgeCenter.y + 6f, 1.2f, node.WccColor);
                        AddRect(vh, badgeCenter.x - 3.2f, badgeCenter.y - 3.2f, badgeCenter.x - 1.1f, badgeCenter.y + 3.2f, node.WccColor);
                        AddRect(vh, badgeCenter.x + 1.1f, badgeCenter.y - 3.2f, badgeCenter.x + 3.2f, badgeCenter.y + 3.2f, node.WccColor);
                    }
                }
            }

            private static void DrawSortModeOverlay(VertexHelper vh, float now)
            {
                if (PrioritySortController.IsActive)
                {
                    bool groupMode = PrioritySortController.IsCtrlGroupMode || PrioritySortController.IsCtrlHeld;
                    int hoveredId = PrioritySortController.HoveredNodeId;
                    if (hoveredId != KPrefabID.InvalidInstanceID
                        && PriorityDagManager.TryGetNodeWorldGeometry(hoveredId, out _, out Vector3 hMin, out Vector3 hMax)
                        && TryWorldToLocal(hMin, out Vector2 lhMin, out _)
                        && TryWorldToLocal(hMax, out Vector2 lhMax, out _))
                    {
                        float xMin = Mathf.Min(lhMin.x, lhMax.x);
                        float xMax = Mathf.Max(lhMin.x, lhMax.x);
                        float yMin = Mathf.Min(lhMin.y, lhMax.y);
                        float yMax = Mathf.Max(lhMin.y, lhMax.y);
                        Vector2 c = new Vector2((xMin + xMax) * 0.5f, (yMin + yMax) * 0.5f);
                        float hw = Mathf.Max(14f, (xMax - xMin) * 0.5f) + 2f;
                        float hh = Mathf.Max(14f, (yMax - yMin) * 0.5f) + 2f;
                        Color hoverCol = groupMode
                            ? new Color(1.00f, 0.84f, 0.28f, 0.96f)
                            : new Color(0.30f, 1.00f, 0.78f, 0.92f);
                        AddRectOutline(vh, c.x - hw, c.y - hh, c.x + hw, c.y + hh, 2.4f, hoverCol);
                    }

                    int srcId = PrioritySortController.SelectedSourceId;
                    if (srcId != KPrefabID.InvalidInstanceID
                        && PriorityDagManager.TryGetNodeWorldGeometry(srcId, out Vector3 srcWorld, out _, out _)
                        && TryWorldToLocal(srcWorld, out Vector2 srcLocal, out _))
                    {
                        Color srcRingCol = groupMode
                            ? new Color(1.00f, 0.84f, 0.28f, 1f)
                            : new Color(0.30f, 1.00f, 0.75f, 1f);
                        AddRegularRing(vh, srcLocal, 17f, 3.6f, 12, DarkOutline);
                        AddRegularRing(vh, srcLocal, 17f, 2.4f, 12, srcRingCol);

                        Vector2 destLocal;
                        Color previewColor = srcRingCol;
                        DagUnit uSrc = PriorityDagManager.GetUnit(srcId);

                        if (hoveredId != KPrefabID.InvalidInstanceID
                            && PriorityDagManager.TryGetNodeWorldGeometry(hoveredId, out Vector3 dstWorld, out _, out _)
                            && TryWorldToLocal(dstWorld, out destLocal, out _))
                        {
                            DagUnit uDst = PriorityDagManager.GetUnit(hoveredId);
                            if (groupMode)
                            {
                                if (uSrc == uDst)
                                {
                                    previewColor = new Color(1.00f, 0.82f, 0.40f, 1f);
                                }
                                else if (PriorityDagManager.CanReachUnit(uSrc, uDst) || PriorityDagManager.CanReachUnit(uDst, uSrc))
                                {
                                    previewColor = new Color(1.00f, 0.30f, 0.35f, 1f); // Merging would create cycle
                                }
                            }
                            else
                            {
                                if (hoveredId == srcId || uSrc == uDst || PriorityDagManager.CanReachUnit(uDst, uSrc))
                                {
                                    previewColor = new Color(1.00f, 0.30f, 0.35f, 1f); // Self, same group, or cycle
                                }
                                else if (PriorityDagManager.HasUnitEdge(uSrc, uDst))
                                {
                                    previewColor = new Color(1.00f, 0.82f, 0.40f, 1f); // Duplicate
                                }
                            }
                        }
                        else if (!TryScreenToLocal(KInputManager.GetMousePos(), out destLocal))
                        {
                            destLocal = srcLocal;
                        }

                        if ((destLocal - srcLocal).sqrMagnitude > 16f)
                        {
                            if (groupMode)
                            {
                                DrawDashedLine(vh, srcLocal, destLocal, 3.4f, 10f, 6f, previewColor);
                            }
                            else
                            {
                                float endTrim = hoveredId != KPrefabID.InvalidInstanceID ? 13f : 2f;
                                DrawCurvedArrow(vh, srcLocal, destLocal, 13f, endTrim, 3.4f, previewColor, (now * 1.1f) % 1f, false);
                            }
                        }
                    }
                }

                if (PrioritySortController.HasErrorFlash)
                {
                    if (TryWorldToLocal(PrioritySortController.ErrorFlashFromWorld, out Vector2 errFrom, out _)
                        && TryWorldToLocal(PrioritySortController.ErrorFlashToWorld, out Vector2 errTo, out _))
                    {
                        float alpha = Mathf.Clamp01((PrioritySortController.ErrorFlashEndTime - now) / 0.65f);
                        float flash = 0.55f + 0.45f * Mathf.Sin(now * 28f);
                        Color errCol = new Color(1.00f, 0.22f, 0.28f, alpha * flash);
                        DrawCurvedArrow(vh, errFrom, errTo, 12f, 12f, 5.2f, errCol, 0.5f, false);

                        Vector2 mid = (errFrom + errTo) * 0.5f;
                        AddLineSegment(vh, mid + new Vector2(-10f, -10f), mid + new Vector2(10f, 10f), 4f, errCol);
                        AddLineSegment(vh, mid + new Vector2(-10f, 10f), mid + new Vector2(10f, -10f), 4f, errCol);
                    }
                }
            }

            private static void DrawCurvedArrow(
                VertexHelper vh,
                Vector2 fromLocal,
                Vector2 toLocal,
                float startTrim,
                float endTrim,
                float shaftWidth,
                Color color,
                float flowT,
                bool drawFlowDiamond)
            {
                Vector2 delta = toLocal - fromLocal;
                float dist = delta.magnitude;
                if (dist < startTrim + endTrim + 6f)
                {
                    Vector2 dir = dist > 0.001f ? delta / dist : Vector2.right;
                    AddLineSegment(vh, fromLocal, toLocal, shaftWidth + 2f, DarkOutline);
                    AddLineSegment(vh, fromLocal, toLocal, shaftWidth, color);
                    Vector2 perp = new Vector2(-dir.y, dir.x);
                    AddTriangle(vh, toLocal, toLocal - dir * 9f + perp * 5.5f, toLocal - dir * 9f - perp * 5.5f, color);
                    return;
                }

                Vector2 ctrl = PrioritySortController.ComputeEdgeControlPoint(fromLocal, toLocal, 24f);
                float tStart = Mathf.Clamp(startTrim / dist, 0f, 0.35f);
                float tEnd = Mathf.Clamp(1f - endTrim / dist, 0.65f, 1f);

                // Dark contrast casing pass
                Vector2 prev = PrioritySortController.EvaluateQuadraticBezier(fromLocal, ctrl, toLocal, tStart);
                for (int s = 1; s <= CurveSegments; s++)
                {
                    float t = Mathf.Lerp(tStart, tEnd, s / (float)CurveSegments);
                    Vector2 cur = PrioritySortController.EvaluateQuadraticBezier(fromLocal, ctrl, toLocal, t);
                    AddLineSegment(vh, prev, cur, shaftWidth + 2.2f, DarkOutline);
                    prev = cur;
                }

                // Colored shaft pass
                prev = PrioritySortController.EvaluateQuadraticBezier(fromLocal, ctrl, toLocal, tStart);
                Vector2 prevBeforeEnd = prev;
                for (int s = 1; s <= CurveSegments; s++)
                {
                    float t = Mathf.Lerp(tStart, tEnd, s / (float)CurveSegments);
                    Vector2 cur = PrioritySortController.EvaluateQuadraticBezier(fromLocal, ctrl, toLocal, t);
                    AddLineSegment(vh, prev, cur, shaftWidth, color);
                    prevBeforeEnd = prev;
                    prev = cur;
                }

                // Arrowhead at destination end
                Vector2 endDir = (prev - prevBeforeEnd).normalized;
                if (endDir.sqrMagnitude < 0.001f) endDir = delta / dist;
                Vector2 endPerp = new Vector2(-endDir.y, endDir.x);

                Vector2 tipOut = prev + endDir * 2.5f;
                Vector2 b1Out = prev - endDir * 12f + endPerp * 7.8f;
                Vector2 b2Out = prev - endDir * 12f - endPerp * 7.8f;
                AddTriangle(vh, tipOut, b1Out, b2Out, DarkOutline);

                Vector2 tip = prev + endDir * 0.5f;
                Vector2 b1 = prev - endDir * 10.5f + endPerp * 6.0f;
                Vector2 b2 = prev - endDir * 10.5f - endPerp * 6.0f;
                AddTriangle(vh, tip, b1, b2, color);

                // Flowing direction diamond along curve
                if (drawFlowDiamond)
                {
                    float ft = Mathf.Lerp(tStart, tEnd, flowT);
                    Vector2 p = PrioritySortController.EvaluateQuadraticBezier(fromLocal, ctrl, toLocal, ft);
                    Vector2 p2 = PrioritySortController.EvaluateQuadraticBezier(fromLocal, ctrl, toLocal, Mathf.Min(tEnd, ft + 0.02f));
                    Vector2 fDir = (p2 - p).normalized;
                    if (fDir.sqrMagnitude < 0.001f) fDir = endDir;
                    Vector2 fPerp = new Vector2(-fDir.y, fDir.x);

                    Color bright = new Color(
                        Mathf.Lerp(color.r, 1f, 0.55f),
                        Mathf.Lerp(color.g, 1f, 0.55f),
                        Mathf.Lerp(color.b, 1f, 0.55f),
                        0.96f);

                    AddQuad(vh, p + fDir * 5.2f, p + fPerp * 4.2f, p - fDir * 5.2f, p - fPerp * 4.2f, bright);
                }
            }

            private static void AddCornerBrackets(
                VertexHelper vh,
                float xMin, float yMin, float xMax, float yMax,
                float len, float thick,
                Color fg, Color bg)
            {
                float pad = 1.4f;
                // Shadow backing
                AddRect(vh, xMin - pad, yMax - thick - pad, xMin + len + pad, yMax + pad, bg);
                AddRect(vh, xMin - pad, yMax - len - pad, xMin + thick + pad, yMax + pad, bg);

                AddRect(vh, xMax - len - pad, yMax - thick - pad, xMax + pad, yMax + pad, bg);
                AddRect(vh, xMax - thick - pad, yMax - len - pad, xMax + pad, yMax + pad, bg);

                AddRect(vh, xMin - pad, yMin - pad, xMin + len + pad, yMin + thick + pad, bg);
                AddRect(vh, xMin - pad, yMin - pad, xMin + thick + pad, yMin + len + pad, bg);

                AddRect(vh, xMax - len - pad, yMin - pad, xMax + pad, yMin + thick + pad, bg);
                AddRect(vh, xMax - thick - pad, yMin - pad, xMax + pad, yMin + len + pad, bg);

                // Foreground crisp arms
                AddRect(vh, xMin, yMax - thick, xMin + len, yMax, fg);
                AddRect(vh, xMin, yMax - len, xMin + thick, yMax, fg);

                AddRect(vh, xMax - len, yMax - thick, xMax, yMax, fg);
                AddRect(vh, xMax - thick, yMax - len, xMax, yMax, fg);

                AddRect(vh, xMin, yMin, xMin + len, yMin + thick, fg);
                AddRect(vh, xMin, yMin, xMin + thick, yMin + len, fg);

                AddRect(vh, xMax - len, yMin, xMax, yMin + thick, fg);
                AddRect(vh, xMax - thick, yMin, xMax, yMin + len, fg);
            }

            private static void AddRegularRing(VertexHelper vh, Vector2 center, float radius, float thickness, int segments, Color color)
            {
                float half = thickness * 0.5f;
                float rIn = Mathf.Max(0.5f, radius - half);
                float rOut = radius + half;
                float step = Mathf.PI * 2f / segments;

                for (int i = 0; i < segments; i++)
                {
                    float a0 = i * step;
                    float a1 = (i + 1) * step;
                    Vector2 d0 = new Vector2(Mathf.Cos(a0), Mathf.Sin(a0));
                    Vector2 d1 = new Vector2(Mathf.Cos(a1), Mathf.Sin(a1));
                    AddQuad(vh, center + d0 * rIn, center + d0 * rOut, center + d1 * rOut, center + d1 * rIn, color);
                }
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
                AddQuad(vh, a - n, a + n, b + n, b - n, color);
            }

            private static void AddRectOutline(VertexHelper vh, float xMin, float yMin, float xMax, float yMax, float thick, Color color)
            {
                AddRect(vh, xMin, yMax - thick, xMax, yMax, color);
                AddRect(vh, xMin, yMin, xMax, yMin + thick, color);
                AddRect(vh, xMin, yMin, xMin + thick, yMax, color);
                AddRect(vh, xMax - thick, yMin, xMax, yMax, color);
            }

            private static void AddRect(VertexHelper vh, float xMin, float yMin, float xMax, float yMax, Color color)
            {
                int idx = vh.currentVertCount;
                vh.AddVert(new Vector3(xMin, yMin), color, Vector2.zero);
                vh.AddVert(new Vector3(xMin, yMax), color, Vector2.zero);
                vh.AddVert(new Vector3(xMax, yMax), color, Vector2.zero);
                vh.AddVert(new Vector3(xMax, yMin), color, Vector2.zero);
                vh.AddTriangle(idx, idx + 1, idx + 2);
                vh.AddTriangle(idx, idx + 2, idx + 3);
            }

            private static void AddQuad(VertexHelper vh, Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, Color color)
            {
                int idx = vh.currentVertCount;
                vh.AddVert(p0, color, Vector2.zero);
                vh.AddVert(p1, color, Vector2.zero);
                vh.AddVert(p2, color, Vector2.zero);
                vh.AddVert(p3, color, Vector2.zero);
                vh.AddTriangle(idx, idx + 1, idx + 2);
                vh.AddTriangle(idx, idx + 2, idx + 3);
            }
        }

        private static void AddTriangle(VertexHelper vh, Vector2 p0, Vector2 p1, Vector2 p2, Color color)
        {
            int idx = vh.currentVertCount;
            vh.AddVert(p0, color, Vector2.zero);
            vh.AddVert(p1, color, Vector2.zero);
            vh.AddVert(p2, color, Vector2.zero);
            vh.AddTriangle(idx, idx + 1, idx + 2);
        }
    }
}
