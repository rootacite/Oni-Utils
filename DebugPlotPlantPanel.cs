using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace OniUtils
{
    /// <summary>
    /// Debug-mode-only docked UI shown when selecting a Planter Box, Farm Tile, or Hydroponic Farm
    /// while native debug mode (DebugHandler.enabled) is active.
    /// Allows instantaneously setting/replacing the planted crop (ignoring seed inventory and discovery),
    /// maturing it to 100%, or clearing the plot without dropping stored fertilizer/liquid.
    /// </summary>
    public static class DebugPlotPlantPanel
    {
        private const float PanelWidth = 316f;
        private const float FrameInset = 2f;
        private const float HeaderHeight = 36f;
        private const float ContentMarginX = 8f;
        private const float ActionRowHeight = 26f;
        private const float ScrollPad = 4f;
        private const int GridCols = 2;
        private const float CellHeight = 30f;
        private const float CellGap = 4f;
        private const int MaxVisibleRows = 7;

        // Same plum/charcoal palette as WireRebuildPanel
        private static readonly Color FrameBorderColor = new Color(0.27f, 0.21f, 0.26f, 0.98f);
        private static readonly Color BodyBgColor = new Color(0.13f, 0.125f, 0.157f, 0.96f);
        private static readonly Color HeaderBgColor = new Color(0.369f, 0.220f, 0.314f, 1f);
        private static readonly Color HeaderDividerColor = new Color(0.478f, 0.306f, 0.412f, 1f);
        private static readonly Color CardBgColor = new Color(0.165f, 0.153f, 0.196f, 1f);
        private static readonly Color CardBorderColor = new Color(0.267f, 0.231f, 0.282f, 1f);
        private static readonly Color ScrollBgColor = new Color(0.094f, 0.090f, 0.118f, 1f);
        private static readonly Color ScrollBorderColor = new Color(0.235f, 0.204f, 0.259f, 1f);
        private static readonly Color BtnDefaultBg = new Color(0.24f, 0.20f, 0.25f, 1f);
        private static readonly Color BtnDefaultBorder = new Color(0.36f, 0.31f, 0.38f, 1f);
        private static readonly Color BtnActiveBg = new Color(0.184f, 0.388f, 0.333f, 1f);
        private static readonly Color BtnActiveBorder = new Color(0.48f, 0.84f, 0.74f, 1f);
        private static readonly Color BtnClearBg = new Color(0.42f, 0.22f, 0.28f, 1f);
        private static readonly Color BtnClearBorder = new Color(0.68f, 0.38f, 0.46f, 1f);
        private static readonly Color BtnMutedBg = new Color(0.18f, 0.17f, 0.21f, 0.85f);
        private static readonly Color BtnMutedBorder = new Color(0.26f, 0.24f, 0.29f, 0.85f);
        private static readonly Color TextMainColor = new Color(0.93f, 0.91f, 0.95f, 1f);
        private static readonly Color TextMutedColor = new Color(0.66f, 0.63f, 0.70f, 1f);
        private static readonly Color TextTagColor = new Color(0.95f, 0.78f, 0.42f, 1f);
        private static readonly Color CloseBtnColor = new Color(0.212f, 0.129f, 0.180f, 1f);

        private sealed class PlantEntry
        {
            public Tag SeedTag;
            public Tag PlantTag;
            public string DisplayName;
            public string OrientationHint;
            public bool MatchesOrientation;
            public Sprite Icon;
            public Color IconTint;
            public int SortOrder;
        }

        private sealed class PlantChipRefs
        {
            public PlantEntry Entry;
            public GameObject Root;
            public RectTransform RootRt;
            public Image BorderImg;
            public Image InnerImg;
            public Image IconImg;
            public TextMeshProUGUI NameText;
            public Button Btn;
        }

        private sealed class ActionButtonRefs
        {
            public Image BorderImg;
            public Image InnerImg;
            public TextMeshProUGUI Label;
            public Button Btn;
        }

        private static readonly MethodInfo UnsubscribeFromOccupantMethod =
            AccessTools.Method(typeof(SingleEntityReceptacle), "UnsubscribeFromOccupant");

        private static readonly FieldInfo OccupyObjectRefField =
            AccessTools.Field(typeof(SingleEntityReceptacle), "occupyObjectRef");

        private static readonly MethodInfo ClearRequireInputsMethod =
            AccessTools.Method(typeof(PlantablePlot), "ClearRequireInputs");

        private static readonly MethodInfo UpdateActiveMethod =
            AccessTools.Method(typeof(SingleEntityReceptacle), "UpdateActive");

        private static readonly MethodInfo UpdateStatusItemMethod =
            AccessTools.Method(typeof(SingleEntityReceptacle), "UpdateStatusItem", Type.EmptyTypes);

        private static GameObject root;
        private static RectTransform rootRt;
        private static Canvas overlayCanvas;
        private static TMP_FontAsset cachedFont;

        private static TextMeshProUGUI titleText;
        private static TextMeshProUGUI statusText;
        private static ActionButtonRefs growMatureBtn;
        private static ActionButtonRefs clearPlotBtn;
        private static RectTransform scrollOuterRt;
        private static RectTransform gridContentRt;
        private static readonly List<PlantChipRefs> chips = new List<PlantChipRefs>();
        private static readonly List<PlantEntry> entries = new List<PlantEntry>();

        private static PlantablePlot activePlot;
        private static PlanterSideScreen activePlanterSideScreen;
        private static bool isRefreshingNative;
        private static bool userHasDragged;
        private static bool pointerInside;

        public static void SetFontHint(TMP_FontAsset font)
        {
            if (font != null)
            {
                cachedFont = font;
            }
        }

        public static void SetActivePlanterSideScreen(PlanterSideScreen screen)
        {
            activePlanterSideScreen = screen;
        }

        public static bool IsRefreshingNative => isRefreshingNative;

        public static bool IsPointerOverPanel()
        {
            return pointerInside && root != null && root.activeInHierarchy;
        }

        public static void Destroy()
        {
            if (root != null)
            {
                UnityEngine.Object.Destroy(root);
            }
            root = null;
            rootRt = null;
            overlayCanvas = null;
            titleText = null;
            statusText = null;
            growMatureBtn = null;
            clearPlotBtn = null;
            scrollOuterRt = null;
            gridContentRt = null;
            chips.Clear();
            entries.Clear();
            activePlot = null;
            activePlanterSideScreen = null;
            pointerInside = false;
            userHasDragged = false;
        }

        public static void Hide()
        {
            activePlot = null;
            pointerInside = false;
            if (root != null)
            {
                root.SetActive(false);
            }
        }

        public static bool IsSupportedPlot(GameObject go, out PlantablePlot plot)
        {
            plot = null;
            if (go == null)
            {
                return false;
            }

            if (!go.TryGetComponent(out KPrefabID kpid) || kpid == null)
            {
                return false;
            }

            string id = kpid.PrefabID().Name;
            if (id != PlanterBoxConfig.ID && id != FarmTileConfig.ID && id != HydroponicFarmConfig.ID)
            {
                return false;
            }

            return go.TryGetComponent(out plot) && plot != null;
        }

        public static void RefreshSelection()
        {
            if (!DebugHandler.enabled)
            {
                Hide();
                return;
            }

            if (SelectTool.Instance == null || SelectTool.Instance.selected == null)
            {
                Hide();
                return;
            }

            if (DetailsScreen.Instance == null || !DetailsScreen.Instance.gameObject.activeInHierarchy)
            {
                Hide();
                return;
            }

            GameObject selectedGo = SelectTool.Instance.selected.gameObject;
            if (!IsSupportedPlot(selectedGo, out PlantablePlot plot))
            {
                Hide();
                return;
            }

            activePlot = plot;
            EnsureCreated();
            if (root == null)
            {
                return;
            }

            RebuildPlantEntries(plot);
            SyncChipsToEntries();
            UpdateHeaderAndButtons();
            ApplyLayout();

            if (!userHasDragged)
            {
                PositionNextToDetailsScreen();
            }

            root.transform.SetAsLastSibling();
            root.SetActive(true);
        }

        private static string GetPlotDisplayName(PlantablePlot plot)
        {
            if (plot == null)
            {
                return "种植地块";
            }

            string id = plot.PrefabID().Name;
            if (id == PlanterBoxConfig.ID) return "种植箱";
            if (id == FarmTileConfig.ID) return "土培砖";
            if (id == HydroponicFarmConfig.ID) return "液培砖";
            return plot.GetProperName();
        }

        private static void RebuildPlantEntries(PlantablePlot plot)
        {
            entries.Clear();
            if (plot == null)
            {
                return;
            }

            HashSet<Tag> seenSeedTags = new HashSet<Tag>();
            IReadOnlyList<Tag> depositTags = plot.possibleDepositObjectTags;
            for (int t = 0; t < depositTags.Count; t++)
            {
                List<GameObject> prefabs = Assets.GetPrefabsWithTag(depositTags[t]);
                if (prefabs == null)
                {
                    continue;
                }

                for (int i = 0; i < prefabs.Count; i++)
                {
                    GameObject seedGo = prefabs[i];
                    if (seedGo == null)
                    {
                        continue;
                    }

                    if (!seedGo.TryGetComponent(out PlantableSeed seed) || seed == null)
                    {
                        continue;
                    }

                    if (!plot.IsValidEntity(seedGo))
                    {
                        continue;
                    }

                    Tag seedTag = seedGo.PrefabID();
                    if (!seenSeedTags.Add(seedTag))
                    {
                        continue;
                    }

                    GameObject plantPrefab = Assets.GetPrefab(seed.PlantID);
                    if (plantPrefab == null)
                    {
                        continue;
                    }

                    Tuple<Sprite, Color> spritePair = Def.GetUISprite(plantPrefab);
                    if (spritePair == null || spritePair.first == null)
                    {
                        spritePair = Def.GetUISprite(seedGo);
                    }

                    bool matchesOrientation = plot.rotatable == null || seed.Direction == plot.Direction;
                    string orientHint = string.Empty;
                    if (!matchesOrientation)
                    {
                        if (seed.Direction == SingleEntityReceptacle.ReceptacleDirection.Bottom) orientHint = "顶";
                        else if (seed.Direction == SingleEntityReceptacle.ReceptacleDirection.Side) orientHint = "壁";
                        else if (seed.Direction == SingleEntityReceptacle.ReceptacleDirection.Top) orientHint = "正";
                    }

                    int sortOrder = 9999;
                    if (seedGo.TryGetComponent(out IHasSortOrder hasSort))
                    {
                        sortOrder = hasSort.sortOrder;
                    }

                    entries.Add(new PlantEntry
                    {
                        SeedTag = seedTag,
                        PlantTag = seed.PlantID,
                        DisplayName = plantPrefab.GetProperName(),
                        OrientationHint = orientHint,
                        MatchesOrientation = matchesOrientation,
                        Icon = spritePair?.first,
                        IconTint = spritePair != null ? spritePair.second : Color.white,
                        SortOrder = sortOrder
                    });
                }
            }

            entries.Sort((a, b) =>
            {
                if (a.MatchesOrientation != b.MatchesOrientation)
                {
                    return a.MatchesOrientation ? -1 : 1;
                }
                int sortCmp = a.SortOrder.CompareTo(b.SortOrder);
                if (sortCmp != 0)
                {
                    return sortCmp;
                }
                return string.Compare(a.DisplayName, b.DisplayName, StringComparison.Ordinal);
            });
        }

        private static void SetPlantOnPlot(PlantablePlot plot, PlantEntry entry)
        {
            if (plot == null || entry == null)
            {
                return;
            }

            GameObject plantPrefab = Assets.GetPrefab(entry.PlantTag);
            if (plantPrefab == null)
            {
                return;
            }

            GameObject oldPlant = plot.Occupant;
            plot.CancelActiveRequest();
            plot.autoReplaceEntity = false;

            Vector3 spawnPos = Grid.CellToPosCBC(Grid.PosToCell(plot), plot.plantLayer);
            GameObject newPlant = GameUtil.KInstantiate(plantPrefab, spawnPos, plot.plantLayer);
            if (newPlant == null)
            {
                return;
            }

            // Must activate BEFORE ReplacePlant so OnPrefabInit/OnSpawn initialize
            // ReceptacleMonitor, Growing.maturity, and Crop (matching PlantablePlot.SpawnOccupyingObject).
            newPlant.SetActive(true);
            plot.ReplacePlant(newPlant, keepStorage: true);

            if (oldPlant != null && oldPlant != newPlant)
            {
                Util.KDestroyGameObject(oldPlant);
            }

            if (PopFXManager.Instance != null)
            {
                PopFXManager.Instance.SpawnFX(
                    entry.Icon ?? PopFXManager.Instance.sprite_Plus,
                    PopFXManager.Instance.sprite_Plus,
                    entry.DisplayName,
                    plot.transform,
                    Vector3.up * 0.5f);
            }

            PlayClickSound();
            RefreshNativeSideScreen(plot);
            UpdateHeaderAndButtons();
            UpdateChipHighlights();
        }

        private static void MatureCurrentPlant(PlantablePlot plot)
        {
            if (plot == null || plot.Occupant == null || !plot.Occupant.activeInHierarchy)
            {
                return;
            }

            if (!plot.Occupant.TryGetComponent(out Growing growing) || growing == null || !growing.isSpawned)
            {
                return;
            }

            growing.OverrideMaturityLevel(1f);
            PlayClickSound();
            UpdateHeaderAndButtons();
        }

        private static void ClearPlantOnPlot(PlantablePlot plot)
        {
            if (plot == null)
            {
                return;
            }

            GameObject oldPlant = plot.Occupant;
            plot.CancelActiveRequest();
            plot.autoReplaceEntity = false;

            if (oldPlant != null)
            {
                UnsubscribeFromOccupantMethod?.Invoke(plot, null);

                if (OccupyObjectRefField?.GetValue(plot) is Ref<KSelectable> occupyRef)
                {
                    occupyRef.Set(null);
                }

                plot.plant = null;
                ClearRequireInputsMethod?.Invoke(plot, null);
                UpdateActiveMethod?.Invoke(plot, null);
                UpdateStatusItemMethod?.Invoke(plot, null);
                plot.Trigger(-731304873, null);
                Util.KDestroyGameObject(oldPlant);
            }

            PlayClickSound();
            RefreshNativeSideScreen(plot);
            UpdateHeaderAndButtons();
            UpdateChipHighlights();
        }

        private static void RefreshNativeSideScreen(PlantablePlot plot)
        {
            if (plot == null || isRefreshingNative)
            {
                return;
            }

            if (activePlanterSideScreen != null && activePlanterSideScreen.gameObject.activeInHierarchy)
            {
                isRefreshingNative = true;
                try
                {
                    activePlanterSideScreen.SetTarget(plot.gameObject);
                }
                finally
                {
                    isRefreshingNative = false;
                }
            }
        }

        private static void UpdateHeaderAndButtons()
        {
            if (activePlot == null)
            {
                return;
            }

            if (titleText != null)
            {
                titleText.text = $"调试种植 · {GetPlotDisplayName(activePlot)}";
            }

            GameObject occ = activePlot.Occupant;
            bool hasPlant = occ != null;
            Growing occGrowing = null;
            bool hasReadyGrowing = hasPlant
                && occ.activeInHierarchy
                && occ.TryGetComponent(out occGrowing)
                && occGrowing != null
                && occGrowing.isSpawned;
            bool canMature = hasReadyGrowing && !occGrowing.IsGrown();

            if (statusText != null)
            {
                if (hasPlant)
                {
                    string extra = hasReadyGrowing
                        ? (occGrowing.IsGrown() ? "（已成熟）" : $"（{occGrowing.PercentGrown() * 100f:F0}%）")
                        : string.Empty;
                    statusText.text = $"当前：{occ.GetProperName()}{extra}";
                }
                else if (activePlot.GetActiveRequest != null)
                {
                    GameObject reqPrefab = Assets.GetPrefab(activePlot.requestedEntityTag);
                    string reqName = reqPrefab != null ? reqPrefab.GetProperName() : activePlot.requestedEntityTag.Name;
                    statusText.text = $"当前：空（待运 {reqName}）";
                }
                else
                {
                    statusText.text = "当前：空";
                }
            }

            SetActionButtonState(growMatureBtn, canMature, BtnActiveBg, BtnActiveBorder, TextMainColor);
            SetActionButtonState(clearPlotBtn, hasPlant || activePlot.GetActiveRequest != null, BtnClearBg, BtnClearBorder, TextMainColor);
        }

        private static void SetActionButtonState(ActionButtonRefs btn, bool interactable, Color activeBg, Color activeBorder, Color activeText)
        {
            if (btn == null)
            {
                return;
            }

            btn.Btn.interactable = interactable;
            btn.InnerImg.color = interactable ? activeBg : BtnMutedBg;
            btn.BorderImg.color = interactable ? activeBorder : BtnMutedBorder;
            btn.Label.color = interactable ? activeText : TextMutedColor;
        }

        private static void UpdateChipHighlights()
        {
            Tag currentPlantTag = activePlot != null && activePlot.Occupant != null
                ? activePlot.Occupant.PrefabID()
                : Tag.Invalid;

            for (int i = 0; i < chips.Count; i++)
            {
                PlantChipRefs chip = chips[i];
                if (!chip.Root.activeSelf || chip.Entry == null)
                {
                    continue;
                }

                bool isCurrent = currentPlantTag.IsValid && chip.Entry.PlantTag == currentPlantTag;
                if (isCurrent)
                {
                    chip.InnerImg.color = BtnActiveBg;
                    chip.BorderImg.color = BtnActiveBorder;
                    chip.NameText.color = Color.white;
                }
                else
                {
                    chip.InnerImg.color = chip.Entry.MatchesOrientation ? BtnDefaultBg : CardBgColor;
                    chip.BorderImg.color = chip.Entry.MatchesOrientation ? BtnDefaultBorder : CardBorderColor;
                    chip.NameText.color = chip.Entry.MatchesOrientation ? TextMainColor : TextMutedColor;
                }
            }
        }

        private static void SyncChipsToEntries()
        {
            while (chips.Count < entries.Count)
            {
                chips.Add(CreatePlantChip(gridContentRt));
            }

            float innerW = PanelWidth - FrameInset * 2f - ContentMarginX * 2f - ScrollPad * 2f - 10f;
            float cellW = (innerW - CellGap * (GridCols - 1)) / GridCols;

            for (int i = 0; i < chips.Count; i++)
            {
                PlantChipRefs chip = chips[i];
                if (i < entries.Count)
                {
                    PlantEntry entry = entries[i];
                    chip.Entry = entry;
                    chip.Root.SetActive(true);

                    int col = i % GridCols;
                    int row = i / GridCols;
                    chip.RootRt.anchoredPosition = new Vector2(
                        col * (cellW + CellGap),
                        -row * (CellHeight + CellGap));
                    chip.RootRt.sizeDelta = new Vector2(cellW, CellHeight);

                    chip.IconImg.sprite = entry.Icon;
                    chip.IconImg.color = entry.IconTint;
                    chip.IconImg.enabled = entry.Icon != null;

                    chip.NameText.text = string.IsNullOrEmpty(entry.OrientationHint)
                        ? entry.DisplayName
                        : $"{entry.DisplayName} <color=#{ColorUtility.ToHtmlStringRGB(TextTagColor)}>[{entry.OrientationHint}]</color>";
                }
                else
                {
                    chip.Entry = null;
                    chip.Root.SetActive(false);
                }
            }

            int totalRows = Mathf.Max(1, (entries.Count + GridCols - 1) / GridCols);
            float totalContentH = totalRows * CellHeight + Mathf.Max(0, totalRows - 1) * CellGap;
            gridContentRt.sizeDelta = new Vector2(0f, totalContentH);

            UpdateChipHighlights();
        }

        private static void ApplyLayout()
        {
            if (rootRt == null || scrollOuterRt == null)
            {
                return;
            }

            int totalRows = Mathf.Max(1, (entries.Count + GridCols - 1) / GridCols);
            int visibleRows = Mathf.Clamp(totalRows, 1, MaxVisibleRows);
            float scrollH = visibleRows * CellHeight + Mathf.Max(0, visibleRows - 1) * CellGap + ScrollPad * 2f;

            float statusH = 20f;
            float y = HeaderHeight + 6f;

            if (statusText != null)
            {
                RectTransform stRt = statusText.rectTransform;
                stRt.anchoredPosition = new Vector2(ContentMarginX, -y);
                stRt.sizeDelta = new Vector2(-(ContentMarginX * 2f), statusH);
            }
            y += statusH + 4f;

            scrollOuterRt.anchoredPosition = new Vector2(0f, -y);
            scrollOuterRt.sizeDelta = new Vector2(-ContentMarginX * 2f, scrollH);
            y += scrollH + 6f;

            float btnAreaW = PanelWidth - FrameInset * 2f - ContentMarginX * 2f;
            float btnW = (btnAreaW - 6f) * 0.5f;
            if (growMatureBtn != null)
            {
                RectTransform rt = growMatureBtn.BorderImg.rectTransform;
                rt.anchoredPosition = new Vector2(ContentMarginX, -y);
                rt.sizeDelta = new Vector2(btnW, ActionRowHeight);
            }
            if (clearPlotBtn != null)
            {
                RectTransform rt = clearPlotBtn.BorderImg.rectTransform;
                rt.anchoredPosition = new Vector2(ContentMarginX + btnW + 6f, -y);
                rt.sizeDelta = new Vector2(btnW, ActionRowHeight);
            }
            y += ActionRowHeight + 8f;

            rootRt.sizeDelta = new Vector2(PanelWidth, y + FrameInset * 2f);
        }

        private static void PositionNextToDetailsScreen()
        {
            if (rootRt == null || overlayCanvas == null)
            {
                return;
            }

            RectTransform canvasRt = overlayCanvas.transform as RectTransform;
            if (canvasRt == null)
            {
                return;
            }

            Vector2 targetPos = new Vector2(0f, -120f);
            if (DetailsScreen.Instance != null && DetailsScreen.Instance.gameObject.activeInHierarchy)
            {
                RectTransform detailsRt = DetailsScreen.Instance.transform as RectTransform;
                if (detailsRt != null)
                {
                    Vector3[] corners = new Vector3[4];
                    detailsRt.GetWorldCorners(corners);
                    // corners[0]=bottom-left, [1]=top-left
                    Camera uiCam = overlayCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : overlayCanvas.worldCamera;
                    Vector2 screenTopLeft = RectTransformUtility.WorldToScreenPoint(uiCam, corners[1]);
                    if (RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRt, screenTopLeft, uiCam, out Vector2 localTopLeft))
                    {
                        float centerX = (canvasRt.rect.xMin + canvasRt.rect.xMax) * 0.5f;
                        float x = (localTopLeft.x - 10f - PanelWidth * 0.5f) - centerX;
                        float y = localTopLeft.y - canvasRt.rect.yMax;
                        targetPos = new Vector2(x, Mathf.Min(y, -12f));
                    }
                }
            }

            ClampPositionToCanvas(canvasRt, ref targetPos);
            rootRt.anchoredPosition = targetPos;
        }

        private static void ClampPositionToCanvas(RectTransform canvasRt, ref Vector2 anchoredPos)
        {
            if (canvasRt == null)
            {
                return;
            }

            float w = canvasRt.rect.width > 100f ? canvasRt.rect.width : Screen.width;
            float halfW = PanelWidth * 0.5f;
            float minX = -w * 0.5f + halfW + 8f;
            float maxX = w * 0.5f - halfW - 8f;
            anchoredPos.x = Mathf.Clamp(anchoredPos.x, minX, maxX);

            float minY = canvasRt.rect.yMin + HeaderHeight - canvasRt.rect.yMax;
            anchoredPos.y = Mathf.Clamp(anchoredPos.y, minY, -8f);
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
                if (sample != null)
                {
                    cachedFont = sample.font;
                }
            }

            GameObject canvasGo = GameScreenManager.Instance.ssOverlayCanvas;
            overlayCanvas = canvasGo.GetComponent<Canvas>();

            root = new GameObject("OniUtils_DebugPlotPlantPanel", typeof(RectTransform), typeof(Image));
            root.transform.SetParent(canvasGo.transform, false);
            rootRt = root.GetComponent<RectTransform>();
            rootRt.anchorMin = new Vector2(0.5f, 1f);
            rootRt.anchorMax = new Vector2(0.5f, 1f);
            rootRt.pivot = new Vector2(0.5f, 1f);
            rootRt.anchoredPosition = new Vector2(0f, -120f);
            rootRt.sizeDelta = new Vector2(PanelWidth, 300f);

            Image frameImg = root.GetComponent<Image>();
            frameImg.color = FrameBorderColor;
            frameImg.raycastTarget = true;

            root.AddComponent<PanelHoverTracker>();

            GameObject body = CreateImagePanel("Body", root.transform, BodyBgColor, true);
            RectTransform bodyRt = body.GetComponent<RectTransform>();
            bodyRt.anchorMin = Vector2.zero;
            bodyRt.anchorMax = Vector2.one;
            bodyRt.offsetMin = new Vector2(FrameInset, FrameInset);
            bodyRt.offsetMax = new Vector2(-FrameInset, -FrameInset);

            // Header
            GameObject header = CreateImagePanel("Header", body.transform, HeaderBgColor, true);
            header.AddComponent<PanelDragHandler>();
            RectTransform hRt = header.GetComponent<RectTransform>();
            hRt.anchorMin = new Vector2(0f, 1f);
            hRt.anchorMax = new Vector2(1f, 1f);
            hRt.pivot = new Vector2(0.5f, 1f);
            hRt.anchoredPosition = Vector2.zero;
            hRt.sizeDelta = new Vector2(0f, HeaderHeight);

            GameObject hLine = CreateImagePanel("Divider", header.transform, HeaderDividerColor, false);
            RectTransform hlRt = hLine.GetComponent<RectTransform>();
            hlRt.anchorMin = new Vector2(0f, 0f);
            hlRt.anchorMax = new Vector2(1f, 0f);
            hlRt.offsetMin = Vector2.zero;
            hlRt.offsetMax = new Vector2(0f, 1f);

            titleText = CreateLabel("Title", header.transform, "调试种植", 13.5f, FontStyles.Bold, TextAlignmentOptions.MidlineLeft, Color.white);
            RectTransform tRt = titleText.rectTransform;
            tRt.anchorMin = new Vector2(0f, 0f);
            tRt.anchorMax = new Vector2(1f, 1f);
            tRt.offsetMin = new Vector2(10f, 0f);
            tRt.offsetMax = new Vector2(-34f, 0f);

            GameObject closeGo = CreateImagePanel("CloseBtn", header.transform, CloseBtnColor, true);
            RectTransform cRt = closeGo.GetComponent<RectTransform>();
            cRt.anchorMin = new Vector2(1f, 0.5f);
            cRt.anchorMax = new Vector2(1f, 0.5f);
            cRt.pivot = new Vector2(1f, 0.5f);
            cRt.anchoredPosition = new Vector2(-6f, 0f);
            cRt.sizeDelta = new Vector2(22f, 22f);
            Button closeBtn = closeGo.AddComponent<Button>();
            closeBtn.onClick.AddListener(Hide);
            TextMeshProUGUI closeTxt = CreateLabel("X", closeGo.transform, "×", 14f, FontStyles.Bold, TextAlignmentOptions.Center, TextMainColor);
            StretchFill(closeTxt.rectTransform, 0f);

            // Status line
            statusText = CreateLabel("Status", body.transform, "当前：空", 12f, FontStyles.Normal, TextAlignmentOptions.MidlineLeft, TextMutedColor);
            RectTransform stRt = statusText.rectTransform;
            stRt.anchorMin = new Vector2(0f, 1f);
            stRt.anchorMax = new Vector2(1f, 1f);
            stRt.pivot = new Vector2(0f, 1f);

            // Scrollable plant grid
            GameObject scrollOuter = CreateImagePanel("ScrollOuter", body.transform, ScrollBorderColor, true);
            scrollOuterRt = scrollOuter.GetComponent<RectTransform>();
            scrollOuterRt.anchorMin = new Vector2(0f, 1f);
            scrollOuterRt.anchorMax = new Vector2(1f, 1f);
            scrollOuterRt.pivot = new Vector2(0.5f, 1f);

            GameObject scrollInner = CreateImagePanel("ScrollInner", scrollOuter.transform, ScrollBgColor, true);
            RectTransform siRt = scrollInner.GetComponent<RectTransform>();
            StretchFill(siRt, 1f);

            GameObject viewport = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D));
            viewport.transform.SetParent(scrollInner.transform, false);
            RectTransform vpRt = viewport.GetComponent<RectTransform>();
            vpRt.anchorMin = Vector2.zero;
            vpRt.anchorMax = Vector2.one;
            vpRt.offsetMin = new Vector2(ScrollPad, ScrollPad);
            vpRt.offsetMax = new Vector2(-(ScrollPad + 6f), -ScrollPad);

            GameObject content = new GameObject("Content", typeof(RectTransform));
            content.transform.SetParent(viewport.transform, false);
            gridContentRt = content.GetComponent<RectTransform>();
            gridContentRt.anchorMin = new Vector2(0f, 1f);
            gridContentRt.anchorMax = new Vector2(1f, 1f);
            gridContentRt.pivot = new Vector2(0.5f, 1f);
            gridContentRt.anchoredPosition = Vector2.zero;
            gridContentRt.sizeDelta = new Vector2(0f, 100f);

            ScrollRect scrollRect = scrollInner.AddComponent<ScrollRect>();
            scrollRect.viewport = vpRt;
            scrollRect.content = gridContentRt;
            scrollRect.horizontal = false;
            scrollRect.vertical = true;
            scrollRect.movementType = ScrollRect.MovementType.Clamped;
            scrollRect.scrollSensitivity = 28f;

            // Minimal scrollbar track & handle
            GameObject sbGo = CreateImagePanel("Scrollbar", scrollInner.transform, new Color(0.14f, 0.13f, 0.17f, 0.9f), true);
            RectTransform sbRt = sbGo.GetComponent<RectTransform>();
            sbRt.anchorMin = new Vector2(1f, 0f);
            sbRt.anchorMax = new Vector2(1f, 1f);
            sbRt.offsetMin = new Vector2(-5f, 2f);
            sbRt.offsetMax = new Vector2(-1f, -2f);
            GameObject handleGo = CreateImagePanel("Handle", sbGo.transform, new Color(0.45f, 0.34f, 0.42f, 0.95f), true);
            StretchFill(handleGo.GetComponent<RectTransform>(), 0f);
            Scrollbar scrollbar = sbGo.AddComponent<Scrollbar>();
            scrollbar.handleRect = handleGo.GetComponent<RectTransform>();
            scrollbar.targetGraphic = handleGo.GetComponent<Image>();
            scrollbar.direction = Scrollbar.Direction.BottomToTop;
            scrollRect.verticalScrollbar = scrollbar;
            scrollRect.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;

            // Action buttons
            growMatureBtn = CreateActionButton(body.transform, "设为成熟", () => MatureCurrentPlant(activePlot));
            clearPlotBtn = CreateActionButton(body.transform, "清空植物", () => ClearPlantOnPlot(activePlot));
        }

        private static PlantChipRefs CreatePlantChip(RectTransform parent)
        {
            GameObject borderGo = CreateImagePanel("PlantChip", parent, BtnDefaultBorder, true);
            RectTransform rt = borderGo.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);

            GameObject innerGo = CreateImagePanel("Inner", borderGo.transform, BtnDefaultBg, true);
            StretchFill(innerGo.GetComponent<RectTransform>(), 1f);

            GameObject iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            iconGo.transform.SetParent(innerGo.transform, false);
            Image iconImg = iconGo.GetComponent<Image>();
            iconImg.preserveAspect = true;
            iconImg.raycastTarget = false;
            RectTransform iconRt = iconGo.GetComponent<RectTransform>();
            iconRt.anchorMin = new Vector2(0f, 0.5f);
            iconRt.anchorMax = new Vector2(0f, 0.5f);
            iconRt.pivot = new Vector2(0f, 0.5f);
            iconRt.anchoredPosition = new Vector2(4f, 0f);
            iconRt.sizeDelta = new Vector2(22f, 22f);

            TextMeshProUGUI label = CreateLabel("Name", innerGo.transform, string.Empty, 11.5f, FontStyles.Normal, TextAlignmentOptions.MidlineLeft, TextMainColor);
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Ellipsis;
            RectTransform lblRt = label.rectTransform;
            lblRt.anchorMin = new Vector2(0f, 0f);
            lblRt.anchorMax = new Vector2(1f, 1f);
            lblRt.offsetMin = new Vector2(29f, 0f);
            lblRt.offsetMax = new Vector2(-4f, 0f);

            Button btn = innerGo.AddComponent<Button>();
            btn.transition = Selectable.Transition.ColorTint;

            PlantChipRefs refs = new PlantChipRefs
            {
                Root = borderGo,
                RootRt = rt,
                BorderImg = borderGo.GetComponent<Image>(),
                InnerImg = innerGo.GetComponent<Image>(),
                IconImg = iconImg,
                NameText = label,
                Btn = btn
            };

            btn.onClick.AddListener(() =>
            {
                if (activePlot != null && refs.Entry != null)
                {
                    SetPlantOnPlot(activePlot, refs.Entry);
                }
            });

            return refs;
        }

        private static ActionButtonRefs CreateActionButton(Transform parent, string text, System.Action onClick)
        {
            GameObject borderGo = CreateImagePanel("ActionBtn", parent, BtnDefaultBorder, true);
            RectTransform bRt = borderGo.GetComponent<RectTransform>();
            bRt.anchorMin = new Vector2(0f, 1f);
            bRt.anchorMax = new Vector2(0f, 1f);
            bRt.pivot = new Vector2(0f, 1f);

            GameObject innerGo = CreateImagePanel("Inner", borderGo.transform, BtnDefaultBg, true);
            StretchFill(innerGo.GetComponent<RectTransform>(), 1f);

            TextMeshProUGUI label = CreateLabel("Label", innerGo.transform, text, 12f, FontStyles.Bold, TextAlignmentOptions.Center, TextMainColor);
            StretchFill(label.rectTransform, 0f);

            Button btn = innerGo.AddComponent<Button>();
            btn.onClick.AddListener(() => onClick?.Invoke());

            return new ActionButtonRefs
            {
                BorderImg = borderGo.GetComponent<Image>(),
                InnerImg = innerGo.GetComponent<Image>(),
                Label = label,
                Btn = btn
            };
        }

        private static GameObject CreateImagePanel(string name, Transform parent, Color color, bool raycast)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            Image img = go.GetComponent<Image>();
            img.color = color;
            img.raycastTarget = raycast;
            return go;
        }

        private static TextMeshProUGUI CreateLabel(
            string name,
            Transform parent,
            string text,
            float size,
            FontStyles style,
            TextAlignmentOptions align,
            Color color)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            TextMeshProUGUI tmp = go.GetComponent<TextMeshProUGUI>();
            if (cachedFont != null)
            {
                tmp.font = cachedFont;
            }
            tmp.text = text;
            tmp.fontSize = size;
            tmp.fontStyle = style;
            tmp.alignment = align;
            tmp.color = color;
            tmp.raycastTarget = false;
            return tmp;
        }

        private static void StretchFill(RectTransform rt, float inset)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(inset, inset);
            rt.offsetMax = new Vector2(-inset, -inset);
        }

        private static void PlayClickSound()
        {
            string sfx = GlobalAssets.GetSound("HUD_Click");
            if (!string.IsNullOrEmpty(sfx))
            {
                KMonoBehaviour.PlaySound(sfx);
            }
        }

        private sealed class PanelHoverTracker : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
        {
            public void OnPointerEnter(PointerEventData eventData)
            {
                pointerInside = true;
            }

            public void OnPointerExit(PointerEventData eventData)
            {
                pointerInside = false;
            }
        }

        private sealed class PanelDragHandler : MonoBehaviour, IBeginDragHandler, IDragHandler
        {
            private Vector2 dragOffset;

            public void OnBeginDrag(PointerEventData eventData)
            {
                if (rootRt == null || overlayCanvas == null)
                {
                    return;
                }

                RectTransform canvasRt = overlayCanvas.transform as RectTransform;
                Camera cam = overlayCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : overlayCanvas.worldCamera;
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRt, eventData.position, cam, out Vector2 localPt))
                {
                    float centerX = (canvasRt.rect.xMin + canvasRt.rect.xMax) * 0.5f;
                    Vector2 mouseAnchored = new Vector2(localPt.x - centerX, localPt.y - canvasRt.rect.yMax);
                    dragOffset = rootRt.anchoredPosition - mouseAnchored;
                }
            }

            public void OnDrag(PointerEventData eventData)
            {
                if (rootRt == null || overlayCanvas == null)
                {
                    return;
                }

                RectTransform canvasRt = overlayCanvas.transform as RectTransform;
                Camera cam = overlayCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : overlayCanvas.worldCamera;
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRt, eventData.position, cam, out Vector2 localPt))
                {
                    float centerX = (canvasRt.rect.xMin + canvasRt.rect.xMax) * 0.5f;
                    Vector2 mouseAnchored = new Vector2(localPt.x - centerX, localPt.y - canvasRt.rect.yMax);
                    Vector2 nextPos = mouseAnchored + dragOffset;
                    ClampPositionToCanvas(canvasRt, ref nextPos);
                    rootRt.anchoredPosition = nextPos;
                    userHasDragged = true;
                }
            }
        }
    }

    [HarmonyPatch(typeof(PlanterSideScreen), nameof(PlanterSideScreen.SetTarget))]
    public static class PlanterSideScreen_SetTarget_DebugPlotPatch
    {
        public static void Postfix(PlanterSideScreen __instance)
        {
            DebugPlotPlantPanel.SetActivePlanterSideScreen(__instance);
            if (!DebugPlotPlantPanel.IsRefreshingNative)
            {
                DebugPlotPlantPanel.RefreshSelection();
            }
        }
    }

    [HarmonyPatch(typeof(ReceptacleSideScreen), nameof(ReceptacleSideScreen.ClearTarget))]
    public static class ReceptacleSideScreen_ClearTarget_DebugPlotPatch
    {
        public static void Postfix(ReceptacleSideScreen __instance)
        {
            if (__instance is PlanterSideScreen)
            {
                DebugPlotPlantPanel.SetActivePlanterSideScreen(null);
                DebugPlotPlantPanel.Hide();
            }
        }
    }

    [HarmonyPatch(typeof(DetailsScreen), "OnCmpDisable")]
    public static class DetailsScreen_OnCmpDisable_DebugPlotPatch
    {
        public static void Postfix()
        {
            DebugPlotPlantPanel.Hide();
        }
    }
}
