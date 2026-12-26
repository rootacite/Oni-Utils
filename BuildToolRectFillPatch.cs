using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using STRINGS;
using UnityEngine;

namespace OniUtils
{
    /// <summary>
    /// Adds Shift + Drag rectangular fill building to BuildTool using ONI's native
    /// DragTool area visualizer rectangle and NameDisplayScreen area label.
    /// Leaves BaseUtilityBuildTool (wires/pipes/rails) untouched so Shift still draws straight lines there.
    /// </summary>
    internal static class BuildToolRectFillHelper
    {
        private const int MaxPreviewScanCount = 400;

        // Native translucent white-blue blueprint tint and soft red invalid tint
        private static readonly Color ValidAreaColor = new Color(0.88f, 0.96f, 1.00f, 0.50f);
        private static readonly Color ValidTextColor = new Color(0.95f, 0.98f, 1.00f, 0.95f);
        private static readonly Color InvalidAreaColor = new Color(1.00f, 0.35f, 0.35f, 0.50f);
        private static readonly Color InvalidTextColor = new Color(1.00f, 0.55f, 0.55f, 0.95f);

        private static readonly FieldInfo DefField = AccessTools.Field(typeof(BuildTool), "def");
        private static readonly FieldInfo SelectedElementsField = AccessTools.Field(typeof(BuildTool), "selectedElements");
        private static readonly FieldInfo OrientationField = AccessTools.Field(typeof(BuildTool), "buildingOrientation");
        private static readonly FieldInfo ActiveField = AccessTools.Field(typeof(BuildTool), "active");
        private static readonly FieldInfo LastCellField = AccessTools.Field(typeof(BuildTool), "lastCell");
        private static readonly FieldInfo LastDragCellField = AccessTools.Field(typeof(BuildTool), "lastDragCell");
        private static readonly FieldInfo LastDragOrientationField = AccessTools.Field(typeof(BuildTool), "lastDragOrientation");
        private static readonly FieldInfo BuildingCountField = AccessTools.Field(typeof(BuildTool), "buildingCount");

        private static readonly FieldInfo AreaVisualizerField = AccessTools.Field(typeof(DragTool), "areaVisualizer");
        private static readonly FieldInfo AreaVisualizerTextPrefabField = AccessTools.Field(typeof(DragTool), "areaVisualizerTextPrefab");
        private static readonly FieldInfo HasFocusField = AccessTools.Field(typeof(InterfaceTool), "hasFocus");

        private static readonly MethodInfo ClearTilePreviewMethod = AccessTools.Method(typeof(BuildTool), "ClearTilePreview");
        private static readonly MethodInfo UpdateVisMethod = AccessTools.Method(typeof(BuildTool), "UpdateVis");
        private static readonly MethodInfo TryBuildMethod = AccessTools.Method(typeof(BuildTool), "TryBuild");

        private struct RectFootprint
        {
            public int AnchorStartX;
            public int AnchorStartY;
            public int StepX;
            public int StepY;
            public int DirX;
            public int DirY;
            public int CountX;
            public int CountY;
            public int BoxMinX;
            public int BoxMaxX; // inclusive
            public int BoxMinY;
            public int BoxMaxY; // inclusive

            public int TotalCount => CountX * CountY;
            public int BoxWidth => BoxMaxX - BoxMinX + 1;
            public int BoxHeight => BoxMaxY - BoxMinY + 1;

            public bool SameAs(RectFootprint other)
            {
                return AnchorStartX == other.AnchorStartX
                    && AnchorStartY == other.AnchorStartY
                    && StepX == other.StepX
                    && StepY == other.StepY
                    && DirX == other.DirX
                    && DirY == other.DirY
                    && CountX == other.CountX
                    && CountY == other.CountY;
            }
        }

        private static bool rectActive;
        private static BuildTool activeTool;
        private static Vector3 downPos;
        private static Vector3 currentPos;
        private static GameObject areaVisualizerGo;
        private static SpriteRenderer areaVisualizerRenderer;
        private static GameObject areaVisualizerTextPrefab;
        private static Guid areaVisualizerTextId = Guid.Empty;
        private static bool hasLastRect;
        private static RectFootprint lastRect;
        private static Orientation lastPreviewOrientation;
        private static bool lastPreviewAnyValid = true;
        private static int lastPreviewValidCount;
        private static Vector2 lastDragSoundSize = Vector2.zero;

