using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace OniUtils
{
    /// <summary>
    /// Handles in-place wire/bridge/joint-plate/switch upgrades: places a construction blueprint
    /// on top of the existing part while it stays powered and connected; the old part is removed
    /// the moment construction finishes. Uses the native tile replacement flow for wire tiles and
    /// joint plates (preserving wire directional connections), and an overlay + swap flow for
    /// 3-wide wire bridges and circuit switches.
    /// </summary>
    public static class WireInPlaceUpgradeManager
    {
        private sealed class UpgradeRecord
        {
            public GameObject OldBuilding;
            public GameObject Blueprint;
            public BuildingDef OldDef;
            public BuildingDef TargetDef;
            public Tag Material;
            public int Cell;
            public Orientation OldOrientation;
            public int OldId;
            public int BlueprintId;
            public bool NativeReplacement;
            public bool NativeReplacesOld;
            public bool Completed;
        }

        internal struct CompletionState
        {
            public bool Active;
            public int Cell;
            public BuildingDef TargetDef;
            public bool PreserveSwitchOff;
        }

        private static readonly Dictionary<int, UpgradeRecord> byOldId = new Dictionary<int, UpgradeRecord>();
        private static readonly Dictionary<int, UpgradeRecord> byBlueprintId = new Dictionary<int, UpgradeRecord>();
        private static readonly Dictionary<string, BuildingDef> defCache = new Dictionary<string, BuildingDef>();

        private static readonly System.Reflection.MethodInfo utilityLinkDisconnectMethod =
            AccessTools.Method(typeof(UtilityNetworkLink), "Disconnect");
        private static readonly System.Reflection.FieldInfo switchSwitchedOnField =
            AccessTools.Field(typeof(Switch), "switchedOn");

        public static void Reset()
        {
            byOldId.Clear();
            byBlueprintId.Clear();
            defCache.Clear();
        }

        public static string GetTargetPrefabId(WireFamily family, bool isBridge)
        {
            switch (family)
            {
                case WireFamily.Standard:
                    return isBridge ? "WireBridge" : "Wire";
                case WireFamily.HeavyWatt:
                    return isBridge ? "WireBridgeHighWattage" : "HighWattageWire";
                case WireFamily.Conductive:
                    return isBridge ? "WireRefinedBridge" : "WireRefined";
                case WireFamily.HeavyWattConductive:
                    return isBridge ? "WireRefinedBridgeHighWattage" : "WireRefinedHighWattage";
                case WireFamily.Insulated:
                    return isBridge ? "WireRubberBridge" : "WireRubber";
                default:
                    return null;
            }
        }

        public static BuildingDef GetTargetDef(WireFamily family, bool isBridge)
        {
            string id = GetTargetPrefabId(family, isBridge);
            if (string.IsNullOrEmpty(id)) return null;
            if (defCache.TryGetValue(id, out BuildingDef cached) && cached != null) return cached;
            BuildingDef def = Assets.GetBuildingDef(id);
            defCache[id] = def;
            return def;
        }

        public static bool CanBuildWithMaterial(BuildingDef def, Tag material)
        {
            if (def == null || !material.IsValid) return false;
            Recipe recipe = def.CraftRecipe;
            if (recipe == null || recipe.Ingredients == null || recipe.Ingredients.Count == 0) return false;
            List<Tag> valid = MaterialSelector.GetValidMaterials(recipe.Ingredients[0].tag);
            return valid != null && valid.Contains(material);
        }

        public static float GetPrimaryIngredientAmount(BuildingDef def)
        {
            if (def == null) return 0f;
            Recipe recipe = def.CraftRecipe;
            if (recipe == null || recipe.Ingredients == null || recipe.Ingredients.Count == 0) return 0f;
            return recipe.Ingredients[0].amount;
        }

        public static bool HasActiveUpgrade(GameObject oldBuilding)
        {
            if (oldBuilding == null) return false;
            int id = oldBuilding.GetInstanceID();
            if (!byOldId.TryGetValue(id, out UpgradeRecord rec)) return false;
            if (rec.Completed)
            {
                byOldId.Remove(id);
                return false;
            }
            if (rec.Blueprint == null || rec.OldBuilding == null)
            {
                byOldId.Remove(id);
                byBlueprintId.Remove(rec.BlueprintId);
                return false;
            }
            return true;
        }

        public static bool CancelUpgrade(GameObject oldBuilding)
        {
            if (oldBuilding == null) return false;
            int id = oldBuilding.GetInstanceID();
            if (!byOldId.TryGetValue(id, out UpgradeRecord rec)) return false;
            if (rec.Completed)
            {
                byOldId.Remove(id);
                return false;
            }

            byOldId.Remove(id);
            if (rec.Blueprint != null)
            {
                rec.Blueprint.DeleteObject();
                return true;
            }
            byBlueprintId.Remove(rec.BlueprintId);
            return false;
        }

        private static PrioritySetting GetBlueprintPriority()
        {
            if (PlanScreen.Instance != null
                && PlanScreen.Instance.ProductInfoScreen != null
                && PlanScreen.Instance.ProductInfoScreen.materialSelectionPanel != null
                && PlanScreen.Instance.ProductInfoScreen.materialSelectionPanel.PriorityScreen != null)
            {
                return PlanScreen.Instance.ProductInfoScreen.materialSelectionPanel.PriorityScreen.GetLastSelectedPriority();
            }
            if (ToolMenu.Instance != null && ToolMenu.Instance.PriorityScreen != null)
            {
                return ToolMenu.Instance.PriorityScreen.GetLastSelectedPriority();
            }
            return DefaultPriorityConfig.DefaultUserPriority;
        }

        public static bool CanPlaceUpgrade(GameObject oldBuilding, BuildingDef targetDef)
        {
            if (oldBuilding == null || targetDef == null) return false;
            Building oldB = oldBuilding.GetComponent<Building>();
            if (oldB == null || oldB.Def == null) return false;
            int cell = Grid.PosToCell(oldBuilding.transform.position);
            if (!Grid.IsValidBuildingCell(cell)) return false;
            if (!targetDef.IsValidBuildLocation(null, oldBuilding.transform.position, oldB.Orientation, out _)) return false;

            if (targetDef.ReplacementLayer != ObjectLayer.NumLayers)
            {
                GameObject candidate = targetDef.GetReplacementCandidate(cell);
                if (candidate != null && candidate != oldBuilding) return false;
                if (candidate == null && targetDef.ObjectLayer != oldB.Def.ObjectLayer)
                {
                    GameObject existingObj = Grid.Objects[cell, (int)targetDef.ObjectLayer];
                    if (existingObj != null && existingObj != oldBuilding) return false;
                }
            }
            return true;
        }

        public static bool StartUpgrade(GameObject oldBuilding, BuildingDef targetDef, Tag material)
        {
            if (oldBuilding == null || targetDef == null || !material.IsValid) return false;
            if (targetDef.BuildingUnderConstruction == null) return false;
            if (HasActiveUpgrade(oldBuilding)) return false;

            Building oldB = oldBuilding.GetComponent<Building>();
            if (oldB == null || oldB.Def == null) return false;
            Reconstructable rc = oldBuilding.GetComponent<Reconstructable>();
            if (rc != null && !rc.AllowReconstruct) return false;

            BuildingDef oldDef = oldB.Def;
            int cell = Grid.PosToCell(oldBuilding.transform.position);
            if (!Grid.IsValidCell(cell)) return false;
            Orientation orientation = oldB.Orientation;
            Vector3 pos = oldBuilding.transform.position;

            if (!CanPlaceUpgrade(oldBuilding, targetDef)) return false;

            if (targetDef.ReplacementLayer != ObjectLayer.NumLayers
                && Grid.Objects[cell, (int)targetDef.ReplacementLayer] != null)
            {
                return false;
            }

            GameObject candidate = targetDef.ReplacementLayer != ObjectLayer.NumLayers
                ? targetDef.GetReplacementCandidate(cell)
                : null;
            bool nativeReplacesOld = candidate != null && candidate == oldBuilding;
            bool useNativeReplacement = targetDef.ReplacementLayer != ObjectLayer.NumLayers && nativeReplacesOld;

            Tag[] tags = new Tag[] { material };
            GameObject blueprint;
            Constructable template = targetDef.BuildingUnderConstruction.GetComponent<Constructable>();
            if (useNativeReplacement && template != null)
            {
                bool prev = template.IsReplacementTile;
                template.IsReplacementTile = true;
                try
                {
                    blueprint = targetDef.Instantiate(pos, orientation, tags);
                }
                finally
                {
                    template.IsReplacementTile = prev;
                }
            }
            else
            {
                blueprint = targetDef.Instantiate(pos, orientation, tags);
            }

            if (blueprint == null) return false;

            Rotatable rot = blueprint.GetComponent<Rotatable>();
            if (rot != null && orientation != Orientation.Neutral)
            {
                rot.SetOrientation(orientation);
            }

            // Preserve the exact wire connection pattern on the new blueprint.
            KAnimGraphTileVisualizer oldViz = oldBuilding.GetComponent<KAnimGraphTileVisualizer>();
            KAnimGraphTileVisualizer newViz = blueprint.GetComponent<KAnimGraphTileVisualizer>();
            if (newViz != null)
            {
                UtilityConnections conns = oldViz != null ? oldViz.Connections : (UtilityConnections)0;
                if (Game.Instance != null && Game.Instance.electricalConduitSystem != null)
                {
                    conns |= Game.Instance.electricalConduitSystem.GetConnections(cell, is_physical_building: false);
                }
                newViz.Connections = conns;

                if (useNativeReplacement)
                {
                    Grid.Objects[cell, (int)targetDef.ReplacementLayer] = blueprint;
                }

                if (Game.Instance != null && Game.Instance.electricalConduitSystem != null)
                {
                    KBatchedAnimController kbac = blueprint.GetComponent<KBatchedAnimController>();
                    if (kbac != null)
                    {
                        string vis = Game.Instance.electricalConduitSystem.GetVisualizerString(conns);
                        if (!string.IsNullOrEmpty(vis))
                        {
                            string placeAnim = vis + "_place";
                            if (kbac.HasAnimation(placeAnim))
                            {
                                kbac.Play(placeAnim);
                            }
                            else if (kbac.HasAnimation(vis))
                            {
                                kbac.Play(vis);
                            }
                        }
                    }
                }
            }
            else if (useNativeReplacement)
            {
                Grid.Objects[cell, (int)targetDef.ReplacementLayer] = blueprint;
            }

            Prioritizable pr = blueprint.GetComponent<Prioritizable>();
            if (pr != null)
            {
                pr.SetMasterPriority(GetBlueprintPriority());
            }

            if (useNativeReplacement && targetDef.TileLayer != ObjectLayer.NumLayers)
            {
                TileVisualizer.RefreshCell(cell, targetDef.TileLayer, targetDef.ReplacementLayer);
            }

            // Blueprint MarkArea may have flagged the overlapping old building; clean it up.
            oldBuilding.RemoveTag(GameTags.HasInvalidPorts);

            UpgradeRecord rec = new UpgradeRecord
            {
                OldBuilding = oldBuilding,
                Blueprint = blueprint,
                OldDef = oldDef,
                TargetDef = targetDef,
                Material = material,
                Cell = cell,
                OldOrientation = orientation,
                OldId = oldBuilding.GetInstanceID(),
                BlueprintId = blueprint.GetInstanceID(),
                NativeReplacement = useNativeReplacement,
                NativeReplacesOld = nativeReplacesOld,
                Completed = false
            };
            byOldId[rec.OldId] = rec;
            byBlueprintId[rec.BlueprintId] = rec;
            return true;
        }

        internal static void HandleBlueprintSpawn(GameObject blueprintGo)
        {
            if (blueprintGo == null) return;
            if (byBlueprintId.TryGetValue(blueprintGo.GetInstanceID(), out UpgradeRecord rec) && rec.OldBuilding != null)
            {
                rec.OldBuilding.RemoveTag(GameTags.HasInvalidPorts);
            }
        }

        internal static void HandleBlueprintCompleting(GameObject blueprintGo, WorkerBase worker, out CompletionState state)
        {
            state = default;
            if (blueprintGo == null) return;
            if (!byBlueprintId.TryGetValue(blueprintGo.GetInstanceID(), out UpgradeRecord rec)) return;
            byBlueprintId.Remove(rec.BlueprintId);
            byOldId.Remove(rec.OldId);
            if (rec.Completed) return;
            rec.Completed = true;

            // Native replacement already refunded and deleted the old candidate during OnCompleteWork.
            if (rec.NativeReplacement && rec.NativeReplacesOld) return;

            state = new CompletionState
            {
                Active = true,
                Cell = rec.Cell,
                TargetDef = rec.TargetDef,
                PreserveSwitchOff = false
            };

            if (rec.OldBuilding != null)
            {
                Switch oldSwitch = rec.OldBuilding.GetComponent<Switch>();
                if (oldSwitch != null && !oldSwitch.IsSwitchedOn)
                {
                    state.PreserveSwitchOff = true;
                }
                DeleteOldBuilding(rec.OldBuilding, worker);
            }
        }

        internal static void HandleBlueprintCompleted(CompletionState state)
        {
            if (!state.Active || !state.PreserveSwitchOff || state.TargetDef == null || !Grid.IsValidCell(state.Cell)) return;
            GameObject newGo = Grid.Objects[state.Cell, (int)state.TargetDef.ObjectLayer];
            Switch newSwitch = newGo != null ? newGo.GetComponent<Switch>() : null;
            if (newSwitch != null && switchSwitchedOnField != null)
            {
                switchSwitchedOnField.SetValue(newSwitch, false);
            }
        }

        internal static void HandleBlueprintCleanUp(GameObject blueprintGo)
        {
            if (blueprintGo == null) return;
            int bpId = blueprintGo.GetInstanceID();
            if (!byBlueprintId.TryGetValue(bpId, out UpgradeRecord rec)) return;
            byBlueprintId.Remove(bpId);
            byOldId.Remove(rec.OldId);
            if (rec.Completed) return;

            // Blueprint cancelled/destroyed before finishing: leave the old part intact.
            int cell = rec.Cell;
            if (rec.TargetDef != null && rec.TargetDef.TileLayer != ObjectLayer.NumLayers)
            {
                if (Grid.IsValidCell(cell) && Grid.Objects[cell, (int)rec.TargetDef.TileLayer] == blueprintGo)
                {
                    Grid.Objects[cell, (int)rec.TargetDef.TileLayer] = null;
                }
                TileVisualizer.RefreshCell(cell, rec.TargetDef.TileLayer, rec.TargetDef.ReplacementLayer);
            }

            if (rec.OldBuilding != null)
            {
                rec.OldBuilding.RemoveTag(GameTags.HasInvalidPorts);
                if (rec.OldDef != null && Grid.IsValidCell(cell))
                {
                    if (!rec.NativeReplacement
                        || !rec.NativeReplacesOld
                        || rec.OldDef.BuildLocationRule == BuildLocationRule.HighWattBridgeTile
                        || rec.OldDef.BuildLocationRule == BuildLocationRule.WireBridge)
                    {
                        rec.OldDef.MarkArea(cell, rec.OldOrientation, rec.OldDef.ObjectLayer, rec.OldBuilding);
                    }
                    if (rec.OldDef.TileLayer != ObjectLayer.NumLayers)
                    {
                        TileVisualizer.RefreshCell(cell, rec.OldDef.TileLayer, rec.OldDef.ReplacementLayer);
                    }
                }
            }
        }

        private static void DeleteOldBuilding(GameObject oldBuilding, WorkerBase worker)
        {
            if (oldBuilding == null) return;
            oldBuilding.RemoveTag(GameTags.HasInvalidPorts);
            UtilityNetworkLink link = oldBuilding.GetComponent<UtilityNetworkLink>();
            if (link != null && utilityLinkDisconnectMethod != null)
            {
                utilityLinkDisconnectMethod.Invoke(link, null);
            }
            SimCellOccupier occ = oldBuilding.GetComponent<SimCellOccupier>();
            if (occ != null)
            {
                occ.DestroySelf(null);
            }
            Deconstructable dec = oldBuilding.GetComponent<Deconstructable>();
            if (dec != null)
            {
                dec.SpawnItemsFromConstruction(worker);
            }
            oldBuilding.DeleteObject();
        }
    }

    [HarmonyPatch(typeof(Constructable), "OnSpawn")]
    internal static class Constructable_OnSpawn_WireUpgradePatch
    {
        private static void Postfix(Constructable __instance)
        {
            if (__instance != null) WireInPlaceUpgradeManager.HandleBlueprintSpawn(__instance.gameObject);
        }
    }

    [HarmonyPatch(typeof(Constructable), "FinishConstruction")]
    internal static class Constructable_FinishConstruction_WireUpgradePatch
    {
        private static void Prefix(Constructable __instance, UtilityConnections connections, WorkerBase workerForGameplayEvent, out WireInPlaceUpgradeManager.CompletionState __state)
        {
            __state = default;
            if (__instance != null) WireInPlaceUpgradeManager.HandleBlueprintCompleting(__instance.gameObject, workerForGameplayEvent, out __state);
        }

        private static void Postfix(WireInPlaceUpgradeManager.CompletionState __state)
        {
            WireInPlaceUpgradeManager.HandleBlueprintCompleted(__state);
        }
    }

    [HarmonyPatch(typeof(Constructable), "OnCleanUp")]
    internal static class Constructable_OnCleanUp_WireUpgradePatch
    {
        private static void Postfix(Constructable __instance)
        {
            if (__instance != null) WireInPlaceUpgradeManager.HandleBlueprintCleanUp(__instance.gameObject);
        }
    }
}
