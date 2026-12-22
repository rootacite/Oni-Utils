using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace OniUtils
{
    /// <summary>
    /// Prevents Flydo (FetchDrone) from executing any task with priority >= 7
    /// (basic 7/8/9, legacy high, or topPriority !!), while keeping its own
    /// idle/personalNeeds/compulsory chores intact and preventing high-priority
    /// fetches from shadowing &lt; 7 fetches during GlobalChoreProvider.UpdateFetches.
    /// </summary>
    internal static class FetchDronePriorityGuard
    {
        public const int MaxAllowedBasicPriority = 6;

        internal static bool IsUpdatingFetchesForFetchDrone;

        public static bool IsPriorityForbidden(PrioritySetting priority)
        {
            if (priority.priority_class == PriorityScreen.PriorityClass.basic)
            {
                return priority.priority_value > MaxAllowedBasicPriority;
            }

            return priority.priority_class == PriorityScreen.PriorityClass.high
                || priority.priority_class == PriorityScreen.PriorityClass.topPriority;
        }

        public static readonly Chore.Precondition FetchDroneMaxPriorityPrecondition = new Chore.Precondition
        {
            id = "OniUtils_FetchDroneMaxPriority7",
            description = "飞寻机禁止执行优先级 7 及以上的任务",
            sortOrder = -2,
            canExecuteOnAnyThread = true,
            fn = CheckFetchDroneMaxPriority
        };

        private static bool CheckFetchDroneMaxPriority(ref Chore.Precondition.Context context, object data)
        {
            if (context.consumerState.worker == null || !context.consumerState.worker.IsFetchDrone())
            {
                return true;
            }

            if (IsPriorityForbidden(context.masterPriority))
            {
                return false;
            }

            // ClearableManager runs preconditions on the destination FetchChore before copying
            // the pickupable's masterPriority onto context.masterPriority, so inspect context.data too.
            if (context.data is Pickupable pickupable)
            {
                Prioritizable p = pickupable.prioritizable;
                if (!object.ReferenceEquals(p, null) && p.IsPrioritizable() && IsPriorityForbidden(p.GetMasterPriority()))
                {
                    return false;
                }
            }

            return true;
        }

        public static void InterruptFetchDronesOnTarget(Prioritizable target)
        {
            if (target == null || GlobalChoreProvider.Instance == null || ClusterManager.Instance == null)
            {
                return;
            }

            KPrefabID targetPid = target.GetComponent<KPrefabID>();
            if (targetPid == null || targetPid.InstanceID == KPrefabID.InvalidInstanceID)
            {
                return;
            }

            int targetInstanceId = targetPid.InstanceID;
            int worldId = target.GetMyWorldId();
            if (worldId == -1)
            {
                return;
            }

            WorldContainer wc = ClusterManager.Instance.GetWorld(worldId);
            int parentWorldId = wc != null ? wc.ParentWorldId : worldId;

            InterruptInWorldBucket(targetInstanceId, parentWorldId);
            if (worldId != parentWorldId)
            {
                InterruptInWorldBucket(targetInstanceId, worldId);
            }
        }

        private static void InterruptInWorldBucket(int targetInstanceId, int bucketWorldId)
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

                    if (chore.driver.GetComponent<FetchDrone>() == null)
                    {
                        continue;
                    }

                    GameObject go = chore.target != null ? chore.target.gameObject : chore.gameObject;
                    if (go != null && go.TryGetComponent<KPrefabID>(out KPrefabID pid) && pid.InstanceID == targetInstanceId)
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
                    if (fc == null || fc.driver == null)
                    {
                        continue;
                    }

                    if (fc.driver.GetComponent<FetchDrone>() == null)
                    {
                        continue;
                    }

                    bool match = false;
                    GameObject go = fc.destination != null ? fc.destination.gameObject : fc.gameObject;
                    if (go != null && go.TryGetComponent<KPrefabID>(out KPrefabID pid) && pid.InstanceID == targetInstanceId)
                    {
                        match = true;
                    }

                    if (!match && fc.fetchTarget != null && fc.fetchTarget.KPrefabID != null
                        && fc.fetchTarget.KPrefabID.InstanceID == targetInstanceId)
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
    public static class StandardChoreBase_Ctor_FetchDroneMaxPriorityPatch
    {
        public static void Postfix(StandardChoreBase __instance)
        {
            if (__instance != null)
            {
                __instance.AddPrecondition(FetchDronePriorityGuard.FetchDroneMaxPriorityPrecondition);
            }
        }
    }

    [HarmonyPatch(typeof(GlobalChoreProvider), nameof(GlobalChoreProvider.UpdateFetches))]
    public static class GlobalChoreProvider_UpdateFetches_FetchDroneMaxPriorityPatch
    {
        public static void Prefix(Navigator navigator)
        {
            FetchDronePriorityGuard.IsUpdatingFetchesForFetchDrone =
                navigator != null
                && navigator.TryGetComponent<WorkerBase>(out WorkerBase w)
                && w.IsFetchDrone();
        }

        public static void Finalizer()
        {
            FetchDronePriorityGuard.IsUpdatingFetchesForFetchDrone = false;
        }
    }

    [HarmonyPatch(typeof(GlobalChoreProvider.Fetch), nameof(GlobalChoreProvider.Fetch.IsBetterThan))]
    public static class GlobalChoreProvider_Fetch_IsBetterThan_FetchDroneMaxPriorityPatch
    {
        public static bool Prefix(ref GlobalChoreProvider.Fetch __instance, ref bool __result)
        {
            if (FetchDronePriorityGuard.IsUpdatingFetchesForFetchDrone
                && FetchDronePriorityGuard.IsPriorityForbidden(__instance.priority))
            {
                __result = false;
                return false;
            }

            return true;
        }
    }

    [HarmonyPatch(typeof(Prioritizable), nameof(Prioritizable.SetMasterPriority))]
    public static class Prioritizable_SetMasterPriority_FetchDroneMaxPriorityPatch
    {
        public static void Postfix(Prioritizable __instance, PrioritySetting priority)
        {
            if (FetchDronePriorityGuard.IsPriorityForbidden(priority))
            {
                FetchDronePriorityGuard.InterruptFetchDronesOnTarget(__instance);
            }
        }
    }
}
