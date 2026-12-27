using System;
using System.Collections.Generic;
using System.Runtime.Serialization;
using HarmonyLib;
using KSerialization;
using UnityEngine;

namespace OniUtils
{
    public struct DagUnit : IEquatable<DagUnit>
    {
        public bool IsGroup;
        public int Id;

        public static readonly DagUnit Invalid = new DagUnit { IsGroup = false, Id = KPrefabID.InvalidInstanceID };

        public static DagUnit Singleton(int nodeId)
        {
            return new DagUnit { IsGroup = false, Id = nodeId };
        }

        public static DagUnit Group(int groupId)
        {
            return new DagUnit { IsGroup = true, Id = groupId };
        }

        public bool IsValid => IsGroup ? Id > 0 : Id != KPrefabID.InvalidInstanceID;

        public bool Equals(DagUnit other)
        {
            return IsGroup == other.IsGroup && Id == other.Id;
        }

        public override bool Equals(object obj)
        {
            return obj is DagUnit other && Equals(other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                return (IsGroup ? 397 : 17) ^ Id;
            }
        }

        public static bool operator ==(DagUnit a, DagUnit b)
        {
            return a.Equals(b);
        }

        public static bool operator !=(DagUnit a, DagUnit b)
        {
            return !a.Equals(b);
        }
    }

    public enum DagAddResult
    {
        Added,
        SelfLoop,
        Duplicate,
        CycleDetected,
        CrossWorld,
        InvalidNode
    }

    public enum DagGroupResult
    {
        Grouped,
        AlreadySameGroup,
        CycleDetected,
        CrossWorld,
        InvalidNode
    }

    public struct SequenceContinuityLease
    {
        public int SourceNodeId;
        public int PreferredDuplicantId;
        public string SourceCategory;
        public float ExclusiveUntilTime;
        public float AffinityUntilTime;
    }

    public struct DagNodeVisual
    {
        public int InstanceId;
        public int GroupId;
        public Vector3 WorldCenter;
        public Vector3 WorldMin;
        public Vector3 WorldMax;
        public Color WccColor;
        public bool IsBlocked;
        public int InDegree;
        public int OutDegree;
    }

    public struct DagEdgeVisual
    {
        public DagUnit FromUnit;
        public DagUnit ToUnit;
        public Vector3 FromWorld;
        public Vector3 ToWorld;
        public Color WccColor;
    }

    public enum DagContinuityStatus
    {
        None = 0,
        Preferred = 1,
        SoftYieldToOther = 2
    }

    public struct DagGroupVisual
    {
        public int GroupId;
        public Color WccColor;
        public bool IsBlocked;
        public List<int> MemberIds;
        public List<Vector3> MemberCenters;
        public List<Vector3> MemberMins;
        public List<Vector3> MemberMaxs;
    }

    /// <summary>
    /// Manages the unit-level task-ordering DAG (supporting unordered Ctrl-grouped task sets),
    /// WCC dynamic coloring, thread-safe chore blocking, and save persistence.
    /// </summary>
    public static class PriorityDagManager
    {
        private static readonly HashSet<int> nodes = new HashSet<int>();
        private static readonly Dictionary<int, int> nodeToGroup = new Dictionary<int, int>();
        private static readonly Dictionary<int, HashSet<int>> groupMembers = new Dictionary<int, HashSet<int>>();
        private static int nextGroupId = 1;

        private static readonly Dictionary<DagUnit, HashSet<DagUnit>> unitOutgoing = new Dictionary<DagUnit, HashSet<DagUnit>>();
        private static readonly Dictionary<DagUnit, HashSet<DagUnit>> unitIncoming = new Dictionary<DagUnit, HashSet<DagUnit>>();

        // Swapped atomically on main thread; safe for lock-free worker-thread reads.
        private static volatile HashSet<int> blockedNodeIdsSnapshot = new HashSet<int>();

        private const float ContinuityExclusiveWindowSeconds = 1.5f;
        private const float ContinuityAffinityWindowSeconds = 6.0f;
        private static readonly Dictionary<int, SequenceContinuityLease> continuityLeases = new Dictionary<int, SequenceContinuityLease>();
        private static readonly HashSet<int> leasedDuplicantIds = new HashSet<int>();
        private static volatile Dictionary<int, SequenceContinuityLease> continuityLeasesSnapshot = new Dictionary<int, SequenceContinuityLease>();

        private static Dictionary<int, int> nodeToColorId = new Dictionary<int, int>();
        private static readonly Dictionary<int, Color> dynamicColors = new Dictionary<int, Color>();
        private static int nextDynamicColorId;
        private static int currentWccCount;
        private static int currentEdgeCount;
        private static float pruneUnlockRealtime;

        private static readonly System.Random rng = new System.Random();

        private static readonly Color[] PresetWccColors =
        {
            new Color(0.18f, 0.88f, 0.96f, 1f), // Cyan
            new Color(1.00f, 0.58f, 0.16f, 1f), // Orange
            new Color(0.24f, 0.90f, 0.48f, 1f), // Emerald
            new Color(0.98f, 0.34f, 0.78f, 1f), // Magenta
            new Color(1.00f, 0.84f, 0.22f, 1f), // Gold
            new Color(0.66f, 0.44f, 1.00f, 1f), // Violet
            new Color(1.00f, 0.34f, 0.38f, 1f), // CoralRed
            new Color(0.20f, 0.92f, 0.76f, 1f), // MintTeal
            new Color(0.68f, 0.94f, 0.22f, 1f), // Lime
            new Color(0.46f, 0.64f, 1.00f, 1f), // Periwinkle
            new Color(1.00f, 0.58f, 0.66f, 1f), // PeachRose
            new Color(0.98f, 0.70f, 0.24f, 1f)  // Amber
        };

        public static readonly Chore.Precondition NotBlockedByPriorityDag = new Chore.Precondition
        {
            id = "OniUtils_NotBlockedByPriorityDag",
            description = "等待前置连线任务完成",
            sortOrder = -3,
            canExecuteOnAnyThread = true,
            fn = CheckNotBlockedByDag
        };

        public static readonly Chore.Precondition SequenceContinuityAffinity = new Chore.Precondition
        {
            id = "OniUtils_SequenceContinuityAffinity",
            description = "等待上一任务执行者衔接",
            sortOrder = -2,
            canExecuteOnAnyThread = true,
            fn = CheckSequenceContinuity
        };

        public static event System.Action OnGraphChanged;

        public static int TotalEdgeCount => currentEdgeCount;
        public static int TotalGroupCount => groupMembers.Count;
        public static int TotalWccCount => currentWccCount;
        public static bool HasAnyBlockedNodes => blockedNodeIdsSnapshot.Count > 0;

        static PriorityDagManager()
        {
            nextDynamicColorId = PresetWccColors.Length;
        }

        public static DagUnit GetUnit(int nodeId)
        {
            if (nodeId == KPrefabID.InvalidInstanceID)
            {
                return DagUnit.Invalid;
            }

            if (nodeToGroup.TryGetValue(nodeId, out int gid))
            {
                return DagUnit.Group(gid);
            }

            return DagUnit.Singleton(nodeId);
        }

        public static bool TryGetGroupId(int nodeId, out int groupId)
        {
            if (nodeId == KPrefabID.InvalidInstanceID)
            {
                groupId = 0;
                return false;
            }

            return nodeToGroup.TryGetValue(nodeId, out groupId);
        }

        public static bool HasNode(int instanceId)
        {
            return instanceId != KPrefabID.InvalidInstanceID && nodes.Contains(instanceId);
        }

        public static bool IsNodeBlockedThreadSafe(int instanceId)
        {
            if (instanceId == KPrefabID.InvalidInstanceID)
            {
                return false;
            }

            HashSet<int> snap = blockedNodeIdsSnapshot;
            return snap.Count > 0 && snap.Contains(instanceId);
        }

        public static bool IsConstructableSupplyChore(Chore chore)
        {
            if (!(chore is FetchChore fc))
            {
                return false;
            }

            if (Db.Get() != null && Db.Get().ChoreTypes != null && fc.choreType == Db.Get().ChoreTypes.BuildFetch)
            {
                return true;
            }

            if (fc.destination != null && fc.destination.GetComponent<Constructable>() != null)
            {
                return true;
            }

            GameObject targetGo = fc.target != null ? fc.target.gameObject : null;
            return targetGo != null && targetGo.GetComponent<Constructable>() != null;
        }

        public static bool IsChoreBlockedByDagThreadSafe(Chore chore)
        {
            if (chore == null || !HasAnyBlockedNodes || IsConstructableSupplyChore(chore))
            {
                return false;
            }

            if (chore.target != null && chore.target.gameObject != null
                && chore.target.gameObject.TryGetComponent<KPrefabID>(out KPrefabID targetPid)
                && IsNodeBlockedThreadSafe(targetPid.InstanceID))
            {
                return true;
            }

            if (chore.gameObject != null
                && chore.gameObject.TryGetComponent<KPrefabID>(out KPrefabID objPid)
                && IsNodeBlockedThreadSafe(objPid.InstanceID))
            {
                return true;
            }

            if (chore is FetchChore fc && fc.destination != null && fc.destination.gameObject != null
                && fc.destination.gameObject.TryGetComponent<KPrefabID>(out KPrefabID destPid)
                && IsNodeBlockedThreadSafe(destPid.InstanceID))
            {
                return true;
            }

            return false;
        }

        public static DagContinuityStatus GetContinuityStatusThreadSafe(Chore chore, int dupePrefabInstanceId)
        {
            Dictionary<int, SequenceContinuityLease> snap = continuityLeasesSnapshot;
            if (snap.Count == 0 || chore == null || chore.choreType == null || dupePrefabInstanceId == KPrefabID.InvalidInstanceID)
            {
                return DagContinuityStatus.None;
            }

            GameObject targetGo = (chore.target != null && chore.target.gameObject != null) ? chore.target.gameObject : chore.gameObject;
            if (targetGo == null || !targetGo.TryGetComponent<KPrefabID>(out KPrefabID targetPid))
            {
                return DagContinuityStatus.None;
            }

            if (!snap.TryGetValue(targetPid.InstanceID, out SequenceContinuityLease lease))
            {
                return DagContinuityStatus.None;
            }

            float now = GameClock.Instance != null ? GameClock.Instance.GetTime() : 0f;
            if (now >= lease.AffinityUntilTime)
            {
                return DagContinuityStatus.None;
            }

            if (GetChoreCategory(chore.choreType) != lease.SourceCategory)
            {
                return DagContinuityStatus.None;
            }

            return dupePrefabInstanceId == lease.PreferredDuplicantId
                ? DagContinuityStatus.Preferred
                : DagContinuityStatus.SoftYieldToOther;
        }

