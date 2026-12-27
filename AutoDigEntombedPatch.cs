using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace OniUtils
{
    /// <summary>
    /// Automatically places tile dig errands on solid material entombing completed buildings,
    /// matching the entombed building's priority. Respects manual cancellations and keeps
    /// existing dig errands synced when an entombed building's priority is changed.
    /// </summary>
    internal static class AutoDigEntombedManager
    {
        private static readonly Tag DigPlacerTag = new Tag("DigPlacer");
        private static readonly HashSet<BuildingComplete> PendingBuildings = new HashSet<BuildingComplete>();
        private static readonly HashSet<int> AutoDigCells = new HashSet<int>();
        private static readonly HashSet<int> SuppressedDigCells = new HashSet<int>();

        private static bool isFlushing;
        private static bool isSyncingPriority;

        public static void Reset()
        {
            PendingBuildings.Clear();
            AutoDigCells.Clear();
            SuppressedDigCells.Clear();
            isFlushing = false;
            isSyncingPriority = false;
        }

        public static void EnqueueBuilding(BuildingComplete building)
        {
            if (building == null || Game.quitting)
            {
                return;
            }

            PendingBuildings.Add(building);
        }

        public static void ClearSuppressedIfCleared(BuildingComplete building)
        {
            if (building == null || SuppressedDigCells.Count == 0)
            {
                return;
            }

            int[] cells = building.PlacementCells;
            if (cells == null)
            {
                return;
            }

            for (int i = 0; i < cells.Length; i++)
            {
                int cell = cells[i];
                if (SuppressedDigCells.Contains(cell) && !IsEntombedSolidCell(cell))
                {
                    SuppressedDigCells.Remove(cell);
                }
            }
        }

        public static void OnDigCancelled(Diggable diggable)
        {
            if (diggable == null || Game.quitting)
            {
                return;
            }

            int cell = Grid.PosToCell(diggable.gameObject);
            if (!Grid.IsValidCell(cell))
            {
                return;
            }

            bool wasAutoDig = AutoDigCells.Remove(cell);
            if (wasAutoDig || (IsEntombedSolidCell(cell) && HasEntombedBuildingAtCell(cell)))
            {
                SuppressedDigCells.Add(cell);
            }
        }

        public static void OnDigCleanedUp(Diggable diggable)
        {
            if (diggable == null)
            {
                return;
            }

            int cell = Grid.PosToCell(diggable.gameObject);
            if (Grid.IsValidCell(cell))
            {
                AutoDigCells.Remove(cell);
            }
        }

        public static void OnBuildingPriorityChanged(Prioritizable prioritizable, PrioritySetting newPriority)
        {
            if (isSyncingPriority || prioritizable == null || Game.quitting)
            {
                return;
            }

            BuildingComplete building = prioritizable.GetComponent<BuildingComplete>();
            if (building == null || building.Def == null || !building.Def.Entombable)
            {
                return;
            }

            Structure structure = building.GetComponent<Structure>();
            if (structure == null || !structure.IsEntombed())
            {
                return;
            }

            int[] cells = building.PlacementCells;
            if (cells == null || cells.Length == 0)
            {
                return;
            }

            isSyncingPriority = true;
            try
            {
                for (int i = 0; i < cells.Length; i++)
                {
                    int cell = cells[i];
                    if (!IsEntombedSolidCell(cell))
                    {
                        SuppressedDigCells.Remove(cell);
                        continue;
                    }

                    Diggable existing = Diggable.GetDiggable(cell);
                    if (existing != null)
                    {
                        Prioritizable digPrioritizable = existing.GetComponent<Prioritizable>();
                        if (digPrioritizable != null && digPrioritizable.GetMasterPriority() != newPriority)
                        {
                            digPrioritizable.SetMasterPriority(newPriority);
                        }
                        continue;
                    }

                    TryPlaceDigForCell(cell, newPriority);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Oni-Utils][AutoDigEntombed] Failed to sync priority: {ex.Message}");
            }
            finally
            {
                isSyncingPriority = false;
            }
        }

        public static void FlushPending()
        {
            if (isFlushing || PendingBuildings.Count == 0 || Game.quitting)
            {
                return;
            }

            if (Game.Instance == null || Assets.GetPrefab(DigPlacerTag) == null)
            {
                return;
            }

            isFlushing = true;
            try
            {
                // Snapshot so any re-entrant callbacks won't mutate during iteration.
                List<BuildingComplete> snapshot = new List<BuildingComplete>(PendingBuildings);
                PendingBuildings.Clear();

                for (int i = 0; i < snapshot.Count; i++)
                {
                    ProcessBuilding(snapshot[i]);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Oni-Utils][AutoDigEntombed] Flush error: {ex.Message}");
            }
            finally
            {
                isFlushing = false;
            }
        }

        private static void ProcessBuilding(BuildingComplete building)
        {
            if (building == null || building.gameObject == null)
            {
                return;
            }

            int[] cells = building.PlacementCells;
            if (cells == null || cells.Length == 0)
            {
                return;
            }

            for (int i = 0; i < cells.Length; i++)
            {
                int cell = cells[i];
                if (!IsEntombedSolidCell(cell))
                {
                    SuppressedDigCells.Remove(cell);
                }
            }

            Structure structure = building.GetComponent<Structure>();
            if (structure == null || !structure.IsEntombed())
            {
                return;
            }

            for (int i = 0; i < cells.Length; i++)
            {
                int cell = cells[i];
                if (!IsEntombedSolidCell(cell))
                {
                    continue;
                }

                // Respect any existing dig errand (player-placed or already auto-placed).
                if (Diggable.GetDiggable(cell) != null)
                {
                    continue;
                }

                PrioritySetting targetPriority = ResolveHighestEntombedBuildingPriority(cell, building);
                TryPlaceDigForCell(cell, targetPriority);
            }
        }

        private static bool TryPlaceDigForCell(int cell, PrioritySetting priority)
        {
            if (!IsEntombedSolidCell(cell))
            {
                return false;
            }

            if (SuppressedDigCells.Contains(cell))
            {
                return false;
            }

            Element element = Grid.Element[cell];
            if (element == null || element.hardness == byte.MaxValue || Diggable.Undiggable(element))
            {
                return false;
            }

            if (!IsCellRevealed(cell))
            {
                return false;
            }

            if (HasConstructable(cell))
            {
                return false;
            }

            if (Grid.Objects[cell, (int)ObjectLayer.DigPlacer] != null)
            {
                return false;
            }

            GameObject prefab = Assets.GetPrefab(DigPlacerTag);
            if (prefab == null)
            {
                return false;
            }

            GameObject digObj = Util.KInstantiate(prefab);
            Diggable diggable = digObj.GetComponent<Diggable>();
            if (diggable == null)
            {
                Util.KDestroyGameObject(digObj);
                return false;
            }

            Grid.SceneLayer sceneLayer = DigTool.Instance != null
                ? DigTool.Instance.visualizerLayer
                : Grid.SceneLayer.Move;
            Vector3 pos = Grid.CellToPosCBC(cell, sceneLayer);
            pos.z += -0.15f;
            digObj.transform.SetPosition(pos);

            diggable.digTypeFlags = (int)Diggable.DiggableType.Tile;
            digObj.SetActive(true);
            Grid.Objects[cell, (int)ObjectLayer.DigPlacer] = digObj;

            EasingAnimations easing = digObj.GetComponentInChildren<EasingAnimations>();
            if (easing != null)
            {
                easing.PlayAnimation("ScaleUp", 0f);
            }

            Prioritizable digPrioritizable = diggable.GetComponent<Prioritizable>();
            if (digPrioritizable != null)
            {
                bool prevSyncing = isSyncingPriority;
                isSyncingPriority = true;
                try
                {
                    digPrioritizable.SetMasterPriority(priority);
                }
                finally
                {
                    isSyncingPriority = prevSyncing;
                }
            }

            AutoDigCells.Add(cell);
            return true;
        }

        private static PrioritySetting ResolveHighestEntombedBuildingPriority(int cell, BuildingComplete fallback)
        {
            PrioritySetting best = GetBuildingPriority(fallback);
            bool hasBest = fallback != null;

            foreach (BuildingComplete entombed in Components.EntombedBuildings.Items)
            {
                if (entombed == null || entombed.gameObject == null || !entombed.PlacementCellsContainCell(cell))
                {
                    continue;
                }

                PrioritySetting candidate = GetBuildingPriority(entombed);
                if (!hasBest || candidate > best)
                {
                    best = candidate;
                    hasBest = true;
                }
            }

            return hasBest
                ? best
                : new PrioritySetting(PriorityScreen.PriorityClass.basic, 5);
        }

        private static PrioritySetting GetBuildingPriority(BuildingComplete building)
        {
            if (building != null)
            {
                Prioritizable p = building.GetComponent<Prioritizable>();
                if (p != null)
                {
                    return p.GetMasterPriority();
                }
            }

            return new PrioritySetting(PriorityScreen.PriorityClass.basic, 5);
        }

        private static bool HasEntombedBuildingAtCell(int cell)
        {
            foreach (BuildingComplete entombed in Components.EntombedBuildings.Items)
            {
                if (entombed != null && entombed.gameObject != null && entombed.PlacementCellsContainCell(cell))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsEntombedSolidCell(int cell)
        {
            if (!Grid.IsValidCell(cell))
            {
                return false;
            }

            Element element = Grid.Element[cell];
            return element != null && element.IsSolid && !Grid.Foundation[cell];
        }

        private static bool IsCellRevealed(int cell)
        {
            if (!PropertyTextures.IsFogOfWarEnabled)
            {
                return true;
            }

            return Grid.Revealed[cell] || Grid.Visible[cell] > 0;
        }

        private static bool HasConstructable(int cell)
        {
            for (int layer = 0; layer < (int)ObjectLayer.NumLayers; layer++)
            {
                GameObject obj = Grid.Objects[cell, layer];
                if (obj != null && obj.GetComponent<Constructable>() != null)
                {
                    return true;
                }
            }

            return false;
        }
    }

    [HarmonyPatch(typeof(Structure), "OnSpawn")]
    public static class Structure_OnSpawn_AutoDigPatch
    {
        public static void Postfix(Structure __instance)
        {
            if (__instance == null || !__instance.IsEntombed())
            {
                return;
            }

            BuildingComplete building = __instance.GetComponent<BuildingComplete>();
            if (building != null)
            {
                AutoDigEntombedManager.EnqueueBuilding(building);
            }
        }
    }

    [HarmonyPatch(typeof(Structure), "OnSolidChanged")]
    public static class Structure_OnSolidChanged_AutoDigPatch
    {
        public static void Postfix(Structure __instance)
        {
            if (__instance == null)
            {
                return;
            }

            BuildingComplete building = __instance.GetComponent<BuildingComplete>();
            if (building == null)
            {
                return;
            }

            AutoDigEntombedManager.ClearSuppressedIfCleared(building);

            if (__instance.IsEntombed())
            {
                AutoDigEntombedManager.EnqueueBuilding(building);
            }
        }
    }

    [HarmonyPatch(typeof(Prioritizable), nameof(Prioritizable.SetMasterPriority))]
    public static class Prioritizable_SetMasterPriority_AutoDigPatch
    {
        public static void Prefix(Prioritizable __instance, out PrioritySetting __state)
        {
            __state = __instance != null
                ? __instance.GetMasterPriority()
                : new PrioritySetting(PriorityScreen.PriorityClass.basic, 5);
        }

        public static void Postfix(Prioritizable __instance, PrioritySetting priority, PrioritySetting __state)
        {
            if (__instance == null || priority == __state)
            {
                return;
            }

            AutoDigEntombedManager.OnBuildingPriorityChanged(__instance, priority);
        }
    }

    [HarmonyPatch(typeof(CancellableDig), "OnCancel")]
    public static class CancellableDig_OnCancel_AutoDigPatch
    {
        public static void Prefix(CancellableDig __instance)
        {
            if (__instance == null)
            {
                return;
            }

            Diggable diggable = __instance.GetComponent<Diggable>();
            if (diggable != null)
            {
                AutoDigEntombedManager.OnDigCancelled(diggable);
            }
        }
    }

    [HarmonyPatch(typeof(Diggable), "OnCleanUp")]
    public static class Diggable_OnCleanUp_AutoDigPatch
    {
        public static void Postfix(Diggable __instance)
        {
            AutoDigEntombedManager.OnDigCleanedUp(__instance);
        }
    }

    [HarmonyPatch(typeof(Game), "LateUpdate")]
    public static class Game_LateUpdate_AutoDigPatch
    {
        public static void Postfix()
        {
            AutoDigEntombedManager.FlushPending();
        }
    }
}
