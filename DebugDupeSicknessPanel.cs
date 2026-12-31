using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Klei.AI;
using STRINGS;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace OniUtils
{
    /// <summary>
    /// Debug-mode-only docked UI shown when selecting a living Duplicant
    /// while native debug mode (DebugHandler.enabled) is active.
    /// Allows instantaneously infecting/curing any registered sickness, advancing active
    /// sickness progress by +1 cycle, or curing all active sicknesses at once.
    /// </summary>
    public static class DebugDupeSicknessPanel
    {
        private const float PanelWidth = 316f;
        private const float FrameInset = 2f;
        private const float HeaderHeight = 36f;
        private const float ContentMarginX = 8f;
        private const float ActionRowHeight = 26f;
        private const float ScrollPad = 4f;
        private const int GridCols = 2;
        private const float CellHeight = 46f;
        private const float CellGap = 4f;
        private const int MaxVisibleRows = 5;
        private const float SecondsPerCycle = 600f;
        private const float AdvanceStepCycles = 0.25f;

        // Same plum/charcoal palette as DebugPlotPlantPanel & WireRebuildPanel
        private static readonly Color FrameBorderColor = new Color(0.27f, 0.21f, 0.26f, 0.98f);
        private static readonly Color BodyBgColor = new Color(0.13f, 0.125f, 0.157f, 0.96f);
        private static readonly Color HeaderBgColor = new Color(0.369f, 0.220f, 0.314f, 1f);
        private static readonly Color HeaderDividerColor = new Color(0.478f, 0.306f, 0.412f, 1f);
        private static readonly Color ScrollBgColor = new Color(0.094f, 0.090f, 0.118f, 1f);
        private static readonly Color ScrollBorderColor = new Color(0.235f, 0.204f, 0.259f, 1f);
        private static readonly Color BtnDefaultBg = new Color(0.24f, 0.20f, 0.25f, 1f);
        private static readonly Color BtnDefaultBorder = new Color(0.36f, 0.31f, 0.38f, 1f);
        private static readonly Color BtnInfectedBg = new Color(0.46f, 0.20f, 0.24f, 1f);
        private static readonly Color BtnInfectedBorder = new Color(0.86f, 0.42f, 0.46f, 1f);
        private static readonly Color BtnAdvanceBg = new Color(0.24f, 0.33f, 0.44f, 1f);
        private static readonly Color BtnAdvanceBorder = new Color(0.50f, 0.72f, 0.92f, 1f);
        private static readonly Color BtnCureAllBg = new Color(0.184f, 0.388f, 0.333f, 1f);
        private static readonly Color BtnCureAllBorder = new Color(0.48f, 0.84f, 0.74f, 1f);
        private static readonly Color BtnBladderBg = new Color(0.46f, 0.36f, 0.16f, 1f);
        private static readonly Color BtnBladderBorder = new Color(0.88f, 0.72f, 0.34f, 1f);
        private static readonly Color BtnCaloriesBg = new Color(0.48f, 0.27f, 0.17f, 1f);
        private static readonly Color BtnCaloriesBorder = new Color(0.90f, 0.56f, 0.34f, 1f);
        private static readonly Color BtnMutedBg = new Color(0.18f, 0.17f, 0.21f, 0.85f);
        private static readonly Color BtnMutedBorder = new Color(0.26f, 0.24f, 0.29f, 0.85f);
        private static readonly Color TextMainColor = new Color(0.93f, 0.91f, 0.95f, 1f);
        private static readonly Color TextMutedColor = new Color(0.66f, 0.63f, 0.70f, 1f);
        private static readonly Color TextInfectedBadgeColor = new Color(1.0f, 0.82f, 0.62f, 1f);
        private static readonly Color CloseBtnColor = new Color(0.212f, 0.129f, 0.180f, 1f);

        private sealed class SicknessEntry
        {
            public Sickness Sickness;
            public string DisplayName;
            public int SortPriority;
        }

        private sealed class SicknessChipRefs
        {
            public SicknessEntry Entry;
            public GameObject Root;
            public RectTransform RootRt;
            public Image BorderImg;
            public Image InnerImg;
            public TextMeshProUGUI NameText;
            public TextMeshProUGUI SubText;
            public Button Btn;
        }

        private sealed class ActionButtonRefs
        {
            public Image BorderImg;
            public Image InnerImg;
            public TextMeshProUGUI Label;
            public Button Btn;
        }

        private static readonly FieldInfo SicknessInstanceSmiField =
            AccessTools.Field(typeof(SicknessInstance), "smi");

        private static readonly FieldInfo SicknessInstanceComponentDataField =
            AccessTools.Field(typeof(SicknessInstance.StatesInstance), "componentData");

        private static GameObject root;
        private static RectTransform rootRt;
        private static Canvas overlayCanvas;
        private static TMP_FontAsset cachedFont;

        private static TextMeshProUGUI titleText;
        private static TextMeshProUGUI statusText;
        private static ActionButtonRefs advanceBtn;
        private static ActionButtonRefs cureAllBtn;
        private static ActionButtonRefs bladder99Btn;
        private static ActionButtonRefs calories200Btn;
        private static RectTransform scrollOuterRt;
        private static RectTransform gridContentRt;
        private static readonly List<SicknessChipRefs> chips = new List<SicknessChipRefs>();
        private static readonly List<SicknessEntry> entries = new List<SicknessEntry>();

        private static MinionIdentity activeDupe;
        private static bool userHasDragged;
        private static bool pointerInside;

        public static void SetFontHint(TMP_FontAsset font)
        {
            if (font != null)
            {
                cachedFont = font;
            }
        }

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
            advanceBtn = null;
            cureAllBtn = null;
            bladder99Btn = null;
            calories200Btn = null;
            scrollOuterRt = null;
            gridContentRt = null;
            chips.Clear();
            entries.Clear();
            activeDupe = null;
            pointerInside = false;
            userHasDragged = false;
        }

        public static void Hide()
        {
            activeDupe = null;
            pointerInside = false;
            if (root != null)
            {
                root.SetActive(false);
            }
        }

        public static bool IsSupportedDuplicant(GameObject go, out MinionIdentity identity)
        {
            identity = null;
            if (go == null)
            {
                return false;
            }

            if (!go.TryGetComponent(out identity) || identity == null)
            {
                return false;
            }

            if (go.TryGetComponent(out KPrefabID kpid) && kpid != null && kpid.HasTag(GameTags.Dead))
            {
                identity = null;
                return false;
            }

            if (go.GetSicknesses() == null)
            {
                identity = null;
                return false;
            }

            return true;
        }

        public static void RefreshSelection()
        {
            GameObject selectedGo = SelectTool.Instance != null && SelectTool.Instance.selected != null
                ? SelectTool.Instance.selected.gameObject
                : null;
            RefreshSelection(selectedGo);
        }

        public static void RefreshSelection(GameObject targetGo)
        {
            if (!DebugHandler.enabled)
            {
                Hide();
                return;
            }

            if (DetailsScreen.Instance == null || !DetailsScreen.Instance.gameObject.activeInHierarchy)
            {
                Hide();
                return;
            }

            if (!IsSupportedDuplicant(targetGo, out MinionIdentity identity))
            {
                Hide();
                return;
            }

            activeDupe = identity;
            EnsureCreated();
            if (root == null)
            {
                return;
            }

            RebuildSicknessEntries();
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

        private static int GetSortPriority(string sicknessId)
        {
            switch (sicknessId)
            {
                case SlimeSickness.ID: return 0;
                case FoodSickness.ID: return 1;
                case ZombieSickness.ID: return 2;
                case Allergies.ID: return 3;
                case Sunburn.ID: return 4;
                case RadiationSickness.ID: return 5;
                default: return 100;
            }
        }

        private static string GetCleanSicknessName(Sickness sickness)
        {
            if (sickness == null)
            {
                return string.Empty;
            }

            string raw = sickness.Name;
            string clean = !string.IsNullOrEmpty(raw) ? UI.StripLinkFormatting(raw) : string.Empty;
            return string.IsNullOrWhiteSpace(clean) ? sickness.Id : clean;
        }

        private static void RebuildSicknessEntries()
        {
            entries.Clear();
            Database.Sicknesses dbSicknesses = Db.Get()?.Sicknesses;
            if (dbSicknesses == null || dbSicknesses.resources == null)
            {
                return;
            }

            for (int i = 0; i < dbSicknesses.resources.Count; i++)
            {
                Sickness sickness = dbSicknesses.resources[i];
                if (sickness == null)
                {
                    continue;
                }

                entries.Add(new SicknessEntry
                {
                    Sickness = sickness,
                    DisplayName = GetCleanSicknessName(sickness),
                    SortPriority = GetSortPriority(sickness.Id)
                });
            }

            entries.Sort((a, b) =>
            {
                int pCmp = a.SortPriority.CompareTo(b.SortPriority);
                if (pCmp != 0)
                {
                    return pCmp;
                }
                return string.Compare(a.DisplayName, b.DisplayName, StringComparison.Ordinal);
            });
        }

        private static void ToggleSickness(MinionIdentity dupe, Sickness sickness)
        {
            if (!DebugHandler.enabled || dupe == null || sickness == null)
            {
                return;
            }

            if (dupe.TryGetComponent(out KPrefabID kpid) && kpid != null && kpid.HasTag(GameTags.Dead))
            {
                Hide();
                return;
            }

            Sicknesses sicknesses = dupe.gameObject.GetSicknesses();
            if (sicknesses == null)
            {
                return;
            }

            SicknessInstance existing = sicknesses.Get(sickness.Id);
            if (existing != null)
            {
                existing.Cure();
            }
            else
            {
                if (!string.IsNullOrEmpty(sickness.recoveryEffect))
                {
                    Effects effects = dupe.gameObject.GetComponent<Effects>();
                    if (effects != null && effects.HasEffect(sickness.recoveryEffect))
                    {
                        effects.Remove(sickness.recoveryEffect);
                    }
                }

                sicknesses.Infect(new SicknessExposureInfo(sickness.Id, "调试"));
                RefreshProgressiveComponents(sicknesses.Get(sickness.Id));
            }

            PlayClickSound();
            UpdateHeaderAndButtons();
            UpdateChipHighlights();
        }

        private static void AdvanceActiveSicknesses(MinionIdentity dupe, float deltaSeconds)
        {
            if (!DebugHandler.enabled || dupe == null)
            {
                return;
            }

            Sicknesses sicknesses = dupe.gameObject.GetSicknesses();
            if (sicknesses == null || sicknesses.Count == 0)
            {
                return;
            }

            List<SicknessInstance> snapshot = new List<SicknessInstance>(sicknesses.ModifierList);
            for (int i = 0; i < snapshot.Count; i++)
            {
                SicknessInstance inst = snapshot[i];
                if (inst == null)
                {
                    continue;
                }

                if (inst.modifier != null && inst.modifier.Id == ZombieSickness.ID)
                {
                    ZombieSicknessEnhanced.AdvanceElapsedSeconds(dupe.gameObject, deltaSeconds);
                    if (dupe == null || dupe.gameObject == null || ZombieSicknessEnhanced.HasTransformed(dupe.gameObject))
                    {
                        PlayClickSound();
                        Hide();
                        return;
                    }
                    continue;
                }

                float duration = inst.modifier != null && inst.modifier.SicknessDuration > 0f
                    ? inst.modifier.SicknessDuration
                    : SecondsPerCycle;
                float nextPct = inst.GetPercentCured() + deltaSeconds / duration;
                if (nextPct >= 1f)
                {
                    inst.Cure();
                }
                else
                {
                    inst.SetPercentCured(nextPct);
                    RefreshProgressiveComponents(inst);
                }
            }

            PlayClickSound();
            UpdateHeaderAndButtons();
            UpdateChipHighlights();
        }

        private static void CureAllSicknesses(MinionIdentity dupe)
        {
            if (!DebugHandler.enabled || dupe == null)
            {
                return;
            }

            Sicknesses sicknesses = dupe.gameObject.GetSicknesses();
            if (sicknesses == null || sicknesses.Count == 0)
            {
                return;
            }

            List<SicknessInstance> snapshot = new List<SicknessInstance>(sicknesses.ModifierList);
            for (int i = 0; i < snapshot.Count; i++)
            {
                snapshot[i]?.Cure();
            }

            PlayClickSound();
            UpdateHeaderAndButtons();
            UpdateChipHighlights();
        }

        private static void SetBladderTo99(MinionIdentity dupe)
        {
            if (!DebugHandler.enabled || dupe == null)
            {
                return;
            }

            if (dupe.TryGetComponent(out KPrefabID kpid) && kpid != null && kpid.HasTag(GameTags.Dead))
            {
                Hide();
                return;
            }

            AmountInstance bladder = Db.Get()?.Amounts?.Bladder?.Lookup(dupe.gameObject);
            if (bladder == null)
            {
                return;
            }

            float maxVal = bladder.GetMax();
            if (maxVal > 0f)
            {
                bladder.SetValue(maxVal * 0.99f);
            }

            PlayClickSound();
            UpdateHeaderAndButtons();
        }

        private const float DebugCaloriesTarget = 200_000f; // 200 kcal (ONI stores small calories)

        private static void SetCaloriesTo200(MinionIdentity dupe)
        {
            if (!DebugHandler.enabled || dupe == null)
            {
                return;
            }

            if (dupe.TryGetComponent(out KPrefabID kpid) && kpid != null && kpid.HasTag(GameTags.Dead))
            {
                Hide();
                return;
            }

            AmountInstance calories = Db.Get()?.Amounts?.Calories?.Lookup(dupe.gameObject);
            if (calories == null || calories.GetMax() <= 0f)
            {
                return;
            }

            calories.SetValue(Mathf.Clamp(DebugCaloriesTarget, 0f, calories.GetMax()));

            PlayClickSound();
            UpdateHeaderAndButtons();
        }

        private static void RefreshProgressiveComponents(SicknessInstance inst)
        {
            if (inst == null || SicknessInstanceSmiField == null || SicknessInstanceComponentDataField == null)
            {
                return;
            }

            if (!(SicknessInstanceSmiField.GetValue(inst) is SicknessInstance.StatesInstance smi))
            {
                return;
            }

            if (!(SicknessInstanceComponentDataField.GetValue(smi) is object[] componentData))
            {
                return;
            }

            for (int i = 0; i < componentData.Length; i++)
            {
                if (componentData[i] is SlimeLungProgressiveComponent.StatesInstance progSmi)
                {
                    progSmi.RefreshEffects();
                }
                else if (componentData[i] is ZombieSicknessProgressiveComponent.StatesInstance zombieSmi)
                {
                    zombieSmi.RefreshEffects(0f);
                }
            }
        }

        private static string FormatRemainingCycles(SicknessInstance inst)
        {
            if (inst == null)
            {
                return string.Empty;
            }

            if (inst.modifier != null && inst.modifier.Id == ZombieSickness.ID && activeDupe != null)
            {
                float remTransformCycles = ZombieSicknessEnhanced.GetRemainingTransformSeconds(activeDupe.gameObject) / SecondsPerCycle;
                return $"尸变剩 {remTransformCycles:0.##}周期";
            }

            float remainingSec = Mathf.Max(0f, inst.GetInfectedTimeRemaining());
            float remainingCycles = remainingSec / SecondsPerCycle;
            return $"{remainingCycles:0.##}周期";
        }

        private static void UpdateHeaderAndButtons()
        {
            if (activeDupe == null)
            {
                return;
            }

            if (titleText != null)
            {
                titleText.text = $"调试疾病 · {activeDupe.GetProperName()}";
            }

            Sicknesses sicknesses = activeDupe.gameObject.GetSicknesses();
            bool hasAny = sicknesses != null && sicknesses.Count > 0;

            if (statusText != null)
            {
                if (!hasAny)
                {
                    statusText.text = "当前：健康";
                }
                else
                {
                    List<string> parts = new List<string>(sicknesses.Count);
                    for (int i = 0; i < sicknesses.ModifierList.Count; i++)
                    {
                        SicknessInstance inst = sicknesses.ModifierList[i];
                        if (inst?.modifier == null)
                        {
                            continue;
                        }
                        parts.Add($"{GetCleanSicknessName(inst.modifier)} ({FormatRemainingCycles(inst)})");
                    }
                    statusText.text = parts.Count > 0 ? $"当前：{string.Join("，", parts)}" : "当前：健康";
                }
            }

            SetActionButtonState(advanceBtn, hasAny, BtnAdvanceBg, BtnAdvanceBorder, TextMainColor);
            SetActionButtonState(cureAllBtn, hasAny, BtnCureAllBg, BtnCureAllBorder, TextMainColor);

            if (bladder99Btn != null)
            {
                AmountInstance bladder = Db.Get()?.Amounts?.Bladder?.Lookup(activeDupe.gameObject);
                bool hasBladder = bladder != null && bladder.GetMax() > 0f;
                if (hasBladder)
                {
                    float pct = Mathf.Clamp01(bladder.value / bladder.GetMax()) * 100f;
                    bladder99Btn.Label.text = $"膀胱 → 99%（当前 {pct:0}%）";
                }
                else
                {
                    bladder99Btn.Label.text = "膀胱 → 99%（无膀胱）";
                }
                SetActionButtonState(bladder99Btn, hasBladder, BtnBladderBg, BtnBladderBorder, TextMainColor);
            }

            if (calories200Btn != null)
            {
                AmountInstance calories = Db.Get()?.Amounts?.Calories?.Lookup(activeDupe.gameObject);
                bool hasCalories = calories != null && calories.GetMax() > 0f;
                if (hasCalories)
                {
                    float kcal = Mathf.Max(0f, calories.value / 1000f);
                    calories200Btn.Label.text = $"卡路里 → 200 千卡（当前 {kcal:0}）";
                }
                else
                {
                    calories200Btn.Label.text = "卡路里 → 200 千卡（无热量）";
                }
                SetActionButtonState(calories200Btn, hasCalories, BtnCaloriesBg, BtnCaloriesBorder, TextMainColor);
            }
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
            Sicknesses sicknesses = activeDupe != null ? activeDupe.gameObject.GetSicknesses() : null;

            for (int i = 0; i < chips.Count; i++)
            {
                SicknessChipRefs chip = chips[i];
                if (!chip.Root.activeSelf || chip.Entry?.Sickness == null)
                {
                    continue;
                }

                SicknessInstance inst = sicknesses?.Get(chip.Entry.Sickness.Id);
                bool infected = inst != null;
                if (infected)
                {
                    chip.InnerImg.color = BtnInfectedBg;
                    chip.BorderImg.color = BtnInfectedBorder;
                    chip.NameText.color = Color.white;
                    chip.SubText.color = TextInfectedBadgeColor;
                    chip.SubText.text = $"已感染 · {FormatRemainingCycles(inst)}";
                }
                else
                {
                    chip.InnerImg.color = BtnDefaultBg;
                    chip.BorderImg.color = BtnDefaultBorder;
                    chip.NameText.color = TextMainColor;
                    chip.SubText.color = TextMutedColor;
                    chip.SubText.text = "点击感染";
                }
            }
        }

        private static void SyncChipsToEntries()
        {
            while (chips.Count < entries.Count)
            {
                chips.Add(CreateSicknessChip(gridContentRt));
            }

            float innerW = PanelWidth - FrameInset * 2f - ContentMarginX * 2f - ScrollPad * 2f - 10f;
            float cellW = (innerW - CellGap * (GridCols - 1)) / GridCols;

            for (int i = 0; i < chips.Count; i++)
            {
                SicknessChipRefs chip = chips[i];
                if (i < entries.Count)
                {
                    SicknessEntry entry = entries[i];
                    chip.Entry = entry;
                    chip.Root.SetActive(true);

                    int col = i % GridCols;
                    int row = i / GridCols;
                    chip.RootRt.anchoredPosition = new Vector2(
                        col * (cellW + CellGap),
                        -row * (CellHeight + CellGap));
                    chip.RootRt.sizeDelta = new Vector2(cellW, CellHeight);

                    chip.NameText.text = entry.DisplayName;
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
            if (advanceBtn != null)
            {
                RectTransform rt = advanceBtn.BorderImg.rectTransform;
                rt.anchoredPosition = new Vector2(ContentMarginX, -y);
                rt.sizeDelta = new Vector2(btnW, ActionRowHeight);
            }
            if (cureAllBtn != null)
            {
                RectTransform rt = cureAllBtn.BorderImg.rectTransform;
                rt.anchoredPosition = new Vector2(ContentMarginX + btnW + 6f, -y);
                rt.sizeDelta = new Vector2(btnW, ActionRowHeight);
            }
            y += ActionRowHeight + 6f;

            if (bladder99Btn != null)
            {
                RectTransform rt = bladder99Btn.BorderImg.rectTransform;
                rt.anchoredPosition = new Vector2(ContentMarginX, -y);
                rt.sizeDelta = new Vector2(btnAreaW, ActionRowHeight);
            }
            y += ActionRowHeight + 6f;

            if (calories200Btn != null)
            {
                RectTransform rt = calories200Btn.BorderImg.rectTransform;
                rt.anchoredPosition = new Vector2(ContentMarginX, -y);
                rt.sizeDelta = new Vector2(btnAreaW, ActionRowHeight);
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
                    Canvas detailsCanvas = detailsRt.GetComponentInParent<Canvas>();
                    Camera detailsCam = detailsCanvas != null && detailsCanvas.renderMode != RenderMode.ScreenSpaceOverlay ? detailsCanvas.worldCamera : null;
                    Camera uiCam = overlayCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : overlayCanvas.worldCamera;
                    Vector2 screenTopLeft = RectTransformUtility.WorldToScreenPoint(detailsCam, corners[1]);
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

            root = new GameObject("OniUtils_DebugDupeSicknessPanel", typeof(RectTransform), typeof(Image));
            root.transform.SetParent(canvasGo.transform, false);
            rootRt = root.GetComponent<RectTransform>();
            rootRt.anchorMin = new Vector2(0.5f, 1f);
            rootRt.anchorMax = new Vector2(0.5f, 1f);
            rootRt.pivot = new Vector2(0.5f, 1f);
            rootRt.anchoredPosition = new Vector2(0f, -120f);
            rootRt.sizeDelta = new Vector2(PanelWidth, 240f);

            Image frameImg = root.GetComponent<Image>();
            frameImg.color = FrameBorderColor;
            frameImg.raycastTarget = true;

            root.AddComponent<PanelHoverTracker>();
            root.AddComponent<PanelLiveRefresher>();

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

            titleText = CreateLabel("Title", header.transform, "调试疾病", 13.5f, FontStyles.Bold, TextAlignmentOptions.MidlineLeft, Color.white);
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
            statusText = CreateLabel("Status", body.transform, "当前：健康", 11.5f, FontStyles.Normal, TextAlignmentOptions.MidlineLeft, TextMutedColor);
            statusText.textWrappingMode = TextWrappingModes.NoWrap;
            statusText.overflowMode = TextOverflowModes.Ellipsis;
            RectTransform stRt = statusText.rectTransform;
            stRt.anchorMin = new Vector2(0f, 1f);
            stRt.anchorMax = new Vector2(1f, 1f);
            stRt.pivot = new Vector2(0f, 1f);

            // Scrollable sickness grid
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
            advanceBtn = CreateActionButton(body.transform, "病程 +0.25 周期", () => AdvanceActiveSicknesses(activeDupe, SecondsPerCycle * AdvanceStepCycles));
            cureAllBtn = CreateActionButton(body.transform, "治愈全部", () => CureAllSicknesses(activeDupe));
            bladder99Btn = CreateActionButton(body.transform, "膀胱 → 99%", () => SetBladderTo99(activeDupe));
            calories200Btn = CreateActionButton(body.transform, "卡路里 → 200 千卡", () => SetCaloriesTo200(activeDupe));
        }

        private static SicknessChipRefs CreateSicknessChip(RectTransform parent)
        {
            GameObject borderGo = CreateImagePanel("SicknessChip", parent, BtnDefaultBorder, true);
            RectTransform rt = borderGo.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);

            GameObject innerGo = CreateImagePanel("Inner", borderGo.transform, BtnDefaultBg, true);
            StretchFill(innerGo.GetComponent<RectTransform>(), 1f);

            TextMeshProUGUI nameLabel = CreateLabel("Name", innerGo.transform, string.Empty, 12f, FontStyles.Bold, TextAlignmentOptions.MidlineLeft, TextMainColor);
            nameLabel.margin = Vector4.zero;
            nameLabel.textWrappingMode = TextWrappingModes.NoWrap;
            nameLabel.overflowMode = TextOverflowModes.Ellipsis;
            RectTransform nameRt = nameLabel.rectTransform;
            nameRt.anchorMin = new Vector2(0f, 0.42f);
            nameRt.anchorMax = new Vector2(1f, 1f);
            nameRt.offsetMin = new Vector2(8f, 0f);
            nameRt.offsetMax = new Vector2(-6f, -1f);

            TextMeshProUGUI subLabel = CreateLabel("Sub", innerGo.transform, string.Empty, 9.5f, FontStyles.Normal, TextAlignmentOptions.MidlineLeft, TextMutedColor);
            subLabel.margin = Vector4.zero;
            subLabel.textWrappingMode = TextWrappingModes.NoWrap;
            subLabel.overflowMode = TextOverflowModes.Ellipsis;
            RectTransform subRt = subLabel.rectTransform;
            subRt.anchorMin = new Vector2(0f, 0f);
            subRt.anchorMax = new Vector2(1f, 0.44f);
            subRt.offsetMin = new Vector2(8f, 1f);
            subRt.offsetMax = new Vector2(-6f, 0f);

            Button btn = innerGo.AddComponent<Button>();
            btn.transition = Selectable.Transition.ColorTint;

            SicknessChipRefs refs = new SicknessChipRefs
            {
                Root = borderGo,
                RootRt = rt,
                BorderImg = borderGo.GetComponent<Image>(),
                InnerImg = innerGo.GetComponent<Image>(),
                NameText = nameLabel,
                SubText = subLabel,
                Btn = btn
            };

            btn.onClick.AddListener(() =>
            {
                if (activeDupe != null && refs.Entry?.Sickness != null)
                {
                    ToggleSickness(activeDupe, refs.Entry.Sickness);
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

        private sealed class PanelLiveRefresher : MonoBehaviour
        {
            private float nextRefreshTime;

            private void Update()
            {
                if (Time.unscaledTime < nextRefreshTime)
                {
                    return;
                }
                nextRefreshTime = Time.unscaledTime + 0.5f;

                if (!DebugHandler.enabled
                    || activeDupe == null
                    || DetailsScreen.Instance == null
                    || !DetailsScreen.Instance.gameObject.activeInHierarchy
                    || (activeDupe.TryGetComponent(out KPrefabID kpid) && kpid != null && kpid.HasTag(GameTags.Dead)))
                {
                    Hide();
                    return;
                }

                UpdateHeaderAndButtons();
                UpdateChipHighlights();
                if (!userHasDragged)
                {
                    PositionNextToDetailsScreen();
                }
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

    [HarmonyPatch(typeof(DetailsScreen), nameof(DetailsScreen.Refresh), new[] { typeof(GameObject) })]
    public static class DetailsScreen_Refresh_DebugDupeSicknessPatch
    {
        public static void Postfix(GameObject go)
        {
            DebugDupeSicknessPanel.RefreshSelection(go);
        }
    }

    [HarmonyPatch(typeof(DetailsScreen), "OnCmpDisable")]
    public static class DetailsScreen_OnCmpDisable_DebugDupeSicknessPatch
    {
        public static void Postfix()
        {
            DebugDupeSicknessPanel.Hide();
        }
    }

    // Vanilla RadiationSickness sets recoveryEffect = "RadiationSicknessRecovery", which is missing from Db.effects.
    // Guard Cure() so curing it (individually, via Cure All, or naturally) never throws a NullReferenceException.
    [HarmonyPatch(typeof(SicknessInstance.StatesInstance), nameof(SicknessInstance.StatesInstance.Cure))]
    public static class SicknessInstance_Cure_MissingRecoveryEffect_Patch
    {
        public static void Prefix(SicknessInstance.StatesInstance __instance)
        {
            if (__instance == null || __instance.master == null || __instance.master.modifier == null)
            {
                return;
            }
            string recoveryId = __instance.master.modifier.recoveryEffect;
            if (!string.IsNullOrEmpty(recoveryId))
            {
                Db db = Db.Get();
                if (db != null && db.effects != null && !db.effects.Exists(recoveryId))
                {
                    __instance.master.modifier.recoveryEffect = null;
                }
            }
        }
    }
}