        private static bool suppressBatchEffects;
        private static int batchBuiltCount;
        private static Vector3 lastBatchBuiltPos;

        public static bool IsRectDragging => rectActive;
        public static bool IsSuppressingBatchEffects => suppressBatchEffects;

        public static bool IsShiftHeld()
        {
            return Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
        }

        private static Vector3 ClampToActiveWorld(Vector3 pos)
        {
            WorldContainer world = ClusterManager.Instance != null ? ClusterManager.Instance.activeWorld : null;
            if (world == null)
            {
                return pos;
            }

            pos.x = Mathf.Clamp(pos.x, world.minimumBounds.x, world.maximumBounds.x);
            pos.y = Mathf.Clamp(pos.y, world.minimumBounds.y, world.maximumBounds.y);
            return pos;
        }

        private static BuildingDef GetDef(BuildTool tool)
        {
            return tool != null ? DefField?.GetValue(tool) as BuildingDef : null;
        }

        private static Orientation GetOrientation(BuildTool tool)
        {
            if (tool == null || OrientationField == null)
            {
                return Orientation.Neutral;
            }
            return (Orientation)OrientationField.GetValue(tool);
        }

        private static IList<Tag> GetSelectedElements(BuildTool tool)
        {
            return tool != null ? SelectedElementsField?.GetValue(tool) as IList<Tag> : null;
        }

        private static bool IsToolActive(BuildTool tool)
        {
            if (tool == null || ActiveField == null)
            {
                return false;
            }
            return (bool)ActiveField.GetValue(tool);
        }

        private static bool EnsureAreaVisualizer(BuildTool tool)
        {
            if (areaVisualizerGo != null && areaVisualizerRenderer != null)
            {
                if (areaVisualizerGo.transform.parent != tool.transform)
                {
                    areaVisualizerGo.transform.SetParent(tool.transform, false);
                }
                return true;
            }

            DragTool[] donors =
            {
                tool,
                DigTool.Instance,
                DeconstructTool.Instance,
                CancelTool.Instance,
                ClearTool.Instance,
                PrioritizeTool.Instance
            };

            GameObject templateVis = null;
            GameObject templateText = null;

            for (int i = 0; i < donors.Length; i++)
            {
                DragTool donor = donors[i];
                if (donor == null)
                {
                    continue;
                }

                if (templateVis == null && AreaVisualizerField?.GetValue(donor) is GameObject vis && vis != null)
                {
                    templateVis = vis;
                }

                if (templateText == null && AreaVisualizerTextPrefabField?.GetValue(donor) is GameObject txt && txt != null)
                {
                    templateText = txt;
                }

                if (templateVis != null && templateText != null)
                {
                    break;
                }
            }

            if (templateVis == null)
            {
                return false;
            }

            areaVisualizerGo = Util.KInstantiate(templateVis);
            areaVisualizerGo.name = "OniUtils_BuildRectAreaVisualizer";
            areaVisualizerGo.transform.SetParent(tool.transform, false);
            areaVisualizerGo.SetActive(false);
            areaVisualizerRenderer = areaVisualizerGo.GetComponent<SpriteRenderer>();
            if (areaVisualizerRenderer == null)
            {
                UnityEngine.Object.Destroy(areaVisualizerGo);
                areaVisualizerGo = null;
                return false;
            }

            areaVisualizerTextPrefab = templateText;
            ApplyAreaTint(ValidAreaColor, ValidTextColor);
            return true;
        }

        private static void ApplyAreaTint(Color areaColor, Color textColor)
        {
            if (areaVisualizerRenderer != null)
            {
                areaVisualizerRenderer.color = areaColor;
                Material mat = areaVisualizerRenderer.material;
                if (mat != null)
                {
                    mat.color = areaColor;
                }
            }

            if (areaVisualizerTextId != Guid.Empty && NameDisplayScreen.Instance != null)
            {
                GameObject worldText = NameDisplayScreen.Instance.GetWorldText(areaVisualizerTextId);
                if (worldText != null)
                {
                    LocText loc = worldText.GetComponent<LocText>();
                    if (loc != null)
                    {
                        loc.color = textColor;
                    }
                }
            }
        }