        public static bool HasActiveContinuityLeaseForOther(GameObject targetGo, int dupePrefabInstanceId)
        {
            Dictionary<int, SequenceContinuityLease> snap = continuityLeasesSnapshot;
            if (snap.Count == 0 || targetGo == null || !targetGo.TryGetComponent<KPrefabID>(out KPrefabID targetPid))
            {
                return false;
            }

            if (!snap.TryGetValue(targetPid.InstanceID, out SequenceContinuityLease lease))
            {
                return false;
            }

            float now = GameClock.Instance != null ? GameClock.Instance.GetTime() : 0f;
            return now < lease.AffinityUntilTime && lease.PreferredDuplicantId != dupePrefabInstanceId;
        }

        public static bool HasOutgoingEdges(Chore chore)
        {
            if (unitOutgoing.Count == 0 || chore == null)
            {
                return false;
            }

            GameObject targetGo = (chore.target != null && chore.target.gameObject != null) ? chore.target.gameObject : chore.gameObject;
            if (targetGo == null || !targetGo.TryGetComponent<KPrefabID>(out KPrefabID targetPid))
            {
                return false;
            }

            int id = targetPid.InstanceID;
            return nodes.Contains(id)
                && unitOutgoing.TryGetValue(GetUnit(id), out HashSet<DagUnit> outs)
                && outs.Count > 0;
        }

        public static bool IsDuplicantOnDagContinuity(GameObject dupeGo, Chore chore)
        {
            if (dupeGo == null || chore == null || !dupeGo.TryGetComponent<KPrefabID>(out KPrefabID dPid))
            {
                return false;
            }

            return GetContinuityStatusThreadSafe(chore, dPid.InstanceID) == DagContinuityStatus.Preferred;
        }

        public static bool IsFetchChoreBlocked(FetchChore chore)
        {
            if (chore == null || !HasAnyBlockedNodes || IsConstructableSupplyChore(chore))
            {
                return false;
            }

            GameObject go = chore.destination != null ? chore.destination.gameObject : chore.gameObject;
            if (go != null && go.TryGetComponent<KPrefabID>(out KPrefabID pid))
            {
                return IsNodeBlockedThreadSafe(pid.InstanceID);
            }

            return false;
        }

        private static bool CheckNotBlockedByDag(ref Chore.Precondition.Context context, object data)
        {
            if (data is int targetId && IsNodeBlockedThreadSafe(targetId))
            {
                return false;
            }

            if (context.data is Pickupable pickupable)
            {
                KPrefabID pid = pickupable.KPrefabID;
                if (!object.ReferenceEquals(pid, null) && IsNodeBlockedThreadSafe(pid.InstanceID))
                {
                    return false;
                }
            }

            return true;
        }

        private static string GetChoreCategory(ChoreType choreType)
        {
            if (choreType == null || string.IsNullOrEmpty(choreType.Id))
            {
                return null;
            }

            switch (choreType.Id)
            {
                case "Dig":
                case "BuildDig":
                    return "Dig";
                case "Deconstruct":
                case "Demolish":
                    return "Deconstruct";
                case "Build":
                    return "Build";
                case "Mop":
                    return "Mop";
                case "Uproot":
                case "BuildUproot":
                    return "Uproot";
                case "Toggle":
                    return "Toggle";
                default:
                    return choreType.Id;
            }
        }

        private static bool CheckSequenceContinuity(ref Chore.Precondition.Context context, object data)
        {
            Dictionary<int, SequenceContinuityLease> snap = continuityLeasesSnapshot;
            if (snap.Count == 0 || !(data is int targetId))
            {
                return true;
            }

            if (!snap.TryGetValue(targetId, out SequenceContinuityLease lease))
            {
                return true;
            }

            float now = GameClock.Instance != null ? GameClock.Instance.GetTime() : 0f;
            if (now >= lease.AffinityUntilTime)
            {
                return true;
            }

            if (context.chore == null || context.chore.choreType == null)
            {
                return true;
            }

            if (GetChoreCategory(context.chore.choreType) != lease.SourceCategory)
            {
                return true;
            }

            KPrefabID consumerPid = context.consumerState.prefabid;
            if (object.ReferenceEquals(consumerPid, null))
            {
                return true;
            }

            if (consumerPid.InstanceID == lease.PreferredDuplicantId)
            {
                // Boost only basic player-assigned chores; never override survival/emergency/compulsory tasks.
                if (context.masterPriority.priority_class == PriorityScreen.PriorityClass.basic)
                {
                    if (context.personalPriority < 60)
                    {
                        context.personalPriority = 60;
                    }
                    if (context.masterPriority.priority_value < 9)
                    {
                        context.masterPriority = new PrioritySetting(PriorityScreen.PriorityClass.basic, 9);
                    }
                    context.priorityMod += 1000;
                }
                return true;
            }

            if (now < lease.ExclusiveUntilTime)
            {
                return false;
            }

            if (context.masterPriority.priority_class == PriorityScreen.PriorityClass.basic)
            {
                context.priorityMod -= 250;
            }
            return true;
        }

        private static void PublishContinuitySnapshot()
        {
            leasedDuplicantIds.Clear();
            if (continuityLeases.Count == 0)
            {
                if (continuityLeasesSnapshot.Count != 0)
                {
                    continuityLeasesSnapshot = new Dictionary<int, SequenceContinuityLease>();
                }
                return;
            }

            Dictionary<int, SequenceContinuityLease> next = new Dictionary<int, SequenceContinuityLease>(continuityLeases.Count);
            foreach (KeyValuePair<int, SequenceContinuityLease> kvp in continuityLeases)
            {
                next[kvp.Key] = kvp.Value;
                leasedDuplicantIds.Add(kvp.Value.PreferredDuplicantId);
            }
            continuityLeasesSnapshot = next;
        }

        public static bool CanReachUnit(DagUnit start, DagUnit target)
        {
            if (!start.IsValid || !target.IsValid)
            {
                return false;
            }

            if (start == target)
            {
                return true;
            }

            if (!unitOutgoing.ContainsKey(start))
            {
                return false;
            }

            HashSet<DagUnit> visited = new HashSet<DagUnit>();
            Stack<DagUnit> stack = new Stack<DagUnit>();
            stack.Push(start);
            visited.Add(start);

            while (stack.Count > 0)
            {
                DagUnit current = stack.Pop();
                if (!unitOutgoing.TryGetValue(current, out HashSet<DagUnit> neighbors))
                {
                    continue;
                }

                foreach (DagUnit next in neighbors)
                {
                    if (next == target)
                    {
                        return true;
                    }

                    if (visited.Add(next))
                    {
                        stack.Push(next);
                    }
                }
            }

            return false;
        }

        public static bool CanReach(int startId, int targetId)
        {
            return CanReachUnit(GetUnit(startId), GetUnit(targetId));
        }

        public static bool HasUnitEdge(DagUnit fromUnit, DagUnit toUnit)
        {
            return unitOutgoing.TryGetValue(fromUnit, out HashSet<DagUnit> outs) && outs.Contains(toUnit);
        }

        public static bool HasEdge(int fromId, int toId)
        {
            return HasUnitEdge(GetUnit(fromId), GetUnit(toId));
        }

        public static DagAddResult TryAddEdge(int fromId, int toId)
        {
            if (fromId == toId)
            {
                return DagAddResult.SelfLoop;
            }

            if (fromId == KPrefabID.InvalidInstanceID || toId == KPrefabID.InvalidInstanceID)
            {
                return DagAddResult.InvalidNode;
            }

            KPrefabIDTracker tracker = KPrefabIDTracker.Get();
            KPrefabID fromPid = tracker.GetInstance(fromId);
            KPrefabID toPid = tracker.GetInstance(toId);

            if (!IsValidPrioritizableNode(fromPid) || !IsValidPrioritizableNode(toPid))
            {
                return DagAddResult.InvalidNode;
            }

            int fromWorld = fromPid.GetMyWorldId();
            int toWorld = toPid.GetMyWorldId();
            if (fromWorld == -1 || toWorld == -1 || fromWorld != toWorld)
            {
                return DagAddResult.CrossWorld;
            }

            DagUnit uFrom = GetUnit(fromId);
            DagUnit uTo = GetUnit(toId);

            if (uFrom == uTo)
            {
                return DagAddResult.SelfLoop;
            }

            if (HasUnitEdge(uFrom, uTo))
            {
                return DagAddResult.Duplicate;
            }

            if (CanReachUnit(uTo, uFrom))
            {
                return DagAddResult.CycleDetected;
            }

            AddUnitEdgeInternal(uFrom, uTo);
            RebuildDerivedState();
            InterruptDriversForBlockedUnit(uTo, fromWorld);
            OnGraphChanged?.Invoke();
            return DagAddResult.Added;
        }

        public static DagGroupResult TryGroupNodes(int nodeA, int nodeB)
        {
            if (nodeA == KPrefabID.InvalidInstanceID || nodeB == KPrefabID.InvalidInstanceID)
            {
                return DagGroupResult.InvalidNode;
            }

            if (nodeA == nodeB)
            {
                return DagGroupResult.AlreadySameGroup;
            }

            KPrefabIDTracker tracker = KPrefabIDTracker.Get();
            KPrefabID pidA = tracker.GetInstance(nodeA);
            KPrefabID pidB = tracker.GetInstance(nodeB);

            if (!IsValidPrioritizableNode(pidA) || !IsValidPrioritizableNode(pidB))
            {
                return DagGroupResult.InvalidNode;
            }

            int worldA = pidA.GetMyWorldId();
            int worldB = pidB.GetMyWorldId();
            if (worldA == -1 || worldB == -1 || worldA != worldB)
            {
                return DagGroupResult.CrossWorld;
            }

            DagUnit uA = GetUnit(nodeA);
            DagUnit uB = GetUnit(nodeB);

            if (uA == uB)
            {
                return DagGroupResult.AlreadySameGroup;
            }

            // Merging two units with an existing dependency path between them would create a cycle.
            if (CanReachUnit(uA, uB) || CanReachUnit(uB, uA))
            {
                return DagGroupResult.CycleDetected;
            }

            int targetGid;
            if (uA.IsGroup && uB.IsGroup)
            {
                HashSet<int> membersA = groupMembers[uA.Id];
                HashSet<int> membersB = groupMembers[uB.Id];
                if (membersA.Count >= membersB.Count)
                {
                    targetGid = uA.Id;
                    MergeGroupMembers(uB.Id, targetGid);
                }
                else
                {
                    targetGid = uB.Id;
                    MergeGroupMembers(uA.Id, targetGid);
                }
            }
            else if (uA.IsGroup)
            {
                targetGid = uA.Id;
                groupMembers[targetGid].Add(nodeB);
                nodeToGroup[nodeB] = targetGid;
                nodes.Add(nodeB);
            }
            else if (uB.IsGroup)
            {
                targetGid = uB.Id;
                groupMembers[targetGid].Add(nodeA);
                nodeToGroup[nodeA] = targetGid;
                nodes.Add(nodeA);
            }
            else
            {
                targetGid = nextGroupId++;
                HashSet<int> members = new HashSet<int> { nodeA, nodeB };
                groupMembers[targetGid] = members;
                nodeToGroup[nodeA] = targetGid;
                nodeToGroup[nodeB] = targetGid;
                nodes.Add(nodeA);
                nodes.Add(nodeB);
            }

            DagUnit targetUnit = DagUnit.Group(targetGid);
            MigrateUnitEdges(uA, targetUnit);
            MigrateUnitEdges(uB, targetUnit);

            RebuildDerivedState();
            if (unitIncoming.TryGetValue(targetUnit, out HashSet<DagUnit> ins) && ins.Count > 0)
            {
                InterruptDriversForBlockedUnit(targetUnit, worldA);
            }

            OnGraphChanged?.Invoke();
            return DagGroupResult.Grouped;
        }

