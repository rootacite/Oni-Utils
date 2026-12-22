using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace OniUtils
{
    /// <summary>
    /// Full-map tracking overlay for selected circuit power categories or building types.
    /// Draws pulsing ONI blueprint corner-brackets + wattage pills on-screen, and 24-sector
    /// clickable directional arrows with aggregated wattage off-screen.
    /// </summary>
    public static class CircuitPowerOverlayView
    {
        private const int MaxOnScreenBadges = 36;
        private const int MaxEdgeIndicators = 24;
        private const int SectorCount = 24;

        private static GameObject root;
        private static RectTransform overlayRect;
        private static Canvas overlayCanvas;
        private static CircuitPowerOverlayGraphic graphic;
        private static TMP_FontAsset cachedFont;

        private static readonly List<OnScreenBadge> onScreenPool = new List<OnScreenBadge>();
        private static readonly List<EdgeIndicator> edgePool = new List<EdgeIndicator>();
        private static readonly List<OffscreenCluster> sectorClusters = new List<OffscreenCluster>(SectorCount);

        public static bool IsVisible => root != null && root.activeSelf;

        private sealed class OnScreenBadge
        {
            public GameObject Root;
            public RectTransform Rect;
            public Image Bg;
            public Image Border;
            public TextMeshProUGUI Label;
        }

        private sealed class EdgeIndicator
        {
            public GameObject Root;
            public RectTransform Rect;
            public RectTransform ArrowPivot;
            public TriangleArrowGraphic ArrowGraphic;
            public Image BorderBg;
            public Image BadgeBg;
            public TextMeshProUGUI BadgeText;
            public Button Button;
            public Vector3 TargetWorldPos;
        }

        private struct OffscreenCluster
        {
            public int Count;
            public float TotalWatts;
            public Vector2 DirSum;
            public Vector3 RepresentativeWorldPos;
            public float BestWatts;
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
                EnsureBehindPowerPanel();
                RequestRedraw();
            }
        }

        public static void Hide()
        {
            if (root != null)
            {
                root.SetActive(false);
            }

            for (int i = 0; i < onScreenPool.Count; i++)
            {
                if (onScreenPool[i].Root != null) onScreenPool[i].Root.SetActive(false);
            }

            for (int i = 0; i < edgePool.Count; i++)
            {
                if (edgePool[i].Root != null) edgePool[i].Root.SetActive(false);
            }
        }

        public static void Destroy()
        {
            onScreenPool.Clear();
            edgePool.Clear();

            if (root != null)
            {
                Object.Destroy(root);
                root = null;
            }

            overlayRect = null;
            overlayCanvas = null;
            graphic = null;
        }

        public static void RequestRedraw()
        {
            if (graphic != null && root != null && root.activeInHierarchy)
            {
                graphic.SetVerticesDirty();
            }
        }

        public static string FormatCompactWatts(float watts)
        {
            if (watts >= 1000f)
            {
                return $"{watts / 1000f:0.#}kW";
            }

            if (watts > 0.01f)
            {
                return $"{Mathf.RoundToInt(watts)}W";
            }

            return "0W";
        }

        internal static void EnsureBehindPowerPanel()
        {
            if (root == null)
            {
                return;
            }

            Transform panelT = CircuitPowerChartPanel.GetRootTransform();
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

        private static Camera GetUiCamera()
        {
            if (overlayCanvas == null || overlayCanvas.renderMode == RenderMode.ScreenSpaceOverlay)
            {
                return null;
            }
            return overlayCanvas.worldCamera;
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

            return RectTransformUtility.ScreenPointToLocalPointInRectangle(overlayRect, screenPos, GetUiCamera(), out localPos);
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
                LocText sample = Object.FindFirstObjectByType<LocText>(FindObjectsInactive.Include);
                if (sample != null) cachedFont = sample.font;
            }

            GameObject canvasGo = GameScreenManager.Instance.ssOverlayCanvas;
            overlayCanvas = canvasGo.GetComponent<Canvas>();

            root = new GameObject("OniUtils_PowerTrackingOverlay", typeof(RectTransform));
            root.transform.SetParent(canvasGo.transform, false);

            overlayRect = root.GetComponent<RectTransform>();
            overlayRect.anchorMin = Vector2.zero;
            overlayRect.anchorMax = Vector2.one;
            overlayRect.offsetMin = Vector2.zero;
            overlayRect.offsetMax = Vector2.zero;

            GameObject graphicGo = new GameObject("CanvasGraphic", typeof(RectTransform), typeof(CanvasRenderer), typeof(CircuitPowerOverlayGraphic));
            graphicGo.transform.SetParent(root.transform, false);
            RectTransform gRt = graphicGo.GetComponent<RectTransform>();
            gRt.anchorMin = Vector2.zero;
            gRt.anchorMax = Vector2.one;
            gRt.offsetMin = Vector2.zero;
            gRt.offsetMax = Vector2.zero;

            graphic = graphicGo.GetComponent<CircuitPowerOverlayGraphic>();
            graphic.raycastTarget = false;

            root.AddComponent<CircuitPowerOverlayUpdater>();

            BuildOnScreenBadgePool();
            BuildEdgeIndicatorPool();
            root.SetActive(false);
        }

        private static void BuildOnScreenBadgePool()
        {
            onScreenPool.Clear();
            for (int i = 0; i < MaxOnScreenBadges; i++)
            {
                GameObject borderGo = new GameObject("WattBadge_" + i, typeof(RectTransform), typeof(Image));
                borderGo.transform.SetParent(root.transform, false);
                RectTransform rt = borderGo.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(0.5f, 0.5f);
                rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0.5f, 0f);
                rt.sizeDelta = new Vector2(46f, 17f);

                Image borderImg = borderGo.GetComponent<Image>();
                borderImg.color = new Color(0.45f, 0.35f, 0.45f, 0.90f);
                borderImg.raycastTarget = false;

                GameObject bgGo = new GameObject("Bg", typeof(RectTransform), typeof(Image));
                bgGo.transform.SetParent(borderGo.transform, false);
                RectTransform bgRt = bgGo.GetComponent<RectTransform>();
                bgRt.anchorMin = Vector2.zero;
                bgRt.anchorMax = Vector2.one;
                bgRt.offsetMin = new Vector2(1f, 1f);
                bgRt.offsetMax = new Vector2(-1f, -1f);
                Image bgImg = bgGo.GetComponent<Image>();
                bgImg.color = new Color(0.11f, 0.10f, 0.14f, 0.94f);
                bgImg.raycastTarget = false;

                GameObject lblGo = new GameObject("Lbl", typeof(RectTransform), typeof(TextMeshProUGUI));
                lblGo.transform.SetParent(bgGo.transform, false);
                RectTransform lRt = lblGo.GetComponent<RectTransform>();
                lRt.anchorMin = Vector2.zero;
                lRt.anchorMax = Vector2.one;
                lRt.offsetMin = new Vector2(2f, 0f);
                lRt.offsetMax = new Vector2(-2f, 0f);

                TextMeshProUGUI tmp = lblGo.GetComponent<TextMeshProUGUI>();
                if (cachedFont != null) tmp.font = cachedFont;
                tmp.fontSize = 10.2f;
                tmp.fontStyle = FontStyles.Bold;
                tmp.alignment = TextAlignmentOptions.Center;
                tmp.color = Color.white;
                tmp.raycastTarget = false;

                borderGo.SetActive(false);
                onScreenPool.Add(new OnScreenBadge
                {
                    Root = borderGo,
                    Rect = rt,
                    Bg = bgImg,
                    Border = borderImg,
                    Label = tmp
                });
            }
        }

        private static void BuildEdgeIndicatorPool()
        {
            edgePool.Clear();
            for (int i = 0; i < MaxEdgeIndicators; i++)
            {
                GameObject itemGo = new GameObject("PowerEdge_" + i, typeof(RectTransform), typeof(Image), typeof(Button));
                itemGo.transform.SetParent(root.transform, false);

                RectTransform rt = itemGo.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(0.5f, 0.5f);
                rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(54f, 36f);

                Image borderBg = itemGo.GetComponent<Image>();
                borderBg.color = new Color(0.50f, 0.38f, 0.48f, 0.96f);
                borderBg.raycastTarget = true;

                GameObject innerGo = new GameObject("Inner", typeof(RectTransform), typeof(Image));
                innerGo.transform.SetParent(itemGo.transform, false);
                RectTransform inRt = innerGo.GetComponent<RectTransform>();
                inRt.anchorMin = Vector2.zero;
                inRt.anchorMax = Vector2.one;
                inRt.offsetMin = new Vector2(1.5f, 1.5f);
                inRt.offsetMax = new Vector2(-1.5f, -1.5f);
                Image badgeBg = innerGo.GetComponent<Image>();
                badgeBg.color = new Color(0.11f, 0.10f, 0.14f, 0.95f);
                badgeBg.raycastTarget = false;

                // Rotating direction arrow orbiting the pill
                GameObject arrowGo = new GameObject("Arrow", typeof(RectTransform), typeof(CanvasRenderer), typeof(TriangleArrowGraphic));
                arrowGo.transform.SetParent(itemGo.transform, false);
                RectTransform arrowRt = arrowGo.GetComponent<RectTransform>();
                arrowRt.anchorMin = new Vector2(0.5f, 0.5f);
                arrowRt.anchorMax = new Vector2(0.5f, 0.5f);
                arrowRt.pivot = new Vector2(0.5f, 0.5f);
                arrowRt.sizeDelta = new Vector2(74f, 74f);
                TriangleArrowGraphic arrowG = arrowGo.GetComponent<TriangleArrowGraphic>();
                arrowG.raycastTarget = false;

                GameObject lblGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
                lblGo.transform.SetParent(innerGo.transform, false);
                RectTransform lRt = lblGo.GetComponent<RectTransform>();
                lRt.anchorMin = Vector2.zero;
                lRt.anchorMax = Vector2.one;
                lRt.offsetMin = new Vector2(2f, 1f);
                lRt.offsetMax = new Vector2(-2f, -1f);

                TextMeshProUGUI tmp = lblGo.GetComponent<TextMeshProUGUI>();
                if (cachedFont != null) tmp.font = cachedFont;
                tmp.fontSize = 10.2f;
                tmp.fontStyle = FontStyles.Bold;
                tmp.alignment = TextAlignmentOptions.Center;
                tmp.color = Color.white;
                tmp.raycastTarget = false;
                tmp.lineSpacing = -10f;

                EdgeIndicator ind = new EdgeIndicator
                {
                    Root = itemGo,
                    Rect = rt,
                    ArrowPivot = arrowRt,
                    ArrowGraphic = arrowG,
                    BorderBg = borderBg,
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

        private static void UpdateBadgesAndIndicators(int activeWorldId, out int onScreenCount, out int offScreenCount, out float totalWatts)
        {
            onScreenCount = 0;
            offScreenCount = 0;
            totalWatts = 0f;

            for (int i = 0; i < onScreenPool.Count; i++) onScreenPool[i].Root.SetActive(false);
            for (int i = 0; i < edgePool.Count; i++) edgePool[i].Root.SetActive(false);

            if (!CircuitPowerChartPanel.HasActiveTracking || overlayRect == null || Camera.main == null)
            {
                return;
            }

            List<PowerBuildingInstance> tracked = CircuitPowerChartPanel.GetTrackedInstances();
            if (tracked == null || tracked.Count == 0)
            {
                return;
            }

            sectorClusters.Clear();
            for (int i = 0; i < SectorCount; i++) sectorClusters.Add(default);

            Rect viewRect = overlayRect.rect;
            float left = viewRect.xMin + 56f;
            float right = viewRect.xMax - 56f;
            float bottom = viewRect.yMin + 96f;
            float top = viewRect.yMax - 76f;

            bool hasPanelRect = CircuitPowerChartPanel.TryGetPanelLocalBounds(overlayRect, out Rect panelLocal);
            Color accent = CircuitPowerChartPanel.TrackedAccentColor;

            int badgeIdx = 0;
            for (int i = 0; i < tracked.Count; i++)
            {
                PowerBuildingInstance inst = tracked[i];
                if (inst.GameObject == null || inst.WorldId != activeWorldId)
                {
                    continue;
                }

                totalWatts += inst.ActualWatts;

                if (!TryWorldToLocal(inst.WorldCenter, out Vector2 localCenter))
                {
                    continue;
                }

                if (viewRect.Contains(localCenter))
                {
                    onScreenCount++;
                    if (badgeIdx < onScreenPool.Count
                        && TryWorldToLocal(inst.WorldMax, out Vector2 localMax)
                        && TryWorldToLocal(inst.WorldMin, out Vector2 localMin))
                    {
                        float xMid = (localMin.x + localMax.x) * 0.5f;
                        float yTop = Mathf.Max(localMin.y, localMax.y) + 4f;
                        Vector2 badgePos = new Vector2(xMid, yTop);

                        if (!hasPanelRect || !panelLocal.Contains(badgePos))
                        {
                            OnScreenBadge b = onScreenPool[badgeIdx++];
                            b.Rect.anchoredPosition = badgePos;
                            string label = FormatCompactWatts(inst.ActualWatts);
                            b.Label.text = label;
                            b.Label.color = inst.IsActive ? Color.white : new Color(0.68f, 0.65f, 0.72f, 1f);
                            b.Border.color = inst.IsActive
                                ? accent
                                : new Color(accent.r * 0.55f, accent.g * 0.55f, accent.b * 0.55f, 0.65f);
                            b.Rect.sizeDelta = new Vector2(Mathf.Max(34f, label.Length * 7.8f + 12f), 17f);
                            b.Root.SetActive(true);
                        }
                    }
                    continue;
                }

                offScreenCount++;
                Vector2 dir = localCenter.normalized;
                if (dir.sqrMagnitude < 0.0001f) dir = Vector2.right;

                float angle = Mathf.Atan2(dir.y, dir.x);
                if (angle < 0f) angle += Mathf.PI * 2f;
                int sector = Mathf.Clamp(Mathf.FloorToInt(angle / (Mathf.PI * 2f) * SectorCount), 0, SectorCount - 1);

                OffscreenCluster cluster = sectorClusters[sector];
                cluster.Count++;
                cluster.TotalWatts += inst.ActualWatts;
                cluster.DirSum += dir;

                float distSqr = localCenter.sqrMagnitude;
                bool betterRep = cluster.Count == 1
                    || inst.ActualWatts > cluster.BestWatts + 0.01f
                    || (Mathf.Abs(inst.ActualWatts - cluster.BestWatts) <= 0.01f && distSqr < cluster.BestDistSqr);
                if (betterRep)
                {
                    cluster.BestWatts = inst.ActualWatts;
                    cluster.BestDistSqr = distSqr;
                    cluster.RepresentativeWorldPos = inst.WorldCenter;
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

                // Keep off-screen arrows clear of the CircuitPowerChartPanel box.
                if (hasPanelRect
                    && edgePos.x >= panelLocal.xMin - 34f
                    && edgePos.x <= panelLocal.xMax + 34f
                    && edgePos.y >= panelLocal.yMin - 24f
                    && edgePos.y <= panelLocal.yMax + 24f)
                {
                    float toBottom = Mathf.Abs(edgePos.y - (panelLocal.yMin - 26f));
                    float toLeft = Mathf.Abs(edgePos.x - (panelLocal.xMin - 38f));
                    float toRight = Mathf.Abs((panelLocal.xMax + 38f) - edgePos.x);
                    if (toBottom <= toLeft && toBottom <= toRight)
                    {
                        edgePos.y = panelLocal.yMin - 26f;
                    }
                    else if (toLeft <= toRight)
                    {
                        edgePos.x = panelLocal.xMin - 38f;
                    }
                    else
                    {
                        edgePos.x = panelLocal.xMax + 38f;
                    }
                }

                EdgeIndicator ind = edgePool[poolIdx++];
                ind.TargetWorldPos = cluster.RepresentativeWorldPos;
                ind.Rect.anchoredPosition = edgePos;

                float deg = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
                ind.ArrowPivot.localRotation = Quaternion.Euler(0f, 0f, deg);
                ind.ArrowGraphic.ArrowColor = accent;
                ind.ArrowGraphic.SetVerticesDirty();

                ind.BorderBg.color = cluster.TotalWatts > 0.01f
                    ? accent
                    : new Color(accent.r * 0.6f, accent.g * 0.6f, accent.b * 0.6f, 0.85f);

                string wText = FormatCompactWatts(cluster.TotalWatts);
                ind.BadgeText.text = cluster.Count > 1 ? $"{wText}\n×{cluster.Count}" : wText;
                ind.BadgeText.color = cluster.TotalWatts > 0.01f ? Color.white : new Color(0.75f, 0.72f, 0.78f, 1f);
                ind.Rect.sizeDelta = new Vector2(Mathf.Max(52f, wText.Length * 7.6f + 14f), cluster.Count > 1 ? 34f : 22f);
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
            if (t >= float.MaxValue * 0.5f) t = 0f;

            return new Vector2(
                Mathf.Clamp(dir.x * t, left, right),
                Mathf.Clamp(dir.y * t, bottom, top));
        }

        private sealed class CircuitPowerOverlayUpdater : MonoBehaviour
        {
            private void Update()
            {
                if (!CircuitPowerChartPanel.IsVisible || !CircuitPowerChartPanel.HasActiveTracking || ClusterManager.Instance == null)
                {
                    return;
                }

                int activeWorldId = ClusterManager.Instance.activeWorldId;
                UpdateBadgesAndIndicators(activeWorldId, out int onScreen, out int offScreen, out float totalWatts);
                CircuitPowerChartPanel.UpdateTrackingCounts(onScreen, offScreen, totalWatts);

                if (graphic != null)
                {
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
                Vector2 tipOut = new Vector2(r + 2f, 0f);
                Vector2 topOut = new Vector2(r - 12f, 10.5f);
                Vector2 botOut = new Vector2(r - 12f, -10.5f);
                AddTriangle(vh, tipOut, topOut, botOut, new Color(0f, 0f, 0f, 0.85f));

                Vector2 tip = new Vector2(r - 0.5f, 0f);
                Vector2 top = new Vector2(r - 10.5f, 7.5f);
                Vector2 bot = new Vector2(r - 10.5f, -7.5f);
                AddTriangle(vh, tip, top, bot, ArrowColor);
            }
        }

        private sealed class CircuitPowerOverlayGraphic : MaskableGraphic
        {
            private static readonly Color DarkOutline = new Color(0f, 0f, 0f, 0.78f);

            protected override void OnPopulateMesh(VertexHelper vh)
            {
                vh.Clear();

                if (!CircuitPowerChartPanel.HasActiveTracking || ClusterManager.Instance == null || Camera.main == null || overlayRect == null)
                {
                    return;
                }

                List<PowerBuildingInstance> tracked = CircuitPowerChartPanel.GetTrackedInstances();
                if (tracked == null || tracked.Count == 0)
                {
                    return;
                }

                int activeWorldId = ClusterManager.Instance.activeWorldId;
                Rect viewRect = overlayRect.rect;
                float now = Time.unscaledTime;
                float pulse = 0.5f + 0.5f * Mathf.Sin(now * 5.2f);
                Color accent = CircuitPowerChartPanel.TrackedAccentColor;

                Color activeFill = new Color(accent.r, accent.g, accent.b, 0.14f + 0.10f * pulse);
                Color activeFrame = new Color(accent.r, accent.g, accent.b, 0.56f + 0.24f * pulse);
                Color activeBracket = new Color(
                    Mathf.Lerp(accent.r, 1f, 0.20f),
                    Mathf.Lerp(accent.g, 1f, 0.20f),
                    Mathf.Lerp(accent.b, 1f, 0.20f),
                    0.96f);

                Color idleFill = new Color(accent.r, accent.g, accent.b, 0.06f);
                Color idleFrame = new Color(accent.r * 0.7f, accent.g * 0.7f, accent.b * 0.7f, 0.42f);
                Color idleBracket = new Color(accent.r * 0.8f, accent.g * 0.8f, accent.b * 0.8f, 0.68f);

                float activeExpand = 2.0f + 2.6f * pulse;

                for (int i = 0; i < tracked.Count; i++)
                {
                    PowerBuildingInstance inst = tracked[i];
                    if (inst.GameObject == null || inst.WorldId != activeWorldId)
                    {
                        continue;
                    }

                    if (!TryWorldToLocal(inst.WorldMin, out Vector2 lMin)
                        || !TryWorldToLocal(inst.WorldMax, out Vector2 lMax))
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

                    if (inst.IsActive)
                    {
                        AddRect(vh, box.xMin, box.yMin, box.xMax, box.yMax, activeFill);
                        AddRectOutline(vh, box.xMin, box.yMin, box.xMax, box.yMax, 1.5f, activeFrame);
                        float armLen = Mathf.Clamp(Mathf.Min(halfW, halfH) * 0.48f, 7f, 18f);
                        AddCornerBrackets(vh, box.xMin - activeExpand, box.yMin - activeExpand, box.xMax + activeExpand, box.yMax + activeExpand, armLen, 3.0f, activeBracket, DarkOutline);
                    }
                    else
                    {
                        AddRect(vh, box.xMin, box.yMin, box.xMax, box.yMax, idleFill);
                        AddRectOutline(vh, box.xMin, box.yMin, box.xMax, box.yMax, 1.2f, idleFrame);
                        float armLen = Mathf.Clamp(Mathf.Min(halfW, halfH) * 0.36f, 6f, 13f);
                        AddCornerBrackets(vh, box.xMin - 1.5f, box.yMin - 1.5f, box.xMax + 1.5f, box.yMax + 1.5f, armLen, 2.2f, idleBracket, DarkOutline);
                    }
                }
            }

            private static void AddCornerBrackets(
                VertexHelper vh,
                float xMin, float yMin, float xMax, float yMax,
                float len, float thick,
                Color fg, Color bg)
            {
                float pad = 1.3f;
                AddRect(vh, xMin - pad, yMax - thick - pad, xMin + len + pad, yMax + pad, bg);
                AddRect(vh, xMin - pad, yMax - len - pad, xMin + thick + pad, yMax + pad, bg);

                AddRect(vh, xMax - len - pad, yMax - thick - pad, xMax + pad, yMax + pad, bg);
                AddRect(vh, xMax - thick - pad, yMax - len - pad, xMax + pad, yMax + pad, bg);

                AddRect(vh, xMin - pad, yMin - pad, xMin + len + pad, yMin + thick + pad, bg);
                AddRect(vh, xMin - pad, yMin - pad, xMin + thick + pad, yMin + len + pad, bg);

                AddRect(vh, xMax - len - pad, yMin - pad, xMax + pad, yMin + thick + pad, bg);
                AddRect(vh, xMax - thick - pad, yMin - pad, xMax + pad, yMin + len + pad, bg);

                AddRect(vh, xMin, yMax - thick, xMin + len, yMax, fg);
                AddRect(vh, xMin, yMax - len, xMin + thick, yMax, fg);

                AddRect(vh, xMax - len, yMax - thick, xMax, yMax, fg);
                AddRect(vh, xMax - thick, yMax - len, xMax, yMax, fg);

                AddRect(vh, xMin, yMin, xMin + len, yMin + thick, fg);
                AddRect(vh, xMin, yMin, xMin + thick, yMin + len, fg);

                AddRect(vh, xMax - len, yMin, xMax, yMin + thick, fg);
                AddRect(vh, xMax - thick, yMin, xMax, yMin + len, fg);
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
