using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace OniUtils
{
    /// <summary>
    /// Vanilla-ONI styled interactive circuit power breakdown panel shown when paused with a wire selected.
    /// Supports recursive transformer pass-through, expandable Category -> Building hierarchy,
    /// click-to-track full-map highlights with off-screen directional wattage arrows,
    /// header drag-to-move, and whole-panel collapse/expand.
    /// </summary>
    public static class CircuitPowerChartPanel
    {
        private const float PanelWidth = 584f;
        private const float MaxPanelHeight = 520f;
        private const float CollapsedHeight = 44f;

        // Vanilla ONI plum/charcoal palette
        private static readonly Color FrameBorderColor = new Color(0.27f, 0.21f, 0.26f, 0.98f);
        private static readonly Color BodyBgColor = new Color(0.13f, 0.125f, 0.157f, 0.96f);      // #212028
        private static readonly Color HeaderBgColor = new Color(0.369f, 0.220f, 0.314f, 1f);     // #5E3850
        private static readonly Color HeaderDividerColor = new Color(0.478f, 0.306f, 0.412f, 1f); // #7A4E69
        private static readonly Color CardBgColor = new Color(0.165f, 0.153f, 0.196f, 1f);       // #2A2732
        private static readonly Color CardBorderColor = new Color(0.267f, 0.231f, 0.282f, 1f);   // #443B48
        private static readonly Color ScrollBgColor = new Color(0.094f, 0.090f, 0.118f, 1f);     // #18171E
        private static readonly Color ScrollBorderColor = new Color(0.235f, 0.204f, 0.259f, 1f); // #3C3442
        private static readonly Color TrackTroughColor = new Color(0.078f, 0.075f, 0.098f, 1f);  // #141319
        private static readonly Color BtnDefaultColor = new Color(0.275f, 0.212f, 0.271f, 1f);   // #463645
        private static readonly Color BtnActiveTealColor = new Color(0.184f, 0.388f, 0.333f, 1f); // #2F6355
        private static readonly Color BtnMutedColor = new Color(0.239f, 0.196f, 0.243f, 1f);     // #3D323E
        private static readonly Color CloseBtnColor = new Color(0.212f, 0.129f, 0.180f, 1f);     // #36212E
        private static readonly Color RowBgColor = new Color(0.149f, 0.141f, 0.180f, 0.96f);     // #26242E
        private static readonly Color SubRowBgColor = new Color(0.118f, 0.114f, 0.149f, 0.94f);  // #1E1D26
        private static readonly Color TrackingBarBg = new Color(0.231f, 0.169f, 0.212f, 0.98f);  // #3B2B36
        private static readonly Color TrackingAccentGold = new Color(0.949f, 0.757f, 0.306f, 1f); // #F2C14E

        private static GameObject root;
        private static RectTransform rootRt;
        private static Canvas overlayCanvas;
        private static TextMeshProUGUI titleText;
        private static GameObject summaryOuterGo;
        private static TextMeshProUGUI summaryText;
        private static Image transformerBtnBg;
        private static TextMeshProUGUI transformerBtnText;
        private static TextMeshProUGUI modeBtnText;
        private static TextMeshProUGUI collapseBtnText;
        private static GameObject trackingBarGo;
        private static Image trackingStripe;
        private static TextMeshProUGUI trackingBarText;
        private static RectTransform stackedBarOuter;
        private static RectTransform stackedBarContainer;
        private static RectTransform scrollOuterRt;
        private static RectTransform rowsContainer;
        private static TMP_FontAsset cachedFont;

        private static bool isCollapsed;
        private static bool hasCustomPosition;
        private static Vector2 savedAnchoredPosition;

        private static bool expandTransformers = true;
        private static PowerGroupMode currentMode = PowerGroupMode.ByBuildingCategory;
        private static readonly HashSet<string> expandedCategories = new HashSet<string>();

        private static bool userDismissedForSelection;
        private static KSelectable lastSelectedWire;
        private static ushort lastCircuitId = ushort.MaxValue;
        private static string lastWireName = string.Empty;
        private static CircuitAnalysisResult lastResult;

        private static int lastOnScreenCount;
        private static int lastOffScreenCount;
        private static float lastTrackedWatts;

        public static string TrackedCategoryKey { get; private set; }
        public static string TrackedPrefabKey { get; private set; }
        public static Color TrackedAccentColor { get; private set; } = TrackingAccentGold;
        public static bool HasActiveTracking => !string.IsNullOrEmpty(TrackedCategoryKey) || !string.IsNullOrEmpty(TrackedPrefabKey);
        public static bool IsVisible => root != null && root.activeSelf;

        public static void SetFontHint(TMP_FontAsset font)
        {
            if (font != null)
            {
                cachedFont = font;
            }
        }

        public static void Destroy()
        {
            ClearTracking();
            CircuitPowerOverlayView.Hide();

            if (root != null)
            {
                Object.Destroy(root);
                root = null;
            }

            rootRt = null;
            overlayCanvas = null;
            titleText = null;
            summaryOuterGo = null;
            summaryText = null;
            transformerBtnBg = null;
            transformerBtnText = null;
            modeBtnText = null;
            collapseBtnText = null;
            trackingBarGo = null;
            trackingStripe = null;
            trackingBarText = null;
            stackedBarOuter = null;
            stackedBarContainer = null;
            scrollOuterRt = null;
            rowsContainer = null;
            lastSelectedWire = null;
            lastCircuitId = ushort.MaxValue;
            lastWireName = string.Empty;
            lastResult = null;
            expandedCategories.Clear();
            userDismissedForSelection = false;
            isCollapsed = false;
            hasCustomPosition = false;
        }

        public static void OnActiveWorldChanged()
        {
            ClearTracking();
            if (IsVisible && lastResult != null)
            {
                RenderChart(lastResult);
            }
        }

        public static void ClearTracking()
        {
            TrackedCategoryKey = null;
            TrackedPrefabKey = null;
            TrackedAccentColor = TrackingAccentGold;
            lastOnScreenCount = 0;
            lastOffScreenCount = 0;
            lastTrackedWatts = 0f;
            CircuitPowerOverlayView.Hide();
        }

        public static void UpdateTrackingCounts(int onScreen, int offScreen, float totalWatts)
        {
            if (onScreen == lastOnScreenCount
                && offScreen == lastOffScreenCount
                && Mathf.Abs(totalWatts - lastTrackedWatts) < 0.5f)
            {
                return;
            }

            lastOnScreenCount = onScreen;
            lastOffScreenCount = offScreen;
            lastTrackedWatts = totalWatts;

            if (trackingBarGo != null && trackingBarGo.activeSelf)
            {
                UpdateTrackingBarText();
            }
        }

        public static List<PowerBuildingInstance> GetTrackedInstances()
        {
            if (!HasActiveTracking || lastResult == null)
            {
                return null;
            }

            if (!string.IsNullOrEmpty(TrackedPrefabKey))
            {
                if (!string.IsNullOrEmpty(TrackedCategoryKey))
                {
                    for (int i = 0; i < lastResult.ByBuildingCategory.Count; i++)
                    {
                        PowerCategoryEntry cat = lastResult.ByBuildingCategory[i];
                        if (cat.Key != TrackedCategoryKey) continue;

                        for (int j = 0; j < cat.BuildingTypes.Count; j++)
                        {
                            if (cat.BuildingTypes[j].PrefabKey == TrackedPrefabKey)
                            {
                                return cat.BuildingTypes[j].Instances;
                            }
                        }
                    }
                }

                for (int i = 0; i < lastResult.ByBuildingType.Count; i++)
                {
                    if (lastResult.ByBuildingType[i].PrefabKey == TrackedPrefabKey)
                    {
                        return lastResult.ByBuildingType[i].Instances;
                    }
                }
                return null;
            }

            if (!string.IsNullOrEmpty(TrackedCategoryKey))
            {
                for (int i = 0; i < lastResult.ByBuildingCategory.Count; i++)
                {
                    if (lastResult.ByBuildingCategory[i].Key == TrackedCategoryKey)
                    {
                        return lastResult.ByBuildingCategory[i].Instances;
                    }
                }
            }

            return null;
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

        public static void RefreshVisibility()
        {
            if (SpeedControlScreen.Instance == null || SelectTool.Instance == null)
            {
                Hide();
                return;
            }

            bool isPaused = SpeedControlScreen.Instance.IsPaused;
            KSelectable selected = SelectTool.Instance.selected;

            if (selected != lastSelectedWire)
            {
                lastSelectedWire = selected;
                userDismissedForSelection = false;
            }

            if (!isPaused || userDismissedForSelection)
            {
                Hide();
                return;
            }

            if (!CircuitPowerAnalyzer.TryGetSelectedWireCircuit(selected, out ushort circuitId, out string wireName))
            {
                Hide();
                return;
            }

            if (circuitId != lastCircuitId)
            {
                lastCircuitId = circuitId;
                lastWireName = wireName;
                expandedCategories.Clear();
                ClearTracking();
            }
            else
            {
                lastWireName = wireName;
            }

            if (!CircuitPowerAnalyzer.AnalyzeCircuit(circuitId, wireName, expandTransformers, out CircuitAnalysisResult result))
            {
                Hide();
                return;
            }

            lastResult = result;
            EnsureCreated();
            if (root != null)
            {
                root.SetActive(true);
                AdjustPanelHeight();
                if (hasCustomPosition && rootRt != null && rootRt.parent is RectTransform parentRt)
                {
                    Vector2 pos = savedAnchoredPosition;
                    ClampPositionToCanvas(parentRt, ref pos);
                    rootRt.anchoredPosition = pos;
                    savedAnchoredPosition = pos;
                }
                CircuitPowerOverlayView.EnsureBehindPowerPanel();
                RenderChart(result);
                if (HasActiveTracking)
                {
                    CircuitPowerOverlayView.Show();
                }
            }
        }

        public static bool IsPointerOverChart()
        {
            if (root == null || !root.activeInHierarchy || rootRt == null)
            {
                return false;
            }

            return RectTransformUtility.RectangleContainsScreenPoint(rootRt, KInputManager.GetMousePos(), GetUiCamera());
        }

        public static void Hide()
        {
            ClearTracking();
            if (root != null)
            {
                root.SetActive(false);
            }
            WireRebuildPanel.NotifyLayoutContextChanged();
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

            if (isCollapsed)
            {
                rootRt.sizeDelta = new Vector2(PanelWidth, CollapsedHeight);
                return;
            }

            RectTransform canvasRt = overlayCanvas.transform as RectTransform;
            float canvasH = canvasRt != null && canvasRt.rect.height > 100f ? canvasRt.rect.height : Screen.height;
            float targetH = Mathf.Clamp(canvasH * 0.60f, 320f, MaxPanelHeight);
            rootRt.sizeDelta = new Vector2(PanelWidth, targetH);
        }

        private static void ClampPositionToCanvas(RectTransform canvasRt, ref Vector2 anchoredPos)
        {
            if (canvasRt == null)
            {
                return;
            }

            float w = canvasRt.rect.width > 100f ? canvasRt.rect.width : Screen.width;
            float h = canvasRt.rect.height > 100f ? canvasRt.rect.height : Screen.height;
            float halfW = PanelWidth * 0.5f;

            float minX = -w * 0.5f - halfW + 120f;
            float maxX = w * 0.5f + halfW - 120f;
            anchoredPos.x = Mathf.Clamp(anchoredPos.x, minX, maxX);
            anchoredPos.y = Mathf.Clamp(anchoredPos.y, -h + CollapsedHeight, -4f);
        }

        private sealed class PowerPanelDragHandler : MonoBehaviour, IPointerDownHandler, IDragHandler
        {
            private Vector2 dragOffset;

            public void OnPointerDown(PointerEventData eventData)
            {
                if (eventData.button != PointerEventData.InputButton.Left || rootRt == null)
                {
                    return;
                }

                RectTransform parentRt = rootRt.parent as RectTransform;
                if (parentRt != null && RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    parentRt, eventData.position, eventData.pressEventCamera, out Vector2 localPt))
                {
                    dragOffset = rootRt.anchoredPosition - localPt;
                }
            }

            public void OnDrag(PointerEventData eventData)
            {
                if (eventData.button != PointerEventData.InputButton.Left || rootRt == null)
                {
                    return;
                }

                RectTransform parentRt = rootRt.parent as RectTransform;
                if (parentRt == null || !RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    parentRt, eventData.position, eventData.pressEventCamera, out Vector2 localPt))
                {
                    return;
                }

                Vector2 pos = localPt + dragOffset;
                ClampPositionToCanvas(parentRt, ref pos);
                rootRt.anchoredPosition = pos;
                savedAnchoredPosition = pos;
                hasCustomPosition = true;
                CircuitPowerOverlayView.RequestRedraw();
            }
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

            // Outer frame acts as a crisp 2px vanilla ONI border
            root = new GameObject("OniUtils_PowerChart", typeof(RectTransform), typeof(Image));
            root.transform.SetParent(canvasGo.transform, false);

            rootRt = root.GetComponent<RectTransform>();
            rootRt.anchorMin = new Vector2(0.5f, 1f);
            rootRt.anchorMax = new Vector2(0.5f, 1f);
            rootRt.pivot = new Vector2(0.5f, 1f);
            rootRt.anchoredPosition = new Vector2(0f, -64f);
            rootRt.sizeDelta = new Vector2(PanelWidth, MaxPanelHeight);

            Image frameImg = root.GetComponent<Image>();
            frameImg.color = FrameBorderColor;
            frameImg.raycastTarget = true;

            GameObject body = CreatePanel("Body", root.transform, BodyBgColor);
            body.GetComponent<Image>().raycastTarget = true;
            RectTransform bodyRt = body.GetComponent<RectTransform>();
            bodyRt.anchorMin = Vector2.zero;
            bodyRt.anchorMax = Vector2.one;
            bodyRt.offsetMin = new Vector2(2f, 2f);
            bodyRt.offsetMax = new Vector2(-2f, -2f);

            // Klei plum header bar (draggable)
            GameObject header = CreatePanel("Header", body.transform, HeaderBgColor);
            header.GetComponent<Image>().raycastTarget = true;
            header.AddComponent<PowerPanelDragHandler>();
            RectTransform hRt = header.GetComponent<RectTransform>();
            hRt.anchorMin = new Vector2(0f, 1f);
            hRt.anchorMax = new Vector2(1f, 1f);
            hRt.pivot = new Vector2(0.5f, 1f);
            hRt.anchoredPosition = Vector2.zero;
            hRt.sizeDelta = new Vector2(0f, 40f);

            GameObject headerLine = CreatePanel("HeaderDivider", header.transform, HeaderDividerColor);
            headerLine.GetComponent<Image>().raycastTarget = false;
            RectTransform hlRt = headerLine.GetComponent<RectTransform>();
            hlRt.anchorMin = new Vector2(0f, 0f);
            hlRt.anchorMax = new Vector2(1f, 0f);
            hlRt.offsetMin = Vector2.zero;
            hlRt.offsetMax = new Vector2(0f, 1f);

            titleText = CreateLabel("Title", header.transform, "", 15f, FontStyles.Bold, TextAlignmentOptions.Left, Color.white);
            titleText.textWrappingMode = TextWrappingModes.NoWrap;
            titleText.overflowMode = TextOverflowModes.Ellipsis;
            RectTransform tRt = titleText.rectTransform;
            tRt.anchorMin = new Vector2(0f, 0f);
            tRt.anchorMax = new Vector2(1f, 1f);
            tRt.offsetMin = new Vector2(12f, 0f);
            tRt.offsetMax = new Vector2(-276f, 0f);

            // Transformer expansion toggle button
            GameObject trBtn = CreateBorderedButton("TransformerBtn", header.transform, BtnActiveTealColor, CardBorderColor, "穿透变压器: 开", 11.4f, OnToggleExpandTransformersClicked);
            RectTransform trRt = trBtn.GetComponent<RectTransform>();
            trRt.anchorMin = new Vector2(1f, 0.5f);
            trRt.anchorMax = new Vector2(1f, 0.5f);
            trRt.pivot = new Vector2(1f, 0.5f);
            trRt.anchoredPosition = new Vector2(-158f, 0f);
            trRt.sizeDelta = new Vector2(112f, 26f);
            transformerBtnBg = trBtn.transform.Find("Inner").GetComponent<Image>();
            transformerBtnText = trBtn.GetComponentInChildren<TextMeshProUGUI>();

            // Mode toggle button
            GameObject modeBtn = CreateBorderedButton("ModeBtn", header.transform, BtnDefaultColor, HeaderDividerColor, "按建筑类", 11.5f, OnToggleModeClicked);
            RectTransform mRt = modeBtn.GetComponent<RectTransform>();
            mRt.anchorMin = new Vector2(1f, 0.5f);
            mRt.anchorMax = new Vector2(1f, 0.5f);
            mRt.pivot = new Vector2(1f, 0.5f);
            mRt.anchoredPosition = new Vector2(-70f, 0f);
            mRt.sizeDelta = new Vector2(82f, 26f);
            modeBtnText = modeBtn.GetComponentInChildren<TextMeshProUGUI>();

            // Collapse/Expand whole panel button
            GameObject collapseBtn = CreateBorderedButton("CollapseBtn", header.transform, BtnDefaultColor, HeaderDividerColor, "-", 15f, OnToggleCollapseClicked);
            RectTransform clRt = collapseBtn.GetComponent<RectTransform>();
            clRt.anchorMin = new Vector2(1f, 0.5f);
            clRt.anchorMax = new Vector2(1f, 0.5f);
            clRt.pivot = new Vector2(1f, 0.5f);
            clRt.anchoredPosition = new Vector2(-38f, 0f);
            clRt.sizeDelta = new Vector2(26f, 26f);
            collapseBtnText = collapseBtn.GetComponentInChildren<TextMeshProUGUI>();

            // Close button
            GameObject closeBtn = CreateBorderedButton("CloseBtn", header.transform, CloseBtnColor, HeaderDividerColor, "×", 16f, OnCloseClicked);
            RectTransform cRt = closeBtn.GetComponent<RectTransform>();
            cRt.anchorMin = new Vector2(1f, 0.5f);
            cRt.anchorMax = new Vector2(1f, 0.5f);
            cRt.pivot = new Vector2(1f, 0.5f);
            cRt.anchoredPosition = new Vector2(-8f, 0f);
            cRt.sizeDelta = new Vector2(26f, 26f);

            // Summary strip card (bordered)
            summaryOuterGo = CreatePanel("SummaryOuter", body.transform, CardBorderColor);
            RectTransform soRt = summaryOuterGo.GetComponent<RectTransform>();
            soRt.anchorMin = new Vector2(0f, 1f);
            soRt.anchorMax = new Vector2(1f, 1f);
            soRt.pivot = new Vector2(0.5f, 1f);
            soRt.anchoredPosition = new Vector2(0f, -46f);
            soRt.sizeDelta = new Vector2(-16f, 40f);

            GameObject sumInner = CreatePanel("SummaryInner", summaryOuterGo.transform, CardBgColor);
            RectTransform siRt = sumInner.GetComponent<RectTransform>();
            siRt.anchorMin = Vector2.zero;
            siRt.anchorMax = Vector2.one;
            siRt.offsetMin = new Vector2(1f, 1f);
            siRt.offsetMax = new Vector2(-1f, -1f);

            summaryText = CreateLabel("Summary", sumInner.transform, "", 12f, FontStyles.Normal, TextAlignmentOptions.Left, new Color(0.89f, 0.87f, 0.91f, 1f));
            summaryText.lineSpacing = 4f;
            RectTransform sRt = summaryText.rectTransform;
            sRt.anchorMin = Vector2.zero;
            sRt.anchorMax = Vector2.one;
            sRt.offsetMin = new Vector2(10f, 2f);
            sRt.offsetMax = new Vector2(-10f, -2f);

            // Tracking status bar (shown only when a category or building is tracked)
            trackingBarGo = CreatePanel("TrackingBar", body.transform, TrackingBarBg);
            RectTransform tbRt = trackingBarGo.GetComponent<RectTransform>();
            tbRt.anchorMin = new Vector2(0f, 1f);
            tbRt.anchorMax = new Vector2(1f, 1f);
            tbRt.pivot = new Vector2(0.5f, 1f);
            tbRt.anchoredPosition = new Vector2(0f, -92f);
            tbRt.sizeDelta = new Vector2(-16f, 26f);

            GameObject stripeGo = CreatePanel("Stripe", trackingBarGo.transform, TrackingAccentGold);
            trackingStripe = stripeGo.GetComponent<Image>();
            trackingStripe.raycastTarget = false;
            RectTransform stRt = stripeGo.GetComponent<RectTransform>();
            stRt.anchorMin = new Vector2(0f, 0f);
            stRt.anchorMax = new Vector2(0f, 1f);
            stRt.offsetMin = Vector2.zero;
            stRt.offsetMax = new Vector2(3f, 0f);

            trackingBarText = CreateLabel("TrackingBarText", trackingBarGo.transform, "", 11.4f, FontStyles.Bold, TextAlignmentOptions.Left, new Color(0.98f, 0.92f, 0.72f, 1f));
            trackingBarText.textWrappingMode = TextWrappingModes.NoWrap;
            trackingBarText.overflowMode = TextOverflowModes.Ellipsis;
            RectTransform tbtRt = trackingBarText.rectTransform;
            tbtRt.anchorMin = Vector2.zero;
            tbtRt.anchorMax = Vector2.one;
            tbtRt.offsetMin = new Vector2(10f, 0f);
            tbtRt.offsetMax = new Vector2(-72f, 0f);

            GameObject cancelTrackBtn = CreateBorderedButton("CancelTrackBtn", trackingBarGo.transform, new Color(0.38f, 0.20f, 0.22f, 1f), HeaderDividerColor, "取消追踪", 10.6f, OnCancelTrackingClicked);
            RectTransform ctbRt = cancelTrackBtn.GetComponent<RectTransform>();
            ctbRt.anchorMin = new Vector2(1f, 0.5f);
            ctbRt.anchorMax = new Vector2(1f, 0.5f);
            ctbRt.pivot = new Vector2(1f, 0.5f);
            ctbRt.anchoredPosition = new Vector2(-5f, 0f);
            ctbRt.sizeDelta = new Vector2(62f, 19f);
            trackingBarGo.SetActive(false);

            // Stacked overview bar (bordered trough)
            GameObject stackOuter = CreatePanel("StackedBarOuter", body.transform, CardBorderColor);
            stackedBarOuter = stackOuter.GetComponent<RectTransform>();
            stackedBarOuter.anchorMin = new Vector2(0f, 1f);
            stackedBarOuter.anchorMax = new Vector2(1f, 1f);
            stackedBarOuter.pivot = new Vector2(0.5f, 1f);
            stackedBarOuter.anchoredPosition = new Vector2(0f, -92f);
            stackedBarOuter.sizeDelta = new Vector2(-16f, 16f);

            GameObject stackObj = CreatePanel("StackedBar", stackOuter.transform, TrackTroughColor);
            stackedBarContainer = stackObj.GetComponent<RectTransform>();
            stackedBarContainer.anchorMin = Vector2.zero;
            stackedBarContainer.anchorMax = Vector2.one;
            stackedBarContainer.offsetMin = new Vector2(1f, 1f);
            stackedBarContainer.offsetMax = new Vector2(-1f, -1f);

            HorizontalLayoutGroup stackLayout = stackObj.AddComponent<HorizontalLayoutGroup>();
            stackLayout.spacing = 1f;
            stackLayout.childControlWidth = true;
            stackLayout.childControlHeight = true;
            stackLayout.childForceExpandWidth = false;
            stackLayout.childForceExpandHeight = true;

            // Scroll viewport (bordered)
            GameObject scrollOuter = CreatePanel("ScrollOuter", body.transform, ScrollBorderColor);
            scrollOuterRt = scrollOuter.GetComponent<RectTransform>();
            scrollOuterRt.anchorMin = Vector2.zero;
            scrollOuterRt.anchorMax = Vector2.one;
            scrollOuterRt.offsetMin = new Vector2(8f, 8f);
            scrollOuterRt.offsetMax = new Vector2(-8f, -114f);

            GameObject scrollObj = new GameObject("Scroll", typeof(RectTransform), typeof(Image), typeof(Mask), typeof(ScrollRect));
            scrollObj.transform.SetParent(scrollOuter.transform, false);
            RectTransform scRt = scrollObj.GetComponent<RectTransform>();
            scRt.anchorMin = Vector2.zero;
            scRt.anchorMax = Vector2.one;
            scRt.offsetMin = new Vector2(1f, 1f);
            scRt.offsetMax = new Vector2(-1f, -1f);
            scrollObj.GetComponent<Image>().color = ScrollBgColor;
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
            sr.viewport = scRt;
            sr.content = rowsContainer;
            sr.horizontal = false;
            sr.vertical = true;
            sr.scrollSensitivity = 26f;

            root.SetActive(false);
        }

        private static void OnToggleExpandTransformersClicked()
        {
            expandTransformers = !expandTransformers;
            ClearTracking();
            expandedCategories.Clear();
            PlayClickSound();

            if (lastCircuitId != ushort.MaxValue
                && CircuitPowerAnalyzer.AnalyzeCircuit(lastCircuitId, lastWireName, expandTransformers, out CircuitAnalysisResult result))
            {
                lastResult = result;
                RenderChart(result);
            }
        }

        private static void OnToggleModeClicked()
        {
            currentMode = currentMode == PowerGroupMode.ByBuildingCategory
                ? PowerGroupMode.ByBuildingType
                : PowerGroupMode.ByBuildingCategory;

            PlayClickSound();
            if (lastResult != null && root != null && root.activeSelf)
            {
                RenderChart(lastResult);
            }
        }

        private static void OnToggleCollapseClicked()
        {
            isCollapsed = !isCollapsed;
            PlayClickSound();
            ApplyCollapseState();
        }

        private static void ApplyCollapseState()
        {
            if (collapseBtnText != null)
            {
                collapseBtnText.text = isCollapsed ? "+" : "-";
            }

            if (summaryOuterGo != null) summaryOuterGo.SetActive(!isCollapsed);
            if (stackedBarOuter != null) stackedBarOuter.gameObject.SetActive(!isCollapsed);
            if (scrollOuterRt != null) scrollOuterRt.gameObject.SetActive(!isCollapsed);
            if (trackingBarGo != null) trackingBarGo.SetActive(!isCollapsed && HasActiveTracking);

            if (rootRt != null)
            {
                if (isCollapsed)
                {
                    rootRt.sizeDelta = new Vector2(PanelWidth, CollapsedHeight);
                }
                else
                {
                    AdjustPanelHeight();
                    UpdateDynamicHeaderLayout();
                }

                if (rootRt.parent is RectTransform parentRt)
                {
                    Vector2 pos = rootRt.anchoredPosition;
                    ClampPositionToCanvas(parentRt, ref pos);
                    rootRt.anchoredPosition = pos;
                    if (hasCustomPosition)
                    {
                        savedAnchoredPosition = pos;
                    }
                }
            }

            CircuitPowerOverlayView.RequestRedraw();
        }

        private static void OnCloseClicked()
        {
            userDismissedForSelection = true;
            PlayClickSound();
            Hide();
        }

        private static void OnCancelTrackingClicked()
        {
            ClearTracking();
            PlayClickSound();
            if (lastResult != null)
            {
                RenderChart(lastResult);
            }
        }

        private static void OnToggleExpandCategoryClicked(string catKey)
        {
            if (!expandedCategories.Remove(catKey))
            {
                expandedCategories.Add(catKey);
            }

            PlayClickSound();
            if (lastResult != null)
            {
                RenderChart(lastResult);
            }
        }

        private static void OnCategoryRowClicked(PowerCategoryEntry cat)
        {
            if (TrackedCategoryKey == cat.Key && string.IsNullOrEmpty(TrackedPrefabKey))
            {
                ClearTracking();
            }
            else
            {
                TrackedCategoryKey = cat.Key;
                TrackedPrefabKey = null;
                TrackedAccentColor = cat.BarColor;
                expandedCategories.Add(cat.Key);
                CircuitPowerOverlayView.Show();
            }

            PlayClickSound();
            if (lastResult != null)
            {
                RenderChart(lastResult);
            }
        }

        private static void OnSubBuildingRowClicked(PowerCategoryEntry cat, PowerBuildingTypeEntry sub)
        {
            if (TrackedCategoryKey == cat.Key && TrackedPrefabKey == sub.PrefabKey)
            {
                // Revert to tracking the entire category
                TrackedPrefabKey = null;
                TrackedAccentColor = cat.BarColor;
                CircuitPowerOverlayView.Show();
            }
            else
            {
                TrackedCategoryKey = cat.Key;
                TrackedPrefabKey = sub.PrefabKey;
                TrackedAccentColor = sub.BarColor;
                expandedCategories.Add(cat.Key);
                CircuitPowerOverlayView.Show();
            }

            PlayClickSound();
            if (lastResult != null)
            {
                RenderChart(lastResult);
            }
        }

        private static void OnFlatBuildingRowClicked(PowerBuildingTypeEntry entry)
        {
            if (string.IsNullOrEmpty(TrackedCategoryKey) && TrackedPrefabKey == entry.PrefabKey)
            {
                ClearTracking();
            }
            else
            {
                TrackedCategoryKey = null;
                TrackedPrefabKey = entry.PrefabKey;
                TrackedAccentColor = entry.BarColor;
                CircuitPowerOverlayView.Show();
            }

            PlayClickSound();
            if (lastResult != null)
            {
                RenderChart(lastResult);
            }
        }

        private static void UpdateDynamicHeaderLayout()
        {
            if (stackedBarOuter == null || scrollOuterRt == null || trackingBarGo == null)
            {
                return;
            }

            if (isCollapsed)
            {
                trackingBarGo.SetActive(false);
                return;
            }

            float y = -92f;
            bool showTrack = HasActiveTracking;
            trackingBarGo.SetActive(showTrack);
            if (showTrack)
            {
                trackingBarGo.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, y);
                y -= 32f;
            }

            stackedBarOuter.anchoredPosition = new Vector2(0f, y);
            y -= 22f;

            scrollOuterRt.offsetMax = new Vector2(-8f, y);
        }

        private static void UpdateTrackingBarText()
        {
            if (trackingBarText == null || !HasActiveTracking)
            {
                return;
            }

            if (trackingStripe != null)
            {
                trackingStripe.color = TrackedAccentColor;
            }

            string label = ResolveTrackedDisplayName();
            trackingBarText.text =
                $"追踪: {label} (屏内 {lastOnScreenCount} / 屏外 {lastOffScreenCount} · {CircuitPowerOverlayView.FormatCompactWatts(lastTrackedWatts)})";
        }

        private static string ResolveTrackedDisplayName()
        {
            if (lastResult == null)
            {
                return TrackedPrefabKey ?? TrackedCategoryKey ?? string.Empty;
            }

            if (!string.IsNullOrEmpty(TrackedPrefabKey))
            {
                for (int i = 0; i < lastResult.ByBuildingType.Count; i++)
                {
                    if (lastResult.ByBuildingType[i].PrefabKey == TrackedPrefabKey)
                    {
                        return lastResult.ByBuildingType[i].BuildingName;
                    }
                }
                return TrackedPrefabKey;
            }

            return TrackedCategoryKey ?? string.Empty;
        }

        private static void RenderChart(CircuitAnalysisResult result)
        {
            if (titleText == null || summaryText == null || rowsContainer == null)
            {
                return;
            }

            if (transformerBtnText != null && transformerBtnBg != null)
            {
                transformerBtnText.text = expandTransformers ? "穿透变压器: 开" : "穿透变压器: 关";
                transformerBtnBg.color = expandTransformers ? BtnActiveTealColor : BtnMutedColor;
            }

            if (modeBtnText != null)
            {
                modeBtnText.text = currentMode == PowerGroupMode.ByBuildingCategory ? "按建筑类" : "按建筑名";
            }

            titleText.text = $"{result.WireName} (电路 #{result.CircuitId})";

            string loadColor = result.TotalActualWatts > result.MaxSafeWatts && result.MaxSafeWatts > 0f
                ? "#F26D6D"
                : (result.TotalActualWatts > result.MaxSafeWatts * 0.8f && result.MaxSafeWatts > 0f ? "#F2C14E" : "#6FD18A");

            string line1 = $"实际功率: <color={loadColor}><b>{result.TotalActualWatts:F0} W</b></color>   |   额定总需: <b>{result.TotalRatedWatts:F0} W</b>   |   线缆上限: <b>{result.MaxSafeWatts:F0} W</b>";
            string line2 = $"运行中: <b>{result.ActiveCount}/{result.TotalCount}</b> 台";
            if (result.ExpandTransformers && result.ExpandedTransformerCount > 0)
            {
                line2 += $"   ·   <color=#8DD7C6>已穿透 {result.ExpandedTransformerCount} 台变压器 ({result.ExpandedCircuitCount} 条子电路)</color>";
            }
            else if (!result.ExpandTransformers)
            {
                line2 += "   ·   <color=#B4AAB9>未穿透变压器（可点击右上角展开下游）</color>";
            }
            else
            {
                line2 += "   ·   <color=#B4AAB9>点击任意行可全图追踪</color>";
            }
            summaryText.text = line1 + "\n" + line2;

            UpdateDynamicHeaderLayout();
            if (HasActiveTracking)
            {
                UpdateTrackingBarText();
            }

            if (currentMode == PowerGroupMode.ByBuildingCategory)
            {
                RenderCategoryStackedBar(result.ByBuildingCategory, result.TotalActualWatts);
                RenderCategoryRows(result.ByBuildingCategory, result.TotalActualWatts);
            }
            else
            {
                RenderTypeStackedBar(result.ByBuildingType, result.TotalActualWatts);
                RenderFlatTypeRows(result.ByBuildingType, result.TotalActualWatts);
            }

            ApplyCollapseState();
        }

        private static void RenderCategoryStackedBar(List<PowerCategoryEntry> entries, float totalActualWatts)
        {
            ClearChildren(stackedBarContainer);
            if (totalActualWatts <= 0.01f || entries.Count == 0)
            {
                CreateEmptyStackedSegment();
                return;
            }

            for (int i = 0; i < entries.Count; i++)
            {
                PowerCategoryEntry e = entries[i];
                if (e.ActualWatts <= 0.01f) continue;

                GameObject seg = CreatePanel("Seg_" + i, stackedBarContainer, e.BarColor);
                seg.GetComponent<Image>().raycastTarget = false;
                LayoutElement le = seg.AddComponent<LayoutElement>();
                le.flexibleWidth = e.ActualWatts;
                le.minWidth = 3f;
            }
        }

        private static void RenderTypeStackedBar(List<PowerBuildingTypeEntry> entries, float totalActualWatts)
        {
            ClearChildren(stackedBarContainer);
            if (totalActualWatts <= 0.01f || entries.Count == 0)
            {
                CreateEmptyStackedSegment();
                return;
            }

            for (int i = 0; i < entries.Count; i++)
            {
                PowerBuildingTypeEntry e = entries[i];
                if (e.ActualWatts <= 0.01f) continue;

                GameObject seg = CreatePanel("Seg_" + i, stackedBarContainer, e.BarColor);
                seg.GetComponent<Image>().raycastTarget = false;
                LayoutElement le = seg.AddComponent<LayoutElement>();
                le.flexibleWidth = e.ActualWatts;
                le.minWidth = 3f;
            }
        }

        private static void CreateEmptyStackedSegment()
        {
            GameObject emptySeg = CreatePanel("Empty", stackedBarContainer, new Color(0.18f, 0.16f, 0.21f, 1f));
            emptySeg.GetComponent<Image>().raycastTarget = false;
            emptySeg.AddComponent<LayoutElement>().flexibleWidth = 1f;
        }

        private static void RenderCategoryRows(List<PowerCategoryEntry> entries, float totalActualWatts)
        {
            ClearChildren(rowsContainer);
            if (entries.Count == 0)
            {
                CreateEmptyListLabel("该电路上暂无已连接的用电器。");
                return;
            }

            float maxWatts = 0f;
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].ActualWatts > maxWatts) maxWatts = entries[i].ActualWatts;
            }

            for (int i = 0; i < entries.Count; i++)
            {
                PowerCategoryEntry cat = entries[i];
                bool isExpanded = expandedCategories.Contains(cat.Key);
                bool isTrackedCat = TrackedCategoryKey == cat.Key;
                bool isTrackedWhole = isTrackedCat && string.IsNullOrEmpty(TrackedPrefabKey);

                // Pure container holding non-overlapping sibling ExpBtn and TrackBtn
                GameObject row = new GameObject("Cat_" + i, typeof(RectTransform));
                row.transform.SetParent(rowsContainer, false);
                row.AddComponent<LayoutElement>().preferredHeight = 32f;

                // Left sibling: Expand/Collapse button (ASCII + / - for full CJK font compatibility)
                GameObject expBtnGo = CreatePanel("ExpBtnBorder", row.transform, CardBorderColor);
                RectTransform ebRt = expBtnGo.GetComponent<RectTransform>();
                ebRt.anchorMin = new Vector2(0f, 0.5f);
                ebRt.anchorMax = new Vector2(0f, 0.5f);
                ebRt.pivot = new Vector2(0f, 0.5f);
                ebRt.anchoredPosition = new Vector2(1f, 0f);
                ebRt.sizeDelta = new Vector2(24f, 24f);

                GameObject expInner = CreatePanel("ExpInner", expBtnGo.transform, isExpanded ? new Color(0.28f, 0.21f, 0.28f, 1f) : new Color(0.18f, 0.16f, 0.21f, 1f));
                RectTransform eiRt = expInner.GetComponent<RectTransform>();
                eiRt.anchorMin = Vector2.zero;
                eiRt.anchorMax = Vector2.one;
                eiRt.offsetMin = new Vector2(1f, 1f);
                eiRt.offsetMax = new Vector2(-1f, -1f);
                Image expImg = expInner.GetComponent<Image>();
                Button expBtn = expInner.AddComponent<Button>();
                expBtn.targetGraphic = expImg;
                ApplyButtonVisuals(expBtn);
                string capturedKey = cat.Key;
                expBtn.onClick.AddListener(() => OnToggleExpandCategoryClicked(capturedKey));

                TextMeshProUGUI expLbl = CreateLabel("Sign", expInner.transform, isExpanded ? "-" : "+", 14f, FontStyles.Bold, TextAlignmentOptions.Center, new Color(0.92f, 0.90f, 0.94f, 1f));
                StretchFull(expLbl.rectTransform);

                // Right sibling: Track Category button
                Color bgCol = GetHighlightedRowBg(RowBgColor, cat.BarColor, isTrackedCat, isTrackedWhole);
                GameObject trackBtnGo = CreatePanel("TrackBtn", row.transform, bgCol);
                RectTransform tbRt = trackBtnGo.GetComponent<RectTransform>();
                tbRt.anchorMin = new Vector2(0f, 0f);
                tbRt.anchorMax = new Vector2(1f, 1f);
                tbRt.offsetMin = new Vector2(29f, 0f);
                tbRt.offsetMax = Vector2.zero;
                Image trackImg = trackBtnGo.GetComponent<Image>();
                Button trackBtn = trackBtnGo.AddComponent<Button>();
                trackBtn.targetGraphic = trackImg;
                ApplyButtonVisuals(trackBtn);
                PowerCategoryEntry capturedCat = cat;
                trackBtn.onClick.AddListener(() => OnCategoryRowClicked(capturedCat));

                if (isTrackedCat)
                {
                    AddLeftStripe(trackBtnGo.transform, cat.BarColor, 3f);
                }

                // Color swatch
                GameObject dot = CreatePanel("Dot", trackBtnGo.transform, cat.BarColor);
                dot.GetComponent<Image>().raycastTarget = false;
                RectTransform dRt = dot.GetComponent<RectTransform>();
                dRt.anchorMin = new Vector2(0f, 0.5f);
                dRt.anchorMax = new Vector2(0f, 0.5f);
                dRt.pivot = new Vector2(0f, 0.5f);
                dRt.anchoredPosition = new Vector2(8f, 0f);
                dRt.sizeDelta = new Vector2(8f, 16f);

                // Name + counts
                string nameLine = $"{cat.DisplayName} <color=#B4AAB9>({cat.ActiveCount}/{cat.TotalCount})</color>";
                TextMeshProUGUI nameLbl = CreateLabel("Name", trackBtnGo.transform, nameLine, 12.5f, FontStyles.Bold, TextAlignmentOptions.Left, Color.white);
                nameLbl.textWrappingMode = TextWrappingModes.NoWrap;
                nameLbl.overflowMode = TextOverflowModes.Ellipsis;
                RectTransform nRt = nameLbl.rectTransform;
                nRt.anchorMin = new Vector2(0f, 0f);
                nRt.anchorMax = new Vector2(0f, 1f);
                nRt.offsetMin = new Vector2(22f, 0f);
                nRt.offsetMax = new Vector2(182f, 0f);

                // Bar track
                AddBar(trackBtnGo.transform, 188f, -142f, 6.5f, maxWatts > 0.01f ? Mathf.Clamp01(cat.ActualWatts / maxWatts) : 0f, cat.BarColor);

                // Value text
                string valueLine = FormatWattsColumn(cat.ActualWatts, cat.RatedWatts, totalActualWatts);
                TextMeshProUGUI valLbl = CreateLabel("Value", trackBtnGo.transform, valueLine, 12f, FontStyles.Bold, TextAlignmentOptions.Right, new Color(0.94f, 0.92f, 0.96f, 1f));
                RectTransform vRt = valLbl.rectTransform;
                vRt.anchorMin = new Vector2(1f, 0f);
                vRt.anchorMax = new Vector2(1f, 1f);
                vRt.offsetMin = new Vector2(-138f, 0f);
                vRt.offsetMax = new Vector2(-8f, 0f);

                if (!isExpanded)
                {
                    continue;
                }

                // Expanded building name sub-rows
                float maxSubWatts = 0f;
                for (int j = 0; j < cat.BuildingTypes.Count; j++)
                {
                    if (cat.BuildingTypes[j].ActualWatts > maxSubWatts) maxSubWatts = cat.BuildingTypes[j].ActualWatts;
                }

                for (int j = 0; j < cat.BuildingTypes.Count; j++)
                {
                    PowerBuildingTypeEntry sub = cat.BuildingTypes[j];
                    bool isTrackedSub = isTrackedCat && TrackedPrefabKey == sub.PrefabKey;

                    GameObject subRow = CreatePanel($"Sub_{i}_{j}", rowsContainer, GetHighlightedRowBg(SubRowBgColor, sub.BarColor, isTrackedSub, isTrackedSub));
                    subRow.AddComponent<LayoutElement>().preferredHeight = 25f;
                    Image subImg = subRow.GetComponent<Image>();
                    Button subBtn = subRow.AddComponent<Button>();
                    subBtn.targetGraphic = subImg;
                    ApplyButtonVisuals(subBtn);
                    PowerBuildingTypeEntry capturedSub = sub;
                    subBtn.onClick.AddListener(() => OnSubBuildingRowClicked(capturedCat, capturedSub));

                    // Tree guide bar
                    GameObject guide = CreatePanel("Guide", subRow.transform, new Color(cat.BarColor.r, cat.BarColor.g, cat.BarColor.b, isTrackedSub ? 0.95f : 0.45f));
                    guide.GetComponent<Image>().raycastTarget = false;
                    RectTransform gRt = guide.GetComponent<RectTransform>();
                    gRt.anchorMin = new Vector2(0f, 0f);
                    gRt.anchorMax = new Vector2(0f, 1f);
                    gRt.offsetMin = new Vector2(31f, 2f);
                    gRt.offsetMax = new Vector2(34f, -2f);

                    string subName = $"{sub.BuildingName} <color=#9E95A6>({sub.ActiveCount}/{sub.TotalCount})</color>";
                    TextMeshProUGUI snLbl = CreateLabel("SubName", subRow.transform, subName, 11.4f, FontStyles.Normal, TextAlignmentOptions.Left, new Color(0.90f, 0.88f, 0.93f, 1f));
                    snLbl.textWrappingMode = TextWrappingModes.NoWrap;
                    snLbl.overflowMode = TextOverflowModes.Ellipsis;
                    RectTransform snRt = snLbl.rectTransform;
                    snRt.anchorMin = new Vector2(0f, 0f);
                    snRt.anchorMax = new Vector2(0f, 1f);
                    snRt.offsetMin = new Vector2(40f, 0f);
                    snRt.offsetMax = new Vector2(211f, 0f);

                    float subRatio = maxSubWatts > 0.01f ? Mathf.Clamp01(sub.ActualWatts / maxSubWatts) : 0f;
                    AddBar(subRow.transform, 217f, -142f, 4.5f, subRatio, sub.BarColor);

                    string subVal = FormatWattsColumn(sub.ActualWatts, sub.RatedWatts, totalActualWatts);
                    TextMeshProUGUI svLbl = CreateLabel("SubVal", subRow.transform, subVal, 11f, FontStyles.Normal, TextAlignmentOptions.Right, new Color(0.86f, 0.84f, 0.90f, 1f));
                    RectTransform svRt = svLbl.rectTransform;
                    svRt.anchorMin = new Vector2(1f, 0f);
                    svRt.anchorMax = new Vector2(1f, 1f);
                    svRt.offsetMin = new Vector2(-138f, 0f);
                    svRt.offsetMax = new Vector2(-8f, 0f);
                }
            }
        }

        private static void RenderFlatTypeRows(List<PowerBuildingTypeEntry> entries, float totalActualWatts)
        {
            ClearChildren(rowsContainer);
            if (entries.Count == 0)
            {
                CreateEmptyListLabel("该电路上暂无已连接的用电器。");
                return;
            }

            float maxWatts = 0f;
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].ActualWatts > maxWatts) maxWatts = entries[i].ActualWatts;
            }

            for (int i = 0; i < entries.Count; i++)
            {
                PowerBuildingTypeEntry entry = entries[i];
                bool isTracked = string.IsNullOrEmpty(TrackedCategoryKey) && TrackedPrefabKey == entry.PrefabKey;

                GameObject row = CreatePanel("Type_" + i, rowsContainer, GetHighlightedRowBg(RowBgColor, entry.BarColor, isTracked, isTracked));
                row.AddComponent<LayoutElement>().preferredHeight = 30f;
                Image rowImg = row.GetComponent<Image>();
                Button rowBtn = row.AddComponent<Button>();
                rowBtn.targetGraphic = rowImg;
                ApplyButtonVisuals(rowBtn);
                PowerBuildingTypeEntry captured = entry;
                rowBtn.onClick.AddListener(() => OnFlatBuildingRowClicked(captured));

                if (isTracked)
                {
                    AddLeftStripe(row.transform, entry.BarColor, 3f);
                }

                GameObject dot = CreatePanel("Dot", row.transform, entry.BarColor);
                dot.GetComponent<Image>().raycastTarget = false;
                RectTransform dRt = dot.GetComponent<RectTransform>();
                dRt.anchorMin = new Vector2(0f, 0.5f);
                dRt.anchorMax = new Vector2(0f, 0.5f);
                dRt.pivot = new Vector2(0f, 0.5f);
                dRt.anchoredPosition = new Vector2(8f, 0f);
                dRt.sizeDelta = new Vector2(8f, 16f);

                string nameLine = $"{entry.BuildingName} <color=#9E95A6>[{entry.CategoryName}]</color> ({entry.ActiveCount}/{entry.TotalCount})";
                TextMeshProUGUI nameLbl = CreateLabel("Name", row.transform, nameLine, 12f, FontStyles.Normal, TextAlignmentOptions.Left, Color.white);
                nameLbl.textWrappingMode = TextWrappingModes.NoWrap;
                nameLbl.overflowMode = TextOverflowModes.Ellipsis;
                RectTransform nRt = nameLbl.rectTransform;
                nRt.anchorMin = new Vector2(0f, 0f);
                nRt.anchorMax = new Vector2(0f, 1f);
                nRt.offsetMin = new Vector2(22f, 0f);
                nRt.offsetMax = new Vector2(236f, 0f);

                AddBar(row.transform, 242f, -142f, 6f, maxWatts > 0.01f ? Mathf.Clamp01(entry.ActualWatts / maxWatts) : 0f, entry.BarColor);

                string valLine = FormatWattsColumn(entry.ActualWatts, entry.RatedWatts, totalActualWatts);
                TextMeshProUGUI valLbl = CreateLabel("Value", row.transform, valLine, 11.8f, FontStyles.Bold, TextAlignmentOptions.Right, new Color(0.94f, 0.92f, 0.96f, 1f));
                RectTransform vRt = valLbl.rectTransform;
                vRt.anchorMin = new Vector2(1f, 0f);
                vRt.anchorMax = new Vector2(1f, 1f);
                vRt.offsetMin = new Vector2(-138f, 0f);
                vRt.offsetMax = new Vector2(-8f, 0f);
            }
        }

        private static string FormatWattsColumn(float actual, float rated, float totalActual)
        {
            if (totalActual > 0.01f)
            {
                float pct = (actual / totalActual) * 100f;
                return $"{actual:F0} W ({pct:F1}%)";
            }
            return $"0 W (额定 {rated:F0} W)";
        }

        private static Color GetHighlightedRowBg(Color baseCol, Color accent, bool isTrackedAny, bool isTrackedStrong)
        {
            if (isTrackedStrong)
            {
                return new Color(
                    Mathf.Lerp(baseCol.r, accent.r, 0.25f),
                    Mathf.Lerp(baseCol.g, accent.g, 0.25f),
                    Mathf.Lerp(baseCol.b, accent.b, 0.25f),
                    0.98f);
            }

            if (isTrackedAny)
            {
                return new Color(
                    Mathf.Lerp(baseCol.r, accent.r, 0.12f),
                    Mathf.Lerp(baseCol.g, accent.g, 0.12f),
                    Mathf.Lerp(baseCol.b, accent.b, 0.12f),
                    0.96f);
            }

            return baseCol;
        }

        private static void AddBar(Transform parent, float leftOffset, float rightOffset, float halfHeight, float ratio, Color fillColor)
        {
            GameObject track = CreatePanel("Track", parent, TrackTroughColor);
            track.GetComponent<Image>().raycastTarget = false;
            RectTransform trRt = track.GetComponent<RectTransform>();
            trRt.anchorMin = new Vector2(0f, 0.5f);
            trRt.anchorMax = new Vector2(1f, 0.5f);
            trRt.offsetMin = new Vector2(leftOffset, -halfHeight);
            trRt.offsetMax = new Vector2(rightOffset, halfHeight);

            GameObject fill = CreatePanel("Fill", track.transform, fillColor);
            fill.GetComponent<Image>().raycastTarget = false;
            RectTransform fRt = fill.GetComponent<RectTransform>();
            fRt.anchorMin = Vector2.zero;
            fRt.anchorMax = new Vector2(ratio, 1f);
            fRt.offsetMin = Vector2.zero;
            fRt.offsetMax = Vector2.zero;
        }

        private static void AddLeftStripe(Transform parent, Color color, float width)
        {
            GameObject stripe = CreatePanel("Stripe", parent, color);
            stripe.GetComponent<Image>().raycastTarget = false;
            RectTransform sRt = stripe.GetComponent<RectTransform>();
            sRt.anchorMin = new Vector2(0f, 0f);
            sRt.anchorMax = new Vector2(0f, 1f);
            sRt.offsetMin = Vector2.zero;
            sRt.offsetMax = new Vector2(width, 0f);
        }

        private static void CreateEmptyListLabel(string text)
        {
            TextMeshProUGUI emptyLabel = CreateLabel("Empty", rowsContainer, text, 12.5f, FontStyles.Normal, TextAlignmentOptions.Center, new Color(0.68f, 0.65f, 0.72f, 1f));
            emptyLabel.gameObject.AddComponent<LayoutElement>().preferredHeight = 40f;
        }

        private static void ClearChildren(RectTransform parent)
        {
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                Object.Destroy(parent.GetChild(i).gameObject);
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

        private static void ApplyButtonVisuals(Button btn)
        {
            ColorBlock cb = btn.colors;
            cb.normalColor = new Color(0.86f, 0.86f, 0.86f, 1f);
            cb.highlightedColor = Color.white;
            cb.pressedColor = new Color(0.70f, 0.70f, 0.70f, 1f);
            cb.selectedColor = cb.normalColor;
            cb.colorMultiplier = 1.25f;
            cb.fadeDuration = 0.05f;
            btn.colors = cb;
        }

        private static void StretchFull(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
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

        private static GameObject CreateBorderedButton(
            string name,
            Transform parent,
            Color bgColor,
            Color borderColor,
            string labelText,
            float fontSize,
            UnityEngine.Events.UnityAction onClick)
        {
            GameObject borderGo = CreatePanel(name, parent, borderColor);
            borderGo.GetComponent<Image>().raycastTarget = false;

            GameObject innerGo = CreatePanel("Inner", borderGo.transform, bgColor);
            RectTransform inRt = innerGo.GetComponent<RectTransform>();
            inRt.anchorMin = Vector2.zero;
            inRt.anchorMax = Vector2.one;
            inRt.offsetMin = new Vector2(1f, 1f);
            inRt.offsetMax = new Vector2(-1f, -1f);

            Button btn = innerGo.AddComponent<Button>();
            btn.targetGraphic = innerGo.GetComponent<Image>();
            ApplyButtonVisuals(btn);
            btn.onClick.AddListener(onClick);

            TextMeshProUGUI lbl = CreateLabel("Label", innerGo.transform, labelText, fontSize, FontStyles.Bold, TextAlignmentOptions.Center, Color.white);
            StretchFull(lbl.rectTransform);

            return borderGo;
        }
    }
}
