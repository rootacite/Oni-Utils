using HarmonyLib;
using UnityEngine;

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

    [HarmonyPatch(typeof(ToolMenu), nameof(ToolMenu.OnKeyDown))]
    public static class ToolMenu_OnKeyDown_SortPatch
    {
        public static bool Prefix(KButtonEvent e)
        {
            if (PrioritySortController.IsActive && e != null && !e.Consumed && e.TryConsume(Action.Escape))
            {
                PrioritySortController.TryHandleCancelInput();
                return false;
            }
            return true;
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