        private static void RemoveAreaText()
        {
            if (areaVisualizerTextId != Guid.Empty)
            {
                if (NameDisplayScreen.Instance != null)
                {
                    NameDisplayScreen.Instance.RemoveWorldText(areaVisualizerTextId);
                }
                areaVisualizerTextId = Guid.Empty;
            }
        }

        private static RectFootprint ComputeFootprint(BuildingDef def, Orientation orientation, Vector3 startPos, Vector3 endPos)
        {
            Grid.PosToXY(startPos, out int sx, out int sy);
            Grid.PosToXY(endPos, out int ex, out int ey);

            int minOx = 0;
            int maxOx = 0;
            int minOy = 0;
            int maxOy = 0;

            if (def.PlacementOffsets != null && def.PlacementOffsets.Length > 0)
            {
                minOx = int.MaxValue;
                maxOx = int.MinValue;
                minOy = int.MaxValue;
                maxOy = int.MinValue;
                for (int i = 0; i < def.PlacementOffsets.Length; i++)
                {
                    CellOffset rotated = Rotatable.GetRotatedCellOffset(def.PlacementOffsets[i], orientation);
                    if (rotated.x < minOx) minOx = rotated.x;
                    if (rotated.x > maxOx) maxOx = rotated.x;
                    if (rotated.y < minOy) minOy = rotated.y;
                    if (rotated.y > maxOy) maxOy = rotated.y;
                }
            }

            int stepX = Mathf.Max(1, maxOx - minOx + 1);
            int stepY = Mathf.Max(1, maxOy - minOy + 1);

            int dx = ex - sx;
            int dy = ey - sy;

            int dirX = dx >= 0 ? 1 : -1;
            int dirY = dy >= 0 ? 1 : -1;

            int countX = 1 + Mathf.Abs(dx) / stepX;
            int countY = 1 + Mathf.Abs(dy) / stepY;

            int lastAx = sx + dirX * (countX - 1) * stepX;
            int lastAy = sy + dirY * (countY - 1) * stepY;

            int minAx = Mathf.Min(sx, lastAx);
            int maxAx = Mathf.Max(sx, lastAx);
            int minAy = Mathf.Min(sy, lastAy);
            int maxAy = Mathf.Max(sy, lastAy);

            return new RectFootprint
            {
                AnchorStartX = sx,
                AnchorStartY = sy,
                StepX = stepX,
                StepY = stepY,
                DirX = dirX,
                DirY = dirY,
                CountX = countX,
                CountY = countY,
                BoxMinX = minAx + minOx,
                BoxMaxX = maxAx + maxOx,
                BoxMinY = minAy + minOy,
                BoxMaxY = maxAy + maxOy
            };
        }

        private static bool CanPlaceOrReplaceCell(BuildTool tool, BuildingDef def, Orientation orientation, int cell)
        {
            if (!Grid.IsValidCell(cell) || !Grid.IsVisible(cell))
            {
                return false;
            }

            WorldContainer activeWorld = ClusterManager.Instance != null ? ClusterManager.Instance.activeWorld : null;
            if (activeWorld != null && Grid.WorldIdx[cell] != activeWorld.id)
            {
                return false;
            }

            Vector3 pos = Grid.CellToPosCBC(cell, Grid.SceneLayer.Building);
            if (def.IsValidPlaceLocation(tool.visualizer, pos, orientation, out _))
            {
                return true;
            }

            if (def.ReplacementLayer != ObjectLayer.NumLayers
                && def.IsValidReplaceLocation(pos, orientation, def.ReplacementLayer, def.ObjectLayer))
            {
                GameObject candidate = def.GetReplacementCandidate(cell);
                if (candidate != null)
                {
                    BuildingComplete complete = candidate.GetComponent<BuildingComplete>();
                    if (complete != null && complete.Def.Replaceable && def.CanReplace(candidate))
                    {
                        IList<Tag> elems = GetSelectedElements(tool);
                        Tag candidateTag = candidate.GetComponent<PrimaryElement>()?.Element?.tag ?? Tag.Invalid;
                        if (candidateTag.GetHash() == 1542131326)
                        {
                            candidateTag = SimHashes.Snow.CreateTag();
                        }
                        if (complete.Def != def || (elems != null && elems.Count > 0 && elems[0] != candidateTag))
                        {
                            return true;
                        }
                    }
                }
            }

            return false;
        }

