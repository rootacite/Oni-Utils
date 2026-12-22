using System;
using System.Collections.Generic;
using HarmonyLib;

namespace OniUtils
{
    internal static class FetchDroneBuildSupplyGuard
    {
        public static readonly Chore.Precondition NotBuildFetchForFetchDrone = new Chore.Precondition
        {
            id = "NotBuildFetchForFetchDrone",
            description = "Flydo cannot supply construction chores",
            canExecuteOnAnyThread = true,
            fn = delegate(ref Chore.Precondition.Context context, object data)
            {
                return context.consumerState.worker == null || !context.consumerState.worker.IsFetchDrone();
            }
        };

        public static bool IsConstructionSupplyChore(FetchChore chore)
        {
            if (chore == null)
            {
                return false;
            }

            if (chore.choreType == Db.Get().ChoreTypes.BuildFetch)
            {
                return true;
            }

            return chore.destination != null && chore.destination.GetComponent<Constructable>() != null;
        }
    }

    [HarmonyPatch(typeof(FetchDrone), "OnSpawn")]
    public static class FetchDrone_OnSpawn_Patch
    {
        public static void Postfix(FetchDrone __instance)
        {
            ChoreConsumer consumer = __instance.GetComponent<ChoreConsumer>();
            if (consumer != null && Db.Get().ChoreGroups.Build != null)
            {
                consumer.SetPermittedByTraits(Db.Get().ChoreGroups.Build, is_enabled: false);
            }
        }
    }

    [HarmonyPatch(typeof(FetchChore), MethodType.Constructor, new Type[]
    {
        typeof(ChoreType),
        typeof(Storage),
        typeof(float),
        typeof(HashSet<Tag>),
        typeof(FetchChore.MatchCriteria),
        typeof(Tag),
        typeof(Tag[]),
        typeof(ChoreProvider),
        typeof(bool),
        typeof(Action<Chore>),
        typeof(Action<Chore>),
        typeof(Action<Chore>),
        typeof(Operational.State),
        typeof(int)
    })]
    public static class FetchChore_Ctor_Patch
    {
        public static void Postfix(FetchChore __instance)
        {
            if (FetchDroneBuildSupplyGuard.IsConstructionSupplyChore(__instance))
            {
                __instance.AddPrecondition(FetchDroneBuildSupplyGuard.NotBuildFetchForFetchDrone);
            }
        }
    }
}