        private static void MergeGroupMembers(int fromGroupId, int toGroupId)
        {
            if (fromGroupId == toGroupId || !groupMembers.TryGetValue(fromGroupId, out HashSet<int> srcMembers))
            {
                return;
            }

            HashSet<int> dstMembers = groupMembers[toGroupId];
            foreach (int m in srcMembers)
            {
                dstMembers.Add(m);
                nodeToGroup[m] = toGroupId;
                nodes.Add(m);
            }

            groupMembers.Remove(fromGroupId);
        }

        private static void MigrateUnitEdges(DagUnit fromUnit, DagUnit toUnit)
        {
            if (fromUnit == toUnit)
            {
                return;
            }

            if (unitOutgoing.TryGetValue(fromUnit, out HashSet<DagUnit> outs))
            {
                List<DagUnit> outCopy = new List<DagUnit>(outs);
                unitOutgoing.Remove(fromUnit);
                for (int i = 0; i < outCopy.Count; i++)
                {
                    DagUnit dst = outCopy[i];
                    if (unitIncoming.TryGetValue(dst, out HashSet<DagUnit> dstIns))
                    {
                        dstIns.Remove(fromUnit);
                        if (dstIns.Count == 0)
                        {
                            unitIncoming.Remove(dst);
                        }
                    }

                    if (dst != toUnit)
                    {
                        AddUnitEdgeInternal(toUnit, dst);
                    }
                }
            }

            if (unitIncoming.TryGetValue(fromUnit, out HashSet<DagUnit> ins))
            {
                List<DagUnit> inCopy = new List<DagUnit>(ins);
                unitIncoming.Remove(fromUnit);
                for (int i = 0; i < inCopy.Count; i++)
                {
                    DagUnit src = inCopy[i];
                    if (unitOutgoing.TryGetValue(src, out HashSet<DagUnit> srcOuts))
                    {
                        srcOuts.Remove(fromUnit);
                        if (srcOuts.Count == 0)
                        {
                            unitOutgoing.Remove(src);
                        }
                    }

                    if (src != toUnit)
                    {
                        AddUnitEdgeInternal(src, toUnit);
                    }
                }
            }
        }

        public static bool DissolveGroup(int groupId)
        {
            if (!groupMembers.TryGetValue(groupId, out HashSet<int> members))
            {
                return false;
            }

            DagUnit groupUnit = DagUnit.Group(groupId);
            RemoveAllEdgesForUnit(groupUnit);

            List<int> memberList = new List<int>(members);
            groupMembers.Remove(groupId);

            for (int i = 0; i < memberList.Count; i++)
            {
                int m = memberList[i];
                nodeToGroup.Remove(m);
                nodes.Remove(m);
            }

            RebuildDerivedState();
            OnGraphChanged?.Invoke();
            return true;
        }

        public static bool RemoveUnitEdge(DagUnit fromUnit, DagUnit toUnit)
        {
            if (!unitOutgoing.TryGetValue(fromUnit, out HashSet<DagUnit> outs) || !outs.Remove(toUnit))
            {
                return false;
            }

            if (outs.Count == 0)
            {
                unitOutgoing.Remove(fromUnit);
            }

            if (unitIncoming.TryGetValue(toUnit, out HashSet<DagUnit> ins))
            {
                ins.Remove(fromUnit);
                if (ins.Count == 0)
                {
                    unitIncoming.Remove(toUnit);
                }
            }

            PruneUnitIfIsolated(fromUnit);
            PruneUnitIfIsolated(toUnit);

            RebuildDerivedState();
            OnGraphChanged?.Invoke();
            return true;
        }

        public static bool RemoveEdge(int fromId, int toId)
        {
            return RemoveUnitEdge(GetUnit(fromId), GetUnit(toId));
        }

        public static int RemoveNode(int nodeId)
        {
            if (!nodes.Contains(nodeId))
            {
                return 0;
            }

            int removed = RemoveNodeInternal(nodeId);
            if (removed > 0)
            {
                RebuildDerivedState();
                OnGraphChanged?.Invoke();
            }

            return removed;
        }

        public static int ClearWorldEdges(int worldId)
        {
            if (nodes.Count == 0)
            {
                return 0;
            }

            KPrefabIDTracker tracker = KPrefabIDTracker.Get();
            List<int> toRemove = new List<int>();
            foreach (int nodeId in nodes)
            {
                KPrefabID pid = tracker.GetInstance(nodeId);
                if (pid != null && pid.GetMyWorldId() == worldId)
                {
                    toRemove.Add(nodeId);
                }
            }

            int removed = 0;
            for (int i = 0; i < toRemove.Count; i++)
            {
                removed += RemoveNodeInternal(toRemove[i]);
            }

            if (removed > 0)
            {
                RebuildDerivedState();
                OnGraphChanged?.Invoke();
            }

            return removed;
        }

        public static void ClearAll()
        {
            nodes.Clear();
            nodeToGroup.Clear();
            groupMembers.Clear();
            nextGroupId = 1;
            unitOutgoing.Clear();
            unitIncoming.Clear();
            blockedNodeIdsSnapshot = new HashSet<int>();
            continuityLeases.Clear();
            leasedDuplicantIds.Clear();
            continuityLeasesSnapshot = new Dictionary<int, SequenceContinuityLease>();
            nodeToColorId.Clear();
            dynamicColors.Clear();
            nextDynamicColorId = PresetWccColors.Length;
            currentWccCount = 0;
            currentEdgeCount = 0;
            pruneUnlockRealtime = 0f;
            OnGraphChanged?.Invoke();
        }

        public static void CopyDataForSerialization(
            List<int> outLegacyFromIds,
            List<int> outLegacyToIds,
            List<int> outGroupIds,
            List<int> outGroupMemberIds,
            List<bool> outEdgeFromIsGroup,
            List<int> outEdgeFromId,
            List<bool> outEdgeToIsGroup,
            List<int> outEdgeToId)
        {
            outLegacyFromIds.Clear();
            outLegacyToIds.Clear();
            outGroupIds.Clear();
            outGroupMemberIds.Clear();
            outEdgeFromIsGroup.Clear();
            outEdgeFromId.Clear();
            outEdgeToIsGroup.Clear();
            outEdgeToId.Clear();

            foreach (KeyValuePair<int, HashSet<int>> kvp in groupMembers)
            {
                int gid = kvp.Key;
                foreach (int memberId in kvp.Value)
                {
                    outGroupIds.Add(gid);
                    outGroupMemberIds.Add(memberId);
                }
            }

            foreach (KeyValuePair<DagUnit, HashSet<DagUnit>> kvp in unitOutgoing)
            {
                DagUnit fromUnit = kvp.Key;
                foreach (DagUnit toUnit in kvp.Value)
                {
                    outEdgeFromIsGroup.Add(fromUnit.IsGroup);
                    outEdgeFromId.Add(fromUnit.Id);
                    outEdgeToIsGroup.Add(toUnit.IsGroup);
                    outEdgeToId.Add(toUnit.Id);

                    if (!fromUnit.IsGroup && !toUnit.IsGroup)
                    {
                        outLegacyFromIds.Add(fromUnit.Id);
                        outLegacyToIds.Add(toUnit.Id);
                    }
                }
            }
        }

        public static void LoadSerializedData(
            List<int> legacyFromIds,
            List<int> legacyToIds,
            List<int> groupIds,
            List<int> groupMemberIds,
            List<bool> edgeFromIsGroup,
            List<int> edgeFromId,
            List<bool> edgeToIsGroup,
            List<int> edgeToId)
        {
            nodes.Clear();
            nodeToGroup.Clear();
            groupMembers.Clear();
            nextGroupId = 1;
            unitOutgoing.Clear();
            unitIncoming.Clear();
            continuityLeases.Clear();
            leasedDuplicantIds.Clear();
            continuityLeasesSnapshot = new Dictionary<int, SequenceContinuityLease>();
            nodeToColorId.Clear();
            dynamicColors.Clear();
            nextDynamicColorId = PresetWccColors.Length;
            pruneUnlockRealtime = Time.unscaledTime + 1.5f;

            // Restore groups first (discarding any group with < 2 members).
            if (groupIds != null && groupMemberIds != null)
            {
                Dictionary<int, HashSet<int>> tempGroups = new Dictionary<int, HashSet<int>>();
                int count = Mathf.Min(groupIds.Count, groupMemberIds.Count);
                for (int i = 0; i < count; i++)
                {
                    int gid = groupIds[i];
                    int mid = groupMemberIds[i];
                    if (gid <= 0 || mid == KPrefabID.InvalidInstanceID || nodeToGroup.ContainsKey(mid))
                    {
                        continue;
                    }

                    if (!tempGroups.TryGetValue(gid, out HashSet<int> set))
                    {
                        set = new HashSet<int>();
                        tempGroups[gid] = set;
                    }
                    set.Add(mid);
                    nodeToGroup[mid] = gid;
                }

                int maxGid = 0;
                foreach (KeyValuePair<int, HashSet<int>> kvp in tempGroups)
                {
                    if (kvp.Value.Count < 2)
                    {
                        foreach (int solo in kvp.Value)
                        {
                            nodeToGroup.Remove(solo);
                        }
                        continue;
                    }

                    groupMembers[kvp.Key] = kvp.Value;
                    foreach (int member in kvp.Value)
                    {
                        nodes.Add(member);
                    }
                    if (kvp.Key > maxGid) maxGid = kvp.Key;
                }

                nextGroupId = maxGid + 1;
            }

            bool loadedNewEdges = false;
            if (edgeFromIsGroup != null && edgeFromId != null && edgeToIsGroup != null && edgeToId != null)
            {
                int edgeCount = Mathf.Min(
                    Mathf.Min(edgeFromIsGroup.Count, edgeFromId.Count),
                    Mathf.Min(edgeToIsGroup.Count, edgeToId.Count));

                if (edgeCount > 0)
                {
                    loadedNewEdges = true;
                    for (int i = 0; i < edgeCount; i++)
                    {
                        DagUnit fromUnit = edgeFromIsGroup[i] ? DagUnit.Group(edgeFromId[i]) : DagUnit.Singleton(edgeFromId[i]);
                        DagUnit toUnit = edgeToIsGroup[i] ? DagUnit.Group(edgeToId[i]) : DagUnit.Singleton(edgeToId[i]);

                        if (!IsSerializedUnitValid(fromUnit) || !IsSerializedUnitValid(toUnit) || fromUnit == toUnit)
                        {
                            continue;
                        }

                        if (!HasUnitEdge(fromUnit, toUnit) && !CanReachUnit(toUnit, fromUnit))
                        {
                            AddUnitEdgeInternal(fromUnit, toUnit);
                        }
                    }
                }
            }

            // Backward compatibility with pre-group saves.
            if (!loadedNewEdges && legacyFromIds != null && legacyToIds != null)
            {
                int count = Mathf.Min(legacyFromIds.Count, legacyToIds.Count);
                for (int i = 0; i < count; i++)
                {
                    int f = legacyFromIds[i];
                    int t = legacyToIds[i];
                    if (f == KPrefabID.InvalidInstanceID || t == KPrefabID.InvalidInstanceID || f == t)
                    {
                        continue;
                    }

                    DagUnit uFrom = GetUnit(f);
                    DagUnit uTo = GetUnit(t);
                    if (uFrom != uTo && !HasUnitEdge(uFrom, uTo) && !CanReachUnit(uTo, uFrom))
                    {
                        AddUnitEdgeInternal(uFrom, uTo);
                    }
                }
            }

            RebuildDerivedState();
            OnGraphChanged?.Invoke();
        }

