using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using KSerialization;
using UnityEngine;

namespace OniUtils
{
    public enum RestrictedDeviceKind
    {
        TransferArm,
        ObjectDispenser,
        SolidVent,
        SweepBotStation
    }

    /// <summary>
    /// Attached to buildings that automatically pick up or drop debris:
    ///   - SolidTransferArm (Auto-Sweeper): reachable pickup range
    ///   - ObjectDispenser (Automatic Dispenser): 3x3 around drop offset cell
    ///   - SolidVent (Conveyor Chute / SolidConduitDropper): 3x3 around building cell
    ///   - SweepBotStation (Sweepy Dock): same-floor walkable patrol line (up to 32 tiles each side)
    /// Adds a native Checkbox SideScreen toggle: when enabled, floor debris within the building's
    /// range cannot be picked up by Duplicants, while items inside containers remain unaffected.
    /// NOTE: Class name and serialized field name are intentionally preserved for save compatibility.
    /// </summary>
    [SerializationConfig(KSerialization.MemberSerialization.OptIn)]
    public class TransferArmNoMinionPickup : KMonoBehaviour, ICheckboxControl, ISaveLoadable
    {
        public const string TitleKey = "STRINGS.ONIUTILS.SIDESCREEN.TRANSFERARM_NOMINION_TITLE";
        private const int SweepBotMaxProbeRadiusX = 32;
        private const float SweepBotRefreshIntervalSeconds = 2f;

        [MyCmpGet]
        private SolidTransferArm transferArm = null;

        [MyCmpGet]
        private ObjectDispenser objectDispenser = null;

        [MyCmpGet]
        private SolidConduitDropper solidConduitDropper = null;

        [MyCmpGet]
        private SweepBotStation sweepBotStation = null;

        [MyCmpGet]
        private Rotatable rotatable = null;

        [KSerialization.Serialize]
        private bool blockMinionDebrisPickup;

        private SchedulerHandle sweepBotRefreshHandle;
        private readonly HashSet<int> cachedSweepCells = new HashSet<int>();

        public bool BlockMinionDebrisPickup => blockMinionDebrisPickup;

        public RestrictedDeviceKind DeviceKind
        {
            get
            {
                if (transferArm != null) return RestrictedDeviceKind.TransferArm;
                if (objectDispenser != null) return RestrictedDeviceKind.ObjectDispenser;
                if (solidConduitDropper != null) return RestrictedDeviceKind.SolidVent;
                if (sweepBotStation != null) return RestrictedDeviceKind.SweepBotStation;
                return RestrictedDeviceKind.TransferArm;
            }
        }

        public string CheckboxTitleKey => TitleKey;
        public string CheckboxLabel => "禁止复制人拾取范围内碎片";

        public string CheckboxTooltip
        {
            get
            {
                switch (DeviceKind)
                {
                    case RestrictedDeviceKind.ObjectDispenser:
                        return "开启后，该自动卸物箱排放口周围 3×3 范围内的地面物品碎片将禁止复制人捡拾，但储物箱等容器内的物品不受影响。";
                    case RestrictedDeviceKind.SolidVent:
                        return "开启后，该轨道滑槽周围 3×3 范围内的地面物品碎片将禁止复制人捡拾，但储物箱等容器内的物品不受影响。";
                    case RestrictedDeviceKind.SweepBotStation:
                        return "开启后，该扫扫机基站同层可巡逻地面（遇墙或断崖止步，单侧最远 32 格）上的地面物品碎片将禁止复制人捡拾，扫扫机自身与储物箱内物品不受影响。";
                    default:
                        return "开启后，该自动清扫器可达范围内的地面物品碎片将禁止复制人捡拾，但储物箱等容器内的物品不受影响。";
                }
            }
        }

        private static readonly Action<object, object> OnCopySettingsDelegate = (object component, object data) =>
        {
            ((TransferArmNoMinionPickup)component).OnCopySettings(data);
        };

        private static readonly Action<object> SweepBotRefreshCallbackDelegate = (object context) =>
        {
            ((TransferArmNoMinionPickup)context).OnSweepBotRefreshTick();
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
            UpdateSweepBotRefreshSchedule();
        }

        protected override void OnCleanUp()
        {
            ClearSweepBotRefreshSchedule();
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
            UpdateSweepBotRefreshSchedule();
            TransferArmPickupRestrictManager.RebuildSnapshot();

            if (blockMinionDebrisPickup)
            {
                HashSet<int> cells = new HashSet<int>();
                CollectReachableCells(cells);
                TransferArmPickupRestrictManager.InterruptMinionsFetchingInCells(cells);
            }
        }

