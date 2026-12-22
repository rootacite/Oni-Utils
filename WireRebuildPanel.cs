using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace OniUtils
{
    /// <summary>
    /// Self-contained vanilla-ONI styled panel shown in the Power Overlay when a wire is selected.
    /// Displays the directly-connected wire breakdown, lets the player pick a target wire type
    /// (keep original or convert every connected wire/bridge to another wire family) and a build
    /// material, and issues (or cancels) native Rebuild orders across the connected network.
    /// </summary>
    public static class WireRebuildPanel
    {
        private enum TargetWireMode
        {
            KeepOriginal,
            Standard,
            HeavyWatt,
            Conductive,
            HeavyWattConductive,
            Insulated
        }

        private struct TargetOptionDef
        {
            public TargetWireMode Mode;
            public string Label;
        }

        private const float PanelWidth = 376f;
        private const float FrameInset = 2f;
        private const float HeaderHeight = 38f;
        private const float CollapsedHeight = 42f;
        private const float ContentMarginX = 8f;
        private const float SummaryHeight = 30f;

        private const float TypeCols = 3f;
        private const float TypeCellHeight = 22f;
        private const float TypeGap = 3f;

        private const float MatPad = 4f;
        private const float MatCols = 2f;
        private const float MatGap = 4f;
        private const float MatCellHeight = 25f;
        private const int MatMaxVisibleRows = 3;

        // Vanilla ONI plum/charcoal palette (same family as CircuitPowerChartPanel)
        private static readonly Color FrameBorderColor = new Color(0.27f, 0.21f, 0.26f, 0.98f);
        private static readonly Color BodyBgColor = new Color(0.13f, 0.125f, 0.157f, 0.96f);
        private static readonly Color HeaderBgColor = new Color(0.369f, 0.220f, 0.314f, 1f);
        private static readonly Color HeaderDividerColor = new Color(0.478f, 0.306f, 0.412f, 1f);
        private static readonly Color CardBgColor = new Color(0.165f, 0.153f, 0.196f, 1f);
        private static readonly Color CardBorderColor = new Color(0.267f, 0.231f, 0.282f, 1f);
        private static readonly Color ScrollBgColor = new Color(0.094f, 0.090f, 0.118f, 1f);
        private static readonly Color ScrollBorderColor = new Color(0.235f, 0.204f, 0.259f, 1f);
        private static readonly Color BtnDefaultColor = new Color(0.275f, 0.212f, 0.271f, 1f);
        private static readonly Color BtnActiveTealColor = new Color(0.184f, 0.388f, 0.333f, 1f);
        private static readonly Color BtnActiveTealBorder = new Color(0.48f, 0.84f, 0.74f, 1f);
        private static readonly Color BtnMutedColor = new Color(0.239f, 0.196f, 0.243f, 1f);
        private static readonly Color BtnCancelColor = new Color(0.42f, 0.22f, 0.28f, 1f);
        private static readonly Color BtnCancelBorder = new Color(0.68f, 0.38f, 0.46f, 1f);
        private static readonly Color CloseBtnColor = new Color(0.212f, 0.129f, 0.180f, 1f);
        private static readonly Color TextMainColor = new Color(0.93f, 0.91f, 0.95f, 1f);
        private static readonly Color TextMutedColor = new Color(0.66f, 0.63f, 0.70f, 1f);
        private static readonly Color TextWarnColor = new Color(0.96f, 0.45f, 0.43f, 1f);
        private static readonly Color TextOkColor = new Color(0.78f, 0.88f, 0.84f, 1f);
        private static readonly Color KeepOriginalAccent = new Color(0.76f, 0.78f, 0.84f, 1f);
        private static readonly Color WarnCardBorderColor = new Color(0.92f, 0.42f, 0.34f, 1f);
        private static readonly Color WarnCardBgColor = new Color(0.24f, 0.13f, 0.14f, 0.98f);
        private static readonly Color WarnBtnBgColor = new Color(0.46f, 0.22f, 0.20f, 1f);
        private static readonly Color WarnBtnBorderColor = new Color(0.92f, 0.52f, 0.40f, 1f);

        private static readonly TargetOptionDef[] TargetOptions =
        {
            new TargetOptionDef { Mode = TargetWireMode.KeepOriginal, Label = "保持原类型" },
            new TargetOptionDef { Mode = TargetWireMode.Standard, Label = "普通电线" },
            new TargetOptionDef { Mode = TargetWireMode.HeavyWatt, Label = "高负荷电线" },
            new TargetOptionDef { Mode = TargetWireMode.Conductive, Label = "导线" },
            new TargetOptionDef { Mode = TargetWireMode.HeavyWattConductive, Label = "高负荷导线" },
            new TargetOptionDef { Mode = TargetWireMode.Insulated, Label = "绝缘导线" },
        };

        private sealed class TypeChipRefs
        {
            public TargetWireMode Mode;
            public RectTransform RootRt;
            public Image BorderImg;
            public Image InnerImg;
            public Button Btn;
            public TextMeshProUGUI Label;
        }

        private sealed class ChipRefs
        {
            public Tag Tag;
            public GameObject Root;
            public RectTransform RootRt;
            public Image BorderImg;
            public Image InnerImg;
            public Image IconImg;
            public TextMeshProUGUI NameText;
            public TextMeshProUGUI StockText;
            public Button Btn;
        }

        private sealed class ButtonRefs
        {
            public GameObject Root;
            public RectTransform RootRt;
            public Image BorderImg;
            public Image InnerImg;
            public Button Btn;
            public TextMeshProUGUI Label;
        }

        private struct PartInfo
        {
            public GameObject Go;
            public Reconstructable Rc;
            public BuildingDef CurrentDef;
            public BuildingDef TargetDef;
            public PrimaryElement Pe;
            public List<Tag> TargetValidMaterials;
            public bool Unlocked;
            public bool Requested;
            public bool Disallowed;
            public bool SwitchSkipped;
            public bool PlacementInvalid;
            public float TargetMass;
        }

        private static GameObject root;
        private static RectTransform rootRt;
        private static Canvas overlayCanvas;
        private static TMP_FontAsset cachedFont;

        private static GameObject contentRoot;
        private static TextMeshProUGUI titleText;
        private static TextMeshProUGUI collapseBtnText;
        private static RectTransform summaryOuterRt;
        private static Image summaryDot;
        private static TextMeshProUGUI summaryText;

        private static RectTransform mixedWarnOuterRt;
        private static TextMeshProUGUI mixedWarnTitle;
        private static TextMeshProUGUI mixedWarnBody;
        private static ButtonRefs locateMixedBtn;

        private static RectTransform typeHeaderRt;
        private static TextMeshProUGUI typeHintLabel;
        private static RectTransform typeHintRt;
        private static RectTransform typeGridRt;
        private static readonly List<TypeChipRefs> typeChips = new List<TypeChipRefs>();

        private static TextMeshProUGUI matHeaderLabel;
        private static RectTransform matHeaderRt;
        private static TextMeshProUGUI matMassLabel;
        private static RectTransform matMassRt;
        private static RectTransform gridOuterRt;
        private static ScrollRect matScroll;
        private static RectTransform matContentRt;
        private static TextMeshProUGUI emptyMatLabel;
        private static TextMeshProUGUI statusText;
        private static ButtonRefs primaryBtn;
        private static ButtonRefs secondaryBtn;
        private static TextMeshProUGUI footnoteText;

        private static readonly List<ChipRefs> chips = new List<ChipRefs>();
        private static readonly List<PartInfo> partInfos = new List<PartInfo>();
        private static readonly List<Tag> visibleMaterials = new List<Tag>();
        private static string lastChipSignature = string.Empty;

        private static GameObject lastSeed;
        private static int lastSeedId;
        private static TargetWireMode targetMode = TargetWireMode.KeepOriginal;
        private static bool selectedMaterialValid;
        private static Tag selectedMaterial = Tag.Invalid;
        private static float currentRequiredMass;
        private static string shortSummary = string.Empty;

        private static bool isCollapsed;
        private static bool userDismissedForSelection;
        private static bool hasCustomPosition;
        private static Vector2 savedAnchoredPosition;

        private static int lastVisibleRows = 1;
        private static float lastStatusHeight = 30f;
        private static bool lastHasSecondary;
        private static float lastContentHeight = 220f;
        private static bool hasMixedWarning;
        private static float lastMixedWarnHeight;
        private static int locateMixedIndex;
        private static readonly List<Vector3> mixedOutlierPositions = new List<Vector3>();

        private static readonly WireNetworkResult workResult = new WireNetworkResult();

        public static void SetFontHint(TMP_FontAsset font)
        {
            cachedFont = font;
            if (font == null) return;
            ApplyFontToExisting();
        }

        public static void Destroy()
        {
            if (root != null) Object.Destroy(root);
            root = null;
            rootRt = null;
            overlayCanvas = null;
            contentRoot = null;
            titleText = null;
            collapseBtnText = null;
            summaryOuterRt = null;
            summaryDot = null;
            summaryText = null;
            mixedWarnOuterRt = null;
            mixedWarnTitle = null;
            mixedWarnBody = null;
            locateMixedBtn = null;
            typeHeaderRt = null;
            typeHintLabel = null;
            typeHintRt = null;
            typeGridRt = null;
            typeChips.Clear();
            matHeaderLabel = null;
            matHeaderRt = null;
            matMassLabel = null;
            matMassRt = null;
            gridOuterRt = null;
            matScroll = null;
            matContentRt = null;
            emptyMatLabel = null;
            statusText = null;
            primaryBtn = null;
            secondaryBtn = null;
            footnoteText = null;
            chips.Clear();
            partInfos.Clear();
            visibleMaterials.Clear();
            lastChipSignature = string.Empty;
            lastSeed = null;
            lastSeedId = 0;
            targetMode = TargetWireMode.KeepOriginal;
            selectedMaterial = Tag.Invalid;
            selectedMaterialValid = false;
            currentRequiredMass = 0f;
            shortSummary = string.Empty;
            userDismissedForSelection = false;
            lastContentHeight = 220f;
            hasMixedWarning = false;
            lastMixedWarnHeight = 0f;
            locateMixedIndex = 0;
            mixedOutlierPositions.Clear();
        }

        public static void OnTrackerCleared()
        {
            lastSeed = null;
            lastSeedId = 0;
            if (root != null && root.activeSelf) root.SetActive(false);
        }

        public static void NotifyLayoutContextChanged()
        {
            if (root != null && root.activeSelf) Reposition();
        }

        public static bool IsPointerOverPanel()
        {
            if (root == null || !root.activeInHierarchy || rootRt == null) return false;
            return RectTransformUtility.RectangleContainsScreenPoint(rootRt, KInputManager.GetMousePos(), GetUiCamera());
        }

        private static WireFamily ModeToFamily(TargetWireMode mode)
        {
            switch (mode)
            {
                case TargetWireMode.Standard: return WireFamily.Standard;
                case TargetWireMode.HeavyWatt: return WireFamily.HeavyWatt;
                case TargetWireMode.Conductive: return WireFamily.Conductive;
                case TargetWireMode.HeavyWattConductive: return WireFamily.HeavyWattConductive;
                case TargetWireMode.Insulated: return WireFamily.Insulated;
                default: return WireFamily.Unknown;
            }
        }

        private static string ModeDisplayName(TargetWireMode mode)
        {
            switch (mode)
            {
                case TargetWireMode.Standard: return "普通电线";
                case TargetWireMode.HeavyWatt: return "高负荷电线";
                case TargetWireMode.Conductive: return "导线";
                case TargetWireMode.HeavyWattConductive: return "高负荷导线";
                case TargetWireMode.Insulated: return "绝缘导线";
                default: return string.Empty;
            }
        }

        private static Color ModeAccent(TargetWireMode mode)
        {
            if (mode == TargetWireMode.KeepOriginal) return KeepOriginalAccent;
            return WireNetworkOverlayView.GetFamilyColor(ModeToFamily(mode));
        }

        public static void Refresh(GameObject seed, WireNetworkResult result)
        {
            if (seed == null || result == null)
            {
                OnTrackerCleared();
                return;
            }

            int seedId = seed.GetInstanceID();
            if (seedId != lastSeedId)
            {
                lastSeedId = seedId;
                userDismissedForSelection = false;
                targetMode = TargetWireMode.KeepOriginal;
                locateMixedIndex = 0;
            }
            lastSeed = seed;

            if (userDismissedForSelection)
            {
                if (root != null && root.activeSelf) root.SetActive(false);
                return;
            }

            Building seedBuilding = seed.GetComponent<Building>();
            if (seedBuilding == null || seedBuilding.Def == null)
            {
                if (root != null && root.activeSelf) root.SetActive(false);
                return;
            }

            bool sandboxLike = DebugHandler.InstantBuildMode || (Game.Instance != null && Game.Instance.SandboxModeActive);
            bool converting = targetMode != TargetWireMode.KeepOriginal;
            WireFamily targetFamily = ModeToFamily(targetMode);

            // Determine the preview/target def that drives the material list and required mass.
            BuildingDef previewDef = seedBuilding.Def;
            if (converting)
            {
                bool seedIsSwitch = seed.GetComponent<CircuitSwitch>() != null;
                bool isBridge = false;
                if (!seedIsSwitch) WireNetworkGraph.TryGetWireRole(seed, out isBridge);
                previewDef = WireInPlaceUpgradeManager.GetTargetDef(targetFamily, isBridge);
            }

            if (previewDef == null
                || previewDef.CraftRecipe == null
                || previewDef.CraftRecipe.Ingredients == null
                || previewDef.CraftRecipe.Ingredients.Count == 0)
            {
                if (root != null && root.activeSelf) root.SetActive(false);
                return;
            }

            WireNetworkGraph.TryGetValidMaterials(previewDef, out Tag previewCategory, out List<Tag> allValid);
            float requiredMass = previewDef.CraftRecipe.Ingredients[0].amount;
            currentRequiredMass = requiredMass;

            // Build visible material list (hide undiscovered like vanilla material selector).
            visibleMaterials.Clear();
            if (allValid != null)
            {
                DiscoveredResources discovered = DiscoveredResources.Instance;
                for (int i = 0; i < allValid.Count; i++)
                {
                    Tag t = allValid[i];
                    if (!t.IsValid) continue;
                    if (!sandboxLike && discovered != null && !discovered.IsDiscovered(t)) continue;
                    visibleMaterials.Add(t);
                }
            }

            // Gather connected parts and evaluate them against the selected target mode.
            partInfos.Clear();
            AccumulateParts(result, converting, targetFamily, sandboxLike);

            // Keep the chosen material if still available; otherwise auto-pick the best option.
            if (!selectedMaterial.IsValid || !visibleMaterials.Contains(selectedMaterial))
            {
                selectedMaterial = PickDefaultMaterial(requiredMass, sandboxLike);
            }
            selectedMaterialValid = selectedMaterial.IsValid && visibleMaterials.Contains(selectedMaterial);

            EnsureCreated();
            if (root == null) return;

            if (!root.activeSelf)
            {
                root.SetActive(true);
                root.transform.SetAsLastSibling();
            }

            // Header summary
            WireFamily fam = result.SeedFamily;
            Color accent = WireNetworkOverlayView.GetFamilyColor(fam);
            string accentHex = ColorUtility.ToHtmlStringRGB(accent);
            string famName = WireNetworkOverlayView.GetFamilyDisplayName(fam);
            hasMixedWarning = result.HasMixedFamilies;
            shortSummary = hasMixedWarning
                ? $"<color=#FFB84D>[混杂]</color> {famName} · {result.Wires.Count}格/桥{result.Bridges.Count}/开{result.Switches.Count}"
                : $"{famName} · {result.Wires.Count}格/桥{result.Bridges.Count}/开{result.Switches.Count}";

            string summaryBody = $"<color=#{accentHex}><b>{famName}</b></color>  ·  电线 {result.Wires.Count} 格  ·  桥/板 {result.Bridges.Count}  ·  开关 {result.Switches.Count}";
            if (summaryDot != null) summaryDot.color = accent;
            if (summaryText != null) summaryText.text = summaryBody;

            // Mixed wire/bridge family warning card
            if (hasMixedWarning)
            {
                string weakName = WireNetworkOverlayView.GetFamilyDisplayName(result.WeakestFamily);
                string weakW = WireNetworkResult.GetFamilyWattageText(result.WeakestFamily);
                if (mixedWarnTitle != null)
                {
                    mixedWarnTitle.text = string.IsNullOrEmpty(weakW)
                        ? "<color=#FF7A6B>[!] 检测到多种线种混杂</color>"
                        : $"<color=#FF7A6B>[!] 线种混杂</color> <color=#F2BC66>· 瓶颈 {weakName} ({weakW})</color>";
                }

                var sb = new System.Text.StringBuilder();
                for (int i = 0; i < result.DistinctFamilies.Count; i++)
                {
                    if (i > 0) sb.Append("  ·  ");
                    WireFamily df = result.DistinctFamilies[i];
                    string dfHex = ColorUtility.ToHtmlStringRGB(WireNetworkOverlayView.GetFamilyColor(df));
                    string dfName = WireNetworkOverlayView.GetFamilyDisplayName(df);
                    int wc = result.GetWireCount(df);
                    int bc = result.GetBridgeCount(df);
                    sb.Append($"<color=#{dfHex}>{dfName}</color> ");
                    if (wc > 0 && bc > 0) sb.Append($"{wc}格+{bc}桥/板");
                    else if (wc > 0) sb.Append($"{wc}格");
                    else sb.Append($"{bc}桥/板");
                }
                string bodyLine = sb.ToString();
                if (mixedWarnBody != null)
                {
                    mixedWarnBody.text = bodyLine;
                    float bodyW = PanelWidth - FrameInset * 2f - ContentMarginX * 2f - 18f;
                    float bodyH = mixedWarnBody.GetPreferredValues(bodyLine, bodyW, 0f).y;
                    lastMixedWarnHeight = 25f + Mathf.Max(15f, bodyH) + 6f;
                }
                else
                {
                    lastMixedWarnHeight = 46f;
                }

                result.CollectMixedOutlierPositions(mixedOutlierPositions);
                if (locateMixedBtn != null)
                {
                    if (mixedOutlierPositions.Count > 0)
                    {
                        locateMixedBtn.Root.SetActive(true);
                        ConfigureButton(locateMixedBtn, $"定位 ({mixedOutlierPositions.Count})", WarnBtnBgColor, WarnBtnBorderColor, true, OnLocateMixedClicked);
                    }
                    else
                    {
                        locateMixedBtn.Root.SetActive(false);
                    }
                }
                if (mixedWarnOuterRt != null) mixedWarnOuterRt.gameObject.SetActive(true);
            }
            else
            {
                mixedOutlierPositions.Clear();
                lastMixedWarnHeight = 0f;
                if (mixedWarnOuterRt != null) mixedWarnOuterRt.gameObject.SetActive(false);
            }

            // Target wire type chips
            UpdateTypeChips(converting, targetFamily);

            // Material chips (rebuild only when mode/category/visible set changes)
            string sig = BuildChipSignature(previewCategory);
            if (sig != lastChipSignature)
            {
                lastChipSignature = sig;
                RebuildMaterialChips(sandboxLike);
            }
            UpdateMaterialChips(sandboxLike);

            if (matMassLabel != null) matMassLabel.text = $"每件 {FormatMass(requiredMass)}";

            // Stats for the selected material & target mode
            int pending = 0, same = 0, incompatible = 0, locked = 0, requested = 0, disallowed = 0, switchSkipped = 0;
            float pendingMass = 0f;
            for (int i = 0; i < partInfos.Count; i++)
            {
                PartInfo p = partInfos[i];
                if (p.Disallowed) { disallowed++; continue; }
                if (p.Requested) { requested++; continue; }
                if (p.SwitchSkipped) { switchSkipped++; continue; }
                if (p.TargetDef == null) { incompatible++; continue; }
                if (selectedMaterialValid && p.TargetDef == p.CurrentDef && SameElement(p, selectedMaterial))
                {
                    same++;
                    continue;
                }
                if (p.PlacementInvalid) { incompatible++; continue; }
                if (!p.Unlocked) { locked++; continue; }
                if (selectedMaterialValid && p.TargetValidMaterials != null && p.TargetValidMaterials.Contains(selectedMaterial))
                {
                    pending++;
                    pendingMass += p.TargetMass;
                }
                else
                {
                    incompatible++;
                }
            }

            // Status text
            if (statusText != null)
            {
                string line;
                if (!selectedMaterialValid)
                {
                    line = visibleMaterials.Count == 0 ? "暂无已发现的可用材料。" : "请选择一种重建材料。";
                }
                else if (converting)
                {
                    line = $"<color=#C8D8CF>可转换 {pending}</color>  ·  已是目标 {same}  ·  不兼容 {incompatible}";
                    if (locked > 0) line += $"  ·  未研究 {locked}";
                    if (requested > 0) line += $"  ·  已有重建单 {requested}";
                    if (switchSkipped > 0) line += $"  ·  开关 {switchSkipped} 不变";
                    if (disallowed > 0) line += $"  ·  不可拆 {disallowed}";
                }
                else
                {
                    line = $"<color=#C8D8CF>可重建 {pending}</color>  ·  同材料 {same}  ·  不兼容 {incompatible}";
                    if (locked > 0) line += $"  ·  未研究 {locked}";
                    if (requested > 0) line += $"  ·  已有重建单 {requested}";
                    if (disallowed > 0) line += $"  ·  不可拆 {disallowed}";
                }

                if (selectedMaterialValid && pending > 0 && !sandboxLike)
                {
                    float stock = GetStock(selectedMaterial);
                    if (stock < pendingMass)
                    {
                        line += $"\n<color=#F5736E>库存可能不足：约需 {FormatMass(pendingMass)}，现有 {FormatMass(stock)}</color>";
                    }
                }

                statusText.text = line;
                float statusW = PanelWidth - FrameInset * 2f - ContentMarginX * 2f;
                float statusH = Mathf.Max(17f, statusText.GetPreferredValues(line, statusW, 0f).y + 3f);
                lastStatusHeight = statusH;
            }

            // Buttons
            string targetVerb = converting ? $"重建为{ModeDisplayName(targetMode)}" : "重建全部相连";
            if (primaryBtn != null)
            {
                if (!selectedMaterialValid)
                {
                    ConfigureButton(primaryBtn, targetVerb, BtnMutedColor, CardBorderColor, false, null);
                }
                else if (pending > 0)
                {
                    ConfigureButton(primaryBtn, $"{targetVerb} ({pending})", BtnActiveTealColor, BtnActiveTealBorder, true, ExecuteRebuildSelected);
                }
                else if (requested > 0)
                {
                    ConfigureButton(primaryBtn, $"取消全部相连重建 ({requested})", BtnCancelColor, BtnCancelBorder, true, ExecuteCancelAll);
                }
                else
                {
                    ConfigureButton(primaryBtn, targetVerb, BtnMutedColor, CardBorderColor, false, null);
                }
            }

            lastHasSecondary = selectedMaterialValid && pending > 0 && requested > 0;
            if (secondaryBtn != null)
            {
                if (lastHasSecondary)
                {
                    secondaryBtn.Root.SetActive(true);
                    ConfigureButton(secondaryBtn, $"取消已下达的重建 ({requested})", BtnDefaultColor, HeaderDividerColor, true, ExecuteCancelAll);
                }
                else
                {
                    secondaryBtn.Root.SetActive(false);
                }
            }

            if (footnoteText != null)
            {
                footnoteText.text = converting
                    ? "原地建造后替换旧件并保留连接；按目标线种转换，开关不变。"
                    : "原地建造替换旧件并保留连接；不兼容或已有重建单会自动跳过。";
            }

            ApplyLayout();
        }

        private static bool SameElement(PartInfo p, Tag material)
        {
            return material.IsValid && p.Pe != null && p.Pe.Element != null && p.Pe.Element.tag == material;
        }

        private static void AccumulateParts(WireNetworkResult result, bool converting, WireFamily targetFamily, bool sandboxLike)
        {
            foreach (Wire w in result.Wires.Values)
            {
                if (w != null) AddPartInfo(w.gameObject, converting, targetFamily, sandboxLike);
            }
            for (int i = 0; i < result.Bridges.Count; i++)
            {
                if (result.Bridges[i].Link != null) AddPartInfo(result.Bridges[i].Link.gameObject, converting, targetFamily, sandboxLike);
            }
            for (int i = 0; i < result.Switches.Count; i++)
            {
                if (result.Switches[i] != null) AddPartInfo(result.Switches[i].gameObject, converting, targetFamily, sandboxLike);
            }
        }

        private static void AddPartInfo(GameObject go, bool converting, WireFamily targetFamily, bool sandboxLike)
        {
            if (go == null) return;
            Reconstructable rc = go.GetComponent<Reconstructable>();
            Building building = go.GetComponent<Building>();
            PrimaryElement pe = go.GetComponent<PrimaryElement>();
            BuildingDef currentDef = building != null ? building.Def : null;

            PartInfo info = new PartInfo
            {
                Go = go,
                Rc = rc,
                CurrentDef = currentDef,
                TargetDef = currentDef,
                Pe = pe,
                TargetValidMaterials = null,
                Requested = WireInPlaceUpgradeManager.HasActiveUpgrade(go) || (rc != null && rc.ReconstructRequested),
                Disallowed = rc == null || !rc.AllowReconstruct,
                Unlocked = false,
                SwitchSkipped = false,
                PlacementInvalid = false,
                TargetMass = 0f
            };

            if (info.Disallowed || currentDef == null)
            {
                info.Requested = false;
                partInfos.Add(info);
                return;
            }

            if (converting && go.GetComponent<CircuitSwitch>() != null)
            {
                info.SwitchSkipped = true;
                info.Unlocked = true;
                partInfos.Add(info);
                return;
            }

            BuildingDef targetDef = currentDef;
            if (converting)
            {
                bool isBridge = go.GetComponent<WireUtilityNetworkLink>() != null && go.GetComponent<Wire>() == null;
                targetDef = WireInPlaceUpgradeManager.GetTargetDef(targetFamily, isBridge);
            }
            info.TargetDef = targetDef;
            if (targetDef == null)
            {
                partInfos.Add(info);
                return;
            }

            if (!info.Requested && targetDef.ReplacementLayer != ObjectLayer.NumLayers)
            {
                int cell = Grid.PosToCell(go.transform.position);
                if (Grid.IsValidCell(cell) && Grid.Objects[cell, (int)targetDef.ReplacementLayer] != null)
                {
                    info.Requested = true;
                }
            }

            info.Unlocked = sandboxLike || WireNetworkGraph.IsTechUnlocked(targetDef);
            if (!info.Requested)
            {
                info.PlacementInvalid = !WireInPlaceUpgradeManager.CanPlaceUpgrade(go, targetDef);
            }
            if (WireNetworkGraph.TryGetValidMaterials(targetDef, out Tag _, out List<Tag> mats))
            {
                info.TargetValidMaterials = mats;
            }
            info.TargetMass = WireInPlaceUpgradeManager.GetPrimaryIngredientAmount(targetDef);
            partInfos.Add(info);
        }

        private static Tag PickDefaultMaterial(float requiredMass, bool sandboxLike)
        {
            if (visibleMaterials.Count == 0) return Tag.Invalid;

            Tag best = Tag.Invalid;
            float bestStock = -1f;
            for (int i = 0; i < visibleMaterials.Count; i++)
            {
                Tag t = visibleMaterials[i];
                float stock = GetStock(t);
                bool enough = sandboxLike || stock >= requiredMass;
                if (!enough || PendingCountForMaterial(t) <= 0) continue;
                if (stock > bestStock)
                {
                    bestStock = stock;
                    best = t;
                }
            }
            if (best.IsValid) return best;

            for (int i = 0; i < visibleMaterials.Count; i++)
            {
                Tag t = visibleMaterials[i];
                float stock = GetStock(t);
                bool enough = sandboxLike || stock >= requiredMass;
                if (!enough) continue;
                if (stock > bestStock)
                {
                    bestStock = stock;
                    best = t;
                }
            }
            return best.IsValid ? best : visibleMaterials[0];
        }

        private static int PendingCountForMaterial(Tag material)
        {
            if (!material.IsValid) return 0;
            int count = 0;
            for (int i = 0; i < partInfos.Count; i++)
            {
                PartInfo p = partInfos[i];
                if (p.Disallowed || p.Requested || p.SwitchSkipped || p.TargetDef == null || p.PlacementInvalid || !p.Unlocked) continue;
                if (p.TargetDef == p.CurrentDef && SameElement(p, material)) continue;
                if (p.TargetValidMaterials != null && p.TargetValidMaterials.Contains(material)) count++;
            }
            return count;
        }

        private static float GetStock(Tag tag)
        {
            if (!tag.IsValid || ClusterManager.Instance == null) return 0f;
            WorldContainer world = ClusterManager.Instance.activeWorld;
            if (world == null || world.worldInventory == null) return 0f;
            return world.worldInventory.GetAmount(tag, includeRelatedWorlds: true);
        }

        private static string FormatMass(float amount)
        {
            if (amount >= 10000f) return (amount / 1000f).ToString("0.#") + "吨";
            return Mathf.FloorToInt(amount) + " kg";
        }

        private static string BuildChipSignature(Tag previewCategory)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append((int)targetMode);
            sb.Append('|');
            sb.Append(previewCategory.Name);
            for (int i = 0; i < visibleMaterials.Count; i++)
            {
                sb.Append('|');
                sb.Append(visibleMaterials[i].Name);
            }
            return sb.ToString();
        }

        private static void OnTargetChipClicked(TargetWireMode mode)
        {
            if (mode == targetMode) return;
            targetMode = mode;
            PlayClickSound();
            if (lastSeed != null) Refresh(lastSeed, WireNetworkTracker.Current);
        }

        private static void OnMaterialChipClicked(Tag tag)
        {
            if (!tag.IsValid) return;
            selectedMaterial = tag;
            selectedMaterialValid = visibleMaterials.Contains(tag);
            PlayClickSound();
            if (lastSeed != null) Refresh(lastSeed, WireNetworkTracker.Current);
        }

        private static void ExecuteRebuildSelected()
        {
            if (!selectedMaterialValid || lastSeed == null) return;
            Tag material = selectedMaterial;
            bool converting = targetMode != TargetWireMode.KeepOriginal;
            WireFamily targetFamily = ModeToFamily(targetMode);

            WireNetworkGraph.TryCollect(lastSeed, workResult);
            List<GameObject> parts = workResult.SnapshotParts();
            int count = 0;
            for (int i = 0; i < parts.Count; i++)
            {
                GameObject part = parts[i];
                if (part == null) continue;

                Reconstructable rc = part.GetComponent<Reconstructable>();
                if (rc == null || !rc.AllowReconstruct || rc.ReconstructRequested) continue;
                if (WireInPlaceUpgradeManager.HasActiveUpgrade(part)) continue;
                Building building = part.GetComponent<Building>();
                if (building == null || building.Def == null) continue;

                if (converting && part.GetComponent<CircuitSwitch>() != null) continue;

                BuildingDef targetDef = building.Def;
                if (converting)
                {
                    bool isBridge = part.GetComponent<WireUtilityNetworkLink>() != null && part.GetComponent<Wire>() == null;
                    targetDef = WireInPlaceUpgradeManager.GetTargetDef(targetFamily, isBridge);
                    if (targetDef == null) continue;
                }

                PrimaryElement pe = part.GetComponent<PrimaryElement>();
                bool samePrefab = targetDef == building.Def;
                if (samePrefab && pe != null && pe.Element != null && pe.Element.tag == material) continue;
                if (!WireNetworkGraph.IsTechUnlocked(targetDef)) continue;
                if (!WireInPlaceUpgradeManager.CanBuildWithMaterial(targetDef, material)) continue;

                if (WireInPlaceUpgradeManager.StartUpgrade(part, targetDef, material))
                {
                    count++;
                }
            }

            if (count > 0)
            {
                PlayClickSound();
                if (lastSeed != null) lastSeed.Trigger(954267658);
                WireNetworkTracker.ForceRefreshNow();
            }
        }

        private static void ExecuteCancelAll()
        {
            if (lastSeed == null) return;
            WireNetworkGraph.TryCollect(lastSeed, workResult);
            List<GameObject> parts = workResult.SnapshotParts();
            int count = 0;
            for (int i = 0; i < parts.Count; i++)
            {
                GameObject part = parts[i];
                if (part == null) continue;
                bool cancelled = false;
                if (WireInPlaceUpgradeManager.CancelUpgrade(part))
                {
                    cancelled = true;
                }
                Reconstructable rc = part.GetComponent<Reconstructable>();
                if (rc != null && rc.ReconstructRequested)
                {
                    rc.CancelReconstructOrder();
                    cancelled = true;
                }
                if (cancelled) count++;
            }

            if (count > 0)
            {
                PlayClickSound();
                WireNetworkTracker.ForceRefreshNow();
            }
        }

        private static void OnLocateMixedClicked()
        {
            WireNetworkTracker.Current.CollectMixedOutlierPositions(mixedOutlierPositions);
            if (mixedOutlierPositions.Count == 0) return;
            Vector3 pos = mixedOutlierPositions[locateMixedIndex % mixedOutlierPositions.Count];
            locateMixedIndex++;
            if (CameraController.Instance != null)
            {
                CameraController.Instance.CameraGoTo(pos, 2f, true);
            }
            PlayClickSound();
        }

        private static void OnToggleCollapseClicked()
        {
            isCollapsed = !isCollapsed;
            PlayClickSound();
            ApplyLayout();
        }

        private static void OnCloseClicked()
        {
            userDismissedForSelection = true;
            PlayClickSound();
            if (root != null) root.SetActive(false);
        }

        private static Camera GetUiCamera()
        {
            if (overlayCanvas == null || overlayCanvas.renderMode == RenderMode.ScreenSpaceOverlay) return null;
            return overlayCanvas.worldCamera;
        }

        private static void UpdateTypeChips(bool converting, WireFamily targetFamily)
        {
            for (int i = 0; i < typeChips.Count; i++)
            {
                TypeChipRefs chip = typeChips[i];
                bool selected = chip.Mode == targetMode;
                Color accent = ModeAccent(chip.Mode);
                if (selected)
                {
                    chip.BorderImg.color = accent;
                    Color bg = Color.Lerp(CardBgColor, accent, 0.32f);
                    bg.a = 1f;
                    chip.InnerImg.color = bg;
                    chip.Label.color = Color.white;
                    chip.Label.fontStyle = FontStyles.Bold;
                }
                else
                {
                    chip.BorderImg.color = CardBorderColor;
                    chip.InnerImg.color = CardBgColor;
                    chip.Label.color = TextMainColor;
                    chip.Label.fontStyle = FontStyles.Normal;
                }
            }

            if (typeHintLabel != null)
            {
                typeHintLabel.text = converting
                    ? $"转为{ModeDisplayName(targetMode)}，开关不变"
                    : "仅更换材料，保持各自线种";
                typeHintLabel.color = converting
                    ? new Color(0.86f, 0.84f, 0.90f, 1f)
                    : TextMutedColor;
            }
        }

        private static void ApplyLayout()
        {
            if (rootRt == null || contentRoot == null) return;

            if (collapseBtnText != null) collapseBtnText.text = isCollapsed ? "+" : "-";
            if (titleText != null)
            {
                titleText.text = isCollapsed ? $"电线批量重建 · {shortSummary}" : "电线批量重建";
            }
            contentRoot.SetActive(!isCollapsed);

            if (isCollapsed)
            {
                rootRt.sizeDelta = new Vector2(PanelWidth, CollapsedHeight);
                Reposition();
                return;
            }

            float innerW = PanelWidth - FrameInset * 2f - ContentMarginX * 2f;
            float y = HeaderHeight + 5f;

            // Summary card
            if (summaryOuterRt != null)
            {
                summaryOuterRt.anchoredPosition = new Vector2(0f, -y);
                summaryOuterRt.sizeDelta = new Vector2(-ContentMarginX * 2f, SummaryHeight);
            }
            y += SummaryHeight + 5f;

            // Mixed wire/bridge family warning card
            if (hasMixedWarning && mixedWarnOuterRt != null)
            {
                mixedWarnOuterRt.gameObject.SetActive(true);
                mixedWarnOuterRt.anchoredPosition = new Vector2(0f, -y);
                mixedWarnOuterRt.sizeDelta = new Vector2(-ContentMarginX * 2f, lastMixedWarnHeight);
                y += lastMixedWarnHeight + 5f;
            }
            else if (mixedWarnOuterRt != null)
            {
                mixedWarnOuterRt.gameObject.SetActive(false);
            }

            // Target wire type header + 3x2 chips
            if (typeHeaderRt != null)
            {
                typeHeaderRt.anchoredPosition = new Vector2(0f, -y);
            }
            if (typeHintRt != null)
            {
                typeHintRt.anchoredPosition = new Vector2(0f, -y);
            }
            y += 17f;

            int typeRows = Mathf.CeilToInt(typeChips.Count / TypeCols);
            float typeGridH = typeRows * TypeCellHeight + Mathf.Max(0, typeRows - 1) * TypeGap;
            if (typeGridRt != null)
            {
                typeGridRt.anchoredPosition = new Vector2(0f, -y);
                typeGridRt.sizeDelta = new Vector2(-ContentMarginX * 2f, typeGridH);
            }
            float typeCellW = (innerW - TypeGap * (TypeCols - 1f)) / TypeCols;
            for (int i = 0; i < typeChips.Count; i++)
            {
                int row = i / (int)TypeCols;
                int col = i % (int)TypeCols;
                typeChips[i].RootRt.anchoredPosition = new Vector2(col * (typeCellW + TypeGap), -row * (TypeCellHeight + TypeGap));
                typeChips[i].RootRt.sizeDelta = new Vector2(typeCellW, TypeCellHeight);
            }
            y += typeGridH + 6f;

            // Material header labels
            if (matHeaderRt != null)
            {
                matHeaderRt.anchoredPosition = new Vector2(0f, -y);
            }
            if (matMassRt != null)
            {
                matMassRt.anchoredPosition = new Vector2(0f, -y);
            }
            y += 17f;

            // Material scroll grid
            int matCount = visibleMaterials.Count;
            int rowCount = matCount <= 0 ? 1 : Mathf.CeilToInt(matCount / MatCols);
            int visibleRows = Mathf.Clamp(rowCount, 1, MatMaxVisibleRows);
            lastVisibleRows = visibleRows;

            float cellW = (innerW - 2f - MatPad * 2f - MatGap * (MatCols - 1f)) / MatCols;
            float gridInnerH = visibleRows * MatCellHeight + (visibleRows - 1) * MatGap + MatPad * 2f;
            float gridOuterH = gridInnerH + 2f;
            if (gridOuterRt != null)
            {
                gridOuterRt.anchoredPosition = new Vector2(0f, -y);
                gridOuterRt.sizeDelta = new Vector2(-ContentMarginX * 2f, gridOuterH);
            }

            if (matContentRt != null)
            {
                float contentH = rowCount * MatCellHeight + (rowCount - 1) * MatGap + MatPad * 2f;
                matContentRt.sizeDelta = new Vector2(0f, contentH);
                matContentRt.anchoredPosition = Vector2.zero;
                for (int i = 0; i < chips.Count; i++)
                {
                    int row = i / (int)MatCols;
                    int col = i % (int)MatCols;
                    float x = MatPad + col * (cellW + MatGap);
                    float top = MatPad + row * (MatCellHeight + MatGap);
                    chips[i].RootRt.anchoredPosition = new Vector2(x, -top);
                    chips[i].RootRt.sizeDelta = new Vector2(cellW, MatCellHeight);
                }
            }

            if (emptyMatLabel != null)
            {
                emptyMatLabel.gameObject.SetActive(visibleMaterials.Count == 0);
                emptyMatLabel.rectTransform.anchoredPosition = new Vector2(0f, -gridInnerH * 0.5f);
            }

            y += gridOuterH + 6f;

            // Status text
            float statusH = Mathf.Max(17f, lastStatusHeight);
            if (statusText != null)
            {
                statusText.rectTransform.anchoredPosition = new Vector2(0f, -y);
                statusText.rectTransform.sizeDelta = new Vector2(-ContentMarginX * 2f, statusH);
            }
            y += statusH + 4f;

            // Primary button
            if (primaryBtn != null)
            {
                primaryBtn.RootRt.anchoredPosition = new Vector2(0f, -y);
                primaryBtn.RootRt.sizeDelta = new Vector2(-ContentMarginX * 2f, 32f);
            }
            y += 32f + 4f;

            // Secondary button
            if (lastHasSecondary && secondaryBtn != null)
            {
                secondaryBtn.RootRt.anchoredPosition = new Vector2(0f, -y);
                secondaryBtn.RootRt.sizeDelta = new Vector2(-ContentMarginX * 2f, 25f);
                y += 25f + 4f;
            }

            // Footnote
            if (footnoteText != null)
            {
                footnoteText.rectTransform.anchoredPosition = new Vector2(0f, -y);
                footnoteText.rectTransform.sizeDelta = new Vector2(-ContentMarginX * 2f, 15f);
            }
            y += 15f + 5f;

            lastContentHeight = y + FrameInset * 2f;
            rootRt.sizeDelta = new Vector2(PanelWidth, lastContentHeight);
            Reposition();
        }

        private static void Reposition()
        {
            if (rootRt == null || !(rootRt.parent is RectTransform canvasRt)) return;

            if (hasCustomPosition)
            {
                Vector2 pos = savedAnchoredPosition;
                ClampPositionToCanvas(canvasRt, ref pos);
                rootRt.anchoredPosition = pos;
                savedAnchoredPosition = pos;
                return;
            }

            float y = -68f;
            float x = 0f;
            float halfW = PanelWidth * 0.5f;
            Rect cr = canvasRt.rect;
            if (CircuitPowerChartPanel.TryGetPanelLocalBounds(canvasRt, out Rect circuitBounds))
            {
                float minVisibleY = cr.yMin + 96f + lastContentHeight - cr.yMax;
                float belowY = circuitBounds.yMin - 8f - cr.yMax;
                if (belowY >= minVisibleY)
                {
                    // Sit just below the circuit breakdown panel (anchor is top-center).
                    y = belowY;
                }
                else
                {
                    // Not enough vertical room: try sitting to the right of the circuit panel.
                    float centerX = (cr.xMin + cr.xMax) * 0.5f;
                    float leftLocal = circuitBounds.xMax + 12f;
                    if (leftLocal + PanelWidth <= cr.xMax - 16f)
                    {
                        x = leftLocal + halfW - centerX;
                        y = circuitBounds.yMax - cr.yMax;
                    }
                    else
                    {
                        y = Mathf.Max(belowY, minVisibleY);
                    }
                }
            }
            else
            {
                y = -68f;
            }
            if (y > -4f) y = -4f;
            rootRt.anchoredPosition = new Vector2(x, y);
        }

        private static void ClampPositionToCanvas(RectTransform canvasRt, ref Vector2 anchoredPos)
        {
            if (canvasRt == null) return;
            float w = canvasRt.rect.width > 100f ? canvasRt.rect.width : Screen.width;
            float halfW = PanelWidth * 0.5f;

            float minX = -w * 0.5f - halfW + 120f;
            float maxX = w * 0.5f + halfW - 120f;
            anchoredPos.x = Mathf.Clamp(anchoredPos.x, minX, maxX);
            float minY = canvasRt.rect.yMin + HeaderHeight - canvasRt.rect.yMax;
            anchoredPos.y = Mathf.Clamp(anchoredPos.y, minY, -4f);
        }

        private static void EnsureCreated()
        {
            if (root != null) return;
            if (GameScreenManager.Instance == null || GameScreenManager.Instance.ssOverlayCanvas == null) return;

            if (cachedFont == null)
            {
                LocText sample = Object.FindFirstObjectByType<LocText>(FindObjectsInactive.Include);
                if (sample != null) cachedFont = sample.font;
            }

            GameObject canvasGo = GameScreenManager.Instance.ssOverlayCanvas;
            overlayCanvas = canvasGo.GetComponent<Canvas>();

            root = new GameObject("OniUtils_WireRebuildPanel", typeof(RectTransform), typeof(Image));
            root.transform.SetParent(canvasGo.transform, false);
            rootRt = root.GetComponent<RectTransform>();
            rootRt.anchorMin = new Vector2(0.5f, 1f);
            rootRt.anchorMax = new Vector2(0.5f, 1f);
            rootRt.pivot = new Vector2(0.5f, 1f);
            rootRt.anchoredPosition = new Vector2(0f, -68f);
            rootRt.sizeDelta = new Vector2(PanelWidth, 260f);

            Image frame = root.GetComponent<Image>();
            frame.color = FrameBorderColor;
            frame.raycastTarget = true;

            GameObject body = CreatePanel("Body", root.transform, BodyBgColor);
            body.GetComponent<Image>().raycastTarget = true;
            RectTransform bodyRt = body.GetComponent<RectTransform>();
            bodyRt.anchorMin = Vector2.zero;
            bodyRt.anchorMax = Vector2.one;
            bodyRt.offsetMin = new Vector2(FrameInset, FrameInset);
            bodyRt.offsetMax = new Vector2(-FrameInset, -FrameInset);

            // Header
            GameObject header = CreatePanel("Header", body.transform, HeaderBgColor);
            header.GetComponent<Image>().raycastTarget = true;
            header.AddComponent<WirePanelDragHandler>();
            RectTransform hRt = header.GetComponent<RectTransform>();
            hRt.anchorMin = new Vector2(0f, 1f);
            hRt.anchorMax = new Vector2(1f, 1f);
            hRt.pivot = new Vector2(0.5f, 1f);
            hRt.anchoredPosition = Vector2.zero;
            hRt.sizeDelta = new Vector2(0f, HeaderHeight);

            GameObject headerLine = CreatePanel("HeaderDivider", header.transform, HeaderDividerColor);
            headerLine.GetComponent<Image>().raycastTarget = false;
            RectTransform hlRt = headerLine.GetComponent<RectTransform>();
            hlRt.anchorMin = new Vector2(0f, 0f);
            hlRt.anchorMax = new Vector2(1f, 0f);
            hlRt.offsetMin = Vector2.zero;
            hlRt.offsetMax = new Vector2(0f, 1f);

            titleText = CreateLabel("Title", header.transform, "电线批量重建", 14.5f, FontStyles.Bold, TextAlignmentOptions.Left, Color.white);
            titleText.textWrappingMode = TextWrappingModes.NoWrap;
            titleText.overflowMode = TextOverflowModes.Ellipsis;
            RectTransform tRt = titleText.rectTransform;
            tRt.anchorMin = new Vector2(0f, 0f);
            tRt.anchorMax = new Vector2(1f, 1f);
            tRt.offsetMin = new Vector2(12f, 0f);
            tRt.offsetMax = new Vector2(-74f, 0f);

            ButtonRefs collapseBtn = CreateBorderedButton("CollapseBtn", header.transform, BtnDefaultColor, HeaderDividerColor, "-", 15f, OnToggleCollapseClicked);
            RectTransform clRt = collapseBtn.RootRt;
            clRt.anchorMin = new Vector2(1f, 0.5f);
            clRt.anchorMax = new Vector2(1f, 0.5f);
            clRt.pivot = new Vector2(1f, 0.5f);
            clRt.anchoredPosition = new Vector2(-38f, 0f);
            clRt.sizeDelta = new Vector2(26f, 25f);
            collapseBtnText = collapseBtn.Label;

            ButtonRefs closeBtn = CreateBorderedButton("CloseBtn", header.transform, CloseBtnColor, HeaderDividerColor, "×", 16f, OnCloseClicked);
            RectTransform cRt = closeBtn.RootRt;
            cRt.anchorMin = new Vector2(1f, 0.5f);
            cRt.anchorMax = new Vector2(1f, 0.5f);
            cRt.pivot = new Vector2(1f, 0.5f);
            cRt.anchoredPosition = new Vector2(-8f, 0f);
            cRt.sizeDelta = new Vector2(26f, 25f);

            // Content container (everything below header)
            contentRoot = new GameObject("Content", typeof(RectTransform));
            contentRoot.transform.SetParent(body.transform, false);
            RectTransform crRt = contentRoot.GetComponent<RectTransform>();
            crRt.anchorMin = Vector2.zero;
            crRt.anchorMax = Vector2.one;
            crRt.offsetMin = Vector2.zero;
            crRt.offsetMax = Vector2.zero;

            // Summary card
            GameObject summaryOuter = CreatePanel("SummaryOuter", contentRoot.transform, CardBorderColor);
            summaryOuter.GetComponent<Image>().raycastTarget = false;
            summaryOuterRt = summaryOuter.GetComponent<RectTransform>();
            summaryOuterRt.anchorMin = new Vector2(0f, 1f);
            summaryOuterRt.anchorMax = new Vector2(1f, 1f);
            summaryOuterRt.pivot = new Vector2(0.5f, 1f);

            GameObject summaryInner = CreatePanel("SummaryInner", summaryOuter.transform, CardBgColor);
            summaryInner.GetComponent<Image>().raycastTarget = false;
            RectTransform siRt = summaryInner.GetComponent<RectTransform>();
            siRt.anchorMin = Vector2.zero;
            siRt.anchorMax = Vector2.one;
            siRt.offsetMin = new Vector2(1f, 1f);
            siRt.offsetMax = new Vector2(-1f, -1f);

            GameObject dotGo = CreatePanel("Dot", summaryInner.transform, Color.white);
            dotGo.GetComponent<Image>().raycastTarget = false;
            summaryDot = dotGo.GetComponent<Image>();
            RectTransform dotRt = dotGo.GetComponent<RectTransform>();
            dotRt.anchorMin = new Vector2(0f, 0.5f);
            dotRt.anchorMax = new Vector2(0f, 0.5f);
            dotRt.pivot = new Vector2(0f, 0.5f);
            dotRt.anchoredPosition = new Vector2(10f, 0f);
            dotRt.sizeDelta = new Vector2(8f, 8f);

            summaryText = CreateLabel("SummaryText", summaryInner.transform, "", 12f, FontStyles.Normal, TextAlignmentOptions.MidlineLeft, TextMainColor);
            summaryText.textWrappingMode = TextWrappingModes.NoWrap;
            summaryText.overflowMode = TextOverflowModes.Ellipsis;
            RectTransform stRt = summaryText.rectTransform;
            stRt.anchorMin = Vector2.zero;
            stRt.anchorMax = Vector2.one;
            stRt.offsetMin = new Vector2(24f, 0f);
            stRt.offsetMax = new Vector2(-8f, 0f);

            // Mixed wire/bridge family warning card
            GameObject mixedWarnOuter = CreatePanel("MixedWarnOuter", contentRoot.transform, WarnCardBorderColor);
            mixedWarnOuter.GetComponent<Image>().raycastTarget = false;
            mixedWarnOuterRt = mixedWarnOuter.GetComponent<RectTransform>();
            mixedWarnOuterRt.anchorMin = new Vector2(0f, 1f);
            mixedWarnOuterRt.anchorMax = new Vector2(1f, 1f);
            mixedWarnOuterRt.pivot = new Vector2(0.5f, 1f);

            GameObject mixedWarnInner = CreatePanel("MixedWarnInner", mixedWarnOuter.transform, WarnCardBgColor);
            mixedWarnInner.GetComponent<Image>().raycastTarget = false;
            RectTransform mwiRt = mixedWarnInner.GetComponent<RectTransform>();
            mwiRt.anchorMin = Vector2.zero;
            mwiRt.anchorMax = Vector2.one;
            mwiRt.offsetMin = new Vector2(1f, 1f);
            mwiRt.offsetMax = new Vector2(-1f, -1f);

            mixedWarnTitle = CreateLabel("MixedWarnTitle", mixedWarnInner.transform, "", 11.5f, FontStyles.Bold, TextAlignmentOptions.MidlineLeft, TextMainColor);
            mixedWarnTitle.textWrappingMode = TextWrappingModes.NoWrap;
            mixedWarnTitle.overflowMode = TextOverflowModes.Ellipsis;
            RectTransform mwtRt = mixedWarnTitle.rectTransform;
            mwtRt.anchorMin = new Vector2(0f, 1f);
            mwtRt.anchorMax = new Vector2(1f, 1f);
            mwtRt.pivot = new Vector2(0.5f, 1f);
            mwtRt.offsetMin = new Vector2(8f, -22f);
            mwtRt.offsetMax = new Vector2(-78f, -3f);

            locateMixedBtn = CreateBorderedButton("LocateMixedBtn", mixedWarnInner.transform, WarnBtnBgColor, WarnBtnBorderColor, "定位", 10f, OnLocateMixedClicked);
            RectTransform lmRt = locateMixedBtn.RootRt;
            lmRt.anchorMin = new Vector2(1f, 1f);
            lmRt.anchorMax = new Vector2(1f, 1f);
            lmRt.pivot = new Vector2(1f, 1f);
            lmRt.anchoredPosition = new Vector2(-6f, -4f);
            lmRt.sizeDelta = new Vector2(68f, 18f);

            mixedWarnBody = CreateLabel("MixedWarnBody", mixedWarnInner.transform, "", 10.8f, FontStyles.Normal, TextAlignmentOptions.TopLeft, TextMainColor);
            mixedWarnBody.lineSpacing = 1.5f;
            RectTransform mwbRt = mixedWarnBody.rectTransform;
            mwbRt.anchorMin = Vector2.zero;
            mwbRt.anchorMax = Vector2.one;
            mwbRt.offsetMin = new Vector2(8f, 5f);
            mwbRt.offsetMax = new Vector2(-8f, -23f);

            mixedWarnOuter.SetActive(false);

            // Target wire type section
            TextMeshProUGUI typeHeaderLbl = CreateLabel("TypeHeader", contentRoot.transform, "目标线种", 12.5f, FontStyles.Bold, TextAlignmentOptions.Left, TextMainColor);
            typeHeaderLbl.textWrappingMode = TextWrappingModes.NoWrap;
            typeHeaderRt = typeHeaderLbl.rectTransform;
            typeHeaderRt.anchorMin = new Vector2(0f, 1f);
            typeHeaderRt.anchorMax = new Vector2(1f, 1f);
            typeHeaderRt.pivot = new Vector2(0.5f, 1f);
            typeHeaderRt.sizeDelta = new Vector2(-ContentMarginX * 2f, 17f);

            typeHintLabel = CreateLabel("TypeHint", contentRoot.transform, "", 10.5f, FontStyles.Normal, TextAlignmentOptions.Right, TextMutedColor);
            typeHintLabel.textWrappingMode = TextWrappingModes.NoWrap;
            typeHintLabel.overflowMode = TextOverflowModes.Ellipsis;
            typeHintRt = typeHintLabel.rectTransform;
            typeHintRt.anchorMin = new Vector2(0f, 1f);
            typeHintRt.anchorMax = new Vector2(1f, 1f);
            typeHintRt.pivot = new Vector2(0.5f, 1f);
            typeHintRt.sizeDelta = new Vector2(-ContentMarginX * 2f, 17f);

            GameObject typeGrid = new GameObject("TypeGrid", typeof(RectTransform));
            typeGrid.transform.SetParent(contentRoot.transform, false);
            typeGridRt = typeGrid.GetComponent<RectTransform>();
            typeGridRt.anchorMin = new Vector2(0f, 1f);
            typeGridRt.anchorMax = new Vector2(1f, 1f);
            typeGridRt.pivot = new Vector2(0.5f, 1f);

            typeChips.Clear();
            for (int i = 0; i < TargetOptions.Length; i++)
            {
                typeChips.Add(CreateTypeChip(typeGridRt, TargetOptions[i]));
            }

            // Material header labels
            TextMeshProUGUI matHeader = CreateLabel("MatHeader", contentRoot.transform, "重建材料", 12.5f, FontStyles.Bold, TextAlignmentOptions.Left, TextMainColor);
            matHeader.textWrappingMode = TextWrappingModes.NoWrap;
            matHeaderLabel = matHeader;
            matHeaderRt = matHeader.rectTransform;
            matHeaderRt.anchorMin = new Vector2(0f, 1f);
            matHeaderRt.anchorMax = new Vector2(1f, 1f);
            matHeaderRt.pivot = new Vector2(0.5f, 1f);
            matHeaderRt.sizeDelta = new Vector2(-ContentMarginX * 2f, 17f);

            matMassLabel = CreateLabel("MatMass", contentRoot.transform, "", 11f, FontStyles.Normal, TextAlignmentOptions.Right, TextMutedColor);
            matMassLabel.textWrappingMode = TextWrappingModes.NoWrap;
            matMassRt = matMassLabel.rectTransform;
            matMassRt.anchorMin = new Vector2(0f, 1f);
            matMassRt.anchorMax = new Vector2(1f, 1f);
            matMassRt.pivot = new Vector2(0.5f, 1f);
            matMassRt.sizeDelta = new Vector2(-ContentMarginX * 2f, 17f);
            matMassRt.anchoredPosition = Vector2.zero;

            // Material scroll grid
            GameObject gridOuter = CreatePanel("MatGridOuter", contentRoot.transform, ScrollBorderColor);
            gridOuter.GetComponent<Image>().raycastTarget = true;
            gridOuterRt = gridOuter.GetComponent<RectTransform>();
            gridOuterRt.anchorMin = new Vector2(0f, 1f);
            gridOuterRt.anchorMax = new Vector2(1f, 1f);
            gridOuterRt.pivot = new Vector2(0.5f, 1f);

            GameObject scrollObj = new GameObject("MatScroll", typeof(RectTransform), typeof(Image), typeof(Mask), typeof(ScrollRect));
            scrollObj.transform.SetParent(gridOuter.transform, false);
            RectTransform scRt = scrollObj.GetComponent<RectTransform>();
            scRt.anchorMin = Vector2.zero;
            scRt.anchorMax = Vector2.one;
            scRt.offsetMin = new Vector2(1f, 1f);
            scRt.offsetMax = new Vector2(-1f, -1f);
            Image scImg = scrollObj.GetComponent<Image>();
            scImg.color = ScrollBgColor;
            scImg.raycastTarget = true;
            Mask scMask = scrollObj.GetComponent<Mask>();
            scMask.showMaskGraphic = true;

            GameObject contentObj = new GameObject("MatContent", typeof(RectTransform));
            contentObj.transform.SetParent(scrollObj.transform, false);
            matContentRt = contentObj.GetComponent<RectTransform>();
            matContentRt.anchorMin = new Vector2(0f, 1f);
            matContentRt.anchorMax = new Vector2(1f, 1f);
            matContentRt.pivot = new Vector2(0.5f, 1f);
            matContentRt.anchoredPosition = Vector2.zero;
            matContentRt.sizeDelta = new Vector2(0f, 0f);

            matScroll = scrollObj.GetComponent<ScrollRect>();
            matScroll.viewport = scRt;
            matScroll.content = matContentRt;
            matScroll.horizontal = false;
            matScroll.vertical = true;
            matScroll.movementType = ScrollRect.MovementType.Clamped;
            matScroll.scrollSensitivity = 22f;

            emptyMatLabel = CreateLabel("EmptyMat", scrollObj.transform, "暂无已发现的可用材料", 11.5f, FontStyles.Normal, TextAlignmentOptions.Center, TextMutedColor);
            emptyMatLabel.rectTransform.anchorMin = new Vector2(0f, 1f);
            emptyMatLabel.rectTransform.anchorMax = new Vector2(1f, 1f);
            emptyMatLabel.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            emptyMatLabel.rectTransform.sizeDelta = new Vector2(-12f, 24f);

            // Status line
            statusText = CreateLabel("Status", contentRoot.transform, "", 11.2f, FontStyles.Normal, TextAlignmentOptions.TopLeft, TextMainColor);
            statusText.lineSpacing = 2f;
            statusText.rectTransform.anchorMin = new Vector2(0f, 1f);
            statusText.rectTransform.anchorMax = new Vector2(1f, 1f);
            statusText.rectTransform.pivot = new Vector2(0.5f, 1f);

            // Action buttons
            primaryBtn = CreateBorderedButton("PrimaryBtn", contentRoot.transform, BtnActiveTealColor, BtnActiveTealBorder, "重建全部相连", 13.5f, null);
            primaryBtn.RootRt.anchorMin = new Vector2(0f, 1f);
            primaryBtn.RootRt.anchorMax = new Vector2(1f, 1f);
            primaryBtn.RootRt.pivot = new Vector2(0.5f, 1f);

            secondaryBtn = CreateBorderedButton("SecondaryBtn", contentRoot.transform, BtnDefaultColor, HeaderDividerColor, "取消已下达的重建", 11.5f, null);
            secondaryBtn.RootRt.anchorMin = new Vector2(0f, 1f);
            secondaryBtn.RootRt.anchorMax = new Vector2(1f, 1f);
            secondaryBtn.RootRt.pivot = new Vector2(0.5f, 1f);
            secondaryBtn.Root.SetActive(false);

            footnoteText = CreateLabel("Footnote", contentRoot.transform, "", 10.5f, FontStyles.Normal, TextAlignmentOptions.Left, TextMutedColor);
            footnoteText.textWrappingMode = TextWrappingModes.NoWrap;
            footnoteText.overflowMode = TextOverflowModes.Ellipsis;
            footnoteText.rectTransform.anchorMin = new Vector2(0f, 1f);
            footnoteText.rectTransform.anchorMax = new Vector2(1f, 1f);
            footnoteText.rectTransform.pivot = new Vector2(0.5f, 1f);

            root.SetActive(false);
        }

        private static TypeChipRefs CreateTypeChip(Transform parent, TargetOptionDef opt)
        {
            GameObject borderGo = CreatePanel("TypeChip_" + opt.Mode, parent, CardBorderColor);
            borderGo.GetComponent<Image>().raycastTarget = false;
            RectTransform rt = borderGo.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);

            GameObject innerGo = CreatePanel("Inner", borderGo.transform, CardBgColor);
            RectTransform inRt = innerGo.GetComponent<RectTransform>();
            inRt.anchorMin = Vector2.zero;
            inRt.anchorMax = Vector2.one;
            inRt.offsetMin = new Vector2(1f, 1f);
            inRt.offsetMax = new Vector2(-1f, -1f);
            Image innerImg = innerGo.GetComponent<Image>();
            innerImg.raycastTarget = true;

            Button btn = innerGo.AddComponent<Button>();
            btn.targetGraphic = innerImg;
            ApplyButtonVisuals(btn);
            TargetWireMode clickMode = opt.Mode;
            btn.onClick.AddListener(() => OnTargetChipClicked(clickMode));

            TextMeshProUGUI lbl = CreateLabel("Label", innerGo.transform, opt.Label, 10.5f, FontStyles.Normal, TextAlignmentOptions.Center, TextMainColor);
            lbl.textWrappingMode = TextWrappingModes.NoWrap;
            lbl.overflowMode = TextOverflowModes.Ellipsis;
            StretchFull(lbl.rectTransform);

            return new TypeChipRefs
            {
                Mode = opt.Mode,
                RootRt = rt,
                BorderImg = borderGo.GetComponent<Image>(),
                InnerImg = innerImg,
                Btn = btn,
                Label = lbl
            };
        }

        private static void ApplyFontToExisting()
        {
            if (titleText != null) titleText.font = cachedFont;
            if (collapseBtnText != null) collapseBtnText.font = cachedFont;
            if (summaryText != null) summaryText.font = cachedFont;
            if (mixedWarnTitle != null) mixedWarnTitle.font = cachedFont;
            if (mixedWarnBody != null) mixedWarnBody.font = cachedFont;
            if (locateMixedBtn != null && locateMixedBtn.Label != null) locateMixedBtn.Label.font = cachedFont;
            if (matHeaderLabel != null) matHeaderLabel.font = cachedFont;
            if (typeHintLabel != null) typeHintLabel.font = cachedFont;
            if (matMassLabel != null) matMassLabel.font = cachedFont;
            if (statusText != null) statusText.font = cachedFont;
            if (footnoteText != null) footnoteText.font = cachedFont;
            if (emptyMatLabel != null) emptyMatLabel.font = cachedFont;
            if (primaryBtn != null && primaryBtn.Label != null) primaryBtn.Label.font = cachedFont;
            if (secondaryBtn != null && secondaryBtn.Label != null) secondaryBtn.Label.font = cachedFont;
            for (int i = 0; i < typeChips.Count; i++)
            {
                if (typeChips[i].Label != null) typeChips[i].Label.font = cachedFont;
            }
            for (int i = 0; i < chips.Count; i++)
            {
                if (chips[i].NameText != null) chips[i].NameText.font = cachedFont;
                if (chips[i].StockText != null) chips[i].StockText.font = cachedFont;
            }
        }

        private static void RebuildMaterialChips(bool sandboxLike)
        {
            for (int i = 0; i < chips.Count; i++)
            {
                if (chips[i].Root != null) Object.Destroy(chips[i].Root);
            }
            chips.Clear();
            if (matContentRt == null) return;

            for (int i = 0; i < visibleMaterials.Count; i++)
            {
                ChipRefs chip = CreateMaterialChip(visibleMaterials[i]);
                chips.Add(chip);
            }

            if (matScroll != null)
            {
                matScroll.verticalNormalizedPosition = 1f;
            }
        }

        private static ChipRefs CreateMaterialChip(Tag tag)
        {
            ChipRefs chip = new ChipRefs { Tag = tag };

            GameObject borderGo = CreatePanel("MatChip", matContentRt, CardBorderColor);
            borderGo.GetComponent<Image>().raycastTarget = false;
            chip.Root = borderGo;
            chip.RootRt = borderGo.GetComponent<RectTransform>();
            chip.RootRt.anchorMin = new Vector2(0f, 1f);
            chip.RootRt.anchorMax = new Vector2(0f, 1f);
            chip.RootRt.pivot = new Vector2(0f, 1f);
            chip.BorderImg = borderGo.GetComponent<Image>();

            GameObject innerGo = CreatePanel("Inner", borderGo.transform, CardBgColor);
            RectTransform inRt = innerGo.GetComponent<RectTransform>();
            inRt.anchorMin = Vector2.zero;
            inRt.anchorMax = Vector2.one;
            inRt.offsetMin = new Vector2(1f, 1f);
            inRt.offsetMax = new Vector2(-1f, -1f);
            chip.InnerImg = innerGo.GetComponent<Image>();
            chip.InnerImg.raycastTarget = true;

            Button btn = innerGo.AddComponent<Button>();
            btn.targetGraphic = chip.InnerImg;
            ApplyButtonVisuals(btn);
            chip.Btn = btn;
            Tag clickTag = tag;
            btn.onClick.AddListener(() => OnMaterialChipClicked(clickTag));

            GameObject iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            iconGo.transform.SetParent(innerGo.transform, false);
            chip.IconImg = iconGo.GetComponent<Image>();
            chip.IconImg.raycastTarget = false;
            chip.IconImg.preserveAspect = true;
            RectTransform irt = iconGo.GetComponent<RectTransform>();
            irt.anchorMin = new Vector2(0f, 0.5f);
            irt.anchorMax = new Vector2(0f, 0.5f);
            irt.pivot = new Vector2(0f, 0.5f);
            irt.anchoredPosition = new Vector2(4f, 0f);
            irt.sizeDelta = new Vector2(17f, 17f);

            chip.NameText = CreateLabel("Name", innerGo.transform, string.Empty, 10.8f, FontStyles.Normal, TextAlignmentOptions.MidlineLeft, TextMainColor);
            chip.NameText.textWrappingMode = TextWrappingModes.NoWrap;
            chip.NameText.overflowMode = TextOverflowModes.Ellipsis;
            RectTransform nrt = chip.NameText.rectTransform;
            nrt.anchorMin = Vector2.zero;
            nrt.anchorMax = Vector2.one;
            nrt.offsetMin = new Vector2(24f, 0f);
            nrt.offsetMax = new Vector2(-48f, 0f);

            chip.StockText = CreateLabel("Stock", innerGo.transform, string.Empty, 10f, FontStyles.Normal, TextAlignmentOptions.MidlineRight, TextMutedColor);
            chip.StockText.textWrappingMode = TextWrappingModes.NoWrap;
            RectTransform srt = chip.StockText.rectTransform;
            srt.anchorMin = new Vector2(1f, 0.5f);
            srt.anchorMax = new Vector2(1f, 0.5f);
            srt.pivot = new Vector2(1f, 0.5f);
            srt.anchoredPosition = new Vector2(-5f, 0f);
            srt.sizeDelta = new Vector2(46f, 17f);

            return chip;
        }

        private static void UpdateMaterialChips(bool sandboxLike)
        {
            float requiredMass = currentRequiredMass;
            for (int i = 0; i < chips.Count; i++)
            {
                ChipRefs chip = chips[i];
                Tag tag = chip.Tag;
                bool selected = selectedMaterialValid && chip.Tag == selectedMaterial;
                float stock = GetStock(tag);
                bool enough = sandboxLike || stock >= requiredMass;

                chip.NameText.text = GetMaterialDisplayName(tag);
                chip.StockText.text = FormatMass(stock);
                chip.StockText.color = enough ? TextOkColor : TextWarnColor;

                var iconInfo = Def.GetUISprite(tag);
                if (iconInfo != null && iconInfo.first != null)
                {
                    chip.IconImg.sprite = iconInfo.first;
                    Color ic = iconInfo.second;
                    ic.a = enough ? 1f : 0.45f;
                    chip.IconImg.color = ic;
                }
                else
                {
                    chip.IconImg.sprite = null;
                    chip.IconImg.color = enough ? new Color(0.65f, 0.65f, 0.70f, 1f) : new Color(0.4f, 0.4f, 0.45f, 0.6f);
                }

                if (selected)
                {
                    chip.BorderImg.color = BtnActiveTealBorder;
                    chip.InnerImg.color = BtnActiveTealColor;
                    chip.NameText.color = Color.white;
                }
                else
                {
                    chip.BorderImg.color = CardBorderColor;
                    chip.InnerImg.color = CardBgColor;
                    chip.NameText.color = enough ? TextMainColor : new Color(0.62f, 0.60f, 0.66f, 1f);
                }
            }
        }

        private static string GetMaterialDisplayName(Tag tag)
        {
            Element el = ElementLoader.GetElement(tag);
            if (el != null && !string.IsNullOrEmpty(el.name)) return el.name;
            string proper = tag.ProperName();
            return string.IsNullOrEmpty(proper) ? tag.Name : proper;
        }

        private static void ConfigureButton(ButtonRefs btn, string text, Color bg, Color border, bool interactable, UnityEngine.Events.UnityAction onClick)
        {
            if (btn == null) return;
            btn.Btn.onClick.RemoveAllListeners();
            btn.Label.text = text;
            btn.Label.color = interactable ? Color.white : new Color(0.62f, 0.59f, 0.66f, 1f);
            btn.InnerImg.color = bg;
            btn.BorderImg.color = border;
            btn.Btn.interactable = interactable;
            if (interactable && onClick != null) btn.Btn.onClick.AddListener(onClick);
        }

        private static void PlayClickSound()
        {
            string sound = GlobalAssets.GetSound("HUD_Click");
            if (!string.IsNullOrEmpty(sound)) KMonoBehaviour.PlaySound(sound);
        }

        private sealed class WirePanelDragHandler : MonoBehaviour, IPointerDownHandler, IDragHandler
        {
            private Vector2 dragOffset;

            public void OnPointerDown(PointerEventData eventData)
            {
                if (eventData.button != PointerEventData.InputButton.Left || rootRt == null) return;
                RectTransform parentRt = rootRt.parent as RectTransform;
                if (parentRt != null && RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    parentRt, eventData.position, eventData.pressEventCamera, out Vector2 localPt))
                {
                    dragOffset = rootRt.anchoredPosition - localPt;
                }
            }

            public void OnDrag(PointerEventData eventData)
            {
                if (eventData.button != PointerEventData.InputButton.Left || rootRt == null) return;
                RectTransform parentRt = rootRt.parent as RectTransform;
                if (parentRt == null || !RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    parentRt, eventData.position, eventData.pressEventCamera, out Vector2 localPt)) return;

                Vector2 pos = localPt + dragOffset;
                ClampPositionToCanvas(parentRt, ref pos);
                rootRt.anchoredPosition = pos;
                savedAnchoredPosition = pos;
                hasCustomPosition = true;
            }
        }

        private static void ApplyButtonVisuals(Button btn)
        {
            ColorBlock cb = btn.colors;
            cb.normalColor = new Color(0.86f, 0.86f, 0.86f, 1f);
            cb.highlightedColor = Color.white;
            cb.pressedColor = new Color(0.70f, 0.70f, 0.70f, 1f);
            cb.disabledColor = new Color(0.55f, 0.55f, 0.55f, 0.7f);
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

        private static ButtonRefs CreateBorderedButton(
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
            if (onClick != null) btn.onClick.AddListener(onClick);

            TextMeshProUGUI lbl = CreateLabel("Label", innerGo.transform, labelText, fontSize, FontStyles.Bold, TextAlignmentOptions.Center, Color.white);
            StretchFull(lbl.rectTransform);

            return new ButtonRefs
            {
                Root = borderGo,
                RootRt = borderGo.GetComponent<RectTransform>(),
                BorderImg = borderGo.GetComponent<Image>(),
                InnerImg = innerGo.GetComponent<Image>(),
                Btn = btn,
                Label = lbl
            };
        }
    }
}