        private static bool IsSerializedUnitValid(DagUnit unit)
        {
            if (unit.IsGroup)
            {
                return unit.Id > 0 && groupMembers.ContainsKey(unit.Id);
            }
            return unit.Id != KPrefabID.InvalidInstanceID;
        }

        public static void ValidateAndPruneNodes()
        {
            if (continuityLeases.Count > 0)
            {
                float now = GameClock.Instance != null ? GameClock.Instance.GetTime() : 0f;
                List<int> expiredLeases = null;
                foreach (KeyValuePair<int, SequenceContinuityLease> kvp in continuityLeases)
                {
                    if (now >= kvp.Value.AffinityUntilTime)
                    {
                        if (expiredLeases == null) expiredLeases = new List<int>();
                        expiredLeases.Add(kvp.Key);
                    }
                }
                if (expiredLeases != null)
                {
                    for (int i = 0; i < expiredLeases.Count; i++)
                    {
                        continuityLeases.Remove(expiredLeases[i]);
                    }
                    PublishContinuitySnapshot();
                }
            }

            if (Time.unscaledTime < pruneUnlockRealtime || nodes.Count == 0)
            {
                return;
            }

            KPrefabIDTracker tracker = KPrefabIDTracker.Get();
            List<int> invalid = null;

            foreach (int nodeId in nodes)
            {
                KPrefabID pid = tracker.GetInstance(nodeId);
                if (!IsValidPrioritizableNode(pid))
                {
                    if (invalid == null) invalid = new List<int>();
                    invalid.Add(nodeId);
                }
            }

            if (invalid == null || invalid.Count == 0)
            {
                if (HasAnyBlockedNodes)
                {
                    RefreshBlockedSnapshot();
                }
                return;
            }

            for (int i = 0; i < invalid.Count; i++)
            {
                RemoveNodeInternal(invalid[i]);
            }

            RebuildDerivedState();
            OnGraphChanged?.Invoke();
        }

        private static bool IsPrimaryTaskCompletionChore(Chore chore, GameObject go)
        {
            if (chore == null || go == null || IsConstructableSupplyChore(chore) || chore.choreType == null)
            {
                return false;
            }

            string choreId = chore.choreType.Id;
            if (go.GetComponent<Constructable>() != null)
            {
                return choreId == "Build";
            }

            if (go.GetComponent<Diggable>() != null)
            {
                return choreId == "Dig" || choreId == "BuildDig";
            }

            if (go.GetComponent<Moppable>() != null)
            {
                return choreId == "Mop";
            }

            if (go.TryGetComponent<Deconstructable>(out Deconstructable dec) && dec.IsMarkedForDeconstruction())
            {
                return choreId == "Deconstruct";
            }

            if (go.TryGetComponent<Demolishable>(out Demolishable dem) && dem.chore != null)
            {
                return choreId == "Demolish";
            }

            if (go.GetComponent<Clearable>() != null)
            {
                return !IsDestructionOrOrderFlaggedTask(go);
            }

            return true;
        }

        private static bool IsDuplicantAllowedWork(GameObject go)
        {
            if (go == null)
            {
                return false;
            }

            WorldContainer world = go.GetMyWorld();
            if (world == null)
            {
                return false;
            }

            if (world.AlertManager != null && world.AlertManager.IsRedAlert())
            {
                return true;
            }

            if (Db.Get() == null || Db.Get().ScheduleBlockTypes == null || ScheduleManager.Instance == null)
            {
                return true;
            }

            Schedulable schedulable = go.GetComponent<Schedulable>();
            if (schedulable == null)
            {
                return true;
            }

            return schedulable.IsAllowed(Db.Get().ScheduleBlockTypes.Work);
        }

        private static void GrantContinuityLeasesForCompletingNode(int completedNodeId, int driverId, string category, float now)
        {
            if (string.IsNullOrEmpty(category))
            {
                return;
            }

            DagUnit completedUnit = GetUnit(completedNodeId);
            float exclusiveUntil = now + ContinuityExclusiveWindowSeconds;
            float affinityUntil = now + ContinuityAffinityWindowSeconds;

            if (completedUnit.IsGroup && groupMembers.TryGetValue(completedUnit.Id, out HashSet<int> members) && members.Count > 1)
            {
                // Soft-only affinity to remaining siblings if the group itself is currently unblocked.
                bool groupUnblocked = !unitIncoming.TryGetValue(completedUnit, out HashSet<DagUnit> gIns) || gIns.Count == 0;
                if (groupUnblocked)
                {
                    foreach (int memberId in members)
                    {
                        if (memberId == completedNodeId)
                        {
                            continue;
                        }

                        continuityLeases[memberId] = new SequenceContinuityLease
                        {
                            SourceNodeId = completedNodeId,
                            PreferredDuplicantId = driverId,
                            SourceCategory = category,
                            ExclusiveUntilTime = 0f,
                            AffinityUntilTime = affinityUntil
                        };
                    }
                }
                return;
            }

            if (!unitOutgoing.TryGetValue(completedUnit, out HashSet<DagUnit> outs))
            {
                return;
            }

            foreach (DagUnit nextUnit in outs)
            {
                if (!unitIncoming.TryGetValue(nextUnit, out HashSet<DagUnit> ins) || ins.Count != 1)
                {
                    continue;
                }

                if (nextUnit.IsGroup)
                {
                    if (!groupMembers.TryGetValue(nextUnit.Id, out HashSet<int> nextMembers))
                    {
                        continue;
                    }

                    foreach (int nextId in nextMembers)
                    {
                        continuityLeases[nextId] = new SequenceContinuityLease
                        {
                            SourceNodeId = completedNodeId,
                            PreferredDuplicantId = driverId,
                            SourceCategory = category,
                            ExclusiveUntilTime = exclusiveUntil,
                            AffinityUntilTime = affinityUntil
                        };
                    }
                }
                else
                {
                    continuityLeases[nextUnit.Id] = new SequenceContinuityLease
                    {
                        SourceNodeId = completedNodeId,
                        PreferredDuplicantId = driverId,
                        SourceCategory = category,
                        ExclusiveUntilTime = exclusiveUntil,
                        AffinityUntilTime = affinityUntil
                    };
                }
            }
        }

        private static string GetWorkableCategory(Workable workable)
        {
            if (workable == null)
            {
                return null;
            }

            if (workable is Constructable)
            {
                return "Build";
            }

            if (workable is Diggable)
            {
                return "Dig";
            }

            if (workable is Deconstructable dec && dec.IsMarkedForDeconstruction())
            {
                return "Deconstruct";
            }

            if (workable is Demolishable dem && dem.chore != null)
            {
                return "Deconstruct";
            }

            if (workable is Moppable)
            {
                return "Mop";
            }

            return null;
        }

        public static void OnWorkableCompleting(Workable workable, WorkerBase worker)
        {
            if (nodes.Count == 0 || workable == null || workable.gameObject == null)
            {
                return;
            }

            if (!workable.TryGetComponent<KPrefabID>(out KPrefabID pid) || !nodes.Contains(pid.InstanceID))
            {
                return;
            }

            string cat = GetWorkableCategory(workable);
            if (string.IsNullOrEmpty(cat))
            {
                return;
            }

            if (worker != null
                && worker.GetComponent<MinionIdentity>() != null
                && IsDuplicantAllowedWork(worker.gameObject)
                && worker.TryGetComponent<KPrefabID>(out KPrefabID workerPid)
                && workerPid.InstanceID != KPrefabID.InvalidInstanceID)
            {
                float now = GameClock.Instance != null ? GameClock.Instance.GetTime() : 0f;
                GrantContinuityLeasesForCompletingNode(pid.InstanceID, workerPid.InstanceID, cat, now);
            }

            RemoveNode(pid.InstanceID);

            if (worker != null && Game.BrainScheduler != null && worker.TryGetComponent<Brain>(out Brain brain))
            {
                Game.BrainScheduler.PrioritizeBrain(brain);
            }
        }

        public static void OnChoreSucceeding(StandardChoreBase chore)
        {
            if (chore == null || nodes.Count == 0)
            {
                return;
            }

            GameObject go = chore.target != null ? chore.target.gameObject : chore.gameObject;
            if (go == null)
            {
                return;
            }

            KPrefabID pid = go.GetComponent<KPrefabID>();
            if (pid == null || !nodes.Contains(pid.InstanceID))
            {
                return;
            }

            if (!IsPrimaryTaskCompletionChore(chore, go))
            {
                return;
            }

            ChoreDriver driver = chore.driver != null ? chore.driver : chore.lastDriver;
            if (driver != null
                && driver.GetComponent<MinionIdentity>() != null
                && IsDuplicantAllowedWork(driver.gameObject)
                && driver.TryGetComponent<KPrefabID>(out KPrefabID driverPid)
                && driverPid.InstanceID != KPrefabID.InvalidInstanceID)
            {
                string cat = GetChoreCategory(chore.choreType);
                float now = GameClock.Instance != null ? GameClock.Instance.GetTime() : 0f;
                GrantContinuityLeasesForCompletingNode(pid.InstanceID, driverPid.InstanceID, cat, now);
            }

            RemoveNode(pid.InstanceID);

            if (driver != null && Game.BrainScheduler != null && driver.TryGetComponent<Brain>(out Brain brain))
            {
                Game.BrainScheduler.PrioritizeBrain(brain);
            }
        }

