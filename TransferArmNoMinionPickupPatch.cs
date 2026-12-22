using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using KSerialization;
using UnityEngine;

namespace OniUtils
{
    /// <summary>
    /// Attached to SolidTransferArm (Auto-Sweeper). Adds a native Checkbox SideScreen toggle:
    /// when enabled, floor debris within the sweeper's reachable range cannot be picked up by Duplicants,
    /// while items inside containers (Storage Bins, Fridges, Loaders, etc.) remain unaffected.
    /// </summary>
    [SerializationConfig(KSerialization.MemberSerialization.OptIn)]
    public class TransferArmNoMinionPickup : KMonoBehaviour, ICheckboxControl, ISaveLoadable
    {
        public const string TitleKey = "STRINGS.ONIUTILS.SIDESCREEN.TRANSFERARM_NOMINION_TITLE";

        [MyCmpGet]
        private SolidTransferArm transferArm = null;

        [KSerialization.Serialize]
        private bool blockMinionDebrisPickup;

        public bool BlockMinionDebrisPickup => blockMinionDebrisPickup;

        public string CheckboxTitleKey => TitleKey;
        public string CheckboxLabel => "禁止复制人拾取范围内碎片";
        public string CheckboxTooltip => "开启后，该自动清扫器可达范围内的地面物品碎片将禁止复制人捡拾，但储物箱等容器内的物品不受影响。";

        private static readonly Action<object, object> OnCopySettingsDelegate = (object component, object data) =>
        {
            ((TransferArmNoMinionPickup)component).OnCopySettings(data);
        };

        protected override void OnPrefabInit()
        {
            base.OnPrefabInit();
            Subscribe(-905833192, OnCopySettingsDelegate, this);
        }

        protected override void OnSpawn()
        {
            base.OnSpawn();
            TransferArmPickupRestrictManager.Register(this);
        }

        protected override void OnCleanUp()
        {
            TransferArmPickupRestrictManager.Unregister(this);
            base.OnCleanUp();
        }

        private void OnCopySettings(object data)
        {
            if (data is GameObject sourceGo && sourceGo.TryGetComponent<TransferArmNoMinionPickup>(out TransferArmNoMinionPickup src))
            {
                SetCheckboxValue(src.blockMinionDebrisPickup);
            }
        }

        public bool GetCheckboxValue()
        {
            return blockMinionDebrisPickup;
        }

        public void SetCheckboxValue(bool value)
        {
            if (blockMinionDebrisPickup == value)
            {
                return;
            }

            blockMinionDebrisPickup = value;
            TransferArmPickupRestrictManager.RebuildSnapshot();

            if (blockMinionDebrisPickup)
            {
                HashSet<int> cells = new HashSet<int>();
                CollectReachableCells(cells);
                TransferArmPickupRestrictManager.InterruptMinionsFetchingInCells(cells);
            }
        }

        public void CollectReachableCells(HashSet<int> outCells)
        {
            int originCell = Grid.PosToCell(this);
            if (!Grid.IsValidCell(originCell))
            {
                return;
            }

            int range = transferArm != null ? transferArm.pickupRange : 4;
            Grid.CellToXY(originCell, out int ox, out int oy);

            for (int y = oy - range; y <= oy + range; y++)
            {
                for (int x = ox - range; x <= ox + range; x++)
                {
                    int c = Grid.XYToCell(x, y);
                    if (Grid.IsValidCell(c) && Grid.IsPhysicallyAccessible(ox, oy, x, y, blocking_tile_visible: true))
                    {
                        outCells.Add(c);
                    }
                }
            }
        }
    }

    public static class TransferArmPickupRestrictManager
    {
        private static readonly HashSet<TransferArmNoMinionPickup> registeredArms = new HashSet<TransferArmNoMinionPickup>();

        // Immutable snapshots swapped atomically on the main thread for lock-free worker reads.
        private static volatile HashSet<int> restrictedCellsSnapshot = new HashSet<int>();
        private static volatile HashSet<int> minionInstanceIdsSnapshot = new HashSet<int>();
        private static volatile bool snapshotDirty;

        public static readonly Chore.Precondition NotInRestrictedTransferArm = new Chore.Precondition
        {
            id = "OniUtils_NotInRestrictedTransferArm",
            description = "该碎片位于禁止复制人拾取的清扫器范围内",
            sortOrder = -2,
            canExecuteOnAnyThread = true,
            fn = CheckNotRestrictedForClearable
        };

