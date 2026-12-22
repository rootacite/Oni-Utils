using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace OniUtils
{
    public static class UtilsPanel
    {
        private static GameObject rootObject;
        private static GameObject panelObject;
        private static TextMeshProUGUI statusText;
        private static TMP_FontAsset cachedFont;

        public static void Create(TopLeftControlScreen parentScreen)
        {
            Destroy();

            if (GameScreenManager.Instance == null || GameScreenManager.Instance.ssOverlayCanvas == null)
            {
                return;
            }

            if (parentScreen != null)
            {
                LocText sampleText = parentScreen.GetComponentInChildren<LocText>(true);
                if (sampleText != null)
                {
                    cachedFont = sampleText.font;
                }
            }

            Transform canvasTransform = GameScreenManager.Instance.ssOverlayCanvas.transform;
            rootObject = new GameObject("OniUtils_Root", typeof(RectTransform));
            rootObject.transform.SetParent(canvasTransform, false);

            RectTransform rootRect = rootObject.GetComponent<RectTransform>();
            rootRect.anchorMin = new Vector2(0f, 1f);
            rootRect.anchorMax = new Vector2(0f, 1f);
            rootRect.pivot = new Vector2(0f, 1f);
            rootRect.anchoredPosition = new Vector2(12f, -100f);
            rootRect.sizeDelta = new Vector2(280f, 200f);

            // Toggle button
            Button toggleBtn = CreateButton(
                rootObject.transform,
                "OniUtils_Toggle",
                new Vector2(0f, 0f),
                new Vector2(110f, 28f),
                new Color(0.18f, 0.24f, 0.34f, 0.92f),
                "Oni-Utils",
                14f);
            toggleBtn.onClick.AddListener(TogglePanel);

            // Main panel (hidden by default until toggled)
            panelObject = new GameObject("OniUtils_Panel", typeof(RectTransform), typeof(Image));
            panelObject.transform.SetParent(rootObject.transform, false);

            RectTransform panelRect = panelObject.GetComponent<RectTransform>();
            panelRect.anchorMin = new Vector2(0f, 1f);
            panelRect.anchorMax = new Vector2(0f, 1f);
            panelRect.pivot = new Vector2(0f, 1f);
            panelRect.anchoredPosition = new Vector2(0f, -34f);
            panelRect.sizeDelta = new Vector2(276f, 136f);

            Image panelBg = panelObject.GetComponent<Image>();
            panelBg.color = new Color(0.11f, 0.14f, 0.20f, 0.94f);

            // Action 1: Sweep reachable non-meltable items at priority 7
            Button sweepBtn = CreateButton(
                panelObject.transform,
                "OniUtils_SweepBtn",
                new Vector2(10f, -10f),
                new Vector2(256f, 34f),
                new Color(0.22f, 0.42f, 0.32f, 1f),
                "清扫可及非可融化物品 (P7)",
                13f);
            sweepBtn.onClick.AddListener(OnClickSweep);

            // Action 2: Cancel all unreachable tasks
            Button cancelBtn = CreateButton(
                panelObject.transform,
                "OniUtils_CancelBtn",
                new Vector2(10f, -52f),
                new Vector2(256f, 34f),
                new Color(0.48f, 0.24f, 0.24f, 1f),
                "取消所有不可及任务",
                13f);
            cancelBtn.onClick.AddListener(OnClickCancelUnreachable);

            // Status label
            statusText = CreateLabel(
                panelObject.transform,
                "OniUtils_Status",
                new Vector2(10f, -94f),
                new Vector2(256f, 32f),
                "就绪",
                12f,
                TextAlignmentOptions.Left);
            statusText.color = new Color(0.85f, 0.90f, 0.96f, 1f);

            panelObject.SetActive(false);
        }

        public static void Destroy()
        {
            if (rootObject != null)
            {
                Object.Destroy(rootObject);
                rootObject = null;
                panelObject = null;
                statusText = null;
            }
        }

        private static void TogglePanel()
        {
            if (panelObject != null)
            {
                panelObject.SetActive(!panelObject.activeSelf);
            }
        }

        private static void OnClickSweep()
        {
            UtilsActions.SweepReachableNonMeltable(out int newlyMarked, out int upgradedPriority);
            string msg = $"新增清扫: {newlyMarked}，提权至7: {upgradedPriority}";
            if (statusText != null)
            {
                statusText.text = msg;
            }
            Debug.Log($"[Oni-Utils] {msg}");
        }

        private static void OnClickCancelUnreachable()
        {
            UtilsActions.CancelUnreachableTasks(out int canceledCount);
            string msg = $"已取消不可及任务: {canceledCount}";
            if (statusText != null)
            {
                statusText.text = msg;
            }
            Debug.Log($"[Oni-Utils] {msg}");
        }

        private static Button CreateButton(
            Transform parent,
            string name,
            Vector2 anchoredPos,
            Vector2 size,
            Color bgColor,
            string label,
            float fontSize)
        {
            GameObject btnGo = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            btnGo.transform.SetParent(parent, false);

            RectTransform rect = btnGo.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = anchoredPos;
            rect.sizeDelta = size;

            Image img = btnGo.GetComponent<Image>();
            img.color = bgColor;

            Button btn = btnGo.GetComponent<Button>();
            ColorBlock colors = btn.colors;
            colors.normalColor = bgColor;
            colors.highlightedColor = bgColor * 1.18f;
            colors.pressedColor = bgColor * 0.82f;
            btn.colors = colors;

            CreateLabel(btnGo.transform, name + "_Text", Vector2.zero, size, label, fontSize, TextAlignmentOptions.Center);
            return btn;
        }

        private static TextMeshProUGUI CreateLabel(
            Transform parent,
            string name,
            Vector2 anchoredPos,
            Vector2 size,
            string text,
            float fontSize,
            TextAlignmentOptions alignment)
        {
            GameObject textGo = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            textGo.transform.SetParent(parent, false);

            RectTransform rect = textGo.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = anchoredPos;
            rect.sizeDelta = size;

            TextMeshProUGUI tmp = textGo.GetComponent<TextMeshProUGUI>();
            if (cachedFont != null)
            {
                tmp.font = cachedFont;
            }
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.alignment = alignment;
            tmp.color = Color.white;
            tmp.raycastTarget = false;
            return tmp;
        }
    }
}