        public static bool TryBeginRectDrag(BuildTool tool, Vector3 cursorPos)
        {
            if (tool == null || !IsShiftHeld() || !IsToolActive(tool))
            {
                return false;
            }

            BuildingDef def = GetDef(tool);
            if (def == null || def.OnePerWorld || tool.visualizer == null)
            {
                return false;
            }

            if (!EnsureAreaVisualizer(tool))
            {
                return false;
            }

            rectActive = true;
            activeTool = tool;
            downPos = ClampToActiveWorld(cursorPos);
            currentPos = downPos;
            hasLastRect = false;
            lastPreviewAnyValid = true;
            lastPreviewValidCount = 0;
            lastDragSoundSize = Vector2.zero;

            if (KScreenManager.Instance != null)
            {
                KScreenManager.Instance.SetEventSystemEnabled(false);
            }

            HasFocusField?.SetValue(tool, true);

            // Clear any floating single-tile preview block while dragging the selection box
            ClearTilePreviewMethod?.Invoke(tool, null);
            int lastCell = LastCellField != null ? (int)LastCellField.GetValue(tool) : Grid.InvalidCell;
            if (def.IsTilePiece && def.isKAnimTile && def.BlockTileAtlas != null && Grid.IsValidCell(lastCell))
            {
                World.Instance?.blockTileRenderer?.SetInvalidPlaceCell(lastCell, enabled: false);
            }

            tool.visualizer.SetActive(false);

            RemoveAreaText();
            if (areaVisualizerTextPrefab != null && NameDisplayScreen.Instance != null)
            {
                areaVisualizerTextId = NameDisplayScreen.Instance.AddAreaText("", areaVisualizerTextPrefab);
            }

            areaVisualizerGo.SetActive(true);
            UpdateRectVisuals(tool, currentPos);
            return true;
        }

