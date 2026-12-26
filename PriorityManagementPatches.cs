using System.Reflection;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace OniUtils
{
    [HarmonyPatch(typeof(PrioritizeTool), "OnActivateTool")]
    public static class PrioritizeTool_OnActivateTool_Patch
    {
        public static void Postfix()
        {
            PriorityStatsPanel.Show();
            PriorityOverlayView.Show();
        }
    }

    [HarmonyPatch(typeof(PrioritizeTool), "OnDeactivateTool")]
    public static class PrioritizeTool_OnDeactivateTool_Patch
    {
        public static void Prefix()
        {
            PrioritySortController.ExitSortMode(playSound: false);
            PriorityStatsPanel.ClearTracking();
            PriorityStatsPanel.Hide();
            PriorityOverlayView.Hide();
        }
    }

    [HarmonyPatch(typeof(PrioritizeTool), "Update")]
    public static class PrioritizeTool_Update_Patch
    {
        public static void Postfix(PrioritizeTool __instance)
        {
            if (PrioritySortController.IsActive
                && __instance != null
                && __instance.visualizer != null
                && __instance.visualizer.activeSelf)
            {
                __instance.visualizer.SetActive(false);
            }
        }
    }

    [HarmonyPatch(typeof(DragTool), nameof(DragTool.ShowHoverUI))]
    public static class DragTool_ShowHoverUI_SortPatch
    {
        public static bool Prefix(DragTool __instance, ref bool __result)
        {
            if (PrioritySortController.IsActive && __instance == PrioritizeTool.Instance)
            {
                __result = false;
                return false;
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(PrioritizeToolHoverTextCard), nameof(PrioritizeToolHoverTextCard.UpdateHoverElements))]
    public static class PrioritizeToolHoverTextCard_UpdateHoverElements_SortPatch
    {
        public static bool Prefix()
        {
            return !PrioritySortController.IsActive;
        }
    }

    [HarmonyPatch(typeof(DragTool), nameof(DragTool.OnLeftClickDown))]
    public static class DragTool_OnLeftClickDown_SortPatch
    {
        public static bool Prefix(DragTool __instance, Vector3 cursor_pos)
        {
            if (PrioritySortController.IsActive && __instance == PrioritizeTool.Instance)
            {
                PrioritySortController.OnLeftClickDown(cursor_pos);
                return false;
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(DragTool), nameof(DragTool.OnLeftClickUp))]
    public static class DragTool_OnLeftClickUp_SortPatch
    {
        public static bool Prefix(DragTool __instance, Vector3 cursor_pos)
        {
            if (PrioritySortController.IsActive && __instance == PrioritizeTool.Instance)
            {
                PrioritySortController.OnLeftClickUp(cursor_pos);
                return false;
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(DragTool), nameof(DragTool.OnMouseMove))]
    public static class DragTool_OnMouseMove_SortPatch
    {
        public static bool Prefix(DragTool __instance, Vector3 cursorPos)
        {
            if (PrioritySortController.IsActive && __instance == PrioritizeTool.Instance)
            {
                PrioritySortController.OnMouseMove(cursorPos);
                return false;
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(DragTool), nameof(DragTool.OnFocus))]
    public static class DragTool_OnFocus_SortPatch
    {
        public static bool Prefix(DragTool __instance, bool focus)
        {
            if (PrioritySortController.IsActive && __instance == PrioritizeTool.Instance)
            {
                __instance.hasFocus = focus;
                if (__instance.visualizer != null)
                {
                    __instance.visualizer.SetActive(false);
                }
                return false;
            }
            return true;
        }
    }

    // Klei's exact spelling in Assembly-CSharp is "HandlePriortyKeysDown" (missing the 'i').
    [HarmonyPatch(typeof(DragTool), "HandlePriortyKeysDown")]
    public static class DragTool_HandlePriortyKeysDown_SortPatch
    {
        public static bool Prefix(DragTool __instance, KButtonEvent e)
        {
            if (PrioritySortController.IsActive && __instance == PrioritizeTool.Instance)
            {
                if (DragTool.TryConsumePriorityKey(e, out PrioritySetting priority))
                {
                    ToolMenu.Instance.PriorityScreen.SetScreenPriority(priority, play_sound: true);
                    PrioritySortController.ExitSortMode(playSound: false);
                }
                return false;
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(ToolMenu), "OnPriorityClicked")]
    public static class ToolMenu_OnPriorityClicked_SortPatch
    {
        public static void Postfix()
        {
            if (PrioritySortController.IsActive
                && PlayerController.Instance != null
                && PlayerController.Instance.ActiveTool == PrioritizeTool.Instance)
            {
                PrioritySortController.ExitSortMode(playSound: false);
            }
        }
    }

    internal static class PrioritySortHotkeyHelper
    {
        private const float DoubleTapWindowSeconds = 0.38f;

        private static readonly MethodInfo ChooseCollectionMethod =
            AccessTools.Method(typeof(ToolMenu), "ChooseCollection");

        private static readonly MethodInfo ChooseToolMethod =
            AccessTools.Method(typeof(ToolMenu), "ChooseTool");

        private static float lastPrioritizeTapTime = -10f;
        private static int lastShortcutFrame = -1;

        public static void Reset()
        {
            lastPrioritizeTapTime = -10f;
            lastShortcutFrame = -1;
        }

        public static bool IsModifierBlocked()
        {
            return Input.GetKey(KeyCode.LeftControl)
                || Input.GetKey(KeyCode.RightControl)
                || Input.GetKey(KeyCode.LeftAlt)
                || Input.GetKey(KeyCode.RightAlt);
        }

        public static bool IsTypingInTextField()
        {
            if (UnityEngine.EventSystems.EventSystem.current == null)
            {
                return false;
            }

            GameObject selected = UnityEngine.EventSystems.EventSystem.current.currentSelectedGameObject;
            if (selected == null)
            {
                return false;
            }

            if (selected.GetComponent<TMP_InputField>() != null
                || selected.GetComponentInParent<TMP_InputField>() != null)
            {
                return true;
            }

            if (selected.GetComponent<InputField>() != null
                || selected.GetComponentInParent<InputField>() != null)
            {
                return true;
            }

            return false;
        }

        public static bool CanTriggerFromGlobalShortcut()
        {
            if (ToolMenu.Instance == null
                || PlayerController.Instance == null
                || PrioritizeTool.Instance == null)
            {
                return false;
            }

            if (CameraController.Instance == null || CameraController.Instance.DisableUserCameraControl)
            {
                return false;
            }

            if (IsTypingInTextField())
            {
                return false;
            }

            return true;
        }

        public static bool TryHandlePrioritizeKeyDown(ToolMenu toolMenu, KButtonEvent e)
        {
            if (toolMenu == null || e == null || !e.IsAction(Action.Prioritize))
            {
                return false;
            }

            if (IsModifierBlocked() || IsTypingInTextField())
            {
                return false;
            }

            if (PrioritySortController.IsShiftHeld)
            {
                e.TryConsume(Action.Prioritize);
                TriggerSortMode(toolMenu);
                return true;
            }

            float now = Time.unscaledTime;
            if (lastPrioritizeTapTime > 0f && now - lastPrioritizeTapTime <= DoubleTapWindowSeconds)
            {
                lastPrioritizeTapTime = -10f;
                e.TryConsume(Action.Prioritize);
                TriggerSortMode(toolMenu);
                return true;
            }

            lastPrioritizeTapTime = now;
            return false;
        }

        public static void PollShiftP(ToolMenu toolMenu)
        {
            if (toolMenu == null || lastShortcutFrame == Time.frameCount)
            {
                return;
            }

            if (!Input.GetKeyDown(KeyCode.P) || !PrioritySortController.IsShiftHeld || IsModifierBlocked())
            {
                return;
            }

            if (!CanTriggerFromGlobalShortcut())
            {
                return;
            }

            TriggerSortMode(toolMenu);
        }

        private static void TriggerSortMode(ToolMenu toolMenu)
        {
            if (lastShortcutFrame == Time.frameCount)
            {
                return;
            }

            lastShortcutFrame = Time.frameCount;
            lastPrioritizeTapTime = -10f;

            if (PrioritizeTool.Instance == null || PlayerController.Instance == null)
            {
                return;
            }

            if (PlayerController.Instance.ActiveTool != PrioritizeTool.Instance)
            {
                bool activatedViaMenu = false;
                if (toolMenu != null && toolMenu.basicTools != null && ChooseCollectionMethod != null && ChooseToolMethod != null)
                {
                    ToolMenu.ToolCollection prioritizeCollection = toolMenu.basicTools.Find(c => c != null && c.hotkey == Action.Prioritize);
                    if (prioritizeCollection != null && prioritizeCollection.tools != null && prioritizeCollection.tools.Count > 0)
                    {
                        ChooseCollectionMethod.Invoke(toolMenu, new object[] { prioritizeCollection, false });
                        ChooseToolMethod.Invoke(toolMenu, new object[] { prioritizeCollection.tools[0] });
                        activatedViaMenu = true;
                    }
                }

                if (!activatedViaMenu)
                {
                    PlayerController.Instance.ActivateTool(PrioritizeTool.Instance);
                }
            }

            PrioritySortController.EnterSortMode();
        }
    }

    [HarmonyPatch(typeof(ToolMenu), nameof(ToolMenu.OnKeyDown))]
    public static class ToolMenu_OnKeyDown_SortPatch
    {
        public static bool Prefix(ToolMenu __instance, KButtonEvent e)
        {
            if (e == null || e.Consumed)
            {
                return true;
            }

            if (PrioritySortController.IsActive && e.TryConsume(Action.Escape))
            {
                PrioritySortController.TryHandleCancelInput();
                return false;
            }

            if (PrioritySortHotkeyHelper.TryHandlePrioritizeKeyDown(__instance, e))
            {
                return false;
            }

            return true;
        }
    }

    [HarmonyPatch(typeof(ToolMenu), "Update")]
    public static class ToolMenu_Update_SortHotkeyPatch
    {
        public static void Postfix(ToolMenu __instance)
        {
            PrioritySortHotkeyHelper.PollShiftP(__instance);
        }
    }

    [HarmonyPatch(typeof(ToolMenu), nameof(ToolMenu.OnKeyUp))]
    public static class ToolMenu_OnKeyUp_SortPatch
    {
        public static bool Prefix(KButtonEvent e)
        {
            if (PrioritySortController.IsActive
                && e != null
                && !e.Consumed
                && PlayerController.Instance != null
                && PlayerController.Instance.ConsumeIfNotDragging(e, Action.MouseRight))
            {
                PrioritySortController.TryHandleCancelInput();
                return false;
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(Prioritizable), nameof(Prioritizable.SetMasterPriority))]
    public static class Prioritizable_SetMasterPriority_StatsPatch
    {
        public static void Postfix()
        {
            if (PriorityStatsPanel.IsVisible)
            {
                PriorityStatsPanel.MarkDirty();
            }
        }
    }

    [HarmonyPatch(typeof(ClusterManager), nameof(ClusterManager.SetActiveWorld))]
    public static class ClusterManager_SetActiveWorld_PriorityPatch
    {
        public static void Postfix()
        {
            PrioritySortController.OnActiveWorldChanged();
            PriorityStatsPanel.OnActiveWorldChanged();
            PriorityOverlayView.OnActiveWorldChanged();
            CircuitPowerChartPanel.OnActiveWorldChanged();
        }
    }
}