        public static bool HasAnyRestrictedCells => restrictedCellsSnapshot.Count > 0;

        public static void Register(TransferArmNoMinionPickup arm)
        {
            if (arm == null)
            {
                return;
            }

            registeredArms.Add(arm);
            RebuildSnapshot();
        }

        public static void Unregister(TransferArmNoMinionPickup arm)
        {
            if (arm == null)
            {
                return;
            }

            if (registeredArms.Remove(arm))
            {
                RebuildSnapshot();
            }
        }

        public static void MarkDirtyFromWorkerThread()
        {
            snapshotDirty = true;
        }

        public static void FlushDirtyOnMainThread()
        {
            if (snapshotDirty)
            {
                snapshotDirty = false;
                RebuildSnapshot();
            }
        }

        public static void RebuildMinionSnapshot()
        {
            HashSet<int> ids = new HashSet<int>();
            if (Components.LiveMinionIdentities != null)
            {
                List<MinionIdentity> minions = Components.LiveMinionIdentities.Items;
                for (int i = 0; i < minions.Count; i++)
                {
                    MinionIdentity mi = minions[i];
                    if (mi != null && mi.TryGetComponent<KPrefabID>(out KPrefabID pid) && pid.InstanceID != KPrefabID.InvalidInstanceID)
                    {
                        ids.Add(pid.InstanceID);
                    }
                }
            }
            minionInstanceIdsSnapshot = ids;
        }

        public static void RebuildSnapshot()
        {
            snapshotDirty = false;
            HashSet<int> newCells = new HashSet<int>();
            foreach (TransferArmNoMinionPickup arm in registeredArms)
            {
                if (arm != null && arm.BlockMinionDebrisPickup)
                {
                    arm.CollectReachableCells(newCells);
                }
            }

            restrictedCellsSnapshot = newCells;
            RebuildMinionSnapshot();
        }

        public static void ClearAll()
        {
            registeredArms.Clear();
            restrictedCellsSnapshot = new HashSet<int>();
            minionInstanceIdsSnapshot = new HashSet<int>();
            snapshotDirty = false;
        }

        public static bool IsMinionInstanceIdThreadSafe(int carrierId)
        {
            if (carrierId == KPrefabID.InvalidInstanceID)
            {
                return false;
            }

            HashSet<int> ids = minionInstanceIdsSnapshot;
            return ids.Count > 0 && ids.Contains(carrierId);
        }

        public static bool IsCellRestrictedThreadSafe(int cell)
        {
            HashSet<int> cells = restrictedCellsSnapshot;
            return cells.Count > 0 && cells.Contains(cell);
        }

        public static bool IsFloorDebrisBlockedForMinionThreadSafe(Pickupable pickupable, int carrierId)
        {
            if (!HasAnyRestrictedCells || pickupable == null)
            {
                return false;
            }

            // Items inside containers (Storage Bins, Fridges, Ration Boxes, Loaders, etc.) are unaffected.
            if (!object.ReferenceEquals(pickupable.storage, null))
            {
                return false;
            }

            // Do not block wrangling live critters; eggs/debris/food/bottles do not carry GameTags.Creature.
            KPrefabID pid = pickupable.KPrefabID;
            if (!object.ReferenceEquals(pid, null) && pid.HasTag(GameTags.Creature))
            {
                return false;
            }

            return IsCellRestrictedThreadSafe(pickupable.cachedCell) && IsMinionInstanceIdThreadSafe(carrierId);
        }

        public static bool IsFloorDebrisInCells(Pickupable pickupable, HashSet<int> cells)
        {
            if (pickupable == null || pickupable.storage != null || cells == null || cells.Count == 0)
            {
                return false;
            }

            KPrefabID pid = pickupable.KPrefabID;
            if (pid != null && pid.HasTag(GameTags.Creature))
            {
                return false;
            }

            return cells.Contains(pickupable.cachedCell);
        }

        private static bool CheckNotRestrictedForClearable(ref Chore.Precondition.Context context, object data)
        {
            if (!HasAnyRestrictedCells)
            {
                return true;
            }

            if (context.data is Pickupable pickupable && context.consumerState.prefabid != null)
            {
                if (IsFloorDebrisBlockedForMinionThreadSafe(pickupable, context.consumerState.prefabid.InstanceID))
                {
                    return false;
                }
            }

            return true;
        }