        public static void UpdateRectVisuals(BuildTool tool, Vector3 cursorPos)
        {
            if (!rectActive || tool == null || tool != activeTool || areaVisualizerGo == null || areaVisualizerRenderer == null)
            {
                return;
            }

            BuildingDef def = GetDef(tool);
            if (def == null)
            {
                CancelRectDrag(tool);
                return;
            }

            currentPos = ClampToActiveWorld(cursorPos);
            Orientation orientation = GetOrientation(tool);
            RectFootprint fp = ComputeFootprint(def, orientation, downPos, currentPos);

            Vector2 size = new Vector2(fp.BoxWidth, fp.BoxHeight);
            Vector2 center = new Vector2(fp.BoxMinX + fp.BoxWidth * 0.5f, fp.BoxMinY + fp.BoxHeight * 0.5f);

            areaVisualizerGo.transform.SetPosition(new Vector3(center.x, center.y, areaVisualizerGo.transform.position.z));
            areaVisualizerRenderer.size = size;

            if (lastDragSoundSize != size)
            {
                lastDragSoundSize = size;
                string dragSound = GlobalAssets.GetSound("Tile_Drag");
                if (!string.IsNullOrEmpty(dragSound))
                {
                    KMonoBehaviour.PlaySound3DAtLocation(dragSound, new Vector3(center.x, center.y, 0f));
                }
            }

            if (!hasLastRect || !fp.SameAs(lastRect) || lastPreviewOrientation != orientation)
            {
                hasLastRect = true;
                lastRect = fp;
                lastPreviewOrientation = orientation;

                int total = fp.TotalCount;
                if (total <= MaxPreviewScanCount && tool.visualizer != null)
                {
                    Vector3 savedPos = tool.visualizer.transform.position;
                    int validCount = 0;
                    for (int iy = 0; iy < fp.CountY; iy++)
                    {
                        int ay = fp.AnchorStartY + fp.DirY * iy * fp.StepY;
                        for (int ix = 0; ix < fp.CountX; ix++)
                        {
                            int ax = fp.AnchorStartX + fp.DirX * ix * fp.StepX;
                            int cell = Grid.XYToCell(ax, ay);
                            if (CanPlaceOrReplaceCell(tool, def, orientation, cell))
                            {
                                validCount++;
                            }
                        }
                    }
                    tool.visualizer.transform.SetPosition(savedPos);
                    lastPreviewValidCount = validCount;
                    lastPreviewAnyValid = validCount > 0;
                }
                else
                {
                    lastPreviewValidCount = total;
                    lastPreviewAnyValid = true;
                }

                if (lastPreviewAnyValid)
                {
                    ApplyAreaTint(ValidAreaColor, ValidTextColor);
                }
                else
                {
                    ApplyAreaTint(InvalidAreaColor, InvalidTextColor);
                }

                if (ResourceRemainingDisplayScreen.instance != null)
                {
                    ResourceRemainingDisplayScreen.instance.SetNumberOfPendingConstructions(lastPreviewValidCount);
                }
            }

            if (areaVisualizerTextId != Guid.Empty && NameDisplayScreen.Instance != null)
            {
                GameObject worldText = NameDisplayScreen.Instance.GetWorldText(areaVisualizerTextId);
                if (worldText != null)
                {
                    LocText loc = worldText.GetComponent<LocText>();
                    if (loc != null)
                    {
                        loc.text = string.Format(UI.TOOLS.TOOL_AREA_FMT, fp.CountX, fp.CountY, fp.TotalCount);
                    }
                    worldText.transform.SetPosition(center);
                }
            }
        }

        public static bool FinishRectDrag(BuildTool tool, Vector3 cursorPos)
        {
            if (!rectActive || tool != activeTool)
            {
                return false;
            }

            if (KScreenManager.Instance != null)
            {
                KScreenManager.Instance.SetEventSystemEnabled(true);
            }

            currentPos = ClampToActiveWorld(cursorPos);
            BuildingDef def = GetDef(tool);
            Orientation orientation = GetOrientation(tool);
            IList<Tag> selectedElements = GetSelectedElements(tool);

            HideVisualizerAndText();
            rectActive = false;
            activeTool = null;
            hasLastRect = false;

            if (def == null || tool.visualizer == null)
            {
                return true;
            }

            RectFootprint fp = ComputeFootprint(def, orientation, downPos, currentPos);

            // Reset lastDragCell so the anchor cell is never skipped
            LastDragCellField?.SetValue(tool, -1);

            int activeWorldId = ClusterManager.Instance != null && ClusterManager.Instance.activeWorld != null
                ? ClusterManager.Instance.activeWorld.id
                : -1;

            suppressBatchEffects = true;
            batchBuiltCount = 0;
            lastBatchBuiltPos = Grid.CellToPosCBC(Grid.XYToCell(fp.AnchorStartX, fp.AnchorStartY), Grid.SceneLayer.Building);

            try
            {
                for (int iy = 0; iy < fp.CountY; iy++)
                {
                    int ay = fp.AnchorStartY + fp.DirY * iy * fp.StepY;
                    for (int ix = 0; ix < fp.CountX; ix++)
                    {
                        int ax = fp.AnchorStartX + fp.DirX * ix * fp.StepX;
                        int cell = Grid.XYToCell(ax, ay);
                        if (!Grid.IsValidCell(cell) || !Grid.IsVisible(cell))
                        {
                            continue;
                        }
                        if (activeWorldId >= 0 && Grid.WorldIdx[cell] != activeWorldId)
                        {
                            continue;
                        }

                        // Move visualizer to each target cell before TryBuild so LogicPorts/LogicGateBase checks pass
                        Vector3 visPos = Grid.CellToPosCBC(cell, def.SceneLayer);
                        tool.visualizer.transform.SetPosition(visPos);
                        LastDragCellField?.SetValue(tool, -1);
                        LastDragOrientationField?.SetValue(tool, orientation);
                        TryBuildMethod?.Invoke(tool, new object[] { cell });
                    }
                }
            }
            finally
            {
                suppressBatchEffects = false;
            }

            if (batchBuiltCount > 0)
            {
                KMonoBehaviour.PlaySound(GlobalAssets.GetSound("Tile_Confirm"));

                bool instant = DebugHandler.InstantBuildMode
                    || (Game.Instance != null && Game.Instance.SandboxModeActive && SandboxToolParameterMenu.instance != null && SandboxToolParameterMenu.instance.settings.InstantBuild);
                bool hasMaterials = instant
                    || (selectedElements != null && ClusterManager.Instance != null && def.MaterialsAvailable(selectedElements, ClusterManager.Instance.activeWorld))
                    || (Game.Instance != null && Game.Instance.SandboxModeActive);

                if (hasMaterials)
                {
                    string placeSound = GlobalAssets.GetSound("Place_Building_" + def.AudioSize);
                    if (!string.IsNullOrEmpty(placeSound))
                    {
                        int count = BuildingCountField != null ? (int)BuildingCountField.GetValue(tool) : 1;
                        count = count % 14 + 1;
                        BuildingCountField?.SetValue(tool, count);
                        KMonoBehaviour.PlaySound3DAtLocation(placeSound, new Vector3(lastBatchBuiltPos.x, lastBatchBuiltPos.y, 0f));
                    }
                }
                else if (PopFXManager.Instance != null)
                {
                    PopFXManager.Instance.SpawnFX(PopFXManager.Instance.sprite_Resource, UI.TOOLTIPS.NOMATERIAL, null, lastBatchBuiltPos);
                }
            }

            if (ResourceRemainingDisplayScreen.instance != null)
            {
                ResourceRemainingDisplayScreen.instance.SetNumberOfPendingConstructions(0);
            }

            if (tool.visualizer != null && IsToolActive(tool))
            {
                tool.visualizer.SetActive(true);
                UpdateVisMethod?.Invoke(tool, new object[] { currentPos });
            }

            return true;
        }