        public static void OnDuplicantChoreSet(ChoreDriver driver, Chore startedChore)
        {
            if (driver == null || leasedDuplicantIds.Count == 0)
            {
                return;
            }

            if (!driver.TryGetComponent<KPrefabID>(out KPrefabID dPid) || !leasedDuplicantIds.Contains(dPid.InstanceID))
            {
                return;
            }

            if (startedChore != null
                && startedChore.choreType != null
                && startedChore.choreType.Id == "Idle"
                && IsDuplicantAllowedWork(driver.gameObject))
            {
                return;
            }

            int dupId = dPid.InstanceID;
            int startedTargetId = KPrefabID.InvalidInstanceID;
            if (startedChore != null)
            {
                GameObject targetGo = startedChore.target != null ? startedChore.target.gameObject : startedChore.gameObject;
                if (targetGo != null && targetGo.TryGetComponent<KPrefabID>(out KPrefabID tPid))
                {
                    startedTargetId = tPid.InstanceID;
                }
            }

            bool claimedLeasedTarget = startedTargetId != KPrefabID.InvalidInstanceID
                && continuityLeases.TryGetValue(startedTargetId, out SequenceContinuityLease claimed)
                && claimed.PreferredDuplicantId == dupId;

            bool changed = false;
            if (claimedLeasedTarget)
            {
                continuityLeases.Remove(startedTargetId);
                changed = true;

                List<int> siblingKeys = null;
                foreach (KeyValuePair<int, SequenceContinuityLease> kvp in continuityLeases)
                {
                    if (kvp.Value.PreferredDuplicantId == dupId && kvp.Value.ExclusiveUntilTime > 0f)
                    {
                        if (siblingKeys == null) siblingKeys = new List<int>();
                        siblingKeys.Add(kvp.Key);
                    }
                }
                if (siblingKeys != null)
                {
                    for (int i = 0; i < siblingKeys.Count; i++)
                    {
                        int key = siblingKeys[i];
                        SequenceContinuityLease updated = continuityLeases[key];
                        updated.ExclusiveUntilTime = 0f;
                        continuityLeases[key] = updated;
                    }
                }
            }
            else
            {
                List<int> toRelease = null;
                foreach (KeyValuePair<int, SequenceContinuityLease> kvp in continuityLeases)
                {
                    if (kvp.Value.PreferredDuplicantId == dupId)
                    {
                        if (toRelease == null) toRelease = new List<int>();
                        toRelease.Add(kvp.Key);
                    }
                }
                if (toRelease != null)
                {
                    for (int i = 0; i < toRelease.Count; i++)
                    {
                        continuityLeases.Remove(toRelease[i]);
                    }
                    changed = true;
                }
            }

            if (changed)
            {
                PublishContinuitySnapshot();
            }
        }

        public static void OnNodeDestroyedWakeLeasedDuplicants(int destroyedNodeId)
        {
            if (continuityLeases.Count == 0 || Game.BrainScheduler == null)
            {
                return;
            }

            float now = GameClock.Instance != null ? GameClock.Instance.GetTime() : 0f;
            KPrefabIDTracker tracker = KPrefabIDTracker.Get();
            HashSet<int> woken = null;

            foreach (KeyValuePair<int, SequenceContinuityLease> kvp in continuityLeases)
            {
                SequenceContinuityLease lease = kvp.Value;
                if (lease.SourceNodeId != destroyedNodeId || now >= lease.AffinityUntilTime)
                {
                    continue;
                }

                if (woken != null && woken.Contains(lease.PreferredDuplicantId))
                {
                    continue;
                }

                KPrefabID dupPid = tracker.GetInstance(lease.PreferredDuplicantId);
                if (dupPid == null || dupPid.pendingDestruction || dupPid.gameObject == null)
                {
                    continue;
                }

                ChoreDriver driver = dupPid.GetComponent<ChoreDriver>();
                Chore curChore = driver != null ? driver.GetCurrentChore() : null;
                bool isFreeOrIdle = curChore == null || (curChore.choreType != null && curChore.choreType.Id == "Idle");
                if (isFreeOrIdle && IsDuplicantAllowedWork(dupPid.gameObject) && dupPid.TryGetComponent<Brain>(out Brain brain))
                {
                    Game.BrainScheduler.PrioritizeBrain(brain);
                    if (woken == null) woken = new HashSet<int>();
                    woken.Add(lease.PreferredDuplicantId);
                }
            }
        }

        public static void GetActiveWorldStats(int worldId, out int edgeCount, out int groupCount, out int wccCount)
        {
            edgeCount = 0;
            groupCount = 0;
            wccCount = 0;

            if (nodes.Count == 0)
            {
                return;
            }

            KPrefabIDTracker tracker = KPrefabIDTracker.Get();
            HashSet<int> worldColorIds = new HashSet<int>();

            foreach (KeyValuePair<int, HashSet<int>> kvp in groupMembers)
            {
                int validCount = 0;
                int sampleNode = KPrefabID.InvalidInstanceID;
                foreach (int mid in kvp.Value)
                {
                    KPrefabID pid = tracker.GetInstance(mid);
                    if (pid != null && pid.GetMyWorldId() == worldId)
                    {
                        validCount++;
                        if (sampleNode == KPrefabID.InvalidInstanceID) sampleNode = mid;
                    }
                }

                if (validCount >= 2)
                {
                    groupCount++;
                    if (nodeToColorId.TryGetValue(sampleNode, out int cid))
                    {
                        worldColorIds.Add(cid);
                    }
                }
            }

            foreach (KeyValuePair<DagUnit, HashSet<DagUnit>> kvp in unitOutgoing)
            {
                int fromRep = GetRepresentativeNodeInWorld(kvp.Key, worldId, tracker);
                if (fromRep == KPrefabID.InvalidInstanceID)
                {
                    continue;
                }

                foreach (DagUnit toUnit in kvp.Value)
                {
                    int toRep = GetRepresentativeNodeInWorld(toUnit, worldId, tracker);
                    if (toRep == KPrefabID.InvalidInstanceID)
                    {
                        continue;
                    }

                    edgeCount++;
                    if (nodeToColorId.TryGetValue(fromRep, out int cid))
                    {
                        worldColorIds.Add(cid);
                    }
                }
            }

            wccCount = worldColorIds.Count;
        }

        private static int GetRepresentativeNodeInWorld(DagUnit unit, int worldId, KPrefabIDTracker tracker)
        {
            if (unit.IsGroup)
            {
                if (!groupMembers.TryGetValue(unit.Id, out HashSet<int> members))
                {
                    return KPrefabID.InvalidInstanceID;
                }

                foreach (int mid in members)
                {
                    KPrefabID pid = tracker.GetInstance(mid);
                    if (pid != null && !pid.pendingDestruction && pid.GetMyWorldId() == worldId)
                    {
                        return mid;
                    }
                }
                return KPrefabID.InvalidInstanceID;
            }

            KPrefabID singlePid = tracker.GetInstance(unit.Id);
            if (singlePid != null && !singlePid.pendingDestruction && singlePid.GetMyWorldId() == worldId)
            {
                return unit.Id;
            }

            return KPrefabID.InvalidInstanceID;
        }

        public static void GetActiveWorldVisuals(
            int worldId,
            List<DagNodeVisual> outNodes,
            List<DagEdgeVisual> outEdges,
            List<DagGroupVisual> outGroups)
        {
            outNodes.Clear();
            outEdges.Clear();
            if (outGroups != null) outGroups.Clear();

            if (nodes.Count == 0)
            {
                return;
            }

            KPrefabIDTracker tracker = KPrefabIDTracker.Get();
            Dictionary<int, Vector3> centerCache = new Dictionary<int, Vector3>();
            Dictionary<int, Vector3> minCache = new Dictionary<int, Vector3>();
            Dictionary<int, Vector3> maxCache = new Dictionary<int, Vector3>();

            foreach (int nodeId in nodes)
            {
                KPrefabID pid = tracker.GetInstance(nodeId);
                if (pid == null || pid.pendingDestruction || pid.GetMyWorldId() != worldId)
                {
                    continue;
                }

                Prioritizable p = pid.GetComponent<Prioritizable>();
                if (p == null)
                {
                    continue;
                }

                int cell = Grid.PosToCell(p);
                PriorityStatsAnalyzer.GetTaskWorldGeometry(p, cell, out Vector3 center, out Vector3 min, out Vector3 max);
                centerCache[nodeId] = center;
                minCache[nodeId] = min;
                maxCache[nodeId] = max;

                DagUnit unit = GetUnit(nodeId);
                int inDeg = unitIncoming.TryGetValue(unit, out HashSet<DagUnit> ins) ? ins.Count : 0;
                int outDeg = unitOutgoing.TryGetValue(unit, out HashSet<DagUnit> outs) ? outs.Count : 0;

                outNodes.Add(new DagNodeVisual
                {
                    InstanceId = nodeId,
                    GroupId = unit.IsGroup ? unit.Id : 0,
                    WorldCenter = center,
                    WorldMin = min,
                    WorldMax = max,
                    WccColor = GetColorForNode(nodeId),
                    IsBlocked = inDeg > 0,
                    InDegree = inDeg,
                    OutDegree = outDeg
                });
            }

            if (outGroups != null)
            {
                foreach (KeyValuePair<int, HashSet<int>> kvp in groupMembers)
                {
                    int gid = kvp.Key;
                    List<int> mIds = new List<int>(kvp.Value.Count);
                    List<Vector3> mCenters = new List<Vector3>(kvp.Value.Count);
                    List<Vector3> mMins = new List<Vector3>(kvp.Value.Count);
                    List<Vector3> mMaxs = new List<Vector3>(kvp.Value.Count);

                    foreach (int mid in kvp.Value)
                    {
                        if (centerCache.TryGetValue(mid, out Vector3 c))
                        {
                            mIds.Add(mid);
                            mCenters.Add(c);
                            mMins.Add(minCache[mid]);
                            mMaxs.Add(maxCache[mid]);
                        }
                    }

                    if (mIds.Count < 2)
                    {
                        continue;
                    }

                    DagUnit gUnit = DagUnit.Group(gid);
                    bool isBlocked = unitIncoming.TryGetValue(gUnit, out HashSet<DagUnit> gIns) && gIns.Count > 0;

                    outGroups.Add(new DagGroupVisual
                    {
                        GroupId = gid,
                        WccColor = GetColorForNode(mIds[0]),
                        IsBlocked = isBlocked,
                        MemberIds = mIds,
                        MemberCenters = mCenters,
                        MemberMins = mMins,
                        MemberMaxs = mMaxs
                    });
                }
            }

            foreach (KeyValuePair<DagUnit, HashSet<DagUnit>> kvp in unitOutgoing)
            {
                DagUnit fromUnit = kvp.Key;
                foreach (DagUnit toUnit in kvp.Value)
                {
                    if (!TryFindClosestUnitPairCenters(fromUnit, toUnit, centerCache, out Vector3 fromCenter, out Vector3 toCenter, out Color edgeColor))
                    {
                        continue;
                    }

                    outEdges.Add(new DagEdgeVisual
                    {
                        FromUnit = fromUnit,
                        ToUnit = toUnit,
                        FromWorld = fromCenter,
                        ToWorld = toCenter,
                        WccColor = edgeColor
                    });
                }
            }
        }

