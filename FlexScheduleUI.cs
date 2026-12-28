using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Klei.AI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace OniUtils
{
    public static class FlexScheduleUI
    {
        private const string ControlBarObjectName = "OniUtils_FlexScheduleControls";
        private const string FlexCardObjectPrefix = "OniUtils_FlexEntry_";

        private static readonly Color BtnOffBg = new Color(0.20f, 0.19f, 0.23f, 1f);
        private static readonly Color BtnOffBorder = new Color(0.38f, 0.35f, 0.42f, 1f);
        private static readonly Color BtnOnBg = new Color(0.16f, 0.39f, 0.32f, 1f);
        private static readonly Color BtnOnBorder = new Color(0.46f, 0.86f, 0.72f, 1f);
        private static readonly Color BtnStrategyMoraleBg = new Color(0.36f, 0.24f, 0.36f, 1f);
        private static readonly Color BtnStrategyMoraleBorder = new Color(0.80f, 0.56f, 0.82f, 1f);
        private static readonly Color BtnStrategySchedBg = new Color(0.21f, 0.30f, 0.40f, 1f);
        private static readonly Color BtnStrategySchedBorder = new Color(0.50f, 0.70f, 0.90f, 1f);
        private static readonly Color TextLight = new Color(0.95f, 0.93f, 0.97f, 1f);
        private static readonly Color TextDim = new Color(0.75f, 0.73f, 0.79f, 1f);
        private static readonly Color UnrecordedBlockColor = new Color(0.22f, 0.22f, 0.26f, 0.45f);

        // ScheduleScreen reflection
        private static readonly FieldInfo ScheduleEntryPrefabField = AccessTools.Field(typeof(ScheduleScreen), "scheduleEntryPrefab");
        private static readonly FieldInfo ScheduleEntryContainerField = AccessTools.Field(typeof(ScheduleScreen), "scheduleEntryContainer");
        private static readonly FieldInfo AddScheduleButtonField = AccessTools.Field(typeof(ScheduleScreen), "addScheduleButton");
        private static readonly FieldInfo CloseButtonField = AccessTools.Field(typeof(ScheduleScreen), "closeButton");
        private static readonly FieldInfo BottomSpacerField = AccessTools.Field(typeof(ScheduleScreen), "bottomSpacer");
        private static readonly FieldInfo ScheduleEntriesField = AccessTools.Field(typeof(ScheduleScreen), "scheduleEntries");

        // ScheduleScreenEntry reflection
        private static readonly FieldInfo EntryBlockButtonPrefabField = AccessTools.Field(typeof(ScheduleScreenEntry), "blockButtonPrefab");
        private static readonly FieldInfo EntryMinionWidgetPrefabField = AccessTools.Field(typeof(ScheduleScreenEntry), "minionWidgetPrefab");
        private static readonly FieldInfo EntryMinionWidgetContainerField = AccessTools.Field(typeof(ScheduleScreenEntry), "minionWidgetContainer");
        private static readonly FieldInfo EntryDuplicateScheduleBtnField = AccessTools.Field(typeof(ScheduleScreenEntry), "duplicateScheduleButton");
        private static readonly FieldInfo EntryDeleteScheduleBtnField = AccessTools.Field(typeof(ScheduleScreenEntry), "deleteScheduleButton");
        private static readonly FieldInfo EntryTitleField = AccessTools.Field(typeof(ScheduleScreenEntry), "title");
        private static readonly FieldInfo EntryAlarmField = AccessTools.Field(typeof(ScheduleScreenEntry), "alarmField");
        private static readonly FieldInfo EntryOptionsBtnField = AccessTools.Field(typeof(ScheduleScreenEntry), "optionsButton");
        private static readonly FieldInfo EntryNoteLeftField = AccessTools.Field(typeof(ScheduleScreenEntry), "noteEntryLeft");
        private static readonly FieldInfo EntryNoteRightField = AccessTools.Field(typeof(ScheduleScreenEntry), "noteEntryRight");
        private static readonly FieldInfo EntryAlarmBtnField = AccessTools.Field(typeof(ScheduleScreenEntry), "alarmButton");
        private static readonly FieldInfo EntryTimetableRowPrefabField = AccessTools.Field(typeof(ScheduleScreenEntry), "timetableRowPrefab");
        private static readonly FieldInfo EntryTimetableRowContainerField = AccessTools.Field(typeof(ScheduleScreenEntry), "timetableRowContainer");
        private static readonly FieldInfo EntryPaintBathField = AccessTools.Field(typeof(ScheduleScreenEntry), "PaintButtonBathtime");
        private static readonly FieldInfo EntryPaintWorkField = AccessTools.Field(typeof(ScheduleScreenEntry), "PaintButtonWorktime");
        private static readonly FieldInfo EntryPaintRecField = AccessTools.Field(typeof(ScheduleScreenEntry), "PaintButtonRecreation");
        private static readonly FieldInfo EntryPaintSleepField = AccessTools.Field(typeof(ScheduleScreenEntry), "PaintButtonSleep");
        private static readonly FieldInfo EntryTimeOfDayPositionerField = AccessTools.Field(typeof(ScheduleScreenEntry), "timeOfDayPositioner");

        // ScheduleBlockButton reflection
        private static readonly FieldInfo BlockImageField = AccessTools.Field(typeof(ScheduleBlockButton), "image");
        private static readonly FieldInfo BlockToolTipField = AccessTools.Field(typeof(ScheduleBlockButton), "toolTip");

        // ScheduleMinionWidget reflection
        private static readonly FieldInfo WidgetPortraitField = AccessTools.Field(typeof(ScheduleMinionWidget), "portrait");
        private static readonly FieldInfo WidgetDropDownField = AccessTools.Field(typeof(ScheduleMinionWidget), "dropDown");
        private static readonly FieldInfo WidgetLabelField = AccessTools.Field(typeof(ScheduleMinionWidget), "label");
        private static readonly FieldInfo WidgetNightOwlField = AccessTools.Field(typeof(ScheduleMinionWidget), "nightOwlIcon");
        private static readonly FieldInfo WidgetEarlyBirdField = AccessTools.Field(typeof(ScheduleMinionWidget), "earlyBirdIcon");
        private static readonly FieldInfo WidgetWorldContainerField = AccessTools.Field(typeof(ScheduleMinionWidget), "worldContainer");

        private sealed class FlexNativeCard
        {
            public MinionIdentity Minion;
            public ScheduleScreenEntry Entry;
            public EditableTitleBar Title;
            public TextMeshProUGUI HeaderInfoText;
            public GameObject TimetableRow;
            public TimeOfDayPositioner Positioner;
            public ScheduleBlockButton[] BlockButtons = new ScheduleBlockButton[24];
            public Image[] BlockImages = new Image[24];
            public ToolTip[] BlockTooltips = new ToolTip[24];
        }

        private static ScheduleScreen activeScreen;
        private static TMP_FontAsset fontHint;

        private static GameObject controlBarRoot;
        private static Image toggleBorder;
        private static Image toggleInner;
        private static TextMeshProUGUI toggleLabel;
        private static ToolTip toggleTooltip;

        private static Image strategyBorder;
        private static Image strategyInner;
        private static TextMeshProUGUI strategyLabel;
        private static ToolTip strategyTooltip;
        private static Button strategyButton;

        private static readonly List<FlexNativeCard> flexCards = new List<FlexNativeCard>();
        private static readonly List<MinionIdentity> managedScratch = new List<MinionIdentity>();
        private static int lastBuiltWorldId = 255;

        private static bool dirty;
        private static bool rosterDirty;
        private static float liveRefreshTimer;

        public static void SetFontHint(TMP_FontAsset font)
        {
            if (font != null)
            {
                fontHint = font;
            }
        }

        public static void Reset()
        {
            DestroyFlexCards();
            activeScreen = null;
            controlBarRoot = null;
            toggleBorder = null;
            toggleInner = null;
            toggleLabel = null;
            toggleTooltip = null;
            strategyBorder = null;
            strategyInner = null;
            strategyLabel = null;
            strategyTooltip = null;
            strategyButton = null;
            lastBuiltWorldId = 255;
            dirty = false;
            rosterDirty = false;
            liveRefreshTimer = 0f;
        }

        public static void NotifyChanged()
        {
            dirty = true;
            if (activeScreen != null && activeScreen.gameObject.activeInHierarchy)
            {
                Refresh();
            }
        }

        public static void NotifyRosterOrSchedulesChanged()
        {
            rosterDirty = true;
            dirty = true;
            if (activeScreen != null && activeScreen.gameObject.activeInHierarchy)
            {
                Refresh();
            }
        }

        public static int GetActiveWorldId()
        {
            if (ClusterManager.Instance == null || ClusterManager.Instance.activeWorld == null)
            {
                return 255;
            }

            return ClusterManager.Instance.activeWorld.id;
        }

        public static void Attach(ScheduleScreen screen)
        {
            if (screen == null)
            {
                return;
            }

            activeScreen = screen;
            BuildControlBar(screen);
            rosterDirty = true;
            dirty = true;
            Refresh();
        }

        public static void Detach(ScheduleScreen screen)
        {
            if (activeScreen == screen)
            {
                Reset();
            }
        }

        public static void TickLiveRefresh(float dt)
        {
            if (activeScreen == null || !activeScreen.gameObject.activeInHierarchy)
            {
                return;
            }

            liveRefreshTimer += dt;
            if (dirty || liveRefreshTimer >= 1f)
            {
                liveRefreshTimer = 0f;
                dirty = false;
                Refresh();
            }
        }

        private static void BuildControlBar(ScheduleScreen screen)
        {
            GameObject closeGo = CloseButtonField?.GetValue(screen) is KButton cb ? cb.gameObject : null;
            Transform barParent = closeGo != null && closeGo.transform.parent != null ? closeGo.transform.parent : screen.transform;

            Transform existing = barParent.Find(ControlBarObjectName);
            if (existing != null)
            {
                Object.Destroy(existing.gameObject);
            }

            controlBarRoot = new GameObject(ControlBarObjectName, typeof(RectTransform), typeof(LayoutElement));
            controlBarRoot.transform.SetParent(barParent, false);
            controlBarRoot.GetComponent<LayoutElement>().ignoreLayout = true;

            RectTransform rt = controlBarRoot.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(1f, 0.5f);
            rt.anchorMax = new Vector2(1f, 0.5f);
            rt.pivot = new Vector2(1f, 0.5f);
            rt.anchoredPosition = closeGo != null ? new Vector2(-46f, 0f) : new Vector2(-16f, -18f);
            rt.sizeDelta = new Vector2(284f, 24f);

            if (barParent == screen.transform)
            {
                rt.anchorMin = new Vector2(1f, 1f);
                rt.anchorMax = new Vector2(1f, 1f);
                rt.pivot = new Vector2(1f, 1f);
                rt.anchoredPosition = new Vector2(-46f, -8f);
            }

            CreateButton(
                controlBarRoot.transform,
                "FlexToggleBtn",
                new Vector2(0f, 0f),
                new Vector2(130f, 22f),
                "弹性工作制：关",
                OnToggleClicked,
                out toggleBorder,
                out toggleInner,
                out toggleLabel,
                out toggleTooltip,
                out _);

            CreateButton(
                controlBarRoot.transform,
                "FlexStrategyBtn",
                new Vector2(136f, 0f),
                new Vector2(148f, 22f),
                "双人：优先保士气",
                OnStrategyClicked,
                out strategyBorder,
                out strategyInner,
                out strategyLabel,
                out strategyTooltip,
                out strategyButton);
        }

        private static void OnToggleClicked()
        {
            int worldId = GetActiveWorldId();
            if (worldId == 255)
            {
                return;
            }

            bool next = !FlexScheduleManager.IsWorldEnabled(worldId);
            FlexScheduleManager.SetWorldEnabled(worldId, next);
            KMonoBehaviour.PlaySound(GlobalAssets.GetSound(next ? "HUD_Click" : "HUD_Click_Deselect"));
            rosterDirty = true;
            Refresh();
        }

        private static void OnStrategyClicked()
        {
            int worldId = GetActiveWorldId();
            if (worldId == 255 || !FlexScheduleManager.IsWorldEnabled(worldId))
            {
                KMonoBehaviour.PlaySound(GlobalAssets.GetSound("Negative"));
                return;
            }

            FlexDoubleBedroomStrategy current = FlexScheduleManager.GetDoubleBedroomStrategy(worldId);
            FlexDoubleBedroomStrategy next = current == FlexDoubleBedroomStrategy.PreferMorale
                ? FlexDoubleBedroomStrategy.PreferSchedule
                : FlexDoubleBedroomStrategy.PreferMorale;
            FlexScheduleManager.SetDoubleBedroomStrategy(worldId, next);
            KMonoBehaviour.PlaySound(GlobalAssets.GetSound("HUD_Click"));
            Refresh();
        }

        public static void Refresh()
        {
            if (activeScreen == null || controlBarRoot == null)
            {
                return;
            }

            int worldId = GetActiveWorldId();
            bool enabled = worldId != 255 && FlexScheduleManager.IsWorldEnabled(worldId);
            FlexDoubleBedroomStrategy strategy = FlexScheduleManager.GetDoubleBedroomStrategy(worldId);

            RefreshControlButtons(enabled, strategy);

            bool hasBionicOnWorld = HasLivingBionicOnWorld(worldId);
            SetVanillaEntriesVisibility(enabled, hasBionicOnWorld);

            if (!enabled)
            {
                SetFlexCardsActive(false);
                RestoreVanillaScreenChrome();
                return;
            }

            ApplyFlexScreenChrome();

            CollectManagedMinions(worldId, managedScratch);
            if (rosterDirty || lastBuiltWorldId != worldId || DoesCardListDiffer(managedScratch))
            {
                rosterDirty = false;
                lastBuiltWorldId = worldId;
                RebuildFlexCards(managedScratch);
            }

            SetFlexCardsActive(true);
            UpdateFlexCardsContent(worldId);
        }

        private static void RefreshControlButtons(bool enabled, FlexDoubleBedroomStrategy strategy)
        {
            if (toggleLabel != null)
            {
                toggleLabel.text = enabled ? "弹性工作制：开" : "弹性工作制：关";
                toggleLabel.color = TextLight;
            }
            if (toggleInner != null)
            {
                toggleInner.color = enabled ? BtnOnBg : BtnOffBg;
            }
            if (toggleBorder != null)
            {
                toggleBorder.color = enabled ? BtnOnBorder : BtnOffBorder;
            }
            if (toggleTooltip != null)
            {
                toggleTooltip.SetSimpleTooltip(enabled
                    ? "当前小行星已启用弹性工作制（原排班表已保留，关闭即可恢复）。\n仿生人不受接管。"
                    : "点击为当前小行星启用弹性工作制。\n原排班表不会被改动，关闭即可随时恢复。");
            }

            if (strategyLabel != null)
            {
                strategyLabel.text = strategy == FlexDoubleBedroomStrategy.PreferMorale
                    ? "双人：优先保士气"
                    : "双人：优先保排班";
                strategyLabel.color = enabled ? TextLight : TextDim;
            }
            if (strategyInner != null)
            {
                strategyInner.color = enabled
                    ? (strategy == FlexDoubleBedroomStrategy.PreferMorale ? BtnStrategyMoraleBg : BtnStrategySchedBg)
                    : BtnOffBg;
            }
            if (strategyBorder != null)
            {
                strategyBorder.color = enabled
                    ? (strategy == FlexDoubleBedroomStrategy.PreferMorale ? BtnStrategyMoraleBorder : BtnStrategySchedBorder)
                    : BtnOffBorder;
            }
            if (strategyButton != null)
            {
                strategyButton.interactable = enabled;
            }
            if (strategyTooltip != null)
            {
                strategyTooltip.SetSimpleTooltip(strategy == FlexDoubleBedroomStrategy.PreferMorale
                    ? "双人卧室策略：优先保士气。\n室友入睡且需要刷新加成时，主动拉另一方同步入睡。"
                    : "双人卧室策略：优先保排班。\n仅在不空岗且体力较低时顺手同步入睡。");
            }
        }

        private static bool HasLivingBionicOnWorld(int worldId)
        {
            if (worldId == 255 || Components.LiveMinionIdentities == null)
            {
                return false;
            }

            List<MinionIdentity> all = Components.LiveMinionIdentities.Items;
            for (int i = 0; i < all.Count; i++)
            {
                MinionIdentity mi = all[i];
                if (mi != null && mi.model == GameTags.Minions.Models.Bionic && mi.GetMyWorldId() == worldId)
                {
                    if (!mi.TryGetComponent(out KPrefabID kpid) || (!kpid.HasTag(GameTags.Dead) && !kpid.HasTag(GameTags.Dying)))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static void SetVanillaEntriesVisibility(bool flexEnabled, bool keepBionicScheduleVisible)
        {
            if (activeScreen == null || !(ScheduleEntriesField?.GetValue(activeScreen) is List<ScheduleScreenEntry> entries))
            {
                return;
            }

            for (int i = 0; i < entries.Count; i++)
            {
                ScheduleScreenEntry entry = entries[i];
                if (entry == null)
                {
                    continue;
                }

                bool visible = !flexEnabled || (keepBionicScheduleVisible && entry.schedule != null && entry.schedule.isDefaultForBionics);
                if (entry.gameObject.activeSelf != visible)
                {
                    entry.gameObject.SetActive(visible);
                }
            }
        }

        private static void ApplyFlexScreenChrome()
        {
            if (AddScheduleButtonField?.GetValue(activeScreen) is KButton addBtn)
            {
                addBtn.isInteractable = false;
                if (addBtn.gameObject.activeSelf)
                {
                    addBtn.gameObject.SetActive(false);
                }
            }

            if (BottomSpacerField?.GetValue(activeScreen) is GameObject spacer && spacer.activeSelf)
            {
                spacer.SetActive(false);
            }

            LayoutElement le = activeScreen.GetComponent<LayoutElement>();
            if (le != null)
            {
                le.preferredHeight = 604f;
            }
        }

        private static void RestoreVanillaScreenChrome()
        {
            if (activeScreen == null)
            {
                return;
            }

            if (AddScheduleButtonField?.GetValue(activeScreen) is KButton addBtn)
            {
                if (!addBtn.gameObject.activeSelf)
                {
                    addBtn.gameObject.SetActive(true);
                }
                addBtn.isInteractable = true;
            }

            int count = ScheduleManager.Instance != null ? ScheduleManager.Instance.GetSchedules().Count : 1;
            bool single = count == 1;
            LayoutElement le = activeScreen.GetComponent<LayoutElement>();
            if (le != null)
            {
                le.preferredHeight = single ? 410f : 604f;
            }

            if (BottomSpacerField?.GetValue(activeScreen) is GameObject spacer)
            {
                spacer.SetActive(single);
            }
        }

        private static void CollectManagedMinions(int worldId, List<MinionIdentity> output)
        {
            output.Clear();
            if (Components.LiveMinionIdentities == null)
            {
                return;
            }

            List<MinionIdentity> all = Components.LiveMinionIdentities.Items;
            for (int i = 0; i < all.Count; i++)
            {
                MinionIdentity mi = all[i];
                if (FlexScheduleManager.IsStandardMinion(mi) && mi.GetMyWorldId() == worldId)
                {
                    output.Add(mi);
                }
            }

            output.Sort((a, b) => string.Compare(a.GetProperName(), b.GetProperName(), System.StringComparison.Ordinal));
        }

        private static bool DoesCardListDiffer(List<MinionIdentity> minions)
        {
            if (flexCards.Count != minions.Count)
            {
                return true;
            }

            for (int i = 0; i < minions.Count; i++)
            {
                if (flexCards[i].Entry == null || flexCards[i].Minion != minions[i])
                {
                    return true;
                }
            }

            return false;
        }

        private static void DestroyFlexCards()
        {
            for (int i = 0; i < flexCards.Count; i++)
            {
                FlexNativeCard card = flexCards[i];
                if (card != null && card.Entry != null && card.Entry.gameObject != null)
                {
                    Object.Destroy(card.Entry.gameObject);
                }
            }

            flexCards.Clear();
        }

        private static void SetFlexCardsActive(bool active)
        {
            for (int i = 0; i < flexCards.Count; i++)
            {
                FlexNativeCard card = flexCards[i];
                if (card != null && card.Entry != null && card.Entry.gameObject.activeSelf != active)
                {
                    card.Entry.gameObject.SetActive(active);
                }
            }
        }

        private static void RebuildFlexCards(List<MinionIdentity> minions)
        {
            DestroyFlexCards();

            ScheduleScreenEntry prefab = ScheduleEntryPrefabField?.GetValue(activeScreen) as ScheduleScreenEntry;
            GameObject container = ScheduleEntryContainerField?.GetValue(activeScreen) as GameObject;
            if (prefab == null || container == null)
            {
                Debug.LogWarning("[Oni-Utils][FlexScheduleUI] Missing native ScheduleScreenEntry prefab or container.");
                return;
            }

            for (int i = 0; i < minions.Count; i++)
            {
                FlexNativeCard card = CreateNativeCard(prefab, container, minions[i]);
                if (card != null)
                {
                    flexCards.Add(card);
                }
            }
        }

        private static FlexNativeCard CreateNativeCard(ScheduleScreenEntry prefab, GameObject container, MinionIdentity minion)
        {
            ScheduleScreenEntry entry = Util.KInstantiateUI<ScheduleScreenEntry>(prefab.gameObject, container, force_active: true);
            entry.gameObject.name = FlexCardObjectPrefix + minion.GetProperName();

            EditableTitleBar title = EntryTitleField?.GetValue(entry) as EditableTitleBar;
            if (title != null)
            {
                title.SetTitle(minion.GetProperName());
                if (title.inputField != null)
                {
                    title.inputField.interactable = false;
                }
                if (title.editNameButton != null)
                {
                    title.editNameButton.gameObject.SetActive(false);
                }
                if (title.randomNameButton != null)
                {
                    title.randomNameButton.gameObject.SetActive(false);
                }
                // Hide leading empty checkbox/button square next to title (e.g. alarm/toggle icon slot)
                Transform titleParent = title.transform.parent;
                if (titleParent != null)
                {
                    for (int c = 0; c < titleParent.childCount; c++)
                    {
                        Transform child = titleParent.GetChild(c);
                        if (child == null || child == title.transform)
                        {
                            continue;
                        }
                        if (child.name.Contains("Alarm") || child.name.Contains("Button") || child.name.Contains("Options") || child.name.Contains("Icon"))
                        {
                            child.gameObject.SetActive(false);
                        }
                    }
                }
            }

            HideGo(EntryDuplicateScheduleBtnField?.GetValue(entry) as Component);
            HideGo(EntryDeleteScheduleBtnField?.GetValue(entry) as Component);
            HideGo(EntryOptionsBtnField?.GetValue(entry) as Component);
            HideGo(EntryAlarmBtnField?.GetValue(entry) as Component);
            HideGo(EntryAlarmField?.GetValue(entry) as Component);
            HideGo(EntryNoteLeftField?.GetValue(entry) as Component);
            HideGo(EntryNoteRightField?.GetValue(entry) as Component);

            // Hide paint buttons row cleanly
            GameObject pBath = EntryPaintBathField?.GetValue(entry) as GameObject;
            GameObject pWork = EntryPaintWorkField?.GetValue(entry) as GameObject;
            GameObject pRec = EntryPaintRecField?.GetValue(entry) as GameObject;
            GameObject pSleep = EntryPaintSleepField?.GetValue(entry) as GameObject;
            GameObject rowContainer = EntryTimetableRowContainerField?.GetValue(entry) as GameObject;
            HidePaintBarSafely(pBath, pWork, pRec, pSleep, title != null ? title.transform : null, rowContainer != null ? rowContainer.transform : null);

            // Hide redundant bottom minion list row (we embed the portrait right into the left side of the 24h bar!)
            GameObject widgetContainer = EntryMinionWidgetContainerField?.GetValue(entry) as GameObject;
            if (widgetContainer != null)
            {
                widgetContainer.SetActive(false);
            }

            // Hide leading stray icon/white button squares in the header bar while keeping title & our widgets
            Transform headerBar = title != null && title.transform.parent != null ? title.transform.parent : entry.transform;
            if (headerBar != null)
            {
                for (int c = 0; c < headerBar.childCount; c++)
                {
                    Transform child = headerBar.GetChild(c);
                    if (child == null || (title != null && child == title.transform))
                    {
                        continue;
                    }
                    if (child.name == "OniUtils_HeaderPortrait" || child.name == "OniUtils_HeaderInfo")
                    {
                        continue;
                    }
                    if (child.GetComponent<KButton>() != null
                        || child.GetComponent<Button>() != null
                        || child.GetComponent<MultiToggle>() != null
                        || child.name.Contains("Alarm")
                        || child.name.Contains("Button")
                        || child.name.Contains("Options")
                        || child.name.Contains("Icon"))
                    {
                        child.gameObject.SetActive(false);
                    }
                }
            }

            // Place native CrewPortrait directly inside the dark slate header bar (no white widget frame!)
            ScheduleMinionWidget widgetPrefab = EntryMinionWidgetPrefabField?.GetValue(entry) as ScheduleMinionWidget;
            if (headerBar != null && widgetPrefab != null)
            {
                CrewPortrait portraitPrefab = WidgetPortraitField?.GetValue(widgetPrefab) as CrewPortrait;
                if (portraitPrefab != null)
                {
                    GameObject portraitHolder = new GameObject("OniUtils_HeaderPortrait", typeof(RectTransform), typeof(LayoutElement));
                    portraitHolder.transform.SetParent(headerBar, false);
                    LayoutElement pLe = portraitHolder.GetComponent<LayoutElement>();
                    HorizontalLayoutGroup headerHlg = headerBar.GetComponent<HorizontalLayoutGroup>();
                    if (headerHlg != null)
                    {
                        headerHlg.spacing = Mathf.Max(headerHlg.spacing, 8f);
                        headerHlg.padding = new RectOffset(
                            Mathf.Max(headerHlg.padding.left, 8),
                            headerHlg.padding.right,
                            headerHlg.padding.top,
                            headerHlg.padding.bottom);
                        pLe.ignoreLayout = false;
                        pLe.preferredWidth = 44f;
                        pLe.minWidth = 44f;
                        pLe.preferredHeight = 32f;
                        pLe.flexibleWidth = 0f;
                        int targetIdx = title != null ? Mathf.Max(0, title.transform.GetSiblingIndex()) : 1;
                        portraitHolder.transform.SetSiblingIndex(targetIdx);
                    }
                    else
                    {
                        pLe.ignoreLayout = true;
                        RectTransform holderRt = portraitHolder.GetComponent<RectTransform>();
                        holderRt.anchorMin = new Vector2(0f, 0.5f);
                        holderRt.anchorMax = new Vector2(0f, 0.5f);
                        holderRt.pivot = new Vector2(0f, 0.5f);
                        holderRt.anchoredPosition = new Vector2(42f, 0f);
                        holderRt.sizeDelta = new Vector2(28f, 28f);
                        if (title != null && title.transform is RectTransform titleRt)
                        {
                            titleRt.anchoredPosition += new Vector2(34f, 0f);
                        }
                    }

                    CrewPortrait portrait = Util.KInstantiateUI<CrewPortrait>(portraitPrefab.gameObject, portraitHolder, force_active: true);
                    RectTransform prt = portrait.GetComponent<RectTransform>();
                    if (prt != null)
                    {
                        prt.anchorMin = new Vector2(0.5f, 0.5f);
                        prt.anchorMax = new Vector2(0.5f, 0.5f);
                        prt.pivot = new Vector2(0.5f, 0.5f);
                        prt.anchoredPosition = Vector2.zero;
                        prt.sizeDelta = new Vector2(28f, 28f);
                    }
                    // Disable any solid background image inside the portrait wrapper if present
                    Image pBg = portrait.GetComponent<Image>();
                    if (pBg != null)
                    {
                        pBg.enabled = false;
                    }
                    portrait.SetIdentityObject(minion);
                }
            }

            // Add compact stats + reason text directly inside the dark slate title bar (right-aligned)
            TextMeshProUGUI headerInfo = null;
            if (headerBar != null)
            {
                GameObject infoGo = new GameObject("OniUtils_HeaderInfo", typeof(RectTransform), typeof(TextMeshProUGUI), typeof(LayoutElement));
                infoGo.transform.SetParent(headerBar, false);
                infoGo.GetComponent<LayoutElement>().ignoreLayout = true;
                RectTransform infoRt = infoGo.GetComponent<RectTransform>();
                infoRt.anchorMin = new Vector2(0.32f, 0f);
                infoRt.anchorMax = new Vector2(1f, 1f);
                infoRt.offsetMin = new Vector2(0f, 0f);
                infoRt.offsetMax = new Vector2(-12f, 0f);

                headerInfo = infoGo.GetComponent<TextMeshProUGUI>();
                if (fontHint != null)
                {
                    headerInfo.font = fontHint;
                }
                headerInfo.fontSize = 12f;
                headerInfo.alignment = TextAlignmentOptions.Right;
                headerInfo.textWrappingMode = TextWrappingModes.NoWrap;
                headerInfo.overflowMode = TextOverflowModes.Ellipsis;
                headerInfo.color = TextLight;
                headerInfo.raycastTarget = false;
            }

            // Tighten card vertical layout padding/spacing for a sleek compact native row
            VerticalLayoutGroup entryVlg = entry.GetComponent<VerticalLayoutGroup>();
            if (entryVlg != null)
            {
                entryVlg.spacing = 0f;
                entryVlg.padding = new RectOffset(entryVlg.padding.left, entryVlg.padding.right, 2, 2);
            }
            LayoutElement entryLe = entry.GetComponent<LayoutElement>();
            if (entryLe != null)
            {
                entryLe.preferredHeight = -1f;
                entryLe.minHeight = 0f;
            }

            FlexNativeCard card = new FlexNativeCard
            {
                Minion = minion,
                Entry = entry,
                Title = title,
                HeaderInfoText = headerInfo,
                Positioner = EntryTimeOfDayPositionerField?.GetValue(entry) as TimeOfDayPositioner
            };

            // Build 1 native 24-hour timetable row with 24 native ScheduleBlockButtons (all 24 fully uncovered)
            GameObject rowPrefab = EntryTimetableRowPrefabField?.GetValue(entry) as GameObject;
            ScheduleBlockButton blockPrefab = EntryBlockButtonPrefabField?.GetValue(entry) as ScheduleBlockButton;
            if (rowPrefab != null && rowContainer != null && blockPrefab != null)
            {
                GameObject row = Util.KInstantiateUI(rowPrefab, rowContainer, force_active: true);
                card.TimetableRow = row;

                HierarchyReferences hr = row.GetComponent<HierarchyReferences>();
                if (hr != null)
                {
                    GameObject blockContainer = hr.GetReference<RectTransform>("BlockContainer").gameObject;
                    for (int hour = 0; hour < 24; hour++)
                    {
                        ScheduleBlockButton btn = Util.KInstantiateUI<ScheduleBlockButton>(blockPrefab.gameObject, blockContainer, force_active: true);
                        btn.Setup(hour);
                        card.BlockButtons[hour] = btn;
                        card.BlockImages[hour] = BlockImageField?.GetValue(btn) as Image;
                        card.BlockTooltips[hour] = BlockToolTipField?.GetValue(btn) as ToolTip;
                    }

                    ScheduleBlockPainter painter = hr.GetReference<ScheduleBlockPainter>("BlockPainter");
                    if (painter != null)
                    {
                        painter.enabled = false;
                    }

                    HideRefButton(hr, "DuplicateButton");
                    HideRefButton(hr, "DeleteButton");
                    HideRefButton(hr, "RotateLeftButton");
                    HideRefButton(hr, "RotateRightButton");
                    HideRefButton(hr, "ShiftUpButton");
                    HideRefButton(hr, "ShiftDownButton");
                }

                if (card.Positioner != null)
                {
                    card.Positioner.SetTargetTimetable(row);
                }
            }

            return card;
        }

        private static void HidePaintBarSafely(
            GameObject bath,
            GameObject work,
            GameObject rec,
            GameObject sleep,
            Transform titleTransform,
            Transform rowContainerTransform)
        {
            if (bath != null && work != null && rec != null && sleep != null)
            {
                Transform sharedParent = work.transform.parent;
                if (sharedParent != null
                    && bath.transform.parent == sharedParent
                    && rec.transform.parent == sharedParent
                    && sleep.transform.parent == sharedParent
                    && (titleTransform == null || !titleTransform.IsChildOf(sharedParent))
                    && (rowContainerTransform == null || !rowContainerTransform.IsChildOf(sharedParent)))
                {
                    sharedParent.gameObject.SetActive(false);
                    return;
                }
            }

            if (bath != null) bath.SetActive(false);
            if (work != null) work.SetActive(false);
            if (rec != null) rec.SetActive(false);
            if (sleep != null) sleep.SetActive(false);
        }

        private static void HideRefButton(HierarchyReferences hr, string refName)
        {
            KButton btn = hr.GetReference<KButton>(refName);
            if (btn != null && btn.gameObject != null)
            {
                btn.gameObject.SetActive(false);
            }
        }

        private static void HideGo(Component comp)
        {
            if (comp != null && comp.gameObject != null)
            {
                comp.gameObject.SetActive(false);
            }
        }

        private static void UpdateFlexCardsContent(int worldId)
        {
            if (Db.Get() == null)
            {
                return;
            }

            int currentCycle = GameClock.Instance != null ? GameClock.Instance.GetCycle() : 0;
            int currentHour = ScheduleManager.GetCurrentHour();
            Dictionary<MinionIdentity, MinionIdentity> pairs = FlexScheduleManager.GetDoubleBedroomPairsSnapshot(worldId);

            for (int i = 0; i < flexCards.Count; i++)
            {
                FlexNativeCard card = flexCards[i];
                MinionIdentity mi = card.Minion;
                if (card.Entry == null || mi == null || mi.gameObject == null)
                {
                    continue;
                }

                FlexDupeScheduleComponent comp = mi.GetComponent<FlexDupeScheduleComponent>();
                comp?.EnsureHourSlots();

                FlexRoleId role = FlexScheduleManager.ClassifyPrimaryRole(mi);
                string roleName = FlexScheduleManager.GetRoleDisplayName(role);
                string roommateText = pairs.TryGetValue(mi, out MinionIdentity partner) && partner != null
                    ? $" · 室友: {partner.GetProperName()}"
                    : string.Empty;

                if (card.Title != null)
                {
                    card.Title.SetTitle($"{mi.GetProperName()}  [{roleName}]");
                }

                AmountInstance stamina = Db.Get().Amounts.Stamina.Lookup(mi.gameObject);
                AmountInstance calories = Db.Get().Amounts.Calories.Lookup(mi.gameObject);
                AmountInstance bladder = Db.Get().Amounts.Bladder.Lookup(mi.gameObject);
                AmountInstance stress = Db.Get().Amounts.Stress.Lookup(mi.gameObject);

                int staPct = stamina != null && stamina.GetMax() > 0f ? Mathf.RoundToInt(stamina.value / stamina.GetMax() * 100f) : 100;
                float calK = calories != null ? calories.value / 1000f : 4000f;
                int blaPct = bladder != null && bladder.GetMax() > 0f ? Mathf.RoundToInt(bladder.value / bladder.GetMax() * 100f) : 0;
                int strPct = stress != null && stress.GetMax() > 0f ? Mathf.RoundToInt(stress.value / stress.GetMax() * 100f) : 0;
                string reason = comp != null && comp.hasEvaluated ? comp.lastReason : "等待整点";

                if (card.HeaderInfoText != null)
                {
                    card.HeaderInfoText.text = $"体{staPct}%  食{calK:0}千卡  压{strPct}%  膀{blaPct}%{roommateText}  ·  {reason}";
                }

                if (card.Positioner != null && card.TimetableRow != null)
                {
                    card.Positioner.SetTargetTimetable(card.TimetableRow);
                }

                for (int hour = 0; hour < 24; hour++)
                {
                    Image img = card.BlockImages[hour];
                    ToolTip tip = card.BlockTooltips[hour];
                    if (img == null && tip == null)
                    {
                        continue;
                    }

                    string gid = comp != null && comp.hourGroupIds != null && hour < comp.hourGroupIds.Count ? comp.hourGroupIds[hour] : null;
                    int recCycle = comp != null && comp.hourCycles != null && hour < comp.hourCycles.Count ? comp.hourCycles[hour] : -1;
                    string hReason = comp != null && comp.hourReasons != null && hour < comp.hourReasons.Count ? comp.hourReasons[hour] : null;

                    if (string.IsNullOrEmpty(gid) && comp != null && comp.hasEvaluated && hour == currentHour)
                    {
                        gid = comp.currentGroupId;
                        recCycle = currentCycle;
                        hReason = comp.lastReason;
                    }

                    if (!string.IsNullOrEmpty(gid))
                    {
                        ScheduleGroup grp = Db.Get().ScheduleGroups.Get(gid);
                        Color col = grp != null ? grp.uiColor : Color.gray;
                        bool isToday = recCycle == currentCycle;
                        if (!isToday)
                        {
                            col.a = 0.42f;
                        }

                        if (img != null)
                        {
                            img.color = col;
                        }

                        if (tip != null)
                        {
                            string gName = grp != null ? grp.Name : gid;
                            string text = isToday
                                ? (string.IsNullOrEmpty(hReason) ? $"{hour:00}:00  {gName}" : $"{hour:00}:00  {gName}\n{hReason}")
                                : $"{hour:00}:00  昨日：{gName}";
                            tip.SetSimpleTooltip(text);
                        }
                    }
                    else
                    {
                        if (img != null)
                        {
                            img.color = UnrecordedBlockColor;
                        }

                        if (tip != null)
                        {
                            tip.SetSimpleTooltip($"{hour:00}:00  待决策");
                        }
                    }
                }
            }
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
            out ToolTip tooltip,
            out Button button)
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
            borderImg.color = BtnOffBorder;

            GameObject innerGo = new GameObject("Inner", typeof(RectTransform), typeof(Image));
            innerGo.transform.SetParent(btnGo.transform, false);
            RectTransform innerRt = innerGo.GetComponent<RectTransform>();
            innerRt.anchorMin = Vector2.zero;
            innerRt.anchorMax = Vector2.one;
            innerRt.offsetMin = new Vector2(1.5f, 1.5f);
            innerRt.offsetMax = new Vector2(-1.5f, -1.5f);
            innerImg = innerGo.GetComponent<Image>();
            innerImg.color = BtnOffBg;
            innerImg.raycastTarget = false;

            GameObject textGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            textGo.transform.SetParent(btnGo.transform, false);
            RectTransform textRt = textGo.GetComponent<RectTransform>();
            textRt.anchorMin = Vector2.zero;
            textRt.anchorMax = Vector2.one;
            textRt.offsetMin = new Vector2(3f, 0f);
            textRt.offsetMax = new Vector2(-3f, 0f);

            label = textGo.GetComponent<TextMeshProUGUI>();
            if (fontHint != null)
            {
                label.font = fontHint;
            }
            label.fontSize = 11.5f;
            label.alignment = TextAlignmentOptions.Center;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Ellipsis;
            label.color = TextLight;
            label.text = text;
            label.raycastTarget = false;

            button = btnGo.GetComponent<Button>();
            button.targetGraphic = borderImg;
            button.transition = Selectable.Transition.None;
            button.onClick.AddListener(() => onClick?.Invoke());

            tooltip = btnGo.GetComponent<ToolTip>();
            tooltip.refreshWhileHovering = true;
        }

        internal static bool IsActiveWorldFlexLocked()
        {
            int worldId = GetActiveWorldId();
            return worldId != 255 && FlexScheduleManager.IsWorldEnabled(worldId);
        }

        internal static bool ShouldBlockScheduleEdit(Schedule schedule)
        {
            if (IsActiveWorldFlexLocked())
            {
                return true;
            }

            if (schedule == null || !FlexScheduleManager.HasAnyEnabledWorld())
            {
                return false;
            }

            List<Ref<Schedulable>> assigned = schedule.GetAssigned();
            for (int i = 0; i < assigned.Count; i++)
            {
                Schedulable s = assigned[i].Get();
                if (s != null && FlexScheduleManager.IsMinionManaged(s))
                {
                    return true;
                }
            }

            return false;
        }

        internal static Schedule GetEntrySchedule(ScheduleScreenEntry entry)
        {
            return entry != null ? entry.schedule : null;
        }
    }

    [HarmonyPatch(typeof(ScheduleScreen), "OnSpawn")]
    public static class ScheduleScreen_OnSpawn_FlexScheduleUI_Patch
    {
        private sealed class Ticker : MonoBehaviour
        {
            private void Update()
            {
                FlexScheduleUI.TickLiveRefresh(Time.unscaledDeltaTime);
            }
        }

        public static void Postfix(ScheduleScreen __instance)
        {
            if (__instance != null)
            {
                FlexScheduleUI.Attach(__instance);
                __instance.gameObject.AddOrGet<Ticker>();
            }
        }
    }

    [HarmonyPatch(typeof(ScheduleScreen), "OnShow")]
    public static class ScheduleScreen_OnShow_FlexScheduleUI_Patch
    {
        public static void Postfix(bool show)
        {
            if (show)
            {
                FlexScheduleUI.NotifyRosterOrSchedulesChanged();
            }
        }
    }

    [HarmonyPatch(typeof(ScheduleScreen), "OnCleanUp")]
    public static class ScheduleScreen_OnCleanUp_FlexScheduleUI_Patch
    {
        public static void Prefix(ScheduleScreen __instance)
        {
            FlexScheduleUI.Detach(__instance);
        }
    }

    [HarmonyPatch(typeof(ScheduleScreen), "RefreshWidgetWorldData")]
    public static class ScheduleScreen_RefreshWidgetWorldData_FlexScheduleUI_Patch
    {
        public static void Postfix()
        {
            FlexScheduleUI.NotifyRosterOrSchedulesChanged();
        }
    }

    [HarmonyPatch(typeof(ScheduleScreen), "OnSchedulesChanged")]
    public static class ScheduleScreen_OnSchedulesChanged_FlexScheduleUI_Patch
    {
        public static void Postfix()
        {
            FlexScheduleUI.NotifyRosterOrSchedulesChanged();
        }
    }

    [HarmonyPatch(typeof(ScheduleScreen), "OnAddScheduleClick")]
    public static class ScheduleScreen_OnAddScheduleClick_FlexScheduleLock_Patch
    {
        public static bool Prefix()
        {
            if (FlexScheduleUI.IsActiveWorldFlexLocked())
            {
                KMonoBehaviour.PlaySound(GlobalAssets.GetSound("Negative"));
                return false;
            }

            return true;
        }
    }

    [HarmonyPatch(typeof(ScheduleBlockPainter), "PaintBlocksBelow")]
    public static class ScheduleBlockPainter_PaintBlocksBelow_FlexScheduleLock_Patch
    {
        public static bool Prefix()
        {
            return !FlexScheduleUI.IsActiveWorldFlexLocked();
        }
    }

    [HarmonyPatch(typeof(ScheduleMinionWidget), nameof(ScheduleMinionWidget.ChangeAssignment))]
    public static class ScheduleMinionWidget_ChangeAssignment_FlexScheduleLock_Patch
    {
        public static bool Prefix(Schedulable schedulable)
        {
            if (FlexScheduleUI.IsActiveWorldFlexLocked() || FlexScheduleManager.IsMinionManaged(schedulable))
            {
                KMonoBehaviour.PlaySound(GlobalAssets.GetSound("Negative"));
                return false;
            }

            return true;
        }
    }

    [HarmonyPatch(typeof(ScheduleScreenEntry), "DuplicateSchedule")]
    public static class ScheduleScreenEntry_DuplicateSchedule_FlexScheduleLock_Patch
    {
        public static bool Prefix(ScheduleScreenEntry __instance)
        {
            if (FlexScheduleUI.ShouldBlockScheduleEdit(FlexScheduleUI.GetEntrySchedule(__instance)))
            {
                KMonoBehaviour.PlaySound(GlobalAssets.GetSound("Negative"));
                return false;
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(ScheduleScreenEntry), "DeleteSchedule")]
    public static class ScheduleScreenEntry_DeleteSchedule_FlexScheduleLock_Patch
    {
        public static bool Prefix(ScheduleScreenEntry __instance)
        {
            if (FlexScheduleUI.ShouldBlockScheduleEdit(FlexScheduleUI.GetEntrySchedule(__instance)))
            {
                KMonoBehaviour.PlaySound(GlobalAssets.GetSound("Negative"));
                return false;
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(ScheduleScreenEntry), "DuplicateTimetableRow")]
    public static class ScheduleScreenEntry_DuplicateTimetableRow_FlexScheduleLock_Patch
    {
        public static bool Prefix(ScheduleScreenEntry __instance)
        {
            if (FlexScheduleUI.ShouldBlockScheduleEdit(FlexScheduleUI.GetEntrySchedule(__instance)))
            {
                KMonoBehaviour.PlaySound(GlobalAssets.GetSound("Negative"));
                return false;
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(ScheduleScreenEntry), "RemoveTimetableRow")]
    public static class ScheduleScreenEntry_RemoveTimetableRow_FlexScheduleLock_Patch
    {
        public static bool Prefix(ScheduleScreenEntry __instance)
        {
            if (FlexScheduleUI.ShouldBlockScheduleEdit(FlexScheduleUI.GetEntrySchedule(__instance)))
            {
                KMonoBehaviour.PlaySound(GlobalAssets.GetSound("Negative"));
                return false;
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(ScheduleScreenEntry), "OnResetClicked")]
    public static class ScheduleScreenEntry_OnResetClicked_FlexScheduleLock_Patch
    {
        public static bool Prefix(ScheduleScreenEntry __instance)
        {
            if (FlexScheduleUI.ShouldBlockScheduleEdit(FlexScheduleUI.GetEntrySchedule(__instance)))
            {
                KMonoBehaviour.PlaySound(GlobalAssets.GetSound("Negative"));
                return false;
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(ScheduleScreenEntry), "OnDeleteClicked")]
    public static class ScheduleScreenEntry_OnDeleteClicked_FlexScheduleLock_Patch
    {
        public static bool Prefix(ScheduleScreenEntry __instance)
        {
            if (FlexScheduleUI.ShouldBlockScheduleEdit(FlexScheduleUI.GetEntrySchedule(__instance)))
            {
                KMonoBehaviour.PlaySound(GlobalAssets.GetSound("Negative"));
                return false;
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(ScheduleScreenEntry), "OnNameChanged")]
    public static class ScheduleScreenEntry_OnNameChanged_FlexScheduleLock_Patch
    {
        public static bool Prefix(ScheduleScreenEntry __instance)
        {
            return !FlexScheduleUI.ShouldBlockScheduleEdit(FlexScheduleUI.GetEntrySchedule(__instance));
        }
    }
}