        internal static readonly FieldInfo FetchAreaFetchablesField =
            AccessTools.Field(typeof(FetchAreaChore.StatesInstance), "fetchables");

        internal static readonly FieldInfo FetchAreaAmountField =
            AccessTools.Field(typeof(FetchAreaChore.StatesInstance), "fetchAmountRequested");

        internal static readonly FieldInfo DeliveryAmountBackingField =
            AccessTools.Field(typeof(FetchAreaChore.StatesInstance.Delivery), "<amount>k__BackingField");

        public static void InterruptMinionsFetchingInCells(HashSet<int> newlyRestrictedCells)
        {
            if (newlyRestrictedCells == null || newlyRestrictedCells.Count == 0 || Components.LiveMinionIdentities == null)
            {
                return;
            }

            List<MinionIdentity> minions = Components.LiveMinionIdentities.Items;
            for (int i = 0; i < minions.Count; i++)
            {
                MinionIdentity mi = minions[i];
                if (mi == null || !mi.TryGetComponent<ChoreDriver>(out ChoreDriver driver))
                {
                    continue;
                }

                Chore current = driver.GetCurrentChore();
                if (current == null)
                {
                    continue;
                }

                if (current is FetchAreaChore fac && fac.smi != null && FetchAreaFetchablesField != null)
                {
                    if (FetchAreaFetchablesField.GetValue(fac.smi) is List<Pickupable> fetchables)
                    {
                        for (int f = 0; f < fetchables.Count; f++)
                        {
                            if (IsFloorDebrisInCells(fetchables[f], newlyRestrictedCells))
                            {
                                driver.StopChore();
                                break;
                            }
                        }
                    }
                }
                else if (current is MovePickupableChore mpc && mpc.smi != null)
                {
                    GameObject srcGo = mpc.smi.sm.pickupablesource.Get(mpc.smi);
                    if (srcGo != null && srcGo.TryGetComponent<Pickupable>(out Pickupable p)
                        && IsFloorDebrisInCells(p, newlyRestrictedCells))
                    {
                        driver.StopChore();
                    }
                }
            }
        }
    }

    [HarmonyPatch(typeof(SolidTransferArmConfig), nameof(SolidTransferArmConfig.DoPostConfigureComplete))]
    public static class SolidTransferArmConfig_DoPostConfigureComplete_NoMinionPatch
    {
        public static void Postfix(GameObject go)
        {
            if (go != null)
            {
                go.AddOrGet<CopyBuildingSettings>();
                go.AddOrGet<TransferArmNoMinionPickup>();
            }
        }
    }

    [HarmonyPatch(typeof(SolidTransferArm), "OnPrefabInit")]
    public static class SolidTransferArm_OnPrefabInit_NoMinionPatch
    {
        public static void Postfix(SolidTransferArm __instance)
        {
            if (__instance != null && __instance.gameObject != null)
            {
                __instance.gameObject.AddOrGet<CopyBuildingSettings>();
                __instance.gameObject.AddOrGet<TransferArmNoMinionPickup>();
            }
        }
    }

    // Runs on GlobalJobManager worker thread: only flip a volatile flag, never mutate HashSets directly.
    [HarmonyPatch(typeof(SolidTransferArm), "AsyncUpdate")]
    public static class SolidTransferArm_AsyncUpdate_NoMinionPatch
    {
        public static void Postfix(SolidTransferArm __instance, bool __result)
        {
            if (__result && __instance != null
                && __instance.TryGetComponent<TransferArmNoMinionPickup>(out TransferArmNoMinionPickup cmp)
                && cmp.BlockMinionDebrisPickup)
            {
                TransferArmPickupRestrictManager.MarkDirtyFromWorkerThread();
            }
        }
    }

    [HarmonyPatch(typeof(SolidTransferArm), "Sim")]
    public static class SolidTransferArm_Sim_NoMinionPatch
    {
        public static void Prefix()
        {
            TransferArmPickupRestrictManager.FlushDirtyOnMainThread();
        }
    }

    [HarmonyPatch(typeof(MinionIdentity), "OnSpawn")]
    public static class MinionIdentity_OnSpawn_NoMinionPatch
    {
        public static void Postfix()
        {
            TransferArmPickupRestrictManager.RebuildMinionSnapshot();
        }
    }

