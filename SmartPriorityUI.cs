using System;
using System.Collections.Generic;
using System.Reflection;
using Database;
using HarmonyLib;
using STRINGS;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace OniUtils
{
    public static class SmartPriorityUI
    {
        private sealed class WorldControlRefs
        {
            public int WorldId;
            public GameObject Root;
            public Image SmartBorder;
            public Image SmartInner;
            public TextMeshProUGUI SmartLabel;
            public ToolTip SmartTooltip;
            public Image DynamicBorder;
            public Image DynamicInner;
            public TextMeshProUGUI DynamicLabel;
            public ToolTip DynamicTooltip;
        }

        private sealed class LockedCellVisualMarker : MonoBehaviour
        {
            public bool SavedOriginalFg;
            public Color OriginalFgColor;
            public Image VeilOverlay;
        }

        private const string DividerControlObjectName = "OniUtils_SmartPriorityControls";
        private const string TitleBarControlObjectName = "OniUtils_SmartPriorityTitleControls";
        private const string LockedVeilObjectName = "OniUtils_LockedVeil";

        private static readonly Color BtnSmartBg = new Color(0.24f, 0.20f, 0.27f, 1f);
        private static readonly Color BtnSmartBorder = new Color(0.46f, 0.36f, 0.48f, 1f);
        private static readonly Color BtnDynamicOffBg = new Color(0.20f, 0.19f, 0.23f, 1f);
        private static readonly Color BtnDynamicOffBorder = new Color(0.38f, 0.35f, 0.42f, 1f);
        private static readonly Color BtnDynamicOnBg = new Color(0.16f, 0.39f, 0.32f, 1f);
        private static readonly Color BtnDynamicOnBorder = new Color(0.46f, 0.86f, 0.72f, 1f);
        private static readonly Color TextLight = new Color(0.95f, 0.93f, 0.97f, 1f);
        private static readonly Color TextDim = new Color(0.76f, 0.74f, 0.80f, 1f);
        private static readonly Color LockedFgTint = new Color(0.52f, 0.53f, 0.56f, 0.88f);
        private static readonly Color LockedVeilColor = new Color(0.42f, 0.44f, 0.48f, 0.24f);
        private const float LockedCellAlpha = 0.50f;
        private const float LockedRowBtnAlpha = 0.42f;
        private const float LockedHeaderBtnAlpha = 0.45f;

        private static readonly MethodInfo MarkSingleMinionRowDirtyMethod =
            AccessTools.Method(typeof(JobsTableScreen), "MarkSingleMinionRowDirty", new[] { typeof(MinionIdentity) });

        private static readonly MethodInfo GetWidgetRowMethod =
            AccessTools.Method(typeof(TableScreen), "GetWidgetRow", new[] { typeof(GameObject) });

        private static readonly MethodInfo GetWidgetColumnMethod =
            AccessTools.Method(typeof(TableScreen), "GetWidgetColumn", new[] { typeof(GameObject) });

        private static readonly MethodInfo GetPriorityManagerMethod =
            AccessTools.Method(typeof(JobsTableScreen), "GetPriorityManager", new[] { typeof(TableRow) });

        private static readonly MethodInfo UpdateWidgetMethod =
            AccessTools.Method(typeof(JobsTableScreen), "UpdateWidget", new[] { typeof(GameObject), typeof(ChoreGroup), typeof(IPersonalPriorityManager) });

        private static readonly FieldInfo ColumnsField =
            AccessTools.Field(typeof(TableScreen), "columns");

        private static readonly FieldInfo HeaderRowField =
            AccessTools.Field(typeof(TableScreen), "header_row");

        private static readonly FieldInfo OptionSelectorSelectedItemField =
            AccessTools.Field(typeof(OptionSelector), "selectedItem");

        private static readonly Dictionary<int, WorldControlRefs> ControlsByWorld = new Dictionary<int, WorldControlRefs>();

        private static JobsTableScreen activeScreen;
        private static TMP_FontAsset fontHint;

        public static void SetFontHint(TMP_FontAsset font)
        {
            if (font != null)
            {
                fontHint = font;
            }
        }

        public static void SetActiveScreen(JobsTableScreen screen)
        {
            activeScreen = screen;
            ControlsByWorld.Clear();
            RefreshAllControls();
        }

        public static void ClearActiveScreen(JobsTableScreen screen)
        {
            if (activeScreen == screen)
            {
                activeScreen = null;
                ControlsByWorld.Clear();
            }
        }

        public static void Reset()
        {
            activeScreen = null;
            ControlsByWorld.Clear();
        }

        public static void NotifyWorldPrioritiesUpdated(int worldId)
        {
            if (ControlsByWorld.TryGetValue(worldId, out WorldControlRefs refs))
            {
                RefreshControlVisual(refs);
            }

            if (activeScreen == null || !activeScreen.gameObject.activeInHierarchy)
            {
                return;
            }

            if (MarkSingleMinionRowDirtyMethod != null && Components.LiveMinionIdentities != null)
            {
                List<MinionIdentity> minions = Components.LiveMinionIdentities.Items;
                for (int i = 0; i < minions.Count; i++)
                {
                    MinionIdentity mi = minions[i];
                    if (mi != null && mi.GetMyWorldId() == worldId)
                    {
                        MarkSingleMinionRowDirtyMethod.Invoke(activeScreen, new object[] { mi });
                    }
                }
            }

            RefreshAllLockedRowVisuals();
        }

        public static void AttachToWorldDivider(JobsTableScreen screen, int worldId, GameObject dividerGo)
        {
            if (screen == null || dividerGo == null || worldId == 255)
            {
                return;
            }

            if (ClusterManager.Instance == null || ClusterManager.Instance.GetWorld(worldId) == null)
            {
                return;
            }

            Transform existing = dividerGo.transform.Find(DividerControlObjectName);
            if (existing != null)
            {
                if (ControlsByWorld.TryGetValue(worldId, out WorldControlRefs existingRefs) && existingRefs.Root == existing.gameObject)
                {
                    RefreshControlVisual(existingRefs);
                    return;
                }
                UnityEngine.Object.Destroy(existing.gameObject);
            }

            WorldControlRefs refs = BuildControlBar(dividerGo.transform, DividerControlObjectName, worldId, anchorToLeftDivider: true);
            ControlsByWorld[worldId] = refs;
            RefreshControlVisual(refs);
        }

        public static void RefreshAllControls()
        {
            if (activeScreen == null)
            {
                return;
            }

            if (DlcManager.FeatureClusterSpaceEnabled())
            {
                if (activeScreen.worldDividers != null)
                {
                    foreach (KeyValuePair<int, GameObject> kv in activeScreen.worldDividers)
                    {
                        AttachToWorldDivider(activeScreen, kv.Key, kv.Value);
                    }
                }
            }
            else
            {
                AttachBaseGameTitleControls(activeScreen);
            }

            RefreshAllLockedRowVisuals();
        }

        private static void AttachBaseGameTitleControls(JobsTableScreen screen)
        {
            if (screen == null || screen.title_bar == null || ClusterManager.Instance == null)
            {
                return;
            }

            int worldId = ClusterManager.Instance.activeWorldId;
            Transform titleParent = screen.title_bar.transform.parent;
            if (titleParent == null)
            {
                return;
            }

            Transform existing = titleParent.Find(TitleBarControlObjectName);
            if (existing != null)
            {
                if (ControlsByWorld.TryGetValue(worldId, out WorldControlRefs existingRefs) && existingRefs.Root == existing.gameObject)
                {
                    RefreshControlVisual(existingRefs);
                    return;
                }
                UnityEngine.Object.Destroy(existing.gameObject);
            }

            WorldControlRefs refs = BuildControlBar(titleParent, TitleBarControlObjectName, worldId, anchorToLeftDivider: false);
            ControlsByWorld[worldId] = refs;
            RefreshControlVisual(refs);
        }

        private static WorldControlRefs BuildControlBar(Transform parent, string name, int worldId, bool anchorToLeftDivider)
        {
            GameObject root = new GameObject(name, typeof(RectTransform), typeof(LayoutElement));
            root.transform.SetParent(parent, false);

            LayoutElement le = root.GetComponent<LayoutElement>();
            le.ignoreLayout = true;

            RectTransform rootRt = root.GetComponent<RectTransform>();
            rootRt.sizeDelta = new Vector2(216f, 22f);
            if (anchorToLeftDivider)
            {
                rootRt.anchorMin = new Vector2(0f, 0.5f);
                rootRt.anchorMax = new Vector2(0f, 0.5f);
                rootRt.pivot = new Vector2(0f, 0.5f);
                rootRt.anchoredPosition = new Vector2(250f, 0f);
            }
            else
            {
                rootRt.anchorMin = new Vector2(1f, 0.5f);
                rootRt.anchorMax = new Vector2(1f, 0.5f);
                rootRt.pivot = new Vector2(1f, 0.5f);
                rootRt.anchoredPosition = new Vector2(-46f, 0f);
            }

            int capturedWorldId = worldId;

            CreateButton(
                root.transform,
                "SmartSetBtn",
                new Vector2(0f, 0f),
                new Vector2(78f, 22f),
                "智能设置",
                () => OnSmartSetClicked(capturedWorldId),
                out Image smartBorder,
                out Image smartInner,
                out TextMeshProUGUI smartLabel,
                out ToolTip smartTooltip);

            CreateButton(
                root.transform,
                "DynamicTakeoverBtn",
                new Vector2(84f, 0f),
                new Vector2(130f, 22f),
                "动态接管：关",
                () => OnDynamicToggleClicked(capturedWorldId),
                out Image dynBorder,
                out Image dynInner,
                out TextMeshProUGUI dynLabel,
                out ToolTip dynTooltip);

            return new WorldControlRefs
            {
                WorldId = worldId,
                Root = root,
                SmartBorder = smartBorder,
                SmartInner = smartInner,
                SmartLabel = smartLabel,
                SmartTooltip = smartTooltip,
                DynamicBorder = dynBorder,
                DynamicInner = dynInner,
                DynamicLabel = dynLabel,
                DynamicTooltip = dynTooltip
            };
        }

        private static void CreateButton(
            Transform parent,
            string name,
            Vector2 anchoredPos,
            Vector2 size,
            string text,
            System.Action onClick,
            out Image borderImg,
            out Image innerImg,
            out TextMeshProUGUI label,
            out ToolTip tooltip)
        {
            GameObject btnGo = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button), typeof(ToolTip));
            btnGo.transform.SetParent(parent, false);

            RectTransform rt = btnGo.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 0.5f);
            rt.anchorMax = new Vector2(0f, 0.5f);
            rt.pivot = new Vector2(0f, 0.5f);
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = size;

            borderImg = btnGo.GetComponent<Image>();
            borderImg.color = BtnSmartBorder;

            GameObject innerGo = new GameObject("Inner", typeof(RectTransform), typeof(Image));
            innerGo.transform.SetParent(btnGo.transform, false);
            RectTransform innerRt = innerGo.GetComponent<RectTransform>();
            innerRt.anchorMin = Vector2.zero;
            innerRt.anchorMax = Vector2.one;
            innerRt.offsetMin = new Vector2(1.5f, 1.5f);
            innerRt.offsetMax = new Vector2(-1.5f, -1.5f);
            innerImg = innerGo.GetComponent<Image>();
            innerImg.color = BtnSmartBg;
            innerImg.raycastTarget = false;

            GameObject textGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            textGo.transform.SetParent(btnGo.transform, false);
            RectTransform textRt = textGo.GetComponent<RectTransform>();
            textRt.anchorMin = Vector2.zero;
            textRt.anchorMax = Vector2.one;
            textRt.offsetMin = new Vector2(3f, 0f);
            textRt.offsetMax = new Vector2(-3f, 0f);

            label = textGo.GetComponent<TextMeshProUGUI>();
            TMP_FontAsset font = fontHint != null ? fontHint : (activeScreen != null && activeScreen.title_bar != null ? activeScreen.title_bar.font : null);
            if (font != null)
            {
                label.font = font;
            }
            label.fontSize = 11.5f;
            label.alignment = TextAlignmentOptions.Center;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Truncate;
            label.color = TextLight;
            label.text = text;
            label.raycastTarget = false;

            Button btn = btnGo.GetComponent<Button>();
            btn.targetGraphic = borderImg;
            btn.transition = Selectable.Transition.None;
            btn.onClick.AddListener(() => onClick?.Invoke());

            tooltip = btnGo.GetComponent<ToolTip>();
            tooltip.refreshWhileHovering = true;
        }

        private static void OnSmartSetClicked(int worldId)
        {
            if (SmartPriorityManager.IsDynamicEnabled(worldId))
            {
                KMonoBehaviour.PlaySound(GlobalAssets.GetSound("Negative"));
                return;
            }

            SmartPriorityManager.RunSmartSet(worldId);
            KMonoBehaviour.PlaySound(GlobalAssets.GetSound("HUD_Click"));
        }

        private static void OnDynamicToggleClicked(int worldId)
        {
            bool next = !SmartPriorityManager.IsDynamicEnabled(worldId);
            SmartPriorityManager.SetDynamicEnabled(worldId, next);
            KMonoBehaviour.PlaySound(GlobalAssets.GetSound(next ? "HUD_Click" : "HUD_Click_Deselect"));
        }

        private static void RefreshControlVisual(WorldControlRefs refs)
        {
            if (refs == null || refs.Root == null)
            {
                return;
            }

            bool dynamicOn = SmartPriorityManager.IsDynamicEnabled(refs.WorldId);

            if (refs.SmartBorder != null && refs.SmartInner != null && refs.SmartLabel != null)
            {
                refs.SmartBorder.color = dynamicOn ? BtnDynamicOffBorder : BtnSmartBorder;
                refs.SmartInner.color = dynamicOn ? BtnDynamicOffBg : BtnSmartBg;
                refs.SmartLabel.color = dynamicOn ? TextDim : TextLight;
                refs.SmartLabel.text = "智能设置";
            }

            if (refs.DynamicBorder != null && refs.DynamicInner != null && refs.DynamicLabel != null)
            {
                refs.DynamicBorder.color = dynamicOn ? BtnDynamicOnBorder : BtnDynamicOffBorder;
                refs.DynamicInner.color = dynamicOn ? BtnDynamicOnBg : BtnDynamicOffBg;
                refs.DynamicLabel.color = dynamicOn ? TextLight : TextDim;
                refs.DynamicLabel.text = dynamicOn ? "动态接管：开 (锁定)" : "动态接管：关";
            }

            if (refs.SmartTooltip != null)
            {
                int w = refs.WorldId;
                refs.SmartTooltip.OnToolTip = () => SmartPriorityManager.GetWorldSummaryTooltip(w, forDynamicButton: false);
                refs.SmartTooltip.forceRefresh = true;
            }

            if (refs.DynamicTooltip != null)
            {
                int w = refs.WorldId;
                refs.DynamicTooltip.OnToolTip = () => SmartPriorityManager.GetWorldSummaryTooltip(w, forDynamicButton: true);
                refs.DynamicTooltip.forceRefresh = true;
            }
        }

        internal static bool IsWidgetRowDynamicLocked(JobsTableScreen screen, GameObject widgetGo)
        {
            if (screen == null || widgetGo == null || GetWidgetRowMethod == null)
            {
                return false;
            }

            TableRow row = GetWidgetRowMethod.Invoke(screen, new object[] { widgetGo }) as TableRow;
            if (row == null || row.rowType != TableRow.RowType.Minion)
            {
                return false;
            }

            MinionIdentity mi = row.GetIdentity() as MinionIdentity;
            return SmartPriorityManager.IsMinionControlledByDynamic(mi);
        }

        internal static bool IsRowDynamicLocked(TableRow row)
        {
            if (row == null || row.rowType != TableRow.RowType.Minion)
            {
                return false;
            }

            MinionIdentity mi = row.GetIdentity() as MinionIdentity;
            return SmartPriorityManager.IsMinionControlledByDynamic(mi);
        }

        internal static bool AreAllMinionRowsDynamicLocked(JobsTableScreen screen)
        {
            if (screen == null || screen.rows == null)
            {
                return false;
            }

            int minionRowCount = 0;
            for (int i = 0; i < screen.rows.Count; i++)
            {
                TableRow row = screen.rows[i];
                if (row == null || row.rowType != TableRow.RowType.Minion)
                {
                    continue;
                }

                minionRowCount++;
                if (!IsRowDynamicLocked(row))
                {
                    return false;
                }
            }

            return minionRowCount > 0;
        }

        private static Image EnsureVeilOverlay(GameObject widgetGo, Color color)
        {
            if (widgetGo == null)
            {
                return null;
            }

            Transform existing = widgetGo.transform.Find(LockedVeilObjectName);
            if (existing != null)
            {
                Image existingImg = existing.GetComponent<Image>();
                if (existingImg != null)
                {
                    existingImg.color = color;
                    existingImg.raycastTarget = false;
                    existing.SetAsLastSibling();
                    return existingImg;
                }
            }

            GameObject veilGo = new GameObject(LockedVeilObjectName, typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            veilGo.transform.SetParent(widgetGo.transform, false);

            LayoutElement le = veilGo.GetComponent<LayoutElement>();
            le.ignoreLayout = true;

            RectTransform rt = veilGo.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            Image img = veilGo.GetComponent<Image>();
            img.color = color;
            img.raycastTarget = false;

            veilGo.transform.SetAsLastSibling();
            return img;
        }

        private static void ApplyLockedSimpleWidgetVisual(GameObject widgetGo, bool locked, float lockedAlpha = LockedRowBtnAlpha)
        {
            if (widgetGo == null)
            {
                return;
            }

            LockedCellVisualMarker marker = widgetGo.GetComponent<LockedCellVisualMarker>();
            CanvasGroup cg = widgetGo.GetComponent<CanvasGroup>();

            if (locked)
            {
                if (cg == null)
                {
                    cg = widgetGo.AddComponent<CanvasGroup>();
                }
                cg.alpha = lockedAlpha;

                if (marker == null)
                {
                    marker = widgetGo.AddComponent<LockedCellVisualMarker>();
                }
                if (marker.VeilOverlay == null)
                {
                    marker.VeilOverlay = EnsureVeilOverlay(widgetGo, LockedVeilColor);
                }
                if (marker.VeilOverlay != null)
                {
                    marker.VeilOverlay.gameObject.SetActive(true);
                    marker.VeilOverlay.transform.SetAsLastSibling();
                }
            }
            else
            {
                if (cg != null && marker != null)
                {
                    cg.alpha = 1f;
                }
                if (marker != null && marker.VeilOverlay != null)
                {
                    marker.VeilOverlay.gameObject.SetActive(false);
                }
            }
        }

        internal static void RefreshAllLockedRowVisuals()
        {
            if (activeScreen == null || !activeScreen.gameObject.activeInHierarchy)
            {
                return;
            }

            if (!(ColumnsField?.GetValue(activeScreen) is Dictionary<string, TableColumn> cols))
            {
                return;
            }

            if (cols.TryGetValue("prioritize_row", out TableColumn prioritizeRowCol) && prioritizeRowCol != null && activeScreen.rows != null)
            {
                for (int i = 0; i < activeScreen.rows.Count; i++)
                {
                    TableRow row = activeScreen.rows[i];
                    if (row == null || row.rowType != TableRow.RowType.Minion)
                    {
                        continue;
                    }

                    if (prioritizeRowCol.widgets_by_row != null
                        && prioritizeRowCol.widgets_by_row.TryGetValue(row, out GameObject rowWidget)
                        && rowWidget != null)
                    {
                        ApplyLockedSimpleWidgetVisual(rowWidget, IsRowDynamicLocked(row), LockedRowBtnAlpha);
                    }
                }
            }

            bool allLocked = AreAllMinionRowsDynamicLocked(activeScreen);
            GameObject headerRowGo = HeaderRowField?.GetValue(activeScreen) as GameObject;
            TableRow headerRow = headerRowGo != null ? headerRowGo.GetComponent<TableRow>() : null;
            if (headerRow != null)
            {
                foreach (TableColumn col in cols.Values)
                {
                    if (!(col is PrioritizationGroupTableColumn))
                    {
                        continue;
                    }

                    if (col.widgets_by_row == null || !col.widgets_by_row.TryGetValue(headerRow, out GameObject headerWidget) || headerWidget == null)
                    {
                        continue;
                    }

                    HierarchyReferences hr = headerWidget.GetComponent<HierarchyReferences>();
                    KButton prioBtn = hr != null ? hr.GetReference("PrioritizeButton") as KButton : null;
                    if (prioBtn == null)
                    {
                        continue;
                    }

                    CanvasGroup cg = prioBtn.GetComponent<CanvasGroup>();
                    if (allLocked)
                    {
                        if (cg == null)
                        {
                            cg = prioBtn.gameObject.AddComponent<CanvasGroup>();
                        }
                        cg.alpha = LockedHeaderBtnAlpha;
                    }
                    else if (cg != null)
                    {
                        cg.alpha = 1f;
                    }
                }
            }
        }

        internal static void ApplyLockedWidgetVisual(JobsTableScreen screen, GameObject widgetGo, IPersonalPriorityManager priorityMgr)
        {
            if (widgetGo == null)
            {
                return;
            }

            bool locked = priorityMgr is ChoreConsumer cc && SmartPriorityManager.IsMinionControlledByDynamic(cc.GetComponent<MinionIdentity>());
            CanvasGroup cg = widgetGo.GetComponent<CanvasGroup>();
            LockedCellVisualMarker marker = widgetGo.GetComponent<LockedCellVisualMarker>();

            OptionSelector selector = widgetGo.GetComponent<OptionSelector>();
            KImage selectedItem = selector != null ? (OptionSelectorSelectedItemField?.GetValue(selector) as KImage) : null;
            HierarchyReferences hr = selectedItem != null ? selectedItem.GetComponent<HierarchyReferences>() : null;
            KImage fillImg = hr != null ? (hr.GetReference("Fill") as KImage) : null;
            KImage fgImg = hr != null ? (hr.GetReference("FG") as KImage) : null;

            if (locked)
            {
                if (cg == null)
                {
                    cg = widgetGo.AddComponent<CanvasGroup>();
                }
                cg.alpha = LockedCellAlpha;

                if (marker == null)
                {
                    marker = widgetGo.AddComponent<LockedCellVisualMarker>();
                }

                if (fillImg != null)
                {
                    Color c = fillImg.color;
                    float lum = c.r * 0.299f + c.g * 0.587f + c.b * 0.114f;
                    float g = lum * 0.55f + 0.24f;
                    fillImg.color = new Color(g, g, g, c.a * 0.85f);
                }

                if (fgImg != null)
                {
                    if (!marker.SavedOriginalFg)
                    {
                        marker.OriginalFgColor = fgImg.color;
                        marker.SavedOriginalFg = true;
                    }
                    fgImg.color = LockedFgTint;
                }

                if (marker.VeilOverlay == null)
                {
                    marker.VeilOverlay = EnsureVeilOverlay(widgetGo, LockedVeilColor);
                }
                if (marker.VeilOverlay != null)
                {
                    marker.VeilOverlay.gameObject.SetActive(true);
                    marker.VeilOverlay.transform.SetAsLastSibling();
                }
            }
            else
            {
                if (cg != null && marker != null)
                {
                    cg.alpha = 1f;
                }
                if (marker != null)
                {
                    if (fgImg != null && marker.SavedOriginalFg)
                    {
                        fgImg.color = marker.OriginalFgColor;
                    }
                    if (marker.VeilOverlay != null)
                    {
                        marker.VeilOverlay.gameObject.SetActive(false);
                    }
                }
            }
        }

        internal static void ExecuteColumnChangeSkippingLocked(JobsTableScreen screen, object widgetGoObj, int newPriority)
        {
            GameObject widgetGo = widgetGoObj as GameObject;
            if (widgetGo == null || screen == null || GetWidgetColumnMethod == null || GetPriorityManagerMethod == null || UpdateWidgetMethod == null)
            {
                return;
            }

            PrioritizationGroupTableColumn col = GetWidgetColumnMethod.Invoke(screen, new object[] { widgetGo }) as PrioritizationGroupTableColumn;
            if (col == null)
            {
                return;
            }

            ChoreGroup choreGroup = col.userData as ChoreGroup;
            if (choreGroup == null)
            {
                return;
            }

            bool skippedAny = false;
            bool changedAny = false;
            for (int i = 0; i < screen.rows.Count; i++)
            {
                TableRow row = screen.rows[i];
                if (row == null)
                {
                    continue;
                }

                if (IsRowDynamicLocked(row))
                {
                    skippedAny = true;
                    continue;
                }

                IPersonalPriorityManager pm = GetPriorityManagerMethod.Invoke(screen, new object[] { row }) as IPersonalPriorityManager;
                if (pm != null)
                {
                    pm.SetPersonalPriority(choreGroup, newPriority);
                    GameObject widget = row.GetWidget(col);
                    if (widget != null)
                    {
                        UpdateWidgetMethod.Invoke(screen, new object[] { widget, choreGroup, pm });
                    }
                    changedAny = true;
                }
            }

            if (skippedAny && !changedAny)
            {
                KMonoBehaviour.PlaySound(GlobalAssets.GetSound("Negative"));
            }
        }

        internal static void ExecuteResetSkippingLocked(JobsTableScreen screen)
        {
            if (screen == null)
            {
                return;
            }

            bool advanced = Game.Instance != null && Game.Instance.advancedPersonalPriorities;
            if (advanced && Immigration.Instance != null)
            {
                Immigration.Instance.ResetPersonalPriorities();
            }

            if (Components.LiveMinionIdentities != null)
            {
                List<MinionIdentity> minions = Components.LiveMinionIdentities.Items;
                for (int i = 0; i < minions.Count; i++)
                {
                    MinionIdentity mi = minions[i];
                    if (mi == null || SmartPriorityManager.IsMinionControlledByDynamic(mi))
                    {
                        continue;
                    }

                    if (advanced && Immigration.Instance != null)
                    {
                        Immigration.Instance.ApplyDefaultPersonalPriorities(mi.gameObject);
                    }
                    else
                    {
                        ChoreConsumer cc = mi.GetComponent<ChoreConsumer>();
                        if (cc == null)
                        {
                            continue;
                        }
                        foreach (ChoreGroup resource in Db.Get().ChoreGroups.resources)
                        {
                            if (resource.userPrioritizable)
                            {
                                cc.SetPersonalPriority(resource, ChoreConsumer.PRIORITY_FLAT);
                            }
                        }
                    }
                }
            }

            if (ColumnsField?.GetValue(screen) is Dictionary<string, TableColumn> cols)
            {
                foreach (TableColumn col in cols.Values)
                {
                    col?.MarkDirty();
                }
            }

            KMonoBehaviour.PlaySound(GlobalAssets.GetSound("HUD_Click"));
        }
    }

    [HarmonyPatch(typeof(JobsTableScreen), "OnActivate")]
    public static class JobsTableScreen_OnActivate_SmartPriorityPatch
    {
        public static void Postfix(JobsTableScreen __instance)
        {
            SmartPriorityUI.SetActiveScreen(__instance);
        }
    }

    [HarmonyPatch(typeof(TableScreen), "OnCleanUp")]
    public static class TableScreen_OnCleanUp_SmartPriorityPatch
    {
        public static void Prefix(TableScreen __instance)
        {
            if (__instance is JobsTableScreen jobs)
            {
                SmartPriorityUI.ClearActiveScreen(jobs);
            }
        }
    }

    [HarmonyPatch(typeof(TableScreen), "AddWorldDivider", new[] { typeof(int) })]
    public static class TableScreen_AddWorldDivider_SmartPriorityPatch
    {
        public static void Postfix(TableScreen __instance, int worldId)
        {
            if (__instance is JobsTableScreen jobs
                && jobs.worldDividers != null
                && jobs.worldDividers.TryGetValue(worldId, out GameObject divider))
            {
                SmartPriorityUI.AttachToWorldDivider(jobs, worldId, divider);
            }
        }
    }

    [HarmonyPatch(typeof(TableScreen), "RefreshRows")]
    public static class TableScreen_RefreshRows_SmartPriorityPatch
    {
        public static void Postfix(TableScreen __instance)
        {
            if (__instance is JobsTableScreen)
            {
                SmartPriorityUI.RefreshAllControls();
            }
        }
    }

    // Explicit parameter types required: JobsTableScreen has two ChangePersonalPriority overloads.
    [HarmonyPatch(typeof(JobsTableScreen), "ChangePersonalPriority", new[] { typeof(IPersonalPriorityManager), typeof(ChoreGroup), typeof(int), typeof(bool) })]
    public static class JobsTableScreen_ChangePersonalPriority_SmartPriorityPatch
    {
        public static bool Prefix(IPersonalPriorityManager priority_mgr)
        {
            if (priority_mgr is ChoreConsumer cc
                && SmartPriorityManager.IsMinionControlledByDynamic(cc.GetComponent<MinionIdentity>()))
            {
                KMonoBehaviour.PlaySound(GlobalAssets.GetSound("Negative"));
                return false;
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(JobsTableScreen), "ChangeRowPriority", new[] { typeof(object), typeof(int) })]
    public static class JobsTableScreen_ChangeRowPriority_SmartPriorityPatch
    {
        public static bool Prefix(JobsTableScreen __instance, object widget_go_obj)
        {
            if (SmartPriorityUI.IsWidgetRowDynamicLocked(__instance, widget_go_obj as GameObject))
            {
                KMonoBehaviour.PlaySound(GlobalAssets.GetSound("Negative"));
                return false;
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(JobsTableScreen), "ChangeColumnPriority", new[] { typeof(object), typeof(int) })]
    public static class JobsTableScreen_ChangeColumnPriority_SmartPriorityPatch
    {
        public static bool Prefix(JobsTableScreen __instance, object widget_go_obj, int new_priority)
        {
            if (!SmartPriorityManager.HasAnyDynamicEnabledWorld())
            {
                return true;
            }

            SmartPriorityUI.ExecuteColumnChangeSkippingLocked(__instance, widget_go_obj, new_priority);
            return false;
        }
    }

    [HarmonyPatch(typeof(JobsTableScreen), "OnResetSettingsClicked")]
    public static class JobsTableScreen_OnResetSettingsClicked_SmartPriorityPatch
    {
        public static bool Prefix(JobsTableScreen __instance)
        {
            if (!SmartPriorityManager.HasAnyDynamicEnabledWorld())
            {
                return true;
            }

            SmartPriorityUI.ExecuteResetSkippingLocked(__instance);
            return false;
        }
    }

    [HarmonyPatch(typeof(JobsTableScreen), "UpdateWidget", new[] { typeof(GameObject), typeof(ChoreGroup), typeof(IPersonalPriorityManager) })]
    public static class JobsTableScreen_UpdateWidget_SmartPriorityPatch
    {
        public static void Postfix(JobsTableScreen __instance, GameObject widget_go, IPersonalPriorityManager priority_mgr)
        {
            SmartPriorityUI.ApplyLockedWidgetVisual(__instance, widget_go, priority_mgr);
        }
    }

    [HarmonyPatch(typeof(JobsTableScreen), "HoverPersonalPriority", new[] { typeof(object) })]
    public static class JobsTableScreen_HoverPersonalPriority_SmartPriorityPatch
    {
        public static void Postfix(JobsTableScreen __instance, object widget_go_obj)
        {
            GameObject widgetGo = widget_go_obj as GameObject;
            if (widgetGo == null || !SmartPriorityUI.IsWidgetRowDynamicLocked(__instance, widgetGo))
            {
                return;
            }

            ToolTip tt = widgetGo.GetComponentInChildren<ToolTip>();
            if (tt != null)
            {
                tt.AddMultiStringTooltip(
                    UI.HORIZONTAL_RULE + "\n<color=#FFB74D><b>[动态接管已锁定]</b> 当前小行星已开启优先级动态接管，个人优先级无法手动操作。\n请先关闭上方「动态接管」后再调整。</color>",
                    null);
            }
        }
    }

    [HarmonyPatch(typeof(JobsTableScreen), "HoverChangeRowPriorityButton", new[] { typeof(object), typeof(int) })]
    public static class JobsTableScreen_HoverChangeRowPriorityButton_SmartPriorityPatch
    {
        public static void Postfix(JobsTableScreen __instance, object widget_go_obj, ref string __result)
        {
            if (string.IsNullOrEmpty(__result) || !SmartPriorityUI.IsWidgetRowDynamicLocked(__instance, widget_go_obj as GameObject))
            {
                return;
            }

            __result += "\n\n<color=#FFB74D><b>[动态接管已锁定]</b> 无法手动调整，请先关闭该小行星的动态接管。</color>";
        }
    }

    [HarmonyPatch(typeof(JobsTableScreen), "HoverChangeColumnPriorityButton", new[] { typeof(object) })]
    public static class JobsTableScreen_HoverChangeColumnPriorityButton_SmartPriorityPatch
    {
        public static void Postfix(JobsTableScreen __instance, ref string __result)
        {
            if (string.IsNullOrEmpty(__result) || !SmartPriorityManager.HasAnyDynamicEnabledWorld())
            {
                return;
            }

            if (SmartPriorityUI.AreAllMinionRowsDynamicLocked(__instance))
            {
                __result += "\n\n<color=#FFB74D><b>[动态接管已锁定]</b> 所有小行星均已开启动态接管，无法手动批量调整。</color>";
            }
            else
            {
                __result += "\n\n<color=#FFB74D>[提示] 已开启动态接管的小行星将被跳过，仅调整未接管的小行星。</color>";
            }
        }
    }
}