        private void UpdateSweepBotRefreshSchedule()
        {
            ClearSweepBotRefreshSchedule();
            if (DeviceKind != RestrictedDeviceKind.SweepBotStation || !blockMinionDebrisPickup)
            {
                cachedSweepCells.Clear();
                return;
            }

            cachedSweepCells.Clear();
            CollectSweepBotCells(cachedSweepCells);
            if (GameScheduler.Instance != null)
            {
                sweepBotRefreshHandle = GameScheduler.Instance.Schedule(
                    "SweepBotRestrictRefresh",
                    SweepBotRefreshIntervalSeconds,
                    SweepBotRefreshCallbackDelegate,
                    this);
            }
        }

        private void ClearSweepBotRefreshSchedule()
        {
            if (sweepBotRefreshHandle.IsValid)
            {
                sweepBotRefreshHandle.ClearScheduler();
            }
        }

        private void OnSweepBotRefreshTick()
        {
            if (this == null || !blockMinionDebrisPickup || DeviceKind != RestrictedDeviceKind.SweepBotStation)
            {
                return;
            }

            HashSet<int> currentCells = new HashSet<int>();
            CollectSweepBotCells(currentCells);
            if (!cachedSweepCells.SetEquals(currentCells))
            {
                HashSet<int> newlyAdded = new HashSet<int>(currentCells);
                newlyAdded.ExceptWith(cachedSweepCells);

                cachedSweepCells.Clear();
                foreach (int c in currentCells)
                {
                    cachedSweepCells.Add(c);
                }

                TransferArmPickupRestrictManager.RebuildSnapshot();
                if (newlyAdded.Count > 0)
                {
                    TransferArmPickupRestrictManager.InterruptMinionsFetchingInCells(newlyAdded);
                }
            }

            if (GameScheduler.Instance != null)
            {
                sweepBotRefreshHandle = GameScheduler.Instance.Schedule(
                    "SweepBotRestrictRefresh",
                    SweepBotRefreshIntervalSeconds,
                    SweepBotRefreshCallbackDelegate,
                    this);
            }
        }

        public void CollectReachableCells(HashSet<int> outCells)
        {
            switch (DeviceKind)
            {
                case RestrictedDeviceKind.ObjectDispenser:
                    CollectObjectDispenserCells(outCells);
                    break;
                case RestrictedDeviceKind.SolidVent:
                    Collect3x3Cells(Grid.PosToCell(this), outCells);
                    break;
                case RestrictedDeviceKind.SweepBotStation:
                    CollectSweepBotCells(outCells);
                    break;
                default:
                    CollectTransferArmCells(outCells);
                    break;
            }
        }

        private void CollectTransferArmCells(HashSet<int> outCells)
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
                if (y < 0 || y >= Grid.HeightInCells)
                {
                    continue;
                }