        private static bool TryFindClosestUnitPairCenters(
            DagUnit fromUnit,
            DagUnit toUnit,
            Dictionary<int, Vector3> centerCache,
            out Vector3 bestFrom,
            out Vector3 bestTo,
            out Color edgeColor)
        {
            bestFrom = Vector3.zero;
            bestTo = Vector3.zero;
            edgeColor = PresetWccColors[0];

            List<int> fromList = scratchFromList;
            List<int> toList = scratchToList;
            fromList.Clear();
            toList.Clear();

            FillUnitVisibleMembers(fromUnit, centerCache, fromList);
            FillUnitVisibleMembers(toUnit, centerCache, toList);

            if (fromList.Count == 0 || toList.Count == 0)
            {
                return false;
            }

            float bestDistSqr = float.MaxValue;
            int chosenFromId = fromList[0];

            for (int i = 0; i < fromList.Count; i++)
            {
                int fId = fromList[i];
                Vector3 fc = centerCache[fId];
                for (int j = 0; j < toList.Count; j++)
                {
                    Vector3 tc = centerCache[toList[j]];
                    float dx = fc.x - tc.x;
                    float dy = fc.y - tc.y;
                    float dSqr = dx * dx + dy * dy;
                    if (dSqr < bestDistSqr)
                    {
                        bestDistSqr = dSqr;
                        bestFrom = fc;
                        bestTo = tc;
                        chosenFromId = fId;
                    }
                }
            }

            edgeColor = GetColorForNode(chosenFromId);
            return true;
        }

        private static readonly List<int> scratchFromList = new List<int>();
        private static readonly List<int> scratchToList = new List<int>();

        private static void FillUnitVisibleMembers(DagUnit unit, Dictionary<int, Vector3> centerCache, List<int> outIds)
        {
            if (unit.IsGroup)
            {
                if (groupMembers.TryGetValue(unit.Id, out HashSet<int> members))
                {
                    foreach (int mid in members)
                    {
                        if (centerCache.ContainsKey(mid))
                        {
                            outIds.Add(mid);
                        }
                    }
                }
            }
            else if (centerCache.ContainsKey(unit.Id))
            {
                outIds.Add(unit.Id);
            }
        }

        public static Color GetColorForNode(int nodeId)
        {
            if (nodeToColorId.TryGetValue(nodeId, out int cid))
            {
                return ResolveColorById(cid);
            }
            return PresetWccColors[0];
        }

        public static bool TryGetNodeWorldGeometry(int nodeId, out Vector3 center, out Vector3 min, out Vector3 max)
        {
            center = Vector3.zero;
            min = Vector3.zero;
            max = Vector3.zero;

            KPrefabID pid = KPrefabIDTracker.Get().GetInstance(nodeId);
            if (pid == null || pid.pendingDestruction)
            {
                return false;
            }

            Prioritizable p = pid.GetComponent<Prioritizable>();
            if (p == null)
            {
                return false;
            }

            int cell = Grid.PosToCell(p);
            PriorityStatsAnalyzer.GetTaskWorldGeometry(p, cell, out center, out min, out max);
            return true;
        }

        private static bool IsValidPrioritizableNode(KPrefabID pid)
        {
            if (pid == null || pid.pendingDestruction || pid.gameObject == null)
            {
                return false;
            }

            Prioritizable p = pid.GetComponent<Prioritizable>();
            return p != null && p.showIcon && p.IsPrioritizable();
        }

        private static bool IsDestructionOrOrderFlaggedTask(GameObject go)
        {
            if (go.GetComponent<Constructable>() != null)
            {
                return true;
            }

            if (go.GetComponent<Diggable>() != null)
            {
                return true;
            }

            if (go.GetComponent<Moppable>() != null)
            {
                return true;
            }

            if (go.GetComponent<Clearable>() != null)
            {
                Prioritizable p = go.GetComponent<Prioritizable>();
                if (p != null && p.IsPrioritizable())
                {
                    return true;
                }
            }

            if (go.TryGetComponent<Deconstructable>(out Deconstructable dec) && dec.IsMarkedForDeconstruction())
            {
                return true;
            }

            if (go.TryGetComponent<Demolishable>(out Demolishable dem) && dem.chore != null)
            {
                return true;
            }

            return false;
        }

        private static void EnsureUnitNodesPresent(DagUnit unit)
        {
            if (unit.IsGroup)
            {
                if (groupMembers.TryGetValue(unit.Id, out HashSet<int> members))
                {
                    foreach (int m in members)
                    {
                        nodes.Add(m);
                    }
                }
            }
            else if (unit.Id != KPrefabID.InvalidInstanceID)
            {
                nodes.Add(unit.Id);
            }
        }

        private static void AddUnitEdgeInternal(DagUnit fromUnit, DagUnit toUnit)
        {
            EnsureUnitNodesPresent(fromUnit);
            EnsureUnitNodesPresent(toUnit);

            if (!unitOutgoing.TryGetValue(fromUnit, out HashSet<DagUnit> outs))
            {
                outs = new HashSet<DagUnit>();
                unitOutgoing[fromUnit] = outs;
            }
            outs.Add(toUnit);

            if (!unitIncoming.TryGetValue(toUnit, out HashSet<DagUnit> ins))
            {
                ins = new HashSet<DagUnit>();
                unitIncoming[toUnit] = ins;
            }
            ins.Add(fromUnit);
        }

        private static int RemoveAllEdgesForUnit(DagUnit unit)
        {
            int removed = 0;

            if (unitOutgoing.TryGetValue(unit, out HashSet<DagUnit> outs))
            {
                List<DagUnit> outCopy = new List<DagUnit>(outs);
                unitOutgoing.Remove(unit);
                for (int i = 0; i < outCopy.Count; i++)
                {
                    DagUnit target = outCopy[i];
                    if (unitIncoming.TryGetValue(target, out HashSet<DagUnit> targetIns))
                    {
                        targetIns.Remove(unit);
                        if (targetIns.Count == 0)
                        {
                            unitIncoming.Remove(target);
                        }
                    }
                    PruneUnitIfIsolated(target);
                    removed++;
                }
            }

            if (unitIncoming.TryGetValue(unit, out HashSet<DagUnit> ins))
            {
                List<DagUnit> inCopy = new List<DagUnit>(ins);
                unitIncoming.Remove(unit);
                for (int i = 0; i < inCopy.Count; i++)
                {
                    DagUnit src = inCopy[i];
                    if (unitOutgoing.TryGetValue(src, out HashSet<DagUnit> srcOuts))
                    {
                        srcOuts.Remove(unit);
                        if (srcOuts.Count == 0)
                        {
                            unitOutgoing.Remove(src);
                        }
                    }
                    PruneUnitIfIsolated(src);
                    removed++;
                }
            }

            return removed;
        }

        private static int RemoveNodeInternal(int nodeId)
        {
            continuityLeases.Remove(nodeId);

            if (nodeToGroup.TryGetValue(nodeId, out int gid))
            {
                nodeToGroup.Remove(nodeId);
                nodes.Remove(nodeId);

                if (!groupMembers.TryGetValue(gid, out HashSet<int> members))
                {
                    return 1;
                }

                members.Remove(nodeId);

                if (members.Count >= 2)
                {
                    return 1;
                }

                DagUnit oldGroupUnit = DagUnit.Group(gid);
                if (members.Count == 1)
                {
                    int soleRemaining = KPrefabID.InvalidInstanceID;
                    foreach (int m in members)
                    {
                        soleRemaining = m;
                        break;
                    }

                    groupMembers.Remove(gid);
                    nodeToGroup.Remove(soleRemaining);

                    DagUnit singletonUnit = DagUnit.Singleton(soleRemaining);
                    MigrateUnitEdges(oldGroupUnit, singletonUnit);
                    PruneUnitIfIsolated(singletonUnit);
                }
                else
                {
                    groupMembers.Remove(gid);
                    RemoveAllEdgesForUnit(oldGroupUnit);
                }

                return 1;
            }

            int removedEdges = RemoveAllEdgesForUnit(DagUnit.Singleton(nodeId));
            nodes.Remove(nodeId);
            return removedEdges;
        }

        private static void PruneUnitIfIsolated(DagUnit unit)
        {
            if (unit.IsGroup)
            {
                // Groups with >= 2 members persist even with 0 DAG edges.
                return;
            }

            if (nodeToGroup.ContainsKey(unit.Id))
            {
                return;
            }

            bool hasOut = unitOutgoing.TryGetValue(unit, out HashSet<DagUnit> outs) && outs.Count > 0;
            bool hasIn = unitIncoming.TryGetValue(unit, out HashSet<DagUnit> ins) && ins.Count > 0;
            if (!hasOut && !hasIn)
            {
                nodes.Remove(unit.Id);
            }
        }

        public static void RefreshBlockedSnapshot()
        {
            RebuildBlockedSnapshot();
        }

        private static void RebuildBlockedSnapshot()
        {
            HashSet<int> blocked = new HashSet<int>();
            foreach (KeyValuePair<DagUnit, HashSet<DagUnit>> kvp in unitIncoming)
            {
                if (kvp.Value.Count <= 0)
                {
                    continue;
                }

                DagUnit unit = kvp.Key;
                if (unit.IsGroup)
                {
                    if (groupMembers.TryGetValue(unit.Id, out HashSet<int> members))
                    {
                        foreach (int m in members)
                        {
                            blocked.Add(m);
                        }
                    }
                }
                else
                {
                    blocked.Add(unit.Id);
                }
            }

            if (blocked.Count > 0)
            {
                List<int> directBlocked = new List<int>(blocked);
                for (int i = 0; i < directBlocked.Count; i++)
                {
                    CollectConstructableChildTaskIds(directBlocked[i], blocked);
                }
            }

            blockedNodeIdsSnapshot = blocked;
        }