    [HarmonyPatch(typeof(MinionIdentity), "OnCleanUp")]
    public static class MinionIdentity_OnCleanUp_NoMinionPatch
    {
        public static void Postfix()
        {
            TransferArmPickupRestrictManager.RebuildMinionSnapshot();
        }
    }

    [HarmonyPatch(typeof(Pickupable), nameof(Pickupable.CouldBePickedUpByMinion), new[] { typeof(int) })]
    public static class Pickupable_CouldBePickedUpByMinion_NoMinionPatch
    {
        public static void Postfix(Pickupable __instance, int carrierID, ref bool __result)
        {
            if (__result && TransferArmPickupRestrictManager.IsFloorDebrisBlockedForMinionThreadSafe(__instance, carrierID))
            {
                __result = false;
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
    public static class StandardChoreBase_Ctor_TransferArmRestrictPatch
    {
        public static void Postfix(StandardChoreBase __instance)
        {
            __instance?.AddPrecondition(TransferArmPickupRestrictManager.NotInRestrictedTransferArm);
        }
    }

    [HarmonyPatch(typeof(FetchAreaChore.StatesInstance), nameof(FetchAreaChore.StatesInstance.Begin))]
    public static class FetchAreaChore_StatesInstance_Begin_NoMinionPatch
    {
        public static void Postfix(FetchAreaChore.StatesInstance __instance, Chore.Precondition.Context context)
        {
            if (!TransferArmPickupRestrictManager.HasAnyRestrictedCells
                || __instance == null
                || context.consumerState.prefabid == null
                || !TransferArmPickupRestrictManager.IsMinionInstanceIdThreadSafe(context.consumerState.prefabid.InstanceID))
            {
                return;
            }

            if (TransferArmPickupRestrictManager.FetchAreaFetchablesField == null
                || TransferArmPickupRestrictManager.FetchAreaAmountField == null)
            {
                return;
            }

            List<Pickupable> fetchables = TransferArmPickupRestrictManager.FetchAreaFetchablesField.GetValue(__instance) as List<Pickupable>;
            if (fetchables == null || fetchables.Count == 0)
            {
                return;
            }

            int carrierId = context.consumerState.prefabid.InstanceID;
            bool removedAny = false;
            for (int i = fetchables.Count - 1; i >= 0; i--)
            {
                Pickupable p = fetchables[i];
                if (TransferArmPickupRestrictManager.IsFloorDebrisBlockedForMinionThreadSafe(p, carrierId))
                {
                    fetchables.RemoveAt(i);
                    removedAny = true;
                }
            }

            if (!removedAny)
            {
                return;
            }

            float remainingAvailable = 0f;
            for (int i = 0; i < fetchables.Count; i++)
            {
                if (fetchables[i] != null)
                {
                    remainingAvailable += fetchables[i].UnreservedFetchAmount;
                }
            }

            float req = (float)TransferArmPickupRestrictManager.FetchAreaAmountField.GetValue(__instance);
            float clampedReq = Mathf.Min(req, remainingAvailable);
            TransferArmPickupRestrictManager.FetchAreaAmountField.SetValue(__instance, clampedReq);

            List<FetchAreaChore.StatesInstance.Delivery> deliveries = __instance.deliveries;
            if (deliveries != null && deliveries.Count > 0 && TransferArmPickupRestrictManager.DeliveryAmountBackingField != null)
            {
                float budget = clampedReq;
                for (int i = 0; i < deliveries.Count; i++)
                {
                    FetchAreaChore.StatesInstance.Delivery d = deliveries[i];
                    if (budget <= 0f)
                    {
                        d.Cleanup();
                        deliveries.RemoveAt(i);
                        i--;
                        continue;
                    }

                    float take = Mathf.Min(d.amount, budget);
                    if (take < d.amount)
                    {
                        object boxed = d;
                        TransferArmPickupRestrictManager.DeliveryAmountBackingField.SetValue(boxed, take);
                        deliveries[i] = (FetchAreaChore.StatesInstance.Delivery)boxed;
                    }
                    budget -= take;
                }
            }
        }
    }

    [HarmonyPatch(typeof(SaveGame), nameof(SaveGame.DestroyInstance))]
    public static class SaveGame_DestroyInstance_NoMinionPatch
    {
        public static void Prefix()
        {
            TransferArmPickupRestrictManager.ClearAll();
        }
    }
}
