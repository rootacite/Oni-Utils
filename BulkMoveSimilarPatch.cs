using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace OniUtils
{
    /// <summary>
    /// Adds a SideScreen button to MovePickupablePlacer markers to queue all identical loose items
    /// on the same asteroid, and coordinates parallel MovePickupableChores so multiple Duplicants
    /// haul simultaneously without hitting Klei's stale CanPickup precondition loop.
    /// </summary>
    public class BulkMoveSimilarController : KMonoBehaviour, ISidescreenButtonControl, ISim1000ms
    {
        private struct ItemMatchKey : IEquatable<ItemMatchKey>
        {
            public Tag PrefabTag;
            public SimHashes ElementId;
            public bool IsCritter;

            public bool Equals(ItemMatchKey other)
            {
                return PrefabTag == other.PrefabTag && ElementId == other.ElementId && IsCritter == other.IsCritter;
            }

            public override bool Equals(object obj)
            {
                return obj is ItemMatchKey other && Equals(other);
            }

            public override int GetHashCode()
            {
                unchecked
                {
                    int hash = PrefabTag.GetHashCode();
                    hash = (hash * 397) ^ (int)ElementId;
                    hash = (hash * 397) ^ (IsCritter ? 1 : 0);
                    return hash;
                }
            }
        }

        private static readonly FieldInfo CancellableMoveFetchChoreField =
            AccessTools.Field(typeof(CancellableMove), "fetchChore");

        private static readonly MethodInfo CancellableMoveValidateMethod =
            AccessTools.Method(typeof(CancellableMove), "ValidateMovables");

        [MyCmpGet]
        private CancellableMove cancellableMove = null;

        private readonly Dictionary<MovePickupableChore, Movable> activeChores =
            new Dictionary<MovePickupableChore, Movable>();

        private readonly HashSet<Movable> assignedMovables = new HashSet<Movable>();
        private bool isCancelling;
        private bool isSyncing;
        private bool isBulkAdding;

        public string SidescreenTitle => "批量搬运";

        public string SidescreenButtonText
        {
            get
            {
                int count = CountEligibleMatchingMovables();
                return count > 0 ? $"搬运全部相同物体 (+{count})" : "当前世界无更多相同物体";
            }
        }

        public string SidescreenButtonTooltip => "将当前小行星所有未在容器内且可到达的相同物体（物品碎片、瓶装液/气等）全部加入此搬运任务，并允许多个复制人并行搬运。";

        public bool SidescreenEnabled()
        {
            return cancellableMove != null && HasValidReferenceObject();
        }

        public bool SidescreenButtonInteractable()
        {
            return CountEligibleMatchingMovables() > 0;
        }

        public void SetButtonTextOverride(ButtonMenuTextOverride textOverride)
        {
        }

        public int HorizontalGroupID()
        {
            return -1;
        }

        public int ButtonSideScreenSortOrder()
        {
            return 20;
        }

        protected override void OnCleanUp()
        {
            isCancelling = true;
            if (activeChores.Count > 0)
            {
                List<MovePickupableChore> copy = new List<MovePickupableChore>(activeChores.Keys);
                activeChores.Clear();
                assignedMovables.Clear();
                if (cancellableMove != null && CancellableMoveFetchChoreField != null)
                {
                    CancellableMoveFetchChoreField.SetValue(cancellableMove, null);
                }

                for (int i = 0; i < copy.Count; i++)
                {
                    MovePickupableChore c = copy[i];
                    if (c != null && !c.isComplete)
                    {
                        c.Cancel("CancelMove");
                    }
                }
            }
            base.OnCleanUp();
        }

        public void Sim1000ms(float dt)
        {
            if (cancellableMove == null || isCancelling || isSyncing || isBulkAdding)
            {
                return;
            }

            if ((cancellableMove.movingObjects != null && cancellableMove.movingObjects.Count > activeChores.Count)
                || activeChores.Count > 0)
            {
                SyncParallelChores(allowDestroyIfDone: false);
            }
        }

        public void OnSidescreenButtonPressed()
        {
            List<Movable> matches = new List<Movable>();
            CollectEligibleMatchingMovables(matches);
            if (matches.Count == 0)
            {
                return;
            }

            int targetCell = Grid.PosToCell(this);
            int added = 0;

            isBulkAdding = true;
            try
            {
                for (int i = 0; i < matches.Count; i++)
                {
                    Movable m = matches[i];
                    if (m != null && !m.IsMarkedForMove && m.CanMoveTo(targetCell))
                    {
                        m.MoveToLocation(targetCell);
                        added++;
                    }
                }
            }
            finally
            {
                isBulkAdding = false;
            }

            if (added > 0)
            {
                SyncParallelChores(allowDestroyIfDone: false);

                string sound = GlobalAssets.GetSound("HUD_Click");
                if (!string.IsNullOrEmpty(sound))
                {
                    KMonoBehaviour.PlaySound(sound);
                }

                if (PopFXManager.Instance != null)
                {
                    PopFXManager.Instance.SpawnFX(
                        PopFXManager.Instance.sprite_Plus,
                        $"已添加 {added} 个相同物体",
                        null,
                        transform.GetPosition(),
                        1.6f,
                        false,
                        true);
                }
            }
        }

        public void SyncParallelChores(bool allowDestroyIfDone = true)
        {
            if (isCancelling || isSyncing || isBulkAdding || cancellableMove == null)
            {
                return;
            }

            isSyncing = true;
            try
            {
                RegisterExistingVanillaChore();
                PruneCompletedChores();

                CancellableMoveValidateMethod?.Invoke(cancellableMove, null);

                List<Ref<Movable>> movingObjects = cancellableMove.movingObjects;
                HashSet<Movable> validMovingSet = new HashSet<Movable>();
                if (movingObjects != null)
                {
                    for (int i = 0; i < movingObjects.Count; i++)
                    {
                        Movable m = movingObjects[i] != null ? movingObjects[i].Get() : null;
                        if (m != null)
                        {
                            validMovingSet.Add(m);
                        }
                    }
                }

                // Cancel idle chores pointing at stale, removed, stored, or arrived targets.
                List<MovePickupableChore> staleIdleChores = null;
                foreach (KeyValuePair<MovePickupableChore, Movable> kvp in activeChores)
                {
                    MovePickupableChore chore = kvp.Key;
                    Movable target = kvp.Value;
                    if (chore == null || chore.driver != null)
                    {
                        continue;
                    }

                    bool targetValid = target != null
                        && validMovingSet.Contains(target)
                        && IsMovableEligibleForNewChore(target, out _);
                    if (!targetValid)
                    {
                        if (staleIdleChores == null) staleIdleChores = new List<MovePickupableChore>();
                        staleIdleChores.Add(chore);
                    }
                }

                if (staleIdleChores != null)
                {
                    for (int i = 0; i < staleIdleChores.Count; i++)
                    {
                        CancelTrackedChore(staleIdleChores[i]);
                    }
                }

                if ((movingObjects == null || movingObjects.Count == 0) && activeChores.Count == 0)
                {
                    SyncVanillaFetchChoreField();
                    if (allowDestroyIfDone && gameObject != null)
                    {
                        Util.KDestroyGameObject(gameObject);
                    }
                    return;
                }

                // Gather unassigned candidate movables split by current reachability.
                int targetCell = Grid.PosToCell(this);
                Grid.CellToXY(targetCell, out int tx, out int ty);

                List<Movable> reachableCandidates = new List<Movable>();
                List<Movable> fallbackCandidates = new List<Movable>();

                foreach (Movable m in validMovingSet)
                {
                    if (assignedMovables.Contains(m))
                    {
                        continue;
                    }

                    if (!IsMovableEligibleForNewChore(m, out bool isReachableNow))
                    {
                        continue;
                    }

                    if (isReachableNow)
                    {
                        reachableCandidates.Add(m);
                    }
                    else
                    {
                        fallbackCandidates.Add(m);
                    }
                }

                if (reachableCandidates.Count > 1)
                {
                    reachableCandidates.Sort((a, b) =>
                        GetCellManhattanDistance(Grid.PosToCell(a), tx, ty)
                        .CompareTo(GetCellManhattanDistance(Grid.PosToCell(b), tx, ty)));
                }

                // If reachable candidates exist, free up any idle chores stuck on unreachable items.
                if (reachableCandidates.Count > 0)
                {
                    List<MovePickupableChore> unreachableIdleChores = null;
                    foreach (KeyValuePair<MovePickupableChore, Movable> kvp in activeChores)
                    {
                        MovePickupableChore chore = kvp.Key;
                        Movable target = kvp.Value;
                        if (chore == null || chore.driver != null || target == null)
                        {
                            continue;
                        }

                        if (!IsMovableEligibleForNewChore(target, out bool isReachableNow) || !isReachableNow)
                        {
                            if (unreachableIdleChores == null) unreachableIdleChores = new List<MovePickupableChore>();
                            unreachableIdleChores.Add(chore);
                        }
                    }

                    if (unreachableIdleChores != null)
                    {
                        for (int i = 0; i < unreachableIdleChores.Count; i++)
                        {
                            CancelTrackedChore(unreachableIdleChores[i]);
                        }
                    }
                }

                int maxParallel = GetMaxParallelChores();
                int reachableIdx = 0;
                while (activeChores.Count < maxParallel && reachableIdx < reachableCandidates.Count)
                {
                    Movable candidate = reachableCandidates[reachableIdx++];
                    SpawnChoreForMovable(candidate);
                }

                // Keep one fallback chore only if nothing else is active, so unreachable manual moves display status.
                if (activeChores.Count == 0 && fallbackCandidates.Count > 0)
                {
                    SpawnChoreForMovable(fallbackCandidates[0]);
                }

                SyncVanillaFetchChoreField();
            }
            finally
            {
                isSyncing = false;
            }
        }

        public void HandleChoreEnded(Chore chore)
        {
            if (chore is MovePickupableChore mpc && activeChores.Remove(mpc))
            {
                RebuildAssignedSet();
            }

            if (isCancelling)
            {
                return;
            }

            SyncParallelChores(allowDestroyIfDone: true);
        }

        public void HandleCancel(Movable cancelMovable)
        {
            if (isCancelling || cancellableMove == null)
            {
                return;
            }

            List<Ref<Movable>> movables = cancellableMove.movingObjects;

            if (cancelMovable == null)
            {
                isCancelling = true;
                try
                {
                    RegisterExistingVanillaChore();

                    if (movables != null)
                    {
                        for (int i = movables.Count - 1; i >= 0; i--)
                        {
                            Ref<Movable> r = movables[i];
                            Movable m = r != null ? r.Get() : null;
                            if (m != null)
                            {
                                m.ClearMove();
                            }
                            movables.RemoveAt(i);
                        }
                    }

                    List<MovePickupableChore> toCancel = new List<MovePickupableChore>(activeChores.Keys);
                    activeChores.Clear();
                    assignedMovables.Clear();

                    if (CancellableMoveFetchChoreField != null)
                    {
                        CancellableMoveFetchChoreField.SetValue(cancellableMove, null);
                    }

                    for (int i = 0; i < toCancel.Count; i++)
                    {
                        MovePickupableChore c = toCancel[i];
                        if (c != null && !c.isComplete)
                        {
                            c.Cancel("CancelMove");
                        }
                    }

                    if (gameObject != null)
                    {
                        Util.KDestroyGameObject(gameObject);
                    }
                }
                finally
                {
                    isCancelling = false;
                }
                return;
            }

            isCancelling = true;
            try
            {
                RegisterExistingVanillaChore();

                if (movables != null)
                {
                    for (int i = movables.Count - 1; i >= 0; i--)
                    {
                        Ref<Movable> r = movables[i];
                        Movable m = r != null ? r.Get() : null;
                        if (m == null || m == cancelMovable)
                        {
                            if (m != null)
                            {
                                m.ClearMove();
                            }
                            movables.RemoveAt(i);
                        }
                    }
                }

                List<MovePickupableChore> matchingChores = null;
                foreach (KeyValuePair<MovePickupableChore, Movable> kvp in activeChores)
                {
                    if (kvp.Value == cancelMovable)
                    {
                        if (matchingChores == null) matchingChores = new List<MovePickupableChore>();
                        matchingChores.Add(kvp.Key);
                    }
                }

                if (matchingChores != null)
                {
                    for (int i = 0; i < matchingChores.Count; i++)
                    {
                        MovePickupableChore c = matchingChores[i];
                        activeChores.Remove(c);
                        if (c != null && !c.isComplete)
                        {
                            c.Cancel("CancelMove");
                        }
                    }
                    RebuildAssignedSet();
                }

                SyncVanillaFetchChoreField();
            }
            finally
            {
                isCancelling = false;
            }

            SyncParallelChores(allowDestroyIfDone: true);
        }

        public bool HasOtherActiveDrivers(Movable excludingMovable)
        {
            foreach (KeyValuePair<MovePickupableChore, Movable> kvp in activeChores)
            {
                MovePickupableChore c = kvp.Key;
                if (c != null && !c.isComplete && c.driver != null && kvp.Value != excludingMovable)
                {
                    return true;
                }
            }
            return false;
        }

        private static int GetMaxParallelChores()
        {
            int minionCount = Components.LiveMinionIdentities != null ? Components.LiveMinionIdentities.Count : 8;
            return Mathf.Clamp(minionCount + 4, 8, 32);
        }

        private void RegisterExistingVanillaChore()
        {
            if (cancellableMove == null || CancellableMoveFetchChoreField == null)
            {
                return;
            }

            MovePickupableChore existing = CancellableMoveFetchChoreField.GetValue(cancellableMove) as MovePickupableChore;
            if (existing == null || existing.isComplete || activeChores.ContainsKey(existing))
            {
                return;
            }

            Movable target = null;
            if (existing.smi != null)
            {
                GameObject srcGo = existing.smi.sm.pickupablesource.Get(existing.smi);
                if (srcGo != null)
                {
                    target = srcGo.GetComponent<Movable>();
                }
            }

            activeChores[existing] = target;
            if (target != null)
            {
                assignedMovables.Add(target);
            }
        }

        private void PruneCompletedChores()
        {
            List<MovePickupableChore> dead = null;
            foreach (KeyValuePair<MovePickupableChore, Movable> kvp in activeChores)
            {
                if (kvp.Key == null || kvp.Key.isComplete)
                {
                    if (dead == null) dead = new List<MovePickupableChore>();
                    dead.Add(kvp.Key);
                }
            }

            if (dead != null)
            {
                for (int i = 0; i < dead.Count; i++)
                {
                    activeChores.Remove(dead[i]);
                }
                RebuildAssignedSet();
            }
        }

        private void RebuildAssignedSet()
        {
            assignedMovables.Clear();
            foreach (Movable m in activeChores.Values)
            {
                if (m != null)
                {
                    assignedMovables.Add(m);
                }
            }
        }

        private void CancelTrackedChore(MovePickupableChore chore)
        {
            activeChores.Remove(chore);
            RebuildAssignedSet();

            if (chore == null || chore.isComplete)
            {
                return;
            }

            bool prevCancelling = isCancelling;
            isCancelling = true;
            try
            {
                chore.Cancel("CancelMove");
            }
            finally
            {
                isCancelling = prevCancelling;
            }
        }

        private void SpawnChoreForMovable(Movable candidate)
        {
            if (candidate == null || candidate.gameObject == null)
            {
                return;
            }

            MovePickupableChore chore = new MovePickupableChore(cancellableMove, candidate.gameObject, cancellableMove.OnChoreEnd);
            activeChores[chore] = candidate;
            assignedMovables.Add(candidate);
        }

        private void SyncVanillaFetchChoreField()
        {
            if (cancellableMove == null || CancellableMoveFetchChoreField == null)
            {
                return;
            }

            MovePickupableChore firstLive = null;
            foreach (MovePickupableChore c in activeChores.Keys)
            {
                if (c != null && !c.isComplete)
                {
                    firstLive = c;
                    break;
                }
            }

            CancellableMoveFetchChoreField.SetValue(cancellableMove, firstLive);
        }

        private static bool IsMovableEligibleForNewChore(Movable m, out bool isReachableNow)
        {
            isReachableNow = false;
            if (m == null || m.gameObject == null || !m.gameObject.activeInHierarchy)
            {
                return false;
            }

            if (!m.TryGetComponent<Pickupable>(out Pickupable p) || p.storage != null)
            {
                return false;
            }

            KPrefabID pid = p.KPrefabID;
            if (pid == null || pid.HasTag(GameTags.Stored) || pid.HasTag(GameTags.StoredPrivate))
            {
                return false;
            }

            if (p.FetchTotalAmount <= 0f)
            {
                return false;
            }

            int cell = p.cachedCell;
            isReachableNow = !p.IsEntombed
                && !pid.HasTag(GameTags.Entombed)
                && Grid.IsValidCell(cell)
                && MinionGroupProber.Get().IsReachable(cell, OffsetGroups.Standard)
                && !TransferArmPickupRestrictManager.IsCellRestrictedThreadSafe(cell);
            return true;
        }

        private bool HasValidReferenceObject()
        {
            if (cancellableMove == null || cancellableMove.movingObjects == null)
            {
                return false;
            }

            List<Ref<Movable>> list = cancellableMove.movingObjects;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] != null && list[i].Get() != null)
                {
                    return true;
                }
            }
            return false;
        }

        private static bool TryBuildKey(GameObject go, out ItemMatchKey key)
        {
            key = default;
            if (go == null || !go.TryGetComponent<KPrefabID>(out KPrefabID pid))
            {
                return false;
            }

            SimHashes elemId = SimHashes.Void;
            if (go.TryGetComponent<PrimaryElement>(out PrimaryElement pe))
            {
                elemId = pe.ElementID;
            }

            key = new ItemMatchKey
            {
                PrefabTag = pid.PrefabTag,
                ElementId = elemId,
                IsCritter = Movable.IsCritterPickupable(go)
            };
            return true;
        }

        private void CollectReferenceKeys(HashSet<ItemMatchKey> outKeys)
        {
            outKeys.Clear();
            if (cancellableMove == null || cancellableMove.movingObjects == null)
            {
                return;
            }

            List<Ref<Movable>> list = cancellableMove.movingObjects;
            for (int i = 0; i < list.Count; i++)
            {
                Ref<Movable> r = list[i];
                Movable m = r != null ? r.Get() : null;
                if (m != null && TryBuildKey(m.gameObject, out ItemMatchKey key))
                {
                    outKeys.Add(key);
                }
            }
        }

        private int CountEligibleMatchingMovables()
        {
            List<Movable> list = new List<Movable>();
            CollectEligibleMatchingMovables(list);
            return list.Count;
        }

        private static int GetCellManhattanDistance(int cell, int targetX, int targetY)
        {
            if (!Grid.IsValidCell(cell))
            {
                return int.MaxValue;
            }

            Grid.CellToXY(cell, out int cx, out int cy);
            return Mathf.Abs(cx - targetX) + Mathf.Abs(cy - targetY);
        }

        private void CollectEligibleMatchingMovables(List<Movable> outList)
        {
            outList.Clear();
            if (cancellableMove == null || Components.Pickupables == null)
            {
                return;
            }

            HashSet<ItemMatchKey> refKeys = new HashSet<ItemMatchKey>();
            CollectReferenceKeys(refKeys);
            if (refKeys.Count == 0)
            {
                return;
            }

            int targetCell = Grid.PosToCell(this);
            int targetWorldId = this.GetMyWorldId();
            if (!Grid.IsValidCell(targetCell) || targetWorldId == -1)
            {
                return;
            }

            Grid.CellToXY(targetCell, out int tx, out int ty);
            List<Pickupable> items = Components.Pickupables.Items;
            for (int i = 0; i < items.Count; i++)
            {
                Pickupable p = items[i];
                if (p == null || p.storage != null || p.gameObject == null || !p.gameObject.activeInHierarchy)
                {
                    continue;
                }

                if (p.GetMyWorldId() != targetWorldId)
                {
                    continue;
                }

                KPrefabID pid = p.KPrefabID;
                if (pid == null
                    || pid.HasTag(GameTags.Stored)
                    || pid.HasTag(GameTags.StoredPrivate)
                    || pid.HasTag(GameTags.Entombed))
                {
                    continue;
                }

                if (p.IsEntombed || p.FetchTotalAmount <= 0f)
                {
                    continue;
                }

                int cell = p.cachedCell;
                if (cell == targetCell || !Grid.IsValidCell(cell) || !Grid.IsVisible(cell))
                {
                    continue;
                }

                if (!MinionGroupProber.Get().IsReachable(cell, OffsetGroups.Standard))
                {
                    continue;
                }

                if (TransferArmPickupRestrictManager.IsCellRestrictedThreadSafe(cell))
                {
                    continue;
                }

                if (!TryBuildKey(p.gameObject, out ItemMatchKey key) || !refKeys.Contains(key))
                {
                    continue;
                }

                if (!p.TryGetComponent<Movable>(out Movable m)
                    || m.IsMarkedForMove
                    || !m.HasTagRequiredToMove()
                    || !m.CanMoveTo(targetCell))
                {
                    continue;
                }

                outList.Add(m);
            }

            if (outList.Count > 1)
            {
                outList.Sort((a, b) =>
                    GetCellManhattanDistance(Grid.PosToCell(a), tx, ty)
                    .CompareTo(GetCellManhattanDistance(Grid.PosToCell(b), tx, ty)));
            }
        }
    }

    // Force each MovePickupableChore to complete cleanly after delivering its assigned item
    // instead of looping via smi.GoTo(fetch) with a stale CanPickup precondition bound to
    // the original (now delivered/absorbed) Pickupable.
    [HarmonyPatch(typeof(MovePickupableChore.States), "IsDeliveryComplete")]
    public static class MovePickupableChore_States_IsDeliveryComplete_Patch
    {
        public static bool Prefix(ref bool __result)
        {
            __result = true;
            return false;
        }
    }

    [HarmonyPatch(typeof(MovePickupablePlacerConfig), nameof(MovePickupablePlacerConfig.CreatePrefab))]
    public static class MovePickupablePlacerConfig_CreatePrefab_BulkMovePatch
    {
        public static void Postfix(GameObject __result)
        {
            if (__result != null)
            {
                __result.AddOrGet<BulkMoveSimilarController>();
            }
        }
    }

    [HarmonyPatch(typeof(CancellableMove), "OnSpawn")]
    public static class CancellableMove_OnSpawn_BulkMovePatch
    {
        public static void Prefix(CancellableMove __instance)
        {
            if (__instance != null && __instance.gameObject != null)
            {
                __instance.gameObject.AddOrGet<BulkMoveSimilarController>();
            }
        }

        public static void Postfix(CancellableMove __instance)
        {
            if (__instance != null && __instance.TryGetComponent<BulkMoveSimilarController>(out BulkMoveSimilarController ctrl))
            {
                ctrl.SyncParallelChores(allowDestroyIfDone: false);
            }
        }
    }

    [HarmonyPatch(typeof(CancellableMove), nameof(CancellableMove.SetMovable))]
    public static class CancellableMove_SetMovable_BulkMovePatch
    {
        public static void Postfix(CancellableMove __instance)
        {
            if (__instance != null && __instance.TryGetComponent<BulkMoveSimilarController>(out BulkMoveSimilarController ctrl))
            {
                ctrl.SyncParallelChores(allowDestroyIfDone: false);
            }
        }
    }

    [HarmonyPatch(typeof(CancellableMove), nameof(CancellableMove.OnChoreEnd))]
    public static class CancellableMove_OnChoreEnd_BulkMovePatch
    {
        public static bool Prefix(CancellableMove __instance, Chore chore)
        {
            if (__instance != null && __instance.TryGetComponent<BulkMoveSimilarController>(out BulkMoveSimilarController ctrl))
            {
                ctrl.HandleChoreEnded(chore);
                return false;
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(CancellableMove), nameof(CancellableMove.OnCancel), new[] { typeof(Movable) })]
    public static class CancellableMove_OnCancel_BulkMovePatch
    {
        public static bool Prefix(CancellableMove __instance, Movable cancel_movable)
        {
            if (__instance != null && __instance.TryGetComponent<BulkMoveSimilarController>(out BulkMoveSimilarController ctrl))
            {
                ctrl.HandleCancel(cancel_movable);
                return false;
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(CancellableMove), nameof(CancellableMove.RemoveMovable))]
    public static class CancellableMove_RemoveMovable_BulkMovePatch
    {
        public static bool Prefix(CancellableMove __instance, Movable moved)
        {
            if (__instance == null || !__instance.TryGetComponent<BulkMoveSimilarController>(out BulkMoveSimilarController ctrl))
            {
                return true;
            }

            List<Ref<Movable>> movables = __instance.movingObjects;
            if (movables != null)
            {
                for (int i = movables.Count - 1; i >= 0; i--)
                {
                    Ref<Movable> r = movables[i];
                    Movable m = r != null ? r.Get() : null;
                    if (m == null || m == moved)
                    {
                        movables.RemoveAt(i);
                    }
                }
            }

            if ((movables == null || movables.Count <= 0) && !ctrl.HasOtherActiveDrivers(moved))
            {
                ctrl.HandleCancel(null);
            }
            return false;
        }
    }
}