                for (int x = ox - range; x <= ox + range; x++)
                {
                    if (x < 0 || x >= Grid.WidthInCells)
                    {
                        continue;
                    }

                    int c = Grid.XYToCell(x, y);
                    if (Grid.IsValidCell(c) && Grid.IsPhysicallyAccessible(ox, oy, x, y, blocking_tile_visible: true))
                    {
                        outCells.Add(c);
                    }
                }
            }
        }

        private void CollectObjectDispenserCells(HashSet<int> outCells)
        {
            int originCell = Grid.PosToCell(this);
            if (!Grid.IsValidCell(originCell))
            {
                return;
            }

            CellOffset dropOffset = objectDispenser != null ? objectDispenser.dropOffset : new CellOffset(1, 0);
            if (rotatable != null)
            {
                dropOffset = rotatable.GetRotatedCellOffset(dropOffset);
            }

            int dropCell = Grid.OffsetCell(originCell, dropOffset);
            Collect3x3Cells(Grid.IsValidCell(dropCell) ? dropCell : originCell, outCells);
        }

        private static void Collect3x3Cells(int centerCell, HashSet<int> outCells)
        {
            if (!Grid.IsValidCell(centerCell))
            {
                return;
            }

            Grid.CellToXY(centerCell, out int cx, out int cy);
            for (int dy = -1; dy <= 1; dy++)
            {
                int y = cy + dy;
                if (y < 0 || y >= Grid.HeightInCells)
                {
                    continue;
                }

                for (int dx = -1; dx <= 1; dx++)
                {
                    int x = cx + dx;
                    if (x < 0 || x >= Grid.WidthInCells)
                    {
                        continue;
                    }

                    int c = Grid.XYToCell(x, y);
                    if (Grid.IsValidCell(c))
                    {
                        outCells.Add(c);
                    }
                }
            }
        }

        private void CollectSweepBotCells(HashSet<int> outCells)
        {
            int originCell = Grid.PosToCell(this);
            if (!Grid.IsValidCell(originCell))
            {
                return;
            }

            Grid.CellToXY(originCell, out int ox, out int oy);

            // Station footprint bottom row (2x2 anchored at bottom-left)
            for (int dx = 0; dx <= 1; dx++)
            {
                int bx = ox + dx;
                if (bx >= 0 && bx < Grid.WidthInCells && oy >= 0 && oy < Grid.HeightInCells)
                {
                    int baseCell = Grid.XYToCell(bx, oy);
                    if (Grid.IsValidCell(baseCell))
                    {
                        outCells.Add(baseCell);
                    }
                }
            }

            // Scan left from station left edge
            for (int step = 1; step <= SweepBotMaxProbeRadiusX; step++)
            {
                int x = ox - step;
                if (!IsSweepBotWalkable(x, oy))
                {
                    break;
                }
                outCells.Add(Grid.XYToCell(x, oy));
            }

            // Scan right from station right edge (SweepBot spawns at ox + 1)
            for (int step = 1; step <= SweepBotMaxProbeRadiusX; step++)
            {
                int x = ox + 1 + step;
                if (!IsSweepBotWalkable(x, oy))
                {
                    break;
                }
                outCells.Add(Grid.XYToCell(x, oy));
            }
        }

        private static bool IsSweepBotWalkable(int x, int y)
        {
            if (x < 0 || x >= Grid.WidthInCells || y <= 0 || y >= Grid.HeightInCells)
            {
                return false;
            }

            int cell = Grid.XYToCell(x, y);
            int below = Grid.XYToCell(x, y - 1);
            return Grid.IsValidCell(cell) && !Grid.Solid[cell] && Grid.IsValidCell(below) && Grid.Solid[below];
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
            description = "该碎片位于禁止复制人拾取的范围内",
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
            if ((!HasAnyRestrictedCells && !DiseaseSensorEnhanced.HasAnyThresholdCells) || pickupable == null)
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

            if (!IsMinionInstanceIdThreadSafe(carrierId))
            {
                return false;
            }

            return IsCellRestrictedThreadSafe(pickupable.cachedCell)
                || DiseaseSensorEnhanced.IsPickupableBlockedByThresholdThreadSafe(pickupable);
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
            if (!HasAnyRestrictedCells && !DiseaseSensorEnhanced.HasAnyThresholdCells)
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

    internal static class PickupRestrictAttachment
    {
        public static void Attach(GameObject go)
        {
            if (go != null)
            {
                go.AddOrGet<CopyBuildingSettings>();
                go.AddOrGet<TransferArmNoMinionPickup>();
            }
        }
    }

    [HarmonyPatch(typeof(SolidTransferArmConfig), nameof(SolidTransferArmConfig.DoPostConfigureComplete))]
    public static class SolidTransferArmConfig_DoPostConfigureComplete_NoMinionPatch
    {
        public static void Postfix(GameObject go) => PickupRestrictAttachment.Attach(go);
    }

    [HarmonyPatch(typeof(SolidTransferArm), "OnPrefabInit")]
    public static class SolidTransferArm_OnPrefabInit_NoMinionPatch
    {
        public static void Postfix(SolidTransferArm __instance) => PickupRestrictAttachment.Attach(__instance?.gameObject);
    }

    [HarmonyPatch(typeof(ObjectDispenserConfig), nameof(ObjectDispenserConfig.DoPostConfigureComplete))]
    public static class ObjectDispenserConfig_DoPostConfigureComplete_NoMinionPatch
    {
        public static void Postfix(GameObject go) => PickupRestrictAttachment.Attach(go);
    }

    [HarmonyPatch(typeof(ObjectDispenser), "OnPrefabInit")]
    public static class ObjectDispenser_OnPrefabInit_NoMinionPatch
    {
        public static void Postfix(ObjectDispenser __instance) => PickupRestrictAttachment.Attach(__instance?.gameObject);
    }

    [HarmonyPatch(typeof(SolidVentConfig), nameof(SolidVentConfig.DoPostConfigureComplete))]
    public static class SolidVentConfig_DoPostConfigureComplete_NoMinionPatch
    {
        public static void Postfix(GameObject go) => PickupRestrictAttachment.Attach(go);
    }

    [HarmonyPatch(typeof(SolidConduitDropper), "OnPrefabInit")]
    public static class SolidConduitDropper_OnPrefabInit_NoMinionPatch
    {
        public static void Postfix(SolidConduitDropper __instance) => PickupRestrictAttachment.Attach(__instance?.gameObject);
    }

    [HarmonyPatch(typeof(SweepBotStationConfig), nameof(SweepBotStationConfig.DoPostConfigureComplete))]
    public static class SweepBotStationConfig_DoPostConfigureComplete_NoMinionPatch
    {
        public static void Postfix(GameObject go) => PickupRestrictAttachment.Attach(go);
    }

    [HarmonyPatch(typeof(SweepBotStation), "OnPrefabInit")]
    public static class SweepBotStation_OnPrefabInit_NoMinionPatch
    {
        public static void Postfix(SweepBotStation __instance) => PickupRestrictAttachment.Attach(__instance?.gameObject);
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
            if ((!TransferArmPickupRestrictManager.HasAnyRestrictedCells && !DiseaseSensorEnhanced.HasAnyThresholdCells)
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
