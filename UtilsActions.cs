using System.Collections.Generic;
using UnityEngine;

namespace OniUtils
{
    public static class UtilsActions
    {
        private const int CancelEventHash = 2127324410; // GameHashes.Cancel
        private static readonly PrioritySetting TargetPriority7 = new PrioritySetting(PriorityScreen.PriorityClass.basic, 7);

        /// <summary>
        /// Marks all reachable, non-meltable dropped items for sweeping at priority 7,
        /// and upgrades existing sweep tasks below priority 7 to priority 7.
        /// </summary>
        public static void SweepReachableNonMeltable(out int newlyMarked, out int upgradedPriority)
        {
            newlyMarked = 0;
            upgradedPriority = 0;

            MinionGroupProber prober = MinionGroupProber.Get();
            if (prober == null)
            {
                return;
            }

            List<Pickupable> snapshot = new List<Pickupable>(Components.Pickupables.Items);
            foreach (Pickupable pickupable in snapshot)
            {
                if (pickupable == null || pickupable.gameObject == null)
                {
                    continue;
                }

                KPrefabID kpid = pickupable.KPrefabID;
                if (kpid == null ||
                    kpid.HasTag(GameTags.BaseMinion) ||
                    kpid.HasTag(GameTags.Stored) ||
                    kpid.HasTag(GameTags.MarkedForMove))
                {
                    continue;
                }

                if (pickupable.IsEntombed || pickupable.Clearable == null || !pickupable.Clearable.isClearable)
                {
                    continue;
                }

                PrimaryElement primaryElement = pickupable.PrimaryElement;
                if (primaryElement != null && primaryElement.Element != null &&
                    primaryElement.Element.HasTag(GameTags.Liquifiable))
                {
                    continue;
                }

                int cell = Grid.PosToCell(pickupable);
                if (!Grid.IsValidCell(cell) || !prober.IsReachable(cell, pickupable.GetOffsets(cell)))
                {
                    continue;
                }

                bool wasMarked = kpid.HasTag(GameTags.Garbage);
                Prioritizable prioritizable = pickupable.GetComponent<Prioritizable>();

                if (!wasMarked)
                {
                    pickupable.Clearable.MarkForClear();
                    if (prioritizable != null)
                    {
                        prioritizable.SetMasterPriority(TargetPriority7);
                    }
                    newlyMarked++;
                }
                else if (prioritizable != null && prioritizable.GetMasterPriority() < TargetPriority7)
                {
                    prioritizable.SetMasterPriority(TargetPriority7);
                    upgradedPriority++;
                }
            }
        }

        /// <summary>
        /// Cancels all unreachable player tasks (dig, build, mop, sweep, deconstruct, move, etc.).
        /// </summary>
        public static void CancelUnreachableTasks(out int canceledCount)
        {
            canceledCount = 0;

            MinionGroupProber prober = MinionGroupProber.Get();
            Database.BuildingStatusItems bsi = Db.Get().BuildingStatusItems;
            Database.MiscStatusItems msi = Db.Get().MiscStatusItems;

            List<Prioritizable> snapshot = new List<Prioritizable>(Components.Prioritizables.Items);
            HashSet<GameObject> processed = new HashSet<GameObject>();

            foreach (Prioritizable prioritizable in snapshot)
            {
                if (prioritizable == null || prioritizable.gameObject == null)
                {
                    continue;
                }

                GameObject go = prioritizable.gameObject;
                if (!processed.Add(go))
                {
                    continue;
                }

                if (IsUnreachableTask(go, prober, bsi, msi))
                {
                    go.Trigger(CancelEventHash);
                    canceledCount++;
                }
            }
        }

        private static bool IsUnreachableTask(
            GameObject go,
            MinionGroupProber prober,
            Database.BuildingStatusItems bsi,
            Database.MiscStatusItems msi)
        {
            KSelectable selectable = go.GetComponent<KSelectable>();
            KPrefabID kpid = go.GetComponent<KPrefabID>();

            if (selectable != null)
            {
                if (selectable.HasStatusItem(bsi.DigUnreachable) ||
                    selectable.HasStatusItem(bsi.ConstructionUnreachable) ||
                    selectable.HasStatusItem(bsi.ConstructableDigUnreachable) ||
                    selectable.HasStatusItem(bsi.MopUnreachable) ||
                    selectable.HasStatusItem(msi.MoveStorageUnreachable))
                {
                    return true;
                }

                if (selectable.HasStatusItem(msi.PickupableUnreachable) &&
                    kpid != null &&
                    (kpid.HasTag(GameTags.Garbage) || kpid.HasTag(GameTags.MarkedForMove)))
                {
                    return true;
                }
            }

            Diggable diggable = go.GetComponent<Diggable>();
            if (diggable != null && !diggable.Reachable)
            {
                return true;
            }

            if (prober != null)
            {
                Deconstructable deconstructable = go.GetComponent<Deconstructable>();
                if (deconstructable != null && deconstructable.IsMarkedForDeconstruction())
                {
                    int cell = deconstructable.GetCell();
                    if (!Grid.IsValidCell(cell) || !prober.IsReachable(cell, deconstructable.GetOffsets(cell)))
                    {
                        return true;
                    }
                }

                Clearable clearable = go.GetComponent<Clearable>();
                if (clearable != null && kpid != null && kpid.HasTag(GameTags.Garbage))
                {
                    int cell = Grid.PosToCell(clearable);
                    if (!Grid.IsValidCell(cell) || !prober.IsReachable(cell, clearable.GetOffsets(cell)))
                    {
                        return true;
                    }
                }
            }

            return false;
        }
    }
}