        private static void CollectConstructableChildTaskIds(int constructableNodeId, HashSet<int> blocked)
        {
            if (Db.Get() == null || Db.Get().ChoreTypes == null)
            {
                return;
            }

            KPrefabID pid = KPrefabIDTracker.Get().GetInstance(constructableNodeId);
            if (pid == null || pid.pendingDestruction || pid.gameObject == null)
            {
                return;
            }

            if (!pid.TryGetComponent<Constructable>(out _) || !pid.TryGetComponent<Building>(out Building building))
            {
                return;
            }

            int[] cells = building.PlacementCells;
            if (cells == null)
            {
                return;
            }

            DagUnit constructableUnit = GetUnit(constructableNodeId);
            HashedString buildDigHash = Db.Get().ChoreTypes.BuildDig.IdHash;
            HashedString buildUprootHash = Db.Get().ChoreTypes.BuildUproot.IdHash;
            int objLayer = building.Def != null ? (int)building.Def.ObjectLayer : -1;

            for (int i = 0; i < cells.Length; i++)
            {
                int cell = cells[i];
                if (!Grid.IsValidCell(cell))
                {
                    continue;
                }

                Diggable dig = Diggable.GetDiggable(cell);
                if (dig != null && dig.choreTypeIdHash == buildDigHash
                    && dig.TryGetComponent<KPrefabID>(out KPrefabID dPid)
                    && dPid.InstanceID != KPrefabID.InvalidInstanceID
                    && !CanReachUnit(GetUnit(dPid.InstanceID), constructableUnit))
                {
                    blocked.Add(dPid.InstanceID);
                }

                TryBlockBuildUproot(Grid.Objects[cell, 1], buildUprootHash, constructableUnit, blocked);
                TryBlockBuildUproot(Grid.Objects[cell, 5], buildUprootHash, constructableUnit, blocked);

                if (objLayer >= 0 && objLayer < 45)
                {
                    GameObject occupant = Grid.Objects[cell, objLayer];
                    if (occupant != null && occupant != pid.gameObject)
                    {
                        bool marked = (occupant.TryGetComponent<Deconstructable>(out Deconstructable dec) && dec.IsMarkedForDeconstruction())
                            || (occupant.TryGetComponent<Demolishable>(out Demolishable dem) && dem.chore != null);
                        if (marked && occupant.TryGetComponent<KPrefabID>(out KPrefabID oPid)
                            && oPid.InstanceID != KPrefabID.InvalidInstanceID
                            && !CanReachUnit(GetUnit(oPid.InstanceID), constructableUnit))
                        {
                            blocked.Add(oPid.InstanceID);
                        }
                    }
                }
            }
        }

        private static void TryBlockBuildUproot(
            GameObject go,
            HashedString buildUprootHash,
            DagUnit constructableUnit,
            HashSet<int> blocked)
        {
            if (go == null || !go.TryGetComponent<Uprootable>(out Uprootable uproot))
            {
                return;
            }

            if (uproot.IsMarkedForUproot && uproot.choreTypeIdHash == buildUprootHash
                && go.TryGetComponent<KPrefabID>(out KPrefabID uPid)
                && uPid.InstanceID != KPrefabID.InvalidInstanceID
                && !CanReachUnit(GetUnit(uPid.InstanceID), constructableUnit))
            {
                blocked.Add(uPid.InstanceID);
            }
        }

        private static void RebuildDerivedState()
        {
            RebuildBlockedSnapshot();
            PublishContinuitySnapshot();

            int edges = 0;
            foreach (KeyValuePair<DagUnit, HashSet<DagUnit>> kvp in unitOutgoing)
            {
                edges += kvp.Value.Count;
            }
            currentEdgeCount = edges;

            RecomputeWccColors();
        }

        private static void RecomputeWccColors()
        {
            if (nodes.Count == 0)
            {
                nodeToColorId.Clear();
                dynamicColors.Clear();
                currentWccCount = 0;
                return;
            }

            HashSet<DagUnit> allUnits = new HashSet<DagUnit>();
            foreach (int gid in groupMembers.Keys)
            {
                allUnits.Add(DagUnit.Group(gid));
            }
            foreach (int nodeId in nodes)
            {
                if (!nodeToGroup.ContainsKey(nodeId))
                {
                    allUnits.Add(DagUnit.Singleton(nodeId));
                }
            }

            HashSet<DagUnit> visited = new HashSet<DagUnit>();
            List<List<int>> components = new List<List<int>>();
            Queue<DagUnit> queue = new Queue<DagUnit>();

            foreach (DagUnit start in allUnits)
            {
                if (!visited.Add(start))
                {
                    continue;
                }

                List<int> compNodeIds = new List<int>();
                queue.Enqueue(start);

                while (queue.Count > 0)
                {
                    DagUnit cur = queue.Dequeue();
                    if (cur.IsGroup)
                    {
                        if (groupMembers.TryGetValue(cur.Id, out HashSet<int> members))
                        {
                            foreach (int m in members)
                            {
                                compNodeIds.Add(m);
                            }
                        }
                    }
                    else
                    {
                        compNodeIds.Add(cur.Id);
                    }

                    if (unitOutgoing.TryGetValue(cur, out HashSet<DagUnit> outs))
                    {
                        foreach (DagUnit n in outs)
                        {
                            if (visited.Add(n)) queue.Enqueue(n);
                        }
                    }

                    if (unitIncoming.TryGetValue(cur, out HashSet<DagUnit> ins))
                    {
                        foreach (DagUnit n in ins)
                        {
                            if (visited.Add(n)) queue.Enqueue(n);
                        }
                    }
                }

                components.Add(compNodeIds);
            }

            components.Sort((a, b) =>
            {
                int cmp = b.Count.CompareTo(a.Count);
                if (cmp != 0) return cmp;
                int minA = int.MaxValue;
                int minB = int.MaxValue;
                for (int i = 0; i < a.Count; i++) if (a[i] < minA) minA = a[i];
                for (int i = 0; i < b.Count; i++) if (b[i] < minB) minB = b[i];
                return minA.CompareTo(minB);
            });

            HashSet<int> usedColorIds = new HashSet<int>();
            Dictionary<int, int> newMap = new Dictionary<int, int>(nodes.Count);
            Dictionary<int, int> tally = new Dictionary<int, int>();

            for (int cIdx = 0; cIdx < components.Count; cIdx++)
            {
                List<int> comp = components[cIdx];
                tally.Clear();

                for (int i = 0; i < comp.Count; i++)
                {
                    if (nodeToColorId.TryGetValue(comp[i], out int prevCid))
                    {
                        tally.TryGetValue(prevCid, out int cnt);
                        tally[prevCid] = cnt + 1;
                    }
                }

                int chosenCid = -1;
                int bestVote = 0;
                foreach (KeyValuePair<int, int> kvp in tally)
                {
                    if (usedColorIds.Contains(kvp.Key))
                    {
                        continue;
                    }

                    if (kvp.Value > bestVote || (kvp.Value == bestVote && kvp.Key < chosenCid))
                    {
                        bestVote = kvp.Value;
                        chosenCid = kvp.Key;
                    }
                }

                if (chosenCid == -1)
                {
                    for (int p = 0; p < PresetWccColors.Length; p++)
                    {
                        if (!usedColorIds.Contains(p))
                        {
                            chosenCid = p;
                            break;
                        }
                    }
                }

                if (chosenCid == -1)
                {
                    Color fresh = GenerateDistinctRandomColor(usedColorIds);
                    chosenCid = nextDynamicColorId++;
                    dynamicColors[chosenCid] = fresh;
                }

                usedColorIds.Add(chosenCid);
                for (int i = 0; i < comp.Count; i++)
                {
                    newMap[comp[i]] = chosenCid;
                }
            }

            List<int> deadDyn = null;
            foreach (int key in dynamicColors.Keys)
            {
                if (!usedColorIds.Contains(key))
                {
                    if (deadDyn == null) deadDyn = new List<int>();
                    deadDyn.Add(key);
                }
            }
            if (deadDyn != null)
            {
                for (int i = 0; i < deadDyn.Count; i++)
                {
                    dynamicColors.Remove(deadDyn[i]);
                }
            }

            nodeToColorId = newMap;
            currentWccCount = components.Count;
        }

        private static Color ResolveColorById(int cid)
        {
            if (cid >= 0 && cid < PresetWccColors.Length)
            {
                return PresetWccColors[cid];
            }

            if (dynamicColors.TryGetValue(cid, out Color dyn))
            {
                return dyn;
            }

            return PresetWccColors[0];
        }

        private static Color GenerateDistinctRandomColor(HashSet<int> usedColorIds)
        {
            List<Color> active = new List<Color>(usedColorIds.Count);
            foreach (int cid in usedColorIds)
            {
                active.Add(ResolveColorById(cid));
            }

            Color bestColor = PresetWccColors[0];
            float bestMinDistSqr = -1f;

            for (int attempt = 0; attempt < 12; attempt++)
            {
                float h = (float)rng.NextDouble();
                float s = 0.72f + (float)rng.NextDouble() * 0.20f;
                float v = 0.88f + (float)rng.NextDouble() * 0.12f;
                Color candidate = Color.HSVToRGB(h, s, v);
                candidate.a = 1f;

                float minDistSqr = float.MaxValue;
                for (int i = 0; i < active.Count; i++)
                {
                    float dr = candidate.r - active[i].r;
                    float dg = candidate.g - active[i].g;
                    float db = candidate.b - active[i].b;
                    float distSqr = dr * dr + dg * dg + db * db;
                    if (distSqr < minDistSqr)
                    {
                        minDistSqr = distSqr;
                    }
                }

                if (minDistSqr > bestMinDistSqr)
                {
                    bestMinDistSqr = minDistSqr;
                    bestColor = candidate;
                }
            }

            return bestColor;
        }

        private static void InterruptDriversForBlockedUnit(DagUnit blockedUnit, int worldId)
        {
            if (blockedUnit.IsGroup)
            {
                if (groupMembers.TryGetValue(blockedUnit.Id, out HashSet<int> members))
                {
                    foreach (int m in members)
                    {
                        InterruptDriversForBlockedNode(m, worldId);
                    }
                }
            }
            else
            {
                InterruptDriversForBlockedNode(blockedUnit.Id, worldId);
            }
        }