        public static void OnBatchItemBuilt(bool instantBuild, Vector3 pos, GameObject builtItem)
        {
            if (builtItem == null)
            {
                return;
            }

            if (!instantBuild)
            {
                Prioritizable prio = builtItem.GetComponent<Prioritizable>();
                if (prio != null)
                {
                    if (BuildMenu.Instance != null)
                    {
                        prio.SetMasterPriority(BuildMenu.Instance.GetBuildingPriority());
                    }
                    if (PlanScreen.Instance != null)
                    {
                        prio.SetMasterPriority(PlanScreen.Instance.GetBuildingPriority());
                    }
                }
            }

            batchBuiltCount++;
            lastBatchBuiltPos = pos;
        }

        public static void CancelRectDrag(BuildTool tool)
        {
            if (!rectActive)
            {
                return;
            }

            if (KScreenManager.Instance != null)
            {
                KScreenManager.Instance.SetEventSystemEnabled(true);
            }

            HideVisualizerAndText();
            rectActive = false;
            hasLastRect = false;

            if (ResourceRemainingDisplayScreen.instance != null)
            {
                ResourceRemainingDisplayScreen.instance.SetNumberOfPendingConstructions(0);
            }

            if (tool != null && tool == activeTool && tool.visualizer != null && IsToolActive(tool))
            {
                tool.visualizer.SetActive(true);
                UpdateVisMethod?.Invoke(tool, new object[] { currentPos });
            }

            activeTool = null;
        }

        private static void HideVisualizerAndText()
        {
            RemoveAreaText();
            if (areaVisualizerGo != null)
            {
                areaVisualizerGo.SetActive(false);
            }
        }

        public static void Reset()
        {
            HideVisualizerAndText();
            if (areaVisualizerGo != null)
            {
                UnityEngine.Object.Destroy(areaVisualizerGo);
                areaVisualizerGo = null;
            }
            areaVisualizerRenderer = null;
            areaVisualizerTextPrefab = null;
            rectActive = false;
            activeTool = null;
            hasLastRect = false;
            suppressBatchEffects = false;
            batchBuiltCount = 0;
            lastDragSoundSize = Vector2.zero;
        }
    }

