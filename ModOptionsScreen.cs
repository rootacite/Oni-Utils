using System;
using System.Collections;
using System.Reflection;
using HarmonyLib;
using KMod;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace OniUtils
{
    /// <summary>
    /// Adds a native-styled "选项" button to the Oni-Utils row in the main menu Mods screen
    /// (aligned with PLib mods to the left of the enabled checkbox) and opens a compact,
    /// ONI-styled modal options dialog with zero external dependencies.
    /// </summary>
    public sealed class ModOptionsModalScreen : KModalScreen
    {
        // Dark slate / plum palette matching ONI & PLib mod options dialogs
        private static readonly Color FrameBorderColor = new Color(0.08f, 0.08f, 0.11f, 0.98f);
        private static readonly Color BodyBgColor = new Color(0.155f, 0.165f, 0.21f, 0.99f);
        private static readonly Color HeaderBgColor = new Color(0.369f, 0.220f, 0.314f, 1f);
        private static readonly Color HeaderDividerColor = new Color(0.50f, 0.32f, 0.44f, 1f);
        private static readonly Color RowBgColor = new Color(0.195f, 0.205f, 0.258f, 1f);
        private static readonly Color RowBorderColor = new Color(0.285f, 0.295f, 0.365f, 1f);

        private static readonly Color NeutralBtnBg = new Color(0.265f, 0.280f, 0.340f, 1f);
        private static readonly Color NeutralBtnBorder = new Color(0.41f, 0.43f, 0.51f, 1f);
        private static readonly Color PrimaryBtnBg = new Color(0.49f, 0.24f, 0.36f, 1f);
        private static readonly Color PrimaryBtnBorder = new Color(0.70f, 0.39f, 0.53f, 1f);
        private static readonly Color CloseBtnBg = new Color(0.24f, 0.14f, 0.20f, 1f);

        private static readonly Color TextMainColor = new Color(0.95f, 0.94f, 0.97f, 1f);
        private static readonly Color TextMutedColor = new Color(0.70f, 0.72f, 0.78f, 1f);

        private const float DialogWidth = 420f;
        private const float DialogHeight = 446f;
        private const float FrameInset = 2f;
        private const float HeaderHeight = 32f;
        private const float OptionCardHeight = 84f;
        private const float OptionCardSpacing = 8f;

        private sealed class OptionRowBinding
        {
            public Func<bool> Getter;
            public Action<bool> Setter;
            public MultiToggle NativeToggle;
            public Image FallbackBg;
            public Image FallbackBorder;
            public TextMeshProUGUI FallbackLabel;
        }

        private static ModOptionsModalScreen activeInstance;

        private TMP_FontAsset fontAsset;
        private ModConfigData draft;
        private readonly System.Collections.Generic.List<OptionRowBinding> optionRows =
            new System.Collections.Generic.List<OptionRowBinding>();

        public static void Show(ModsScreen modsScreen)
        {
            if (activeInstance != null)
            {
                activeInstance.transform.SetAsLastSibling();
                return;
            }

            TMP_FontAsset font = ResolveFont(modsScreen);
            Transform parent = modsScreen != null
                ? modsScreen.transform
                : (Global.Instance != null && Global.Instance.globalCanvas != null
                    ? Global.Instance.globalCanvas.transform
                    : null);

            if (parent == null)
            {
                Debug.LogWarning("[Oni-Utils] Cannot open mod options dialog: no valid parent canvas.");
                return;
            }

            GameObject go = new GameObject("OniUtils_ModOptionsModal", typeof(RectTransform));
            go.SetActive(false);
            go.transform.SetParent(parent, false);

            RectTransform rootRt = go.GetComponent<RectTransform>();
            rootRt.anchorMin = Vector2.zero;
            rootRt.anchorMax = Vector2.one;
            rootRt.offsetMin = Vector2.zero;
            rootRt.offsetMax = Vector2.zero;

            ModOptionsModalScreen modal = go.AddComponent<ModOptionsModalScreen>();
            modal.pause = false;
            modal.canBackoutWithRightClick = true;
            modal.fontAsset = font;
            modal.draft = ModConfig.Current.Clone();
            modal.BuildUI(modsScreen);

            activeInstance = modal;
            go.SetActive(true);
            go.transform.SetAsLastSibling();
            modal.Activate();
        }

        private static TMP_FontAsset ResolveFont(ModsScreen modsScreen)
        {
            if (modsScreen != null)
            {
                LocText loc = modsScreen.GetComponentInChildren<LocText>(true);
                if (loc != null && loc.font != null)
                {
                    return loc.font;
                }
            }

            return TMP_Settings.defaultFontAsset;
        }

        private static MultiToggle FindCheckboxTemplate(ModsScreen modsScreen)
        {
            if (modsScreen == null)
            {
                return null;
            }

            FieldInfo entryPrefabField = AccessTools.Field(typeof(ModsScreen), "entryPrefab");
            if (entryPrefabField?.GetValue(modsScreen) is GameObject entryPrefab)
            {
                HierarchyReferences refs = entryPrefab.GetComponent<HierarchyReferences>();
                if (refs != null)
                {
                    return refs.GetReference<MultiToggle>("EnabledToggle");
                }
            }

            return null;
        }

        private static KButton FindManageButtonTemplate(ModsScreen modsScreen)
        {
            if (modsScreen == null)
            {
                return null;
            }

            FieldInfo entryPrefabField = AccessTools.Field(typeof(ModsScreen), "entryPrefab");
            if (entryPrefabField?.GetValue(modsScreen) is GameObject entryPrefab)
            {
                HierarchyReferences refs = entryPrefab.GetComponent<HierarchyReferences>();
                if (refs != null)
                {
                    return refs.GetReference<KButton>("ManageButton");
                }
            }

            return null;
        }

        protected override void OnDeactivate()
        {
            if (activeInstance == this)
            {
                activeInstance = null;
            }

            base.OnDeactivate();
            if (gameObject != null)
            {
                Destroy(gameObject);
            }
        }

        private void BuildUI(ModsScreen modsScreen)
        {
            MultiToggle checkboxTemplate = FindCheckboxTemplate(modsScreen);
            KButton manageBtnTemplate = FindManageButtonTemplate(modsScreen);

            // Outer dark border frame
            GameObject frameGo = CreateUIObject("Frame", transform);
            RectTransform frameRt = frameGo.GetComponent<RectTransform>();
            frameRt.anchorMin = new Vector2(0.5f, 0.5f);
            frameRt.anchorMax = new Vector2(0.5f, 0.5f);
            frameRt.pivot = new Vector2(0.5f, 0.5f);
            frameRt.sizeDelta = new Vector2(DialogWidth, DialogHeight);
            frameRt.anchoredPosition = Vector2.zero;
            frameGo.AddComponent<Image>().color = FrameBorderColor;

            // Body background
            GameObject bodyGo = CreateUIObject("Body", frameGo.transform);
            RectTransform bodyRt = bodyGo.GetComponent<RectTransform>();
            bodyRt.anchorMin = Vector2.zero;
            bodyRt.anchorMax = Vector2.one;
            bodyRt.offsetMin = new Vector2(FrameInset, FrameInset);
            bodyRt.offsetMax = new Vector2(-FrameInset, -FrameInset);
            bodyGo.AddComponent<Image>().color = BodyBgColor;

            // Header bar
            GameObject headerGo = CreateUIObject("Header", bodyGo.transform);
            RectTransform headerRt = headerGo.GetComponent<RectTransform>();
            headerRt.anchorMin = new Vector2(0f, 1f);
            headerRt.anchorMax = new Vector2(1f, 1f);
            headerRt.pivot = new Vector2(0.5f, 1f);
            headerRt.anchoredPosition = Vector2.zero;
            headerRt.sizeDelta = new Vector2(0f, HeaderHeight);
            headerGo.AddComponent<Image>().color = HeaderBgColor;

            TextMeshProUGUI titleText = CreateText(
                headerGo.transform,
                "Title",
                "Oni-Utils的选项",
                15f,
                TextMainColor,
                TextAlignmentOptions.Center,
                FontStyles.Normal);
            RectTransform titleRt = titleText.rectTransform;
            titleRt.anchorMin = Vector2.zero;
            titleRt.anchorMax = Vector2.one;
            titleRt.offsetMin = new Vector2(32f, 0f);
            titleRt.offsetMax = new Vector2(-32f, 0f);

            // Header close button (outer RectTransform is positioned cleanly!)
            CreateFlatButton(
                headerGo.transform,
                "CloseButton",
                "×",
                16f,
                CloseBtnBg,
                HeaderDividerColor,
                TextMainColor,
                new Vector2(1f, 0.5f),
                new Vector2(1f, 0.5f),
                new Vector2(1f, 0.5f),
                new Vector2(-4f, 0f),
                new Vector2(24f, 24f),
                Deactivate,
                out _,
                out _,
                out _);

            // Subtitle (mirrors PLib's compact mod version/info header)
            string version = ResolveModVersion();
            TextMeshProUGUI versionText = CreateText(
                bodyGo.transform,
                "VersionInfo",
                string.IsNullOrEmpty(version) ? "修改后即时生效，无需重启" : $"模组版本：{version}  ·  修改后即时生效",
                12.5f,
                TextMutedColor,
                TextAlignmentOptions.Center,
                FontStyles.Normal);
            RectTransform versionRt = versionText.rectTransform;
            versionRt.anchorMin = new Vector2(0f, 1f);
            versionRt.anchorMax = new Vector2(1f, 1f);
            versionRt.pivot = new Vector2(0.5f, 1f);
            versionRt.anchoredPosition = new Vector2(0f, -(HeaderHeight + 12f));
            versionRt.sizeDelta = new Vector2(-28f, 20f);

            // Option row cards
            optionRows.Clear();
            float rowTop = HeaderHeight + 42f;

            BuildOptionRow(
                bodyGo.transform,
                checkboxTemplate,
                "SteamTurbine",
                rowTop,
                "蒸汽涡轮机气压机制",
                "启用后按理想气体分压运行（启动 1000 / 满载 3200 kPa）；关闭即恢复原版温度限制（125°C / 200°C）。",
                () => draft != null && draft.EnableSteamTurbinePressure,
                val => { if (draft != null) draft.EnableSteamTurbinePressure = val; },
                () => draft != null && draft.EnableSteamTurbinePressure
                    ? "当前：已启用气压机制"
                    : "当前：已恢复原版温度机制");
            rowTop += OptionCardHeight + OptionCardSpacing;

            BuildOptionRow(
                bodyGo.transform,
                checkboxTemplate,
                "SmartChoreRouting",
                rowTop,
                "智能任务路由（效用与工艺链）",
                "启用后按通勤、工时与工艺链综合调度任务，优化挖→运→建连贯性与短任务响应；关闭即恢复原版调度。",
                () => draft != null && draft.EnableSmartChoreRouting,
                val => { if (draft != null) draft.EnableSmartChoreRouting = val; },
                () => draft != null && draft.EnableSmartChoreRouting
                    ? "当前：已启用智能任务路由"
                    : "当前：已恢复原版任务调度");
            rowTop += OptionCardHeight + OptionCardSpacing;

            int debugPort = draft != null ? ModConfig.ClampDebugServerPort(draft.DebugServerPort) : ModConfig.DefaultDebugServerPort;
            BuildOptionRow(
                bodyGo.transform,
                checkboxTemplate,
                "DebugServer",
                rowTop,
                "本地调试与热补丁接口",
                $"仅监听 127.0.0.1:{debugPort}，用于读取算法状态与动态加载热补丁（修改后即时启停）。",
                () => draft != null && draft.EnableDebugServer,
                val => { if (draft != null) draft.EnableDebugServer = val; },
                () => draft != null && draft.EnableDebugServer
                    ? $"当前：已启用（127.0.0.1:{debugPort}）"
                    : "当前：已关闭本地调试接口");

            // Utility row: Reset Defaults (centered, matches PLib style)
            CreateFlatButton(
                bodyGo.transform,
                "ResetButton",
                "重置为默认",
                13f,
                NeutralBtnBg,
                NeutralBtnBorder,
                TextMainColor,
                new Vector2(0.5f, 0f),
                new Vector2(0.5f, 0f),
                new Vector2(0.5f, 0f),
                new Vector2(0f, 54f),
                new Vector2(104f, 30f),
                OnResetDefaults,
                out _,
                out _,
                out _);

            // Primary row: OK + Cancel (centered, matches PLib style)
            bool createdNativeOk = TryCreateNativeOkButton(
                bodyGo.transform,
                manageBtnTemplate,
                new Vector2(-42f, 14f),
                new Vector2(68f, 30f));

            if (!createdNativeOk)
            {
                CreateFlatButton(
                    bodyGo.transform,
                    "SaveButton",
                    "好的",
                    13f,
                    PrimaryBtnBg,
                    PrimaryBtnBorder,
                    TextMainColor,
                    new Vector2(0.5f, 0f),
                    new Vector2(0.5f, 0f),
                    new Vector2(0.5f, 0f),
                    new Vector2(-42f, 14f),
                    new Vector2(68f, 30f),
                    OnSaveAndClose,
                    out _,
                    out _,
                    out _);
            }

            CreateFlatButton(
                bodyGo.transform,
                "CancelButton",
                "取消",
                13f,
                NeutralBtnBg,
                NeutralBtnBorder,
                TextMainColor,
                new Vector2(0.5f, 0f),
                new Vector2(0.5f, 0f),
                new Vector2(0.5f, 0f),
                new Vector2(42f, 14f),
                new Vector2(68f, 30f),
                Deactivate,
                out _,
                out _,
                out _);

            RefreshToggleVisuals();
        }

        private bool TryCreateNativeOkButton(Transform parent, KButton template, Vector2 anchoredPos, Vector2 size)
        {
            if (template == null)
            {
                return false;
            }

            GameObject go = Instantiate(template.gameObject, parent, false);
            go.name = "SaveButton";
            go.SetActive(true);

            LayoutElement le = go.GetComponent<LayoutElement>();
            if (le != null)
            {
                Destroy(le);
            }

            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0f);
            rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = size;
            rt.localScale = Vector3.one;

            LocText loc = go.GetComponentInChildren<LocText>(true);
            if (loc != null)
            {
                loc.text = "好的";
                loc.fontSize = 13f;
                loc.alignment = TextAlignmentOptions.Center;
            }

            ToolTip tt = go.GetComponent<ToolTip>();
            if (tt != null)
            {
                tt.toolTip = "保存设置并关闭";
            }

            KButton btn = go.GetComponent<KButton>();
            if (btn == null)
            {
                Destroy(go);
                return false;
            }

            btn.ClearOnClick();
            btn.isInteractable = true;
            btn.onClick += OnSaveAndClose;
            return true;
        }

        private void BuildOptionRow(
            Transform parent,
            MultiToggle checkboxTemplate,
            string rowKey,
            float topOffset,
            string title,
            string description,
            Func<bool> getter,
            Action<bool> setter,
            Func<string> tooltipGetter)
        {
            OptionRowBinding binding = new OptionRowBinding
            {
                Getter = getter,
                Setter = setter
            };
            optionRows.Add(binding);

            GameObject rowBorderGo = CreateUIObject($"{rowKey}RowBorder", parent);
            RectTransform rowBorderRt = rowBorderGo.GetComponent<RectTransform>();
            rowBorderRt.anchorMin = new Vector2(0f, 1f);
            rowBorderRt.anchorMax = new Vector2(1f, 1f);
            rowBorderRt.pivot = new Vector2(0.5f, 1f);
            rowBorderRt.anchoredPosition = new Vector2(0f, -topOffset);
            rowBorderRt.sizeDelta = new Vector2(-32f, OptionCardHeight);
            rowBorderGo.AddComponent<Image>().color = RowBorderColor;

            GameObject rowGo = CreateUIObject($"{rowKey}Row", rowBorderGo.transform);
            RectTransform rowRt = rowGo.GetComponent<RectTransform>();
            rowRt.anchorMin = Vector2.zero;
            rowRt.anchorMax = Vector2.one;
            rowRt.offsetMin = new Vector2(1f, 1f);
            rowRt.offsetMax = new Vector2(-1f, -1f);
            rowGo.AddComponent<Image>().color = RowBgColor;

            ToolTip rowTooltip = rowGo.AddComponent<ToolTip>();
            rowTooltip.toolTip = $"配置文件：{ModConfig.GetConfigPath()}";

            TextMeshProUGUI optionTitle = CreateText(
                rowGo.transform,
                "OptionTitle",
                title,
                14f,
                TextMainColor,
                TextAlignmentOptions.TopLeft,
                FontStyles.Normal);
            RectTransform titleRt = optionTitle.rectTransform;
            titleRt.anchorMin = new Vector2(0f, 1f);
            titleRt.anchorMax = new Vector2(1f, 1f);
            titleRt.pivot = new Vector2(0f, 1f);
            titleRt.anchoredPosition = new Vector2(14f, -12f);
            titleRt.sizeDelta = new Vector2(-72f, 22f);

            TextMeshProUGUI optionDesc = CreateText(
                rowGo.transform,
                "OptionDesc",
                description,
                12f,
                TextMutedColor,
                TextAlignmentOptions.TopLeft,
                FontStyles.Normal);
            optionDesc.textWrappingMode = TextWrappingModes.Normal;
            RectTransform descRt = optionDesc.rectTransform;
            descRt.anchorMin = new Vector2(0f, 0f);
            descRt.anchorMax = new Vector2(1f, 1f);
            descRt.offsetMin = new Vector2(14f, 10f);
            descRt.offsetMax = new Vector2(-62f, -36f);

            System.Action onToggle = () =>
            {
                bool next = !(binding.Getter != null && binding.Getter());
                binding.Setter?.Invoke(next);
                RefreshToggleVisuals();
            };

            // Native ONI checkbox (cloned from ModsScreen's EnabledToggle)
            if (checkboxTemplate != null)
            {
                GameObject cbGo = Instantiate(checkboxTemplate.gameObject, rowGo.transform, false);
                cbGo.name = $"{rowKey}Checkbox";
                cbGo.SetActive(true);

                LayoutElement le = cbGo.GetComponent<LayoutElement>();
                if (le != null)
                {
                    Destroy(le);
                }

                RectTransform cbRt = cbGo.GetComponent<RectTransform>();
                cbRt.anchorMin = new Vector2(1f, 0.5f);
                cbRt.anchorMax = new Vector2(1f, 0.5f);
                cbRt.pivot = new Vector2(1f, 0.5f);
                cbRt.anchoredPosition = new Vector2(-14f, 0f);
                cbRt.sizeDelta = new Vector2(26f, 26f);
                cbRt.localScale = Vector3.one;

                ToolTip cbTooltip = cbGo.GetComponent<ToolTip>();
                if (cbTooltip != null && tooltipGetter != null)
                {
                    cbTooltip.OnToolTip = tooltipGetter;
                }

                binding.NativeToggle = cbGo.GetComponent<MultiToggle>();
                if (binding.NativeToggle != null)
                {
                    binding.NativeToggle.onClick = onToggle;
                    return;
                }
            }

            // Fallback flat checkbox button if template isn't available
            CreateFlatButton(
                rowGo.transform,
                $"{rowKey}CheckboxFallback",
                "✓",
                14f,
                PrimaryBtnBg,
                PrimaryBtnBorder,
                TextMainColor,
                new Vector2(1f, 0.5f),
                new Vector2(1f, 0.5f),
                new Vector2(1f, 0.5f),
                new Vector2(-14f, 0f),
                new Vector2(26f, 26f),
                onToggle,
                out binding.FallbackBg,
                out binding.FallbackBorder,
                out binding.FallbackLabel);
        }

        private void OnResetDefaults()
        {
            draft = ModConfigData.CreateDefaults();
            RefreshToggleVisuals();
        }

        private void OnSaveAndClose()
        {
            ModConfig.Save(draft);
            Deactivate();
        }

        private void RefreshToggleVisuals()
        {
            for (int i = 0; i < optionRows.Count; i++)
            {
                OptionRowBinding row = optionRows[i];
                bool enabled = row.Getter != null && row.Getter();

                if (row.NativeToggle != null)
                {
                    row.NativeToggle.ChangeState(enabled ? 1 : 0);
                    continue;
                }

                if (row.FallbackBg != null && row.FallbackBorder != null && row.FallbackLabel != null)
                {
                    row.FallbackBg.color = enabled ? PrimaryBtnBg : NeutralBtnBg;
                    row.FallbackBorder.color = enabled ? PrimaryBtnBorder : NeutralBtnBorder;
                    row.FallbackLabel.text = enabled ? "✓" : "";
                }
            }
        }

        private static string ResolveModVersion()
        {
            if (Global.Instance == null || Global.Instance.modManager == null)
            {
                return null;
            }

            foreach (Mod mod in Global.Instance.modManager.mods)
            {
                if (mod != null && string.Equals(mod.staticID, ModConfig.ModStaticID, StringComparison.Ordinal))
                {
                    string v = mod.packagedModInfo?.version;
                    if (!string.IsNullOrEmpty(v))
                    {
                        return v.StartsWith("v", StringComparison.OrdinalIgnoreCase) ? v.Substring(1) : v;
                    }
                    break;
                }
            }

            return null;
        }

        private static GameObject CreateUIObject(string name, Transform parent)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go;
        }

        private TextMeshProUGUI CreateText(
            Transform parent,
            string name,
            string content,
            float fontSize,
            Color color,
            TextAlignmentOptions alignment,
            FontStyles style)
        {
            GameObject go = CreateUIObject(name, parent);
            TextMeshProUGUI tmp = go.AddComponent<TextMeshProUGUI>();
            if (fontAsset != null)
            {
                tmp.font = fontAsset;
            }

            tmp.text = content;
            tmp.fontSize = fontSize;
            tmp.color = color;
            tmp.alignment = alignment;
            tmp.fontStyle = style;
            tmp.raycastTarget = false;
            return tmp;
        }

        private RectTransform CreateFlatButton(
            Transform parent,
            string name,
            string label,
            float fontSize,
            Color bgColor,
            Color borderColor,
            Color textColor,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Vector2 pivot,
            Vector2 anchoredPos,
            Vector2 size,
            System.Action onClick,
            out Image bgImg,
            out Image borderImg,
            out TextMeshProUGUI labelTmp)
        {
            // Outer border object receives ALL positioning and sizing!
            GameObject outerGo = CreateUIObject(name, parent);
            RectTransform outerRt = outerGo.GetComponent<RectTransform>();
            outerRt.anchorMin = anchorMin;
            outerRt.anchorMax = anchorMax;
            outerRt.pivot = pivot;
            outerRt.anchoredPosition = anchoredPos;
            outerRt.sizeDelta = size;

            borderImg = outerGo.AddComponent<Image>();
            borderImg.color = borderColor;
            borderImg.raycastTarget = false;

            // Inner fill stretches cleanly inside the 1px border
            GameObject innerGo = CreateUIObject("Inner", outerGo.transform);
            RectTransform innerRt = innerGo.GetComponent<RectTransform>();
            innerRt.anchorMin = Vector2.zero;
            innerRt.anchorMax = Vector2.one;
            innerRt.offsetMin = new Vector2(1f, 1f);
            innerRt.offsetMax = new Vector2(-1f, -1f);

            bgImg = innerGo.AddComponent<Image>();
            bgImg.color = bgColor;
            bgImg.raycastTarget = true;

            Button btn = innerGo.AddComponent<Button>();
            btn.targetGraphic = bgImg;
            ColorBlock cb = btn.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(1.18f, 1.18f, 1.18f, 1f);
            cb.pressedColor = new Color(0.84f, 0.84f, 0.84f, 1f);
            cb.colorMultiplier = 1f;
            btn.colors = cb;

            if (onClick != null)
            {
                btn.onClick.AddListener(() => onClick());
            }

            labelTmp = CreateText(
                innerGo.transform,
                "Label",
                label,
                fontSize,
                textColor,
                TextAlignmentOptions.Center,
                FontStyles.Normal);
            RectTransform labelRt = labelTmp.rectTransform;
            labelRt.anchorMin = Vector2.zero;
            labelRt.anchorMax = Vector2.one;
            labelRt.offsetMin = Vector2.zero;
            labelRt.offsetMax = Vector2.zero;

            return outerRt;
        }
    }

    [HarmonyPatch(typeof(ModsScreen), "BuildDisplay")]
    public static class ModsScreen_BuildDisplay_OptionsButton_Patch
    {
        private const string OptionsButtonObjectName = "OniUtilsOptionsButton";

        private static readonly FieldInfo DisplayedModsField =
            AccessTools.Field(typeof(ModsScreen), "displayedMods");

        private static FieldInfo rectTransformField;
        private static FieldInfo modIndexField;

        public static void Postfix(ModsScreen __instance)
        {
            if (__instance == null || Global.Instance == null || Global.Instance.modManager == null)
            {
                return;
            }

            if (DisplayedModsField == null)
            {
                return;
            }

            if (!(DisplayedModsField.GetValue(__instance) is IList displayedMods))
            {
                return;
            }

            for (int i = 0; i < displayedMods.Count; i++)
            {
                object entry = displayedMods[i];
                if (entry == null)
                {
                    continue;
                }

                if (rectTransformField == null || modIndexField == null)
                {
                    Type entryType = entry.GetType();
                    rectTransformField = AccessTools.Field(entryType, "rect_transform");
                    modIndexField = AccessTools.Field(entryType, "mod_index");
                }

                if (rectTransformField == null || modIndexField == null)
                {
                    return;
                }

                int modIndex = (int)modIndexField.GetValue(entry);
                if (modIndex < 0 || modIndex >= Global.Instance.modManager.mods.Count)
                {
                    continue;
                }

                Mod mod = Global.Instance.modManager.mods[modIndex];
                if (mod == null || !string.Equals(mod.staticID, ModConfig.ModStaticID, StringComparison.Ordinal))
                {
                    continue;
                }

                RectTransform rowRt = rectTransformField.GetValue(entry) as RectTransform;
                if (rowRt == null)
                {
                    continue;
                }

                AttachOptionsButton(__instance, rowRt);
            }
        }

        private static void AttachOptionsButton(ModsScreen screen, RectTransform rowRt)
        {
            HierarchyReferences refs = rowRt.GetComponent<HierarchyReferences>();
            if (refs == null)
            {
                return;
            }

            KButton manageBtn = refs.GetReference<KButton>("ManageButton");
            MultiToggle enabledToggle = refs.GetReference<MultiToggle>("EnabledToggle");
            if (manageBtn == null || manageBtn.transform.parent == null)
            {
                return;
            }

            Transform container = enabledToggle != null && enabledToggle.transform.parent != null
                ? enabledToggle.transform.parent
                : manageBtn.transform.parent;

            Transform existing = container.Find(OptionsButtonObjectName);
            if (existing != null)
            {
                return;
            }

            GameObject cloneGo = UnityEngine.Object.Instantiate(manageBtn.gameObject, container, false);
            cloneGo.name = OptionsButtonObjectName;

            // Place right before the enabled checkbox to match PLib ("选项" | [✓] | "浏览")
            if (enabledToggle != null && enabledToggle.transform.parent == container)
            {
                cloneGo.transform.SetSiblingIndex(enabledToggle.transform.GetSiblingIndex());
            }
            else
            {
                cloneGo.transform.SetSiblingIndex(manageBtn.transform.GetSiblingIndex());
            }

            LayoutElement le = cloneGo.GetComponent<LayoutElement>();
            if (le == null)
            {
                le = cloneGo.AddComponent<LayoutElement>();
            }
            le.minWidth = 56f;
            le.preferredWidth = 60f;
            le.flexibleWidth = 0f;

            LocText text = cloneGo.GetComponentInChildren<LocText>(true);
            if (text != null)
            {
                text.text = "选项";
            }

            ToolTip tooltip = cloneGo.GetComponent<ToolTip>();
            if (tooltip != null)
            {
                tooltip.toolTip = "打开 Oni-Utils 选项";
            }

            KButton optionsBtn = cloneGo.GetComponent<KButton>();
            if (optionsBtn != null)
            {
                optionsBtn.ClearOnClick();
                optionsBtn.isInteractable = true;
                optionsBtn.onClick += () => ModOptionsModalScreen.Show(screen);
            }
        }
    }
}