        private static void InterruptDriversForBlockedNode(int blockedNodeId, int worldId)
        {
            if (GlobalChoreProvider.Instance == null || ClusterManager.Instance == null)
            {
                return;
            }

            WorldContainer wc = ClusterManager.Instance.GetWorld(worldId);
            int parentWorldId = wc != null ? wc.ParentWorldId : worldId;

            InterruptChoresInWorldBucket(blockedNodeId, parentWorldId);
            if (worldId != parentWorldId)
            {
                InterruptChoresInWorldBucket(blockedNodeId, worldId);
            }
        }

        private static void InterruptChoresInWorldBucket(int blockedNodeId, int bucketWorldId)
        {
            GlobalChoreProvider gcp = GlobalChoreProvider.Instance;

            if (gcp.choreWorldMap.TryGetValue(bucketWorldId, out List<Chore> chores))
            {
                for (int i = chores.Count - 1; i >= 0; i--)
                {
                    Chore chore = chores[i];
                    if (chore == null || chore.driver == null)
                    {
                        continue;
                    }

                    GameObject go = chore.gameObject;
                    if (go == null)
                    {
                        continue;
                    }

                    KPrefabID pid = go.GetComponent<KPrefabID>();
                    if (pid != null && (pid.InstanceID == blockedNodeId || IsNodeBlockedThreadSafe(pid.InstanceID)))
                    {
                        chore.driver.StopChore();
                    }
                }
            }

            if (gcp.fetchMap.TryGetValue(bucketWorldId, out List<FetchChore> fetches))
            {
                for (int i = fetches.Count - 1; i >= 0; i--)
                {
                    FetchChore fc = fetches[i];
                    if (fc == null || fc.driver == null || IsConstructableSupplyChore(fc))
                    {
                        continue;
                    }

                    bool match = false;
                    GameObject go = fc.gameObject;
                    if (go != null)
                    {
                        KPrefabID pid = go.GetComponent<KPrefabID>();
                        if (pid != null && pid.InstanceID == blockedNodeId)
                        {
                            match = true;
                        }
                    }

                    if (!match && fc.fetchTarget != null && fc.fetchTarget.KPrefabID != null
                        && fc.fetchTarget.KPrefabID.InstanceID == blockedNodeId)
                    {
                        match = true;
                    }

                    if (match)
                    {
                        fc.driver.StopChore();
                    }
                }
            }
        }
    }

    [SerializationConfig(KSerialization.MemberSerialization.OptIn)]
    public class PriorityDagSaveComponent : KMonoBehaviour, ISaveLoadable
    {
        [KSerialization.Serialize]
        public List<int> serializedFromIds = new List<int>();

        [KSerialization.Serialize]
        public List<int> serializedToIds = new List<int>();

        [KSerialization.Serialize]
        public List<int> serializedGroupIds = new List<int>();

        [KSerialization.Serialize]
        public List<int> serializedGroupMemberIds = new List<int>();

        [KSerialization.Serialize]
        public List<bool> serializedUnitEdgeFromIsGroup = new List<bool>();

        [KSerialization.Serialize]
        public List<int> serializedUnitEdgeFromId = new List<int>();

        [KSerialization.Serialize]
        public List<bool> serializedUnitEdgeToIsGroup = new List<bool>();

        [KSerialization.Serialize]
        public List<int> serializedUnitEdgeToId = new List<int>();

        [OnSerializing]
        private void OnSerializing()
        {
            PriorityDagManager.CopyDataForSerialization(
                serializedFromIds,
                serializedToIds,
                serializedGroupIds,
                serializedGroupMemberIds,
                serializedUnitEdgeFromIsGroup,
                serializedUnitEdgeFromId,
                serializedUnitEdgeToIsGroup,
                serializedUnitEdgeToId);

            if (serializedUnitEdgeFromId.Count > 0 || serializedGroupIds.Count > 0)
            {
                Debug.Log($"[Oni-Utils] Saving {serializedUnitEdgeFromId.Count} priority DAG edge(s) and {PriorityDagManager.TotalGroupCount} group(s).");
            }
        }

        [OnDeserialized]
        private void OnDeserialized()
        {
            PriorityDagManager.LoadSerializedData(
                serializedFromIds,
                serializedToIds,
                serializedGroupIds,
                serializedGroupMemberIds,
                serializedUnitEdgeFromIsGroup,
                serializedUnitEdgeFromId,
                serializedUnitEdgeToIsGroup,
                serializedUnitEdgeToId);

            if (PriorityDagManager.TotalEdgeCount > 0 || PriorityDagManager.TotalGroupCount > 0)
            {
                Debug.Log($"[Oni-Utils] Loaded {PriorityDagManager.TotalEdgeCount} priority DAG edge(s) and {PriorityDagManager.TotalGroupCount} group(s) from save.");
            }
        }
    }

    [HarmonyPatch(typeof(GlobalChoreProvider.Fetch), nameof(GlobalChoreProvider.Fetch.IsBetterThan))]
    public static class GlobalChoreProvider_Fetch_IsBetterThan_DagPatch
    {
        public static bool Prefix(
            ref GlobalChoreProvider.Fetch __instance,
            GlobalChoreProvider.Fetch fetch,
            ref bool __result)
        {
            if (!PriorityDagManager.HasAnyBlockedNodes)
            {
                return true;
            }

            if (PriorityDagManager.IsFetchChoreBlocked(__instance.chore)
                || PriorityDagManager.IsFetchChoreBlocked(fetch.chore))
            {
                __result = false;
                return false;
            }

            return true;
        }
    }

    [HarmonyPatch(typeof(StandardChoreBase), MethodType.Constructor, new[]
    {
        typeof(ChoreType),
        typeof(IStateMachineTarget),
        typeof(ChoreProvider),
        typeof(bool),
        typeof(Action<Chore>),
        typeof(Action<Chore>),
        typeof(Action<Chore>),
        typeof(PriorityScreen.PriorityClass),
        typeof(int),
        typeof(bool),
        typeof(bool),
        typeof(int),
        typeof(bool),
        typeof(ReportManager.ReportType)
    })]
    public static class StandardChoreBase_Ctor_Patch
    {
        public static void Postfix(StandardChoreBase __instance, IStateMachineTarget target)
        {
            if (__instance == null)
            {
                return;
            }

            object targetInstanceId = null;
            if (!PriorityDagManager.IsConstructableSupplyChore(__instance))
            {
                GameObject go = target != null ? target.gameObject : null;
                if (go != null)
                {
                    KPrefabID pid = go.GetComponent<KPrefabID>();
                    if (pid != null && pid.InstanceID != KPrefabID.InvalidInstanceID)
                    {
                        targetInstanceId = pid.InstanceID;
                    }
                }
            }

            __instance.AddPrecondition(PriorityDagManager.NotBlockedByPriorityDag, targetInstanceId);
            if (targetInstanceId != null)
            {
                __instance.AddPrecondition(PriorityDagManager.SequenceContinuityAffinity, targetInstanceId);
            }
        }
    }

    [HarmonyPatch(typeof(Constructable), "PlaceDiggables")]
    public static class Constructable_PlaceDiggables_DagPatch
    {
        public static void Postfix(Constructable __instance)
        {
            if (__instance == null || !PriorityDagManager.HasAnyBlockedNodes)
            {
                return;
            }

            if (__instance.TryGetComponent<KPrefabID>(out KPrefabID pid)
                && PriorityDagManager.IsNodeBlockedThreadSafe(pid.InstanceID))
            {
                PriorityDagManager.RefreshBlockedSnapshot();
            }
        }
    }

    [HarmonyPatch(typeof(Workable), nameof(Workable.CompleteWork), new[] { typeof(WorkerBase) })]
    public static class Workable_CompleteWork_DagPatch
    {
        public static void Prefix(Workable __instance, WorkerBase worker)
        {
            PriorityDagManager.OnWorkableCompleting(__instance, worker);
        }
    }

    [HarmonyPatch(typeof(StandardChoreBase), "Succeed")]
    public static class StandardChoreBase_Succeed_Patch
    {
        public static void Prefix(StandardChoreBase __instance)
        {
            if (__instance == null || __instance.provider == null || __instance.isComplete)
            {
                return;
            }

            PriorityDagManager.OnChoreSucceeding(__instance);
        }
    }

    [HarmonyPatch(typeof(ChoreDriver), nameof(ChoreDriver.SetChore))]
    public static class ChoreDriver_SetChore_ContinuityPatch
    {
        public static void Postfix(ChoreDriver __instance, Chore.Precondition.Context context)
        {
            PriorityDagManager.OnDuplicantChoreSet(__instance, context.chore);
        }
    }

    [HarmonyPatch(typeof(Prioritizable), "OnCleanUp")]
    public static class Prioritizable_OnCleanUp_Patch
    {
        public static void Prefix(Prioritizable __instance)
        {
            if (Game.IsQuitting() || SaveGame.Instance == null || __instance == null)
            {
                return;
            }

            if (__instance.TryGetComponent<KPrefabID>(out KPrefabID pid))
            {
                if (PriorityDagManager.HasNode(pid.InstanceID))
                {
                    PriorityDagManager.RemoveNode(pid.InstanceID);
                }
                PriorityDagManager.OnNodeDestroyedWakeLeasedDuplicants(pid.InstanceID);
            }
        }
    }

    [HarmonyPatch(typeof(Prioritizable), nameof(Prioritizable.RemoveRef), new Type[0])]
    public static class Prioritizable_RemoveRef_Patch
    {
        public static void Postfix(Prioritizable __instance)
        {
            if (__instance == null || __instance.IsPrioritizable())
            {
                return;
            }

            if (__instance.TryGetComponent<KPrefabID>(out KPrefabID pid)
                && PriorityDagManager.HasNode(pid.InstanceID))
            {
                PriorityDagManager.RemoveNode(pid.InstanceID);
            }
        }
    }

    [HarmonyPatch(typeof(Deconstructable), nameof(Deconstructable.CancelDeconstruction))]
    public static class Deconstructable_CancelDeconstruction_Patch
    {
        public static void Postfix(Deconstructable __instance)
        {
            if (__instance == null)
            {
                return;
            }

            if (__instance.TryGetComponent<KPrefabID>(out KPrefabID pid)
                && PriorityDagManager.HasNode(pid.InstanceID))
            {
                PriorityDagManager.RemoveNode(pid.InstanceID);
            }
        }
    }

    [HarmonyPatch(typeof(SaveGame), "OnPrefabInit")]
    public static class SaveGame_OnPrefabInit_DagPatch
    {
        public static void Postfix(SaveGame __instance)
        {
            if (__instance != null && __instance.gameObject != null)
            {
                __instance.gameObject.AddOrGet<PriorityDagSaveComponent>();
            }
        }
    }

    [HarmonyPatch(typeof(SaveGame), nameof(SaveGame.DestroyInstance))]
    public static class SaveGame_DestroyInstance_DagPatch
    {
        public static void Prefix()
        {
            PriorityDagManager.ClearAll();
        }
    }
}