    [HarmonyPatch(typeof(BuildTool), nameof(BuildTool.OnLeftClickDown))]
    public static class BuildTool_OnLeftClickDown_RectFillPatch
    {
        public static bool Prefix(BuildTool __instance, Vector3 cursor_pos)
        {
            return !BuildToolRectFillHelper.TryBeginRectDrag(__instance, cursor_pos);
        }
    }

    [HarmonyPatch(typeof(BuildTool), nameof(BuildTool.OnMouseMove))]
    public static class BuildTool_OnMouseMove_RectFillPatch
    {
        public static bool Prefix(BuildTool __instance, Vector3 cursorPos)
        {
            if (!BuildToolRectFillHelper.IsRectDragging)
            {
                return true;
            }

            BuildToolRectFillHelper.UpdateRectVisuals(__instance, cursorPos);
            return false;
        }
    }

    [HarmonyPatch(typeof(BuildTool), nameof(BuildTool.OnLeftClickUp))]
    public static class BuildTool_OnLeftClickUp_RectFillPatch
    {
        public static bool Prefix(BuildTool __instance, Vector3 cursor_pos)
        {
            return !BuildToolRectFillHelper.FinishRectDrag(__instance, cursor_pos);
        }
    }

    [HarmonyPatch(typeof(BuildTool), nameof(BuildTool.TryRotate))]
    public static class BuildTool_TryRotate_RectFillPatch
    {
        public static void Postfix(BuildTool __instance)
        {
            if (BuildToolRectFillHelper.IsRectDragging)
            {
                Vector3 cursorPos = PlayerController.GetCursorPos(KInputManager.GetMousePos());
                BuildToolRectFillHelper.UpdateRectVisuals(__instance, cursorPos);
            }
        }
    }

    [HarmonyPatch(typeof(BuildTool), "OnDeactivateTool")]
    public static class BuildTool_OnDeactivateTool_RectFillPatch
    {
        public static void Prefix(BuildTool __instance)
        {
            BuildToolRectFillHelper.CancelRectDrag(__instance);
        }
    }

    [HarmonyPatch(typeof(BuildTool), "PostProcessBuild")]
    public static class BuildTool_PostProcessBuild_RectFillPatch
    {
        public static bool Prefix(bool instantBuild, Vector3 pos, GameObject builtItem)
        {
            if (!BuildToolRectFillHelper.IsSuppressingBatchEffects)
            {
                return true;
            }

            BuildToolRectFillHelper.OnBatchItemBuilt(instantBuild, pos, builtItem);
            return false;
        }
    }

    [HarmonyPatch(typeof(DragTool), nameof(DragTool.CancelDragging))]
    public static class DragTool_CancelDragging_RectFillPatch
    {
        public static void Prefix(DragTool __instance)
        {
            if (__instance is BuildTool bt)
            {
                BuildToolRectFillHelper.CancelRectDrag(bt);
            }
        }
    }

    [HarmonyPatch(typeof(HoverTextConfiguration), "DrawInstructions")]
    public static class HoverTextConfiguration_DrawInstructions_RectFillPatch
    {
        public static void Postfix(HoverTextConfiguration __instance, HoverTextDrawer drawer)
        {
            if (!(__instance is BuildToolHoverTextCard card) || drawer == null)
            {
                return;
            }

            if (card.currentDef == null || card.currentDef.OnePerWorld)
            {
                return;
            }

            if (PlayerController.Instance == null || !(PlayerController.Instance.ActiveTool is BuildTool))
            {
                return;
            }

            drawer.NewLine(22);
            drawer.AddIndent(8);
            string hint = BuildToolRectFillHelper.IsRectDragging
                ? "松开左键：矩形填充建造（右键/ESC 取消）"
                : "按住 Shift 拖拽：矩形填充建造";
            drawer.DrawText(hint, card.Styles_Instruction.Standard);
        }
    }
}
