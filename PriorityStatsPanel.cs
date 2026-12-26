using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace OniUtils
{
    /// <summary>
    /// Right-side Priority Statistics panel docked during Priority Management mode (PrioritizeTool).
    /// Displays active-world priority breakdown, category sub-rows, tracking controls, and Sort (DAG linking) toggle.
    /// </summary>
    public static class PriorityStatsPanel
    {
        private const float PanelWidth = 336f;
        private const float MaxPanelHeight = 480f;

        private static GameObject root;
        private static RectTransform rootRt;
        private static Canvas overlayCanvas;
        private static TextMeshProUGUI titleText;
        private static TextMeshProUGUI summaryText;
        private static GameObject sortBtnGo;
        private static Image sortBtnBg;
        private static TextMeshProUGUI sortBtnText;
        private static GameObject clearBtnGo;
        private static GameObject shiftBarGo;
        private static GameObject sortBannerGo;
        private static TextMeshProUGUI sortBannerText;
        private static GameObject trackingBarGo;
        private static TextMeshProUGUI trackingBarText;
        private static RectTransform stackedBarContainer;
        private static RectTransform rowsContainer;
        private static RectTransform scrollRt;
        private static TMP_FontAsset cachedFont;

        private sealed class CategoryRowUi
        {
            public string CategoryKey;
            public GameObject Root;
            public Image Bg;
            public RectTransform FillRt;
            public TextMeshProUGUI ValLbl;
        }

        private sealed class BucketRowUi
        {
            public PriorityKey Key;
            public bool IsExpanded;
            public GameObject Root;
            public Image TrackBg;
            public Image Stripe;
            public Image ExpBg;
            public TextMeshProUGUI ExpLbl;
            public RectTransform FillRt;
            public TextMeshProUGUI ValLbl;
            public readonly List<CategoryRowUi> SubRows = new List<CategoryRowUi>();
        }

        private sealed class StackedSegUi
        {
            public PriorityKey Key;
            public GameObject Root;
            public Image Img;
            public LayoutElement Layout;
        }

        private static PriorityWorldStats latestStats;
        private static readonly HashSet<PriorityKey> expandedBuckets = new HashSet<PriorityKey>();
        private static readonly List<BucketRowUi> cachedBucketRows = new List<BucketRowUi>();
        private static readonly List<StackedSegUi> cachedStackedSegs = new List<StackedSegUi>();
        private static GameObject emptyRowGo;
        private static GameObject emptyStackedGo;
        private static bool defaultExpandAppliedForWorld;
        private static int lastWorldId = -1;
        private static bool needsRefresh;
        private static bool graphSubscribed;
        private static int lastOnScreenCount;
        private static int lastOffScreenCount;

        public static PriorityKey? TrackedPriority { get; private set; }
        public static string TrackedCategoryKey { get; private set; }
        public static bool HasActiveTracking => TrackedPriority.HasValue;
        public static bool IsVisible => root != null && root.activeSelf;
        internal static bool NeedsRefresh => needsRefresh;

        public static void SetFontHint(TMP_FontAsset font)
        {
            if (font != null)
            {
                cachedFont = font;
            }
        }

        public static void MarkDirty()
        {
            needsRefresh = true;
        }

        public static void Show()
        {
            EnsureCreated();
            EnsureSubscribed();

            if (root != null)
            {
                root.SetActive(true);
                AdjustPanelHeight();
                PriorityOverlayView.EnsureBehindStatsPanel();
                RefreshNow();
            }
        }

        public static void Hide()
        {
            if (root != null)
            {
                root.SetActive(false);
            }
            needsRefresh = false;
        }

        public static void Destroy()
        {
            if (graphSubscribed)
            {
                PriorityDagManager.OnGraphChanged -= OnDagGraphChanged;
                graphSubscribed = false;
            }

            if (root != null)
            {
                Object.Destroy(root);
                root = null;
            }

            rootRt = null;
            overlayCanvas = null;
            titleText = null;
            summaryText = null;
            sortBtnGo = null;
            sortBtnBg = null;
            sortBtnText = null;
            clearBtnGo = null;
            shiftBarGo = null;
            sortBannerGo = null;
            sortBannerText = null;
            trackingBarGo = null;
            trackingBarText = null;
            stackedBarContainer = null;
            rowsContainer = null;
            scrollRt = null;
            latestStats = null;
            cachedBucketRows.Clear();
            cachedStackedSegs.Clear();
            emptyRowGo = null;
            emptyStackedGo = null;
            expandedBuckets.Clear();
            defaultExpandAppliedForWorld = false;
            lastWorldId = -1;
            ClearTracking();
        }

        public static void ClearTracking()
        {
            TrackedPriority = null;
            TrackedCategoryKey = null;
            lastOnScreenCount = 0;
            lastOffScreenCount = 0;
            needsRefresh = true;
            PriorityOverlayView.RequestRedraw();
        }

        public static void OnActiveWorldChanged()
        {
            ClearTracking();
            expandedBuckets.Clear();
            defaultExpandAppliedForWorld = false;
            lastWorldId = -1;
            needsRefresh = true;
            if (IsVisible)
            {
                RefreshNow();
            }
        }

        public static void RefreshSortState()
        {
            UpdateSortUi();
            UpdateHeaderLayout();
            needsRefresh = true;
        }

        public static void UpdateTrackingCounts(int onScreen, int offScreen)
        {
            if (onScreen == lastOnScreenCount && offScreen == lastOffScreenCount)
            {
                return;
            }

            lastOnScreenCount = onScreen;
            lastOffScreenCount = offScreen;
            if (trackingBarGo != null && trackingBarGo.activeSelf)
            {
                UpdateTrackingBarText();
            }
        }

        public static List<PriorityTaskEntry> GetTrackedItems()
        {
            if (!TrackedPriority.HasValue || latestStats == null)
            {
                return null;
            }

            PriorityKey targetPriority = TrackedPriority.Value;
            for (int i = 0; i < latestStats.Buckets.Count; i++)
            {
                PriorityBucketStat bucket = latestStats.Buckets[i];
                if (bucket.Priority != targetPriority)
                {
                    continue;
                }

                if (string.IsNullOrEmpty(TrackedCategoryKey))
                {
                    return bucket.Items;
                }

                for (int j = 0; j < bucket.Categories.Count; j++)
                {
                    PriorityCategoryStat cat = bucket.Categories[j];
                    if (cat.CategoryKey == TrackedCategoryKey)
                    {
                        return cat.Items;
                    }
                }
                return null;
            }

            return null;
        }

        public static bool IsPointerOverPanel()
        {
            if (root == null || !root.activeInHierarchy || rootRt == null)
            {
                return false;
            }

            return RectTransformUtility.RectangleContainsScreenPoint(rootRt, KInputManager.GetMousePos(), GetUiCamera());
        }

        internal static Transform GetRootTransform()
        {
            return root != null ? root.transform : null;
        }

        internal static bool TryGetPanelLocalBounds(RectTransform targetRect, out Rect localBounds)
        {
            localBounds = default;
            if (root == null || !root.activeInHierarchy || rootRt == null || targetRect == null)
            {
                return false;
            }

            Vector3[] corners = new Vector3[4];
            rootRt.GetWorldCorners(corners);
            Camera uiCam = GetUiCamera();

            Vector2 min = new Vector2(float.MaxValue, float.MaxValue);
            Vector2 max = new Vector2(float.MinValue, float.MinValue);

            for (int i = 0; i < 4; i++)
            {
                Vector2 screenPt = RectTransformUtility.WorldToScreenPoint(uiCam, corners[i]);
                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(targetRect, screenPt, uiCam, out Vector2 lp))
                {
                    return false;
                }
                if (lp.x < min.x) min.x = lp.x;
                if (lp.y < min.y) min.y = lp.y;
                if (lp.x > max.x) max.x = lp.x;
                if (lp.y > max.y) max.y = lp.y;
            }

            localBounds = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
            return true;
        }

        public static void RefreshNow(bool forceRebuild = false)
        {
            if (!IsVisible)
            {
                return;
            }

            needsRefresh = false;
            latestStats = PriorityStatsAnalyzer.CollectActiveWorldStats();

            if (latestStats.WorldId != lastWorldId)
            {
                lastWorldId = latestStats.WorldId;
                expandedBuckets.Clear();
                defaultExpandAppliedForWorld = false;
            }

            if (!defaultExpandAppliedForWorld && latestStats.Buckets.Count > 0)
            {
                defaultExpandAppliedForWorld = true;
                if (latestStats.Buckets.Count <= 4)
                {
                    for (int i = 0; i < latestStats.Buckets.Count; i++)
                    {
                        expandedBuckets.Add(latestStats.Buckets[i].Priority);
                    }
                }
                else
                {
                    expandedBuckets.Add(latestStats.Buckets[0].Priority);
                }
            }

            // If tracked priority disappeared completely, keep filter cleared cleanly? Better: keep until user cancels
            // so newly added tasks of that priority get highlighted automatically.

            AdjustPanelHeight();
            RenderPanel(forceRebuild);
        }

        private static void OnDagGraphChanged()
        {
            needsRefresh = true;
            PriorityOverlayView.RequestRedraw();
        }

        private static void EnsureSubscribed()
        {
            if (!graphSubscribed)
            {
                PriorityDagManager.OnGraphChanged += OnDagGraphChanged;
                graphSubscribed = true;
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

        private static void AdjustPanelHeight()
        {
            if (rootRt == null || overlayCanvas == null)
            {
                return;
            }

            RectTransform canvasRt = overlayCanvas.transform as RectTransform;
            float canvasH = canvasRt != null && canvasRt.rect.height > 100f ? canvasRt.rect.height : Screen.height;
            float targetH = Mathf.Clamp(canvasH * 0.56f, 260f, MaxPanelHeight);
            rootRt.sizeDelta = new Vector2(PanelWidth, targetH);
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

            root = new GameObject("OniUtils_PriorityStatsPanel", typeof(RectTransform), typeof(Image));
            root.transform.SetParent(canvasGo.transform, false);

            rootRt = root.GetComponent<RectTransform>();
            rootRt.anchorMin = new Vector2(1f, 1f);
            rootRt.anchorMax = new Vector2(1f, 1f);
            rootRt.pivot = new Vector2(1f, 1f);
            rootRt.anchoredPosition = new Vector2(-16f, -92f);
            rootRt.sizeDelta = new Vector2(PanelWidth, MaxPanelHeight);

            Image bg = root.GetComponent<Image>();
            bg.color = new Color(0.09f, 0.11f, 0.15f, 0.94f);
            bg.raycastTarget = true;

            // Header bar (38px)
            GameObject header = CreatePanel("Header", root.transform, new Color(0.14f, 0.18f, 0.25f, 1f));
            RectTransform hRt = header.GetComponent<RectTransform>();
            hRt.anchorMin = new Vector2(0f, 1f);
            hRt.anchorMax = new Vector2(1f, 1f);
            hRt.pivot = new Vector2(0.5f, 1f);
            hRt.anchoredPosition = Vector2.zero;
            hRt.sizeDelta = new Vector2(0f, 38f);

            titleText = CreateLabel("Title", header.transform, "优先级统计", 14.5f, FontStyles.Bold, TextAlignmentOptions.Left, Color.white);
            titleText.textWrappingMode = TextWrappingModes.NoWrap;
            titleText.overflowMode = TextOverflowModes.Ellipsis;
            RectTransform tRt = titleText.rectTransform;
            tRt.anchorMin = new Vector2(0f, 0f);
            tRt.anchorMax = new Vector2(1f, 1f);
            tRt.offsetMin = new Vector2(10f, 0f);
            tRt.offsetMax = new Vector2(-132f, 0f);

            // Clear world DAG edges button (only visible when active world has edges)
            clearBtnGo = CreateButton("ClearDagBtn", header.transform, new Color(0.46f, 0.20f, 0.22f, 1f), "清空", 11.5f, OnClearDagClicked);
            RectTransform clRt = clearBtnGo.GetComponent<RectTransform>();
            clRt.anchorMin = new Vector2(1f, 0.5f);
            clRt.anchorMax = new Vector2(1f, 0.5f);
            clRt.pivot = new Vector2(1f, 0.5f);
            clRt.anchoredPosition = new Vector2(-84f, 0f);
            clRt.sizeDelta = new Vector2(44f, 25f);
            clearBtnGo.SetActive(false);

            // Sort toggle button
            sortBtnGo = CreateButton("SortBtn", header.transform, new Color(0.20f, 0.33f, 0.48f, 1f), "Sort", 12f, OnSortButtonClicked);
            RectTransform sbRt = sortBtnGo.GetComponent<RectTransform>();
            sbRt.anchorMin = new Vector2(1f, 0.5f);
            sbRt.anchorMax = new Vector2(1f, 0.5f);
            sbRt.pivot = new Vector2(1f, 0.5f);
            sbRt.anchoredPosition = new Vector2(-8f, 0f);
            sbRt.sizeDelta = new Vector2(70f, 25f);
            sortBtnBg = sortBtnGo.GetComponent<Image>();
            sortBtnText = sortBtnGo.GetComponentInChildren<TextMeshProUGUI>();
            ToolTip sortTip = sortBtnGo.AddComponent<ToolTip>();
            sortTip.toolTip = "进入/退出排序分组模式（快捷键：双击 P 或 Shift+P）";

            // Bulk shift row for active world priorities (-1 / +1)
            shiftBarGo = new GameObject("ShiftBar", typeof(RectTransform));
            shiftBarGo.transform.SetParent(root.transform, false);
            RectTransform shRt = shiftBarGo.GetComponent<RectTransform>();
            shRt.anchorMin = new Vector2(0f, 1f);
            shRt.anchorMax = new Vector2(1f, 1f);
            shRt.pivot = new Vector2(0.5f, 1f);
            shRt.anchoredPosition = new Vector2(0f, -42f);
            shRt.sizeDelta = new Vector2(-20f, 24f);

            HorizontalLayoutGroup shLayout = shiftBarGo.AddComponent<HorizontalLayoutGroup>();
            shLayout.spacing = 6f;
            shLayout.childControlWidth = true;
            shLayout.childControlHeight = true;
            shLayout.childForceExpandWidth = true;
            shLayout.childForceExpandHeight = true;

            CreateButton("ShiftDownBtn", shiftBarGo.transform, new Color(0.24f, 0.28f, 0.38f, 1f), "全部优先级 -1", 11.2f, () => OnShiftAllPrioritiesClicked(-1));
            CreateButton("ShiftUpBtn", shiftBarGo.transform, new Color(0.22f, 0.36f, 0.34f, 1f), "全部优先级 +1", 11.2f, () => OnShiftAllPrioritiesClicked(1));

            // Sort mode banner (shown only when Sort Mode is ON)
            sortBannerGo = CreatePanel("SortBanner", root.transform, new Color(0.08f, 0.24f, 0.28f, 0.96f));
            RectTransform bRt = sortBannerGo.GetComponent<RectTransform>();
            bRt.anchorMin = new Vector2(0f, 1f);
            bRt.anchorMax = new Vector2(1f, 1f);
            bRt.pivot = new Vector2(0.5f, 1f);
            bRt.anchoredPosition = new Vector2(0f, -40f);
            bRt.sizeDelta = new Vector2(-16f, 50f);

            sortBannerText = CreateLabel("SortBannerText", sortBannerGo.transform, "", 10.8f, FontStyles.Normal, TextAlignmentOptions.Left, new Color(0.84f, 0.98f, 0.96f, 1f));
            RectTransform sbtRt = sortBannerText.rectTransform;
            sbtRt.anchorMin = Vector2.zero;
            sbtRt.anchorMax = Vector2.one;
            sbtRt.offsetMin = new Vector2(8f, 2f);
            sbtRt.offsetMax = new Vector2(-8f, -2f);
            sortBannerGo.SetActive(false);

            // Tracking status bar (shown only when tracking is active)
            trackingBarGo = CreatePanel("TrackingBar", root.transform, new Color(0.24f, 0.22f, 0.12f, 0.96f));
            RectTransform tbRt = trackingBarGo.GetComponent<RectTransform>();
            tbRt.anchorMin = new Vector2(0f, 1f);
            tbRt.anchorMax = new Vector2(1f, 1f);
            tbRt.pivot = new Vector2(0.5f, 1f);
            tbRt.anchoredPosition = new Vector2(0f, -40f);
            tbRt.sizeDelta = new Vector2(-16f, 28f);

            trackingBarText = CreateLabel("TrackingBarText", trackingBarGo.transform, "", 11.2f, FontStyles.Bold, TextAlignmentOptions.Left, new Color(1.00f, 0.92f, 0.65f, 1f));
            trackingBarText.textWrappingMode = TextWrappingModes.NoWrap;
            trackingBarText.overflowMode = TextOverflowModes.Ellipsis;
            RectTransform tbtRt = trackingBarText.rectTransform;
            tbtRt.anchorMin = Vector2.zero;
            tbtRt.anchorMax = Vector2.one;
            tbtRt.offsetMin = new Vector2(8f, 0f);
            tbtRt.offsetMax = new Vector2(-66f, 0f);

            GameObject cancelTrackBtn = CreateButton("CancelTrackBtn", trackingBarGo.transform, new Color(0.45f, 0.24f, 0.18f, 1f), "取消追踪", 10.5f, OnCancelTrackingClicked);
            RectTransform ctbRt = cancelTrackBtn.GetComponent<RectTransform>();
            ctbRt.anchorMin = new Vector2(1f, 0.5f);
            ctbRt.anchorMax = new Vector2(1f, 0.5f);
            ctbRt.pivot = new Vector2(1f, 0.5f);
            ctbRt.anchoredPosition = new Vector2(-4f, 0f);
            ctbRt.sizeDelta = new Vector2(58f, 20f);
            trackingBarGo.SetActive(false);

            // Summary line
            summaryText = CreateLabel("Summary", root.transform, "", 11.5f, FontStyles.Normal, TextAlignmentOptions.Left, new Color(0.84f, 0.89f, 0.96f, 1f));
            summaryText.textWrappingMode = TextWrappingModes.NoWrap;
            summaryText.overflowMode = TextOverflowModes.Ellipsis;
            RectTransform sRt = summaryText.rectTransform;
            sRt.anchorMin = new Vector2(0f, 1f);
            sRt.anchorMax = new Vector2(1f, 1f);
            sRt.pivot = new Vector2(0.5f, 1f);
            sRt.anchoredPosition = new Vector2(0f, -44f);
            sRt.sizeDelta = new Vector2(-20f, 22f);

            // Stacked proportion bar
            GameObject stackObj = CreatePanel("StackedBar", root.transform, new Color(0.05f, 0.06f, 0.08f, 1f));
            stackedBarContainer = stackObj.GetComponent<RectTransform>();
            stackedBarContainer.anchorMin = new Vector2(0f, 1f);
            stackedBarContainer.anchorMax = new Vector2(1f, 1f);
            stackedBarContainer.pivot = new Vector2(0.5f, 1f);
            stackedBarContainer.anchoredPosition = new Vector2(0f, -68f);
            stackedBarContainer.sizeDelta = new Vector2(-20f, 14f);

            HorizontalLayoutGroup stackLayout = stackObj.AddComponent<HorizontalLayoutGroup>();
            stackLayout.spacing = 1f;
            stackLayout.childControlWidth = true;
            stackLayout.childControlHeight = true;
            stackLayout.childForceExpandWidth = false;
            stackLayout.childForceExpandHeight = true;

            // ScrollRect for priority buckets & category sub-rows
            GameObject scrollObj = new GameObject("Scroll", typeof(RectTransform), typeof(Image), typeof(Mask), typeof(ScrollRect));
            scrollObj.transform.SetParent(root.transform, false);
            scrollRt = scrollObj.GetComponent<RectTransform>();
            scrollRt.anchorMin = new Vector2(0f, 0f);
            scrollRt.anchorMax = new Vector2(1f, 1f);
            scrollRt.offsetMin = new Vector2(10f, 10f);
            scrollRt.offsetMax = new Vector2(-10f, -88f);
            scrollObj.GetComponent<Image>().color = new Color(0.07f, 0.08f, 0.11f, 0.90f);
            scrollObj.GetComponent<Mask>().showMaskGraphic = true;

            GameObject contentObj = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            contentObj.transform.SetParent(scrollObj.transform, false);
            rowsContainer = contentObj.GetComponent<RectTransform>();
            rowsContainer.anchorMin = new Vector2(0f, 1f);
            rowsContainer.anchorMax = new Vector2(1f, 1f);
            rowsContainer.pivot = new Vector2(0.5f, 1f);
            rowsContainer.anchoredPosition = Vector2.zero;
            rowsContainer.sizeDelta = Vector2.zero;

            VerticalLayoutGroup vlg = contentObj.GetComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(6, 6, 6, 6);
            vlg.spacing = 4f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            ContentSizeFitter csf = contentObj.GetComponent<ContentSizeFitter>();
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            ScrollRect sr = scrollObj.GetComponent<ScrollRect>();
            sr.viewport = scrollRt;
            sr.content = rowsContainer;
            sr.horizontal = false;
            sr.vertical = true;
            sr.scrollSensitivity = 24f;

            root.SetActive(false);
        }

        private static void OnSortButtonClicked()
        {
            PrioritySortController.ToggleSortMode();
        }

        private static void OnClearDagClicked()
        {
            if (ClusterManager.Instance == null)
            {
                return;
            }

            int removed = PriorityDagManager.ClearWorldEdges(ClusterManager.Instance.activeWorldId);
            if (removed > 0)
            {
                string sound = GlobalAssets.GetSound("Tile_Cancel");
                if (!string.IsNullOrEmpty(sound))
                {
                    KMonoBehaviour.PlaySound(sound);
                }
            }
            needsRefresh = true;
        }

        private static void OnShiftAllPrioritiesClicked(int delta)
        {
            if (ClusterManager.Instance == null || Components.Prioritizables == null || delta == 0)
            {
                return;
            }

            int activeWorldId = ClusterManager.Instance.activeWorldId;
            int changedCount = 0;

            List<Prioritizable> items = Components.Prioritizables.Items;
            for (int i = 0; i < items.Count; i++)
            {
                Prioritizable p = items[i];
                if (p == null || !p.showIcon || !p.IsPrioritizable())
                {
                    continue;
                }

                // Strictly match the currently active world only.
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

                PrioritySetting current = p.GetMasterPriority();
                if (current.priority_class != PriorityScreen.PriorityClass.basic
                    && current.priority_class != PriorityScreen.PriorityClass.high)
                {
                    continue;
                }

                int newVal = Mathf.Clamp(current.priority_value + delta, 1, 9);
                if (newVal != current.priority_value)
                {
                    p.SetMasterPriority(new PrioritySetting(current.priority_class, newVal));
                    changedCount++;
                }
            }

            if (changedCount > 0)
            {
                PriorityScreen.PlayPriorityConfirmSound(new PrioritySetting(PriorityScreen.PriorityClass.basic, delta > 0 ? 7 : 4));
            }
            else
            {
                string sound = GlobalAssets.GetSound("Negative");
                if (!string.IsNullOrEmpty(sound))
                {
                    KMonoBehaviour.PlaySound(sound);
                }
            }

            RefreshNow(forceRebuild: true);
            PriorityOverlayView.RequestRedraw();
        }

        private static void OnCancelTrackingClicked()
        {
            ClearTracking();
            RefreshNow(forceRebuild: true);
        }

        private static void OnBucketClicked(PriorityKey pKey)
        {
            if (TrackedPriority.HasValue && TrackedPriority.Value == pKey && string.IsNullOrEmpty(TrackedCategoryKey))
            {
                ClearTracking();
            }
            else
            {
                TrackedPriority = pKey;
                TrackedCategoryKey = null;
                expandedBuckets.Add(pKey);
            }

            PlayClickSound();
            RefreshNow(forceRebuild: true);
            PriorityOverlayView.RequestRedraw();
        }

        private static void OnToggleExpandClicked(PriorityKey pKey)
        {
            if (!expandedBuckets.Remove(pKey))
            {
                expandedBuckets.Add(pKey);
            }

            PlayClickSound();
            RefreshNow(forceRebuild: true);
        }

        private static void OnCategoryClicked(PriorityKey pKey, string categoryKey)
        {
            if (TrackedPriority.HasValue && TrackedPriority.Value == pKey && TrackedCategoryKey == categoryKey)
            {
                // Revert to tracking the whole priority bucket
                TrackedCategoryKey = null;
            }
            else
            {
                TrackedPriority = pKey;
                TrackedCategoryKey = categoryKey;
                expandedBuckets.Add(pKey);
            }

            PlayClickSound();
            RefreshNow(forceRebuild: true);
            PriorityOverlayView.RequestRedraw();
        }

        private static void UpdateSortUi()
        {
            if (sortBtnBg == null || sortBtnText == null)
            {
                return;
            }

            bool active = PrioritySortController.IsActive;
            sortBtnBg.color = active
                ? new Color(0.14f, 0.56f, 0.54f, 1f)
                : new Color(0.20f, 0.33f, 0.48f, 1f);
            sortBtnText.text = active ? "Sort [开]" : "Sort";
        }

        private static void UpdateHeaderLayout()
        {
            if (root == null || summaryText == null || stackedBarContainer == null || scrollRt == null)
            {
                return;
            }

            float y = -42f;

            if (shiftBarGo != null)
            {
                shiftBarGo.SetActive(true);
                RectTransform shRt = shiftBarGo.GetComponent<RectTransform>();
                shRt.anchoredPosition = new Vector2(0f, y);
                y -= 28f;
            }

            if (sortBannerGo != null)
            {
                bool showSort = PrioritySortController.IsActive;
                sortBannerGo.SetActive(showSort);
                if (showSort)
                {
                    RectTransform bRt = sortBannerGo.GetComponent<RectTransform>();
                    bRt.anchoredPosition = new Vector2(0f, y);
                    y -= 54f;
                }
            }

            if (trackingBarGo != null)
            {
                bool showTrack = HasActiveTracking;
                trackingBarGo.SetActive(showTrack);
                if (showTrack)
                {
                    RectTransform tbRt = trackingBarGo.GetComponent<RectTransform>();
                    tbRt.anchoredPosition = new Vector2(0f, y);
                    y -= 32f;
                }
            }

            summaryText.rectTransform.anchoredPosition = new Vector2(0f, y - 2f);
            y -= 24f;

            stackedBarContainer.anchoredPosition = new Vector2(0f, y - 2f);
            y -= 20f;

            scrollRt.offsetMax = new Vector2(-10f, y - 2f);
        }

        private static void UpdateTrackingBarText()
        {
            if (trackingBarText == null || !TrackedPriority.HasValue)
            {
                return;
            }

            string catPart = string.Empty;
            if (!string.IsNullOrEmpty(TrackedCategoryKey) && latestStats != null)
            {
                for (int i = 0; i < latestStats.Buckets.Count; i++)
                {
                    PriorityBucketStat b = latestStats.Buckets[i];
                    if (b.Priority == TrackedPriority.Value)
                    {
                        for (int j = 0; j < b.Categories.Count; j++)
                        {
                            if (b.Categories[j].CategoryKey == TrackedCategoryKey)
                            {
                                catPart = " · " + b.Categories[j].CategoryName;
                                break;
                            }
                        }
                        break;
                    }
                }
            }

            trackingBarText.text =
                $"追踪: {TrackedPriority.Value.GetDisplayName()}{catPart} (屏内 {lastOnScreenCount} / 屏外 {lastOffScreenCount})";
        }

        private static void RenderPanel(bool forceRebuild)
        {
            if (latestStats == null || titleText == null || summaryText == null || rowsContainer == null)
            {
                return;
            }

            UpdateSortUi();
            UpdateHeaderLayout();

            int activeWorldId = latestStats.WorldId;
            PriorityDagManager.GetActiveWorldStats(activeWorldId, out int edgeCount, out int groupCount, out int wccCount);

            if (clearBtnGo != null)
            {
                clearBtnGo.SetActive(edgeCount > 0 || groupCount > 0);
            }

            titleText.text = $"优先级统计 · {latestStats.WorldName}";

            if (sortBannerText != null && PrioritySortController.IsActive)
            {
                sortBannerText.text =
                    $"拖拽/点 A→B 连线 | 按住Ctrl拖拽或连点分组\n点线断开 | Shift+点组解组 / 点任务清线 | 右键/Esc退出\n当前世界: <b>{edgeCount}</b>条连线 | <b>{groupCount}</b>个分组 | <b>{wccCount}</b>个分量";
            }

            if (HasActiveTracking)
            {
                UpdateTrackingBarText();
            }

            int urgentCount = 0;
            for (int i = 0; i < latestStats.Buckets.Count; i++)
            {
                if (latestStats.Buckets[i].Priority.IsTopPriority)
                {
                    urgentCount += latestStats.Buckets[i].Count;
                }
            }

            summaryText.text = groupCount > 0
                ? $"当前世界共 <b>{latestStats.TotalCount}</b> 项 | 紧急: <color=#FFD147><b>{urgentCount}</b></color> | DAG: {edgeCount}边 / {groupCount}组"
                : $"当前世界共 <b>{latestStats.TotalCount}</b> 项 | 紧急: <color=#FFD147><b>{urgentCount}</b></color> | DAG: {edgeCount}边 / {wccCount}分量";

            RenderStackedBar(latestStats);
            RenderRows(latestStats, forceRebuild);
        }

        private static void RenderStackedBar(PriorityWorldStats stats)
        {
            if (stackedBarContainer == null)
            {
                return;
            }

            if (stats.TotalCount <= 0 || stats.Buckets.Count == 0)
            {
                if (emptyStackedGo != null && cachedStackedSegs.Count == 0)
                {
                    return;
                }

                ClearStackedBarChildren();
                emptyStackedGo = CreatePanel("Empty", stackedBarContainer, new Color(0.18f, 0.20f, 0.25f, 1f));
                emptyStackedGo.GetComponent<Image>().raycastTarget = false;
                emptyStackedGo.AddComponent<LayoutElement>().flexibleWidth = 1f;
                return;
            }

            // Count non-zero buckets and check if cached segments match in order.
            int nonZeroCount = 0;
            bool matches = emptyStackedGo == null;
            for (int i = 0; i < stats.Buckets.Count; i++)
            {
                PriorityBucketStat b = stats.Buckets[i];
                if (b.Count <= 0) continue;

                if (matches)
                {
                    if (nonZeroCount >= cachedStackedSegs.Count || cachedStackedSegs[nonZeroCount].Key != b.Priority)
                    {
                        matches = false;
                    }
                }
                nonZeroCount++;
            }

            if (matches && nonZeroCount == cachedStackedSegs.Count)
            {
                int idx = 0;
                for (int i = 0; i < stats.Buckets.Count; i++)
                {
                    PriorityBucketStat b = stats.Buckets[i];
                    if (b.Count <= 0) continue;

                    StackedSegUi seg = cachedStackedSegs[idx++];
                    seg.Img.color = b.AccentColor;
                    seg.Layout.flexibleWidth = b.Count;
                }
                return;
            }

            ClearStackedBarChildren();

            for (int i = 0; i < stats.Buckets.Count; i++)
            {
                PriorityBucketStat b = stats.Buckets[i];
                if (b.Count <= 0)
                {
                    continue;
                }

                GameObject segGo = CreatePanel("Seg_" + i, stackedBarContainer, b.AccentColor);
                Image segImg = segGo.GetComponent<Image>();
                segImg.raycastTarget = false;
                LayoutElement le = segGo.AddComponent<LayoutElement>();
                le.flexibleWidth = b.Count;
                le.minWidth = 3f;

                cachedStackedSegs.Add(new StackedSegUi
                {
                    Key = b.Priority,
                    Root = segGo,
                    Img = segImg,
                    Layout = le
                });
            }
        }

        private static void ClearStackedBarChildren()
        {
            for (int i = stackedBarContainer.childCount - 1; i >= 0; i--)
            {
                Object.Destroy(stackedBarContainer.GetChild(i).gameObject);
            }
            cachedStackedSegs.Clear();
            emptyStackedGo = null;
        }

        private static bool MatchesRowStructure(PriorityWorldStats stats)
        {
            if (stats.Buckets.Count == 0)
            {
                return emptyRowGo != null && cachedBucketRows.Count == 0;
            }

            if (emptyRowGo != null || cachedBucketRows.Count != stats.Buckets.Count)
            {
                return false;
            }

            for (int i = 0; i < stats.Buckets.Count; i++)
            {
                PriorityBucketStat bucket = stats.Buckets[i];
                BucketRowUi ui = cachedBucketRows[i];
                bool isExpanded = expandedBuckets.Contains(bucket.Priority);

                if (ui.Key != bucket.Priority || ui.IsExpanded != isExpanded)
                {
                    return false;
                }

                if (isExpanded)
                {
                    if (ui.SubRows.Count != bucket.Categories.Count)
                    {
                        return false;
                    }

                    for (int j = 0; j < bucket.Categories.Count; j++)
                    {
                        if (ui.SubRows[j].CategoryKey != bucket.Categories[j].CategoryKey)
                        {
                            return false;
                        }
                    }
                }
                else if (ui.SubRows.Count != 0)
                {
                    return false;
                }
            }

            return true;
        }

        private static void UpdateRowsInPlace(PriorityWorldStats stats)
        {
            for (int i = 0; i < stats.Buckets.Count; i++)
            {
                PriorityBucketStat bucket = stats.Buckets[i];
                BucketRowUi ui = cachedBucketRows[i];
                PriorityKey pKey = bucket.Priority;
                bool isTrackedBucket = TrackedPriority.HasValue && TrackedPriority.Value == pKey;
                bool isTrackedWhole = isTrackedBucket && string.IsNullOrEmpty(TrackedCategoryKey);

                ui.TrackBg.color = GetBucketRowBg(bucket.AccentColor, isTrackedBucket, isTrackedWhole);
                ui.Stripe.gameObject.SetActive(isTrackedBucket);
                ui.ExpLbl.text = ui.IsExpanded ? "-" : "+";
                ui.ExpBg.color = ui.IsExpanded
                    ? new Color(0.22f, 0.30f, 0.40f, 0.96f)
                    : new Color(0.18f, 0.23f, 0.31f, 0.96f);

                float ratio = Mathf.Clamp01(bucket.PercentOfWorld / 100f);
                ui.FillRt.anchorMax = new Vector2(ratio, 1f);
                ui.ValLbl.text = $"{bucket.Count} 项 ({bucket.PercentOfWorld:F1}%)";

                if (!ui.IsExpanded)
                {
                    continue;
                }

                for (int j = 0; j < bucket.Categories.Count; j++)
                {
                    PriorityCategoryStat cat = bucket.Categories[j];
                    CategoryRowUi subUi = ui.SubRows[j];
                    bool isTrackedCat = isTrackedBucket && TrackedCategoryKey == cat.CategoryKey;

                    subUi.Bg.color = GetSubRowBg(cat.BarColor, isTrackedCat);
                    float subRatio = Mathf.Clamp01(cat.PercentInPriority / 100f);
                    subUi.FillRt.anchorMax = new Vector2(subRatio, 1f);
                    subUi.ValLbl.text = $"{cat.Count} ({cat.PercentInPriority:F1}%)";
                }
            }
        }

        private static Color GetBucketRowBg(Color accentColor, bool isTrackedBucket, bool isTrackedWhole)
        {
            if (isTrackedWhole)
            {
                return new Color(
                    Mathf.Lerp(0.12f, accentColor.r, 0.26f),
                    Mathf.Lerp(0.14f, accentColor.g, 0.26f),
                    Mathf.Lerp(0.19f, accentColor.b, 0.26f),
                    0.95f);
            }

            return isTrackedBucket
                ? new Color(0.16f, 0.20f, 0.26f, 0.92f)
                : new Color(0.12f, 0.14f, 0.19f, 0.88f);
        }

        private static Color GetSubRowBg(Color barColor, bool isTrackedCat)
        {
            return isTrackedCat
                ? new Color(
                    Mathf.Lerp(0.10f, barColor.r, 0.28f),
                    Mathf.Lerp(0.12f, barColor.g, 0.28f),
                    Mathf.Lerp(0.16f, barColor.b, 0.28f),
                    0.94f)
                : new Color(0.09f, 0.11f, 0.15f, 0.80f);
        }

        private static void RenderRows(PriorityWorldStats stats, bool forceRebuild)
        {
            if (!forceRebuild && MatchesRowStructure(stats))
            {
                if (stats.Buckets.Count > 0)
                {
                    UpdateRowsInPlace(stats);
                }
                return;
            }

            // Never destroy/rebuild clickable rows mid-press on a background timer tick.
            if (!forceRebuild && Input.GetMouseButton(0))
            {
                needsRefresh = true;
                return;
            }

            for (int i = rowsContainer.childCount - 1; i >= 0; i--)
            {
                Object.Destroy(rowsContainer.GetChild(i).gameObject);
            }
            cachedBucketRows.Clear();
            emptyRowGo = null;

            if (stats.Buckets.Count == 0)
            {
                TextMeshProUGUI emptyLbl = CreateLabel("Empty", rowsContainer, "当前世界暂无待处理的可设优先级任务。", 12f, FontStyles.Normal, TextAlignmentOptions.Center, new Color(0.65f, 0.70f, 0.78f, 1f));
                emptyLbl.gameObject.AddComponent<LayoutElement>().preferredHeight = 44f;
                emptyRowGo = emptyLbl.gameObject;
                return;
            }

            for (int i = 0; i < stats.Buckets.Count; i++)
            {
                PriorityBucketStat bucket = stats.Buckets[i];
                PriorityKey pKey = bucket.Priority;
                bool isTrackedBucket = TrackedPriority.HasValue && TrackedPriority.Value == pKey;
                bool isTrackedWhole = isTrackedBucket && string.IsNullOrEmpty(TrackedCategoryKey);
                bool isExpanded = expandedBuckets.Contains(pKey);

                // Outer row is a pure layout container (no Button/Image) holding two non-overlapping sibling buttons.
                GameObject row = new GameObject("Bucket_" + i, typeof(RectTransform));
                row.transform.SetParent(rowsContainer, false);
                row.AddComponent<LayoutElement>().preferredHeight = 30f;

                // Left sibling button: Expand/Collapse
                Color expBgColor = isExpanded
                    ? new Color(0.22f, 0.30f, 0.40f, 0.96f)
                    : new Color(0.18f, 0.23f, 0.31f, 0.96f);
                GameObject expBtnGo = CreatePanel("ExpBtn", row.transform, expBgColor);
                RectTransform ebRt = expBtnGo.GetComponent<RectTransform>();
                ebRt.anchorMin = new Vector2(0f, 0.5f);
                ebRt.anchorMax = new Vector2(0f, 0.5f);
                ebRt.pivot = new Vector2(0f, 0.5f);
                ebRt.anchoredPosition = new Vector2(2f, 0f);
                ebRt.sizeDelta = new Vector2(24f, 24f);
                Image expBg = expBtnGo.GetComponent<Image>();
                Button expBtn = expBtnGo.AddComponent<Button>();
                expBtn.targetGraphic = expBg;
                ApplyButtonVisuals(expBtn);
                expBtn.onClick.AddListener(() => OnToggleExpandClicked(pKey));

                TextMeshProUGUI expLbl = CreateLabel("Arrow", expBtnGo.transform, isExpanded ? "-" : "+", 14f, FontStyles.Bold, TextAlignmentOptions.Center, new Color(0.90f, 0.94f, 0.99f, 1f));
                expLbl.rectTransform.anchorMin = Vector2.zero;
                expLbl.rectTransform.anchorMax = Vector2.one;
                expLbl.rectTransform.offsetMin = Vector2.zero;
                expLbl.rectTransform.offsetMax = Vector2.zero;

                // Right sibling button: Track priority
                Color rowBg = GetBucketRowBg(bucket.AccentColor, isTrackedBucket, isTrackedWhole);
                GameObject trackBtnGo = CreatePanel("TrackBtn", row.transform, rowBg);
                RectTransform tbRt = trackBtnGo.GetComponent<RectTransform>();
                tbRt.anchorMin = new Vector2(0f, 0f);
                tbRt.anchorMax = new Vector2(1f, 1f);
                tbRt.offsetMin = new Vector2(30f, 0f);
                tbRt.offsetMax = Vector2.zero;
                Image trackBg = trackBtnGo.GetComponent<Image>();
                Button rowBtn = trackBtnGo.AddComponent<Button>();
                rowBtn.targetGraphic = trackBg;
                ApplyButtonVisuals(rowBtn);
                rowBtn.onClick.AddListener(() => OnBucketClicked(pKey));

                // Left accent stripe when tracked
                GameObject stripeGo = CreatePanel("Stripe", trackBtnGo.transform, bucket.AccentColor);
                RectTransform stRt = stripeGo.GetComponent<RectTransform>();
                stRt.anchorMin = new Vector2(0f, 0f);
                stRt.anchorMax = new Vector2(0f, 1f);
                stRt.offsetMin = Vector2.zero;
                stRt.offsetMax = new Vector2(3f, 0f);
                Image stripeImg = stripeGo.GetComponent<Image>();
                stripeImg.raycastTarget = false;
                stripeGo.SetActive(isTrackedBucket);

                // Priority badge
                GameObject badge = CreatePanel("Badge", trackBtnGo.transform, bucket.AccentColor);
                badge.GetComponent<Image>().raycastTarget = false;
                RectTransform bdRt = badge.GetComponent<RectTransform>();
                bdRt.anchorMin = new Vector2(0f, 0.5f);
                bdRt.anchorMax = new Vector2(0f, 0.5f);
                bdRt.pivot = new Vector2(0f, 0.5f);
                bdRt.anchoredPosition = new Vector2(6f, 0f);
                bdRt.sizeDelta = new Vector2(26f, 20f);

                TextMeshProUGUI bdLbl = CreateLabel("BadgeLbl", badge.transform, pKey.GetShortLabel(), 11.5f, FontStyles.Bold, TextAlignmentOptions.Center, new Color(0.06f, 0.07f, 0.09f, 1f));
                bdLbl.rectTransform.anchorMin = Vector2.zero;
                bdLbl.rectTransform.anchorMax = Vector2.one;
                bdLbl.rectTransform.offsetMin = Vector2.zero;
                bdLbl.rectTransform.offsetMax = Vector2.zero;

                // Proportion bar track
                GameObject track = CreatePanel("Track", trackBtnGo.transform, new Color(0.05f, 0.06f, 0.09f, 1f));
                track.GetComponent<Image>().raycastTarget = false;
                RectTransform trRt = track.GetComponent<RectTransform>();
                trRt.anchorMin = new Vector2(0f, 0.5f);
                trRt.anchorMax = new Vector2(1f, 0.5f);
                trRt.offsetMin = new Vector2(38f, -6f);
                trRt.offsetMax = new Vector2(-102f, 6f);

                float ratio = Mathf.Clamp01(bucket.PercentOfWorld / 100f);
                GameObject fill = CreatePanel("Fill", track.transform, bucket.AccentColor);
                fill.GetComponent<Image>().raycastTarget = false;
                RectTransform fRt = fill.GetComponent<RectTransform>();
                fRt.anchorMin = Vector2.zero;
                fRt.anchorMax = new Vector2(ratio, 1f);
                fRt.offsetMin = Vector2.zero;
                fRt.offsetMax = Vector2.zero;

                // Value text
                string valText = $"{bucket.Count} 项 ({bucket.PercentOfWorld:F1}%)";
                TextMeshProUGUI valLbl = CreateLabel("Val", trackBtnGo.transform, valText, 11.2f, FontStyles.Bold, TextAlignmentOptions.Right, Color.white);
                RectTransform vRt = valLbl.rectTransform;
                vRt.anchorMin = new Vector2(1f, 0f);
                vRt.anchorMax = new Vector2(1f, 1f);
                vRt.offsetMin = new Vector2(-98f, 0f);
                vRt.offsetMax = new Vector2(-8f, 0f);

                BucketRowUi rowUi = new BucketRowUi
                {
                    Key = pKey,
                    IsExpanded = isExpanded,
                    Root = row,
                    TrackBg = trackBg,
                    Stripe = stripeImg,
                    ExpBg = expBg,
                    ExpLbl = expLbl,
                    FillRt = fRt,
                    ValLbl = valLbl
                };
                cachedBucketRows.Add(rowUi);

                if (!isExpanded)
                {
                    continue;
                }

                // Category sub-rows
                for (int j = 0; j < bucket.Categories.Count; j++)
                {
                    PriorityCategoryStat cat = bucket.Categories[j];
                    string catKey = cat.CategoryKey;
                    bool isTrackedCat = isTrackedBucket && TrackedCategoryKey == catKey;

                    Color subBg = GetSubRowBg(cat.BarColor, isTrackedCat);

                    GameObject subRow = CreatePanel($"Sub_{i}_{j}", rowsContainer, subBg);
                    subRow.AddComponent<LayoutElement>().preferredHeight = 22f;

                    Image subImg = subRow.GetComponent<Image>();
                    Button subBtn = subRow.AddComponent<Button>();
                    subBtn.targetGraphic = subImg;
                    ApplyButtonVisuals(subBtn);
                    subBtn.onClick.AddListener(() => OnCategoryClicked(pKey, catKey));

                    GameObject dot = CreatePanel("Dot", subRow.transform, cat.BarColor);
                    dot.GetComponent<Image>().raycastTarget = false;
                    RectTransform dRt = dot.GetComponent<RectTransform>();
                    dRt.anchorMin = new Vector2(0f, 0.5f);
                    dRt.anchorMax = new Vector2(0f, 0.5f);
                    dRt.pivot = new Vector2(0f, 0.5f);
                    dRt.anchoredPosition = new Vector2(34f, 0f);
                    dRt.sizeDelta = new Vector2(7f, 12f);

                    TextMeshProUGUI catLbl = CreateLabel("CatName", subRow.transform, cat.CategoryName, 11f, FontStyles.Normal, TextAlignmentOptions.Left, new Color(0.88f, 0.92f, 0.97f, 1f));
                    catLbl.textWrappingMode = TextWrappingModes.NoWrap;
                    catLbl.overflowMode = TextOverflowModes.Ellipsis;
                    RectTransform cnRt = catLbl.rectTransform;
                    cnRt.anchorMin = new Vector2(0f, 0f);
                    cnRt.anchorMax = new Vector2(0f, 1f);
                    cnRt.offsetMin = new Vector2(46f, 0f);
                    cnRt.offsetMax = new Vector2(126f, 0f);

                    GameObject subTrack = CreatePanel("SubTrack", subRow.transform, new Color(0.04f, 0.05f, 0.08f, 1f));
                    subTrack.GetComponent<Image>().raycastTarget = false;
                    RectTransform strRt = subTrack.GetComponent<RectTransform>();
                    strRt.anchorMin = new Vector2(0f, 0.5f);
                    strRt.anchorMax = new Vector2(1f, 0.5f);
                    strRt.offsetMin = new Vector2(128f, -4f);
                    strRt.offsetMax = new Vector2(-88f, 4f);

                    float subRatio = Mathf.Clamp01(cat.PercentInPriority / 100f);
                    GameObject subFill = CreatePanel("SubFill", subTrack.transform, cat.BarColor);
                    subFill.GetComponent<Image>().raycastTarget = false;
                    RectTransform sfRt = subFill.GetComponent<RectTransform>();
                    sfRt.anchorMin = Vector2.zero;
                    sfRt.anchorMax = new Vector2(subRatio, 1f);
                    sfRt.offsetMin = Vector2.zero;
                    sfRt.offsetMax = Vector2.zero;

                    TextMeshProUGUI subVal = CreateLabel("SubVal", subRow.transform, $"{cat.Count} ({cat.PercentInPriority:F1}%)", 10.6f, FontStyles.Normal, TextAlignmentOptions.Right, new Color(0.84f, 0.90f, 0.96f, 1f));
                    RectTransform svRt = subVal.rectTransform;
                    svRt.anchorMin = new Vector2(1f, 0f);
                    svRt.anchorMax = new Vector2(1f, 1f);
                    svRt.offsetMin = new Vector2(-84f, 0f);
                    svRt.offsetMax = new Vector2(-8f, 0f);

                    rowUi.SubRows.Add(new CategoryRowUi
                    {
                        CategoryKey = catKey,
                        Root = subRow,
                        Bg = subImg,
                        FillRt = sfRt,
                        ValLbl = subVal
                    });
                }
            }
        }

        private static void PlayClickSound()
        {
            string sound = GlobalAssets.GetSound("HUD_Click");
            if (!string.IsNullOrEmpty(sound))
            {
                KMonoBehaviour.PlaySound(sound);
            }
        }

        private static GameObject CreatePanel(string name, Transform parent, Color color)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = color;
            return go;
        }

        private static TextMeshProUGUI CreateLabel(
            string name,
            Transform parent,
            string text,
            float fontSize,
            FontStyles style,
            TextAlignmentOptions align,
            Color color)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            TextMeshProUGUI tmp = go.GetComponent<TextMeshProUGUI>();
            if (cachedFont != null) tmp.font = cachedFont;
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.fontStyle = style;
            tmp.alignment = align;
            tmp.color = color;
            tmp.raycastTarget = false;
            return tmp;
        }

        private static void ApplyButtonVisuals(Button btn)
        {
            ColorBlock cb = btn.colors;
            cb.normalColor = new Color(0.82f, 0.82f, 0.82f, 1f);
            cb.highlightedColor = Color.white;
            cb.pressedColor = new Color(0.68f, 0.68f, 0.68f, 1f);
            cb.selectedColor = cb.normalColor;
            cb.colorMultiplier = 1.35f;
            cb.fadeDuration = 0.05f;
            btn.colors = cb;
        }

        private static GameObject CreateButton(
            string name,
            Transform parent,
            Color bgColor,
            string labelText,
            float fontSize,
            UnityEngine.Events.UnityAction onClick)
        {
            GameObject go = CreatePanel(name, parent, bgColor);
            Button btn = go.AddComponent<Button>();
            btn.targetGraphic = go.GetComponent<Image>();
            ApplyButtonVisuals(btn);
            btn.onClick.AddListener(onClick);

            TextMeshProUGUI lbl = CreateLabel("Label", go.transform, labelText, fontSize, FontStyles.Bold, TextAlignmentOptions.Center, Color.white);
            RectTransform rt = lbl.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            return go;
        }
    }
}
