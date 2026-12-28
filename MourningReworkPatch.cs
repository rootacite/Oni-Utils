using System.Collections.Generic;
using HarmonyLib;
using KSerialization;
using Klei.AI;
using UnityEngine;

namespace OniUtils
{
    public static class MourningRework
    {
        public const string MourningEffectId = "Mourning";
        public const float SightRange = 32f;
        public const float SightRangeSq = SightRange * SightRange;

        private static readonly List<MourningMemoryComponent> ActiveMinions = new List<MourningMemoryComponent>();
        private static int KnownCorpseCount;

        // Reused scratch buffers to keep Sim1000ms and CellChanged allocation-free
        private static readonly List<VisibleCorpse> VisibleCorpses = new List<VisibleCorpse>();
        private static readonly List<MourningMemoryComponent> LivingAwakeMinions = new List<MourningMemoryComponent>();
        private static readonly Dictionary<Room, HashSet<int>> RoomContagionMap = new Dictionary<Room, HashSet<int>>();
        private static readonly List<int> PendingIds = new List<int>();

        private struct VisibleCorpse
        {
            public int InstanceId;
            public int WorldId;
            public Vector2 Pos;
            public int EyeX;
            public int EyeY;
            public string Name;
        }

        public static void Register(MourningMemoryComponent component)
        {
            if (component != null && !ActiveMinions.Contains(component))
            {
                ActiveMinions.Add(component);
                if (component.IsDeadOrCorpse())
                {
                    KnownCorpseCount++;
                }
            }
        }

        public static void Unregister(MourningMemoryComponent component)
        {
            if (component != null && ActiveMinions.Remove(component))
            {
                if (component.IsDeadOrCorpse() && KnownCorpseCount > 0)
                {
                    KnownCorpseCount--;
                }
            }
        }

        public static void NotifyCorpseCreated(MourningMemoryComponent corpseComp)
        {
            if (corpseComp == null || corpseComp.gameObject == null)
            {
                return;
            }

            KnownCorpseCount++;
            CheckSightingForCorpse(corpseComp);
        }

        public static void Reset()
        {
            ActiveMinions.Clear();
            KnownCorpseCount = 0;
            VisibleCorpses.Clear();
            LivingAwakeMinions.Clear();
            RoomContagionMap.Clear();
            PendingIds.Clear();
        }

        /// <summary>
        /// Event-driven sighting check triggered immediately on GameHashes.CellChanged for a living duplicant.
        /// Eliminates the up-to-1s polling gap (e.g. exiting a Transit Tube and re-entering immediately).
        /// </summary>
        public static void CheckSightingForViewer(MourningMemoryComponent viewer)
        {
            if (viewer == null || viewer.gameObject == null || Game.Instance == null || Db.Get() == null)
            {
                return;
            }

            viewer.SyncActiveState();

            if (!viewer.IsAliveAndAwake() || viewer.IsInsideTransitTube())
            {
                return;
            }

            if (KnownCorpseCount <= 0)
            {
                return;
            }

            int viewerWorldId = viewer.gameObject.GetMyWorldId();
            if (viewerWorldId < 0)
            {
                return;
            }

            Vector2 viewerPos = viewer.transform.GetPosition();
            int viewerCell = Grid.PosToCell(viewerPos);
            if (!Grid.IsValidCell(viewerCell))
            {
                return;
            }

            int viewerEyeCell = GetEyeCell(viewerCell);
            Grid.CellToXY(viewerEyeCell, out int viewerEyeX, out int viewerEyeY);

            bool triggered = false;
            int foundCorpses = 0;
            for (int i = ActiveMinions.Count - 1; i >= 0; i--)
            {
                MourningMemoryComponent cand = ActiveMinions[i];
                if (cand == null || cand.gameObject == null)
                {
                    ActiveMinions.RemoveAt(i);
                    continue;
                }

                if (!cand.IsDeadOrCorpse())
                {
                    continue;
                }

                foundCorpses++;
                if (!TryBuildVisibleCorpse(cand, out VisibleCorpse corpse))
                {
                    continue;
                }

                if (corpse.WorldId != viewerWorldId || viewer.HasMourned(corpse.InstanceId))
                {
                    continue;
                }

                if ((corpse.Pos - viewerPos).sqrMagnitude >= SightRangeSq)
                {
                    continue;
                }

                if (!Grid.VisibilityTest(viewerEyeX, viewerEyeY, corpse.EyeX, corpse.EyeY, blocking_tile_visible: false))
                {
                    continue;
                }

                if (viewer.TriggerMourning(corpse.InstanceId, $"目睹尸体: {corpse.Name}", fromContagion: false))
                {
                    triggered = true;
                }
            }

            KnownCorpseCount = foundCorpses;

            if (triggered)
            {
                viewer.FlushPendingReaction();
            }
        }

        /// <summary>
        /// Event-driven sighting check triggered when a corpse changes cell (e.g. carried past a standing dupe)
        /// or when a duplicant dies right in front of others.
        /// </summary>
        public static void CheckSightingForCorpse(MourningMemoryComponent corpseComp)
        {
            if (corpseComp == null || corpseComp.gameObject == null || Game.Instance == null || Db.Get() == null)
            {
                return;
            }

            if (!corpseComp.IsDeadOrCorpse() || !TryBuildVisibleCorpse(corpseComp, out VisibleCorpse corpse))
            {
                return;
            }

            for (int i = ActiveMinions.Count - 1; i >= 0; i--)
            {
                MourningMemoryComponent viewer = ActiveMinions[i];
                if (viewer == null || viewer.gameObject == null)
                {
                    ActiveMinions.RemoveAt(i);
                    continue;
                }

                if (!viewer.IsAliveAndAwake() || viewer.IsInsideTransitTube())
                {
                    continue;
                }

                if (viewer.gameObject.GetMyWorldId() != corpse.WorldId || viewer.HasMourned(corpse.InstanceId))
                {
                    continue;
                }

                Vector2 viewerPos = viewer.transform.GetPosition();
                if ((corpse.Pos - viewerPos).sqrMagnitude >= SightRangeSq)
                {
                    continue;
                }

                int viewerCell = Grid.PosToCell(viewerPos);
                if (!Grid.IsValidCell(viewerCell))
                {
                    continue;
                }

                int viewerEyeCell = GetEyeCell(viewerCell);
                Grid.CellToXY(viewerEyeCell, out int viewerEyeX, out int viewerEyeY);
                if (!Grid.VisibilityTest(viewerEyeX, viewerEyeY, corpse.EyeX, corpse.EyeY, blocking_tile_visible: false))
                {
                    continue;
                }

                if (viewer.TriggerMourning(corpse.InstanceId, $"目睹尸体: {corpse.Name}", fromContagion: false))
                {
                    viewer.FlushPendingReaction();
                }
            }
        }

        public static void Tick()
        {
            if (ActiveMinions.Count == 0 || Game.Instance == null || Db.Get() == null)
            {
                return;
            }

            VisibleCorpses.Clear();
            LivingAwakeMinions.Clear();
            RoomContagionMap.Clear();

            // 1. Classify registered minions into visible corpses vs. living awake observers
            int foundCorpses = 0;
            for (int i = ActiveMinions.Count - 1; i >= 0; i--)
            {
                MourningMemoryComponent comp = ActiveMinions[i];
                if (comp == null || comp.gameObject == null)
                {
                    ActiveMinions.RemoveAt(i);
                    continue;
                }

                comp.SyncActiveState();

                if (comp.IsDeadOrCorpse())
                {
                    foundCorpses++;
                    if (TryBuildVisibleCorpse(comp, out VisibleCorpse corpse))
                    {
                        VisibleCorpses.Add(corpse);
                    }
                    continue;
                }

                if (!comp.IsAliveAndAwake())
                {
                    continue;
                }

                LivingAwakeMinions.Add(comp);
            }
            KnownCorpseCount = foundCorpses;

            if (LivingAwakeMinions.Count == 0)
            {
                return;
            }

            // 2. Direct corpse sighting (LOS matching Zombie targeting: < 32 tiles, Grid.VisibilityTest)
            if (VisibleCorpses.Count > 0)
            {
                for (int i = 0; i < LivingAwakeMinions.Count; i++)
                {
                    MourningMemoryComponent viewer = LivingAwakeMinions[i];
                    if (viewer.IsInsideTransitTube())
                    {
                        continue;
                    }

                    int viewerWorldId = viewer.gameObject.GetMyWorldId();
                    if (viewerWorldId < 0)
                    {
                        continue;
                    }

                    Vector2 viewerPos = viewer.transform.GetPosition();
                    int viewerCell = Grid.PosToCell(viewerPos);
                    if (!Grid.IsValidCell(viewerCell))
                    {
                        continue;
                    }

                    int viewerEyeCell = GetEyeCell(viewerCell);
                    Grid.CellToXY(viewerEyeCell, out int viewerEyeX, out int viewerEyeY);

                    for (int c = 0; c < VisibleCorpses.Count; c++)
                    {
                        VisibleCorpse corpse = VisibleCorpses[c];
                        if (corpse.WorldId != viewerWorldId)
                        {
                            continue;
                        }

                        if (viewer.HasMourned(corpse.InstanceId))
                        {
                            continue;
                        }

                        if ((corpse.Pos - viewerPos).sqrMagnitude >= SightRangeSq)
                        {
                            continue;
                        }

                        if (!Grid.VisibilityTest(viewerEyeX, viewerEyeY, corpse.EyeX, corpse.EyeY, blocking_tile_visible: false))
                        {
                            continue;
                        }

                        viewer.TriggerMourning(corpse.InstanceId, $"目睹尸体: {corpse.Name}", fromContagion: false);
                    }
                }
            }

            // 3. Room contagion during rest (Recreation) schedule blocks
            RoomProber roomProber = Game.Instance.roomProber;
            ScheduleManager scheduleManager = ScheduleManager.Instance;
            ScheduleBlockType recreationType = Db.Get().ScheduleBlockTypes.Recreation;
            if (roomProber != null && scheduleManager != null && recreationType != null)
            {
                for (int i = 0; i < LivingAwakeMinions.Count; i++)
                {
                    MourningMemoryComponent mourner = LivingAwakeMinions[i];
                    if (!mourner.HasActiveMourningCorpses())
                    {
                        continue;
                    }

                    if (!IsInRestTime(mourner.gameObject, scheduleManager, recreationType))
                    {
                        continue;
                    }

                    Room room = roomProber.GetRoomOfGameObject(mourner.gameObject);
                    if (room == null)
                    {
                        continue;
                    }

                    if (!RoomContagionMap.TryGetValue(room, out HashSet<int> corpseIds))
                    {
                        corpseIds = new HashSet<int>();
                        RoomContagionMap[room] = corpseIds;
                    }

                    mourner.CopyActiveCorpseIdsTo(corpseIds);
                }

                if (RoomContagionMap.Count > 0)
                {
                    for (int i = 0; i < LivingAwakeMinions.Count; i++)
                    {
                        MourningMemoryComponent listener = LivingAwakeMinions[i];
                        Room room = roomProber.GetRoomOfGameObject(listener.gameObject);
                        if (room == null || !RoomContagionMap.TryGetValue(room, out HashSet<int> corpseIds))
                        {
                            continue;
                        }

                        PendingIds.Clear();
                        foreach (int corpseId in corpseIds)
                        {
                            if (!listener.HasMourned(corpseId))
                            {
                                PendingIds.Add(corpseId);
                            }
                        }

                        string roomName = room.roomType != null ? room.roomType.Name : "房间";
                        for (int j = 0; j < PendingIds.Count; j++)
                        {
                            listener.TriggerMourning(PendingIds[j], $"休息同室传染: {roomName}", fromContagion: true);
                        }
                    }
                }
            }

            // 4. Flush merged PopFX + reaction emotes immediately for any newly triggered duplicants
            for (int i = 0; i < LivingAwakeMinions.Count; i++)
            {
                LivingAwakeMinions[i].FlushPendingReaction();
            }
        }

        private static bool TryBuildVisibleCorpse(MourningMemoryComponent comp, out VisibleCorpse corpse)
        {
            corpse = default;
            KPrefabID pid = comp.PrefabId;
            if (pid == null || pid.InstanceID == KPrefabID.InvalidInstanceID)
            {
                return false;
            }

            // Preserve Attackable Duplicants feature: player-targeted victims never cause Mourning
            if (MinionHostileMarker.ShouldSuppressMourning(comp.gameObject))
            {
                return false;
            }

            // Stored corpses inside graves or containers are hidden; corpses carried by a Duplicant remain visible
            if (pid.HasTag(GameTags.Stored))
            {
                Pickupable pickupable = comp.GetComponent<Pickupable>();
                Storage storage = pickupable != null ? pickupable.storage : null;
                if (storage == null || storage.GetComponent<MinionIdentity>() == null)
                {
                    return false;
                }
            }

            int worldId = comp.gameObject.GetMyWorldId();
            if (worldId < 0)
            {
                return false;
            }

            Vector2 pos = comp.transform.GetPosition();
            int cell = Grid.PosToCell(pos);
            if (!Grid.IsValidCell(cell))
            {
                return false;
            }

            int eyeCell = GetEyeCell(cell);
            Grid.CellToXY(eyeCell, out int eyeX, out int eyeY);

            corpse = new VisibleCorpse
            {
                InstanceId = pid.InstanceID,
                WorldId = worldId,
                Pos = pos,
                EyeX = eyeX,
                EyeY = eyeY,
                Name = comp.gameObject.GetProperName()
            };
            return true;
        }

        private static bool IsInRestTime(GameObject go, ScheduleManager scheduleManager, ScheduleBlockType recreationType)
        {
            WorldContainer world = go.GetMyWorld();
            if (world == null || (world.AlertManager != null && world.AlertManager.IsRedAlert()))
            {
                return false;
            }

            if (!go.TryGetComponent(out Schedulable schedulable) || schedulable == null)
            {
                return false;
            }

            return scheduleManager.IsAllowed(schedulable, recreationType);
        }

        public static bool CanPlayEmoteNow(GameObject go, Chore candidateChore = null)
        {
            if (go == null)
            {
                return false;
            }

            if (!go.TryGetComponent(out KPrefabID pid) || pid == null)
            {
                return false;
            }

            if (pid.HasTag(GameTags.Dead)
                || pid.HasTag(GameTags.Corpse)
                || pid.HasTag(GameTags.Asleep)
                || pid.HasTag(GameTags.InTransitTube)
                || pid.HasTag(GameTags.Stored)
                || pid.HasTag(GameTags.Incapacitated)
                || pid.HasTag(GameTags.SuffocatingIncapacitated)
                || pid.HasTag(GameTags.Entombed)
                || pid.HasTag(GameTags.RecoveringBreath)
                || pid.HasTag(GameTags.MakingMess))
            {
                return false;
            }

            if (pid.HasTag(GameTags.PreventChoreInterruption))
            {
                if (candidateChore == null || candidateChore.driver == null || candidateChore.driver.GetCurrentChore() != candidateChore)
                {
                    return false;
                }
            }

            if (go.TryGetComponent(out Health health) && health != null && health.IsDefeated())
            {
                return false;
            }

            if (go.TryGetComponent(out Navigator nav) && nav != null && nav.CurrentNavType == NavType.Tube)
            {
                return false;
            }

            FallMonitor.Instance fallSmi = go.GetSMI<FallMonitor.Instance>();
            if (fallSmi != null
                && (fallSmi.IsInsideState(fallSmi.sm.falling_pre)
                    || fallSmi.IsInsideState(fallSmi.sm.falling)
                    || fallSmi.IsInsideState(fallSmi.sm.instorage)))
            {
                return false;
            }

            BladderMonitor.Instance bladderSmi = go.GetSMI<BladderMonitor.Instance>();
            if (bladderSmi != null && bladderSmi.IsPeeing())
            {
                return false;
            }

            if (go.TryGetComponent(out ChoreDriver driver) && driver != null)
            {
                Chore current = driver.GetCurrentChore();
                if (current != null && current != candidateChore && current.choreType != null)
                {
                    Database.ChoreTypes ct = Db.Get()?.ChoreTypes;
                    if (ct != null)
                    {
                        HashedString curId = current.choreType.IdHash;
                        if (curId == ct.Vomit.IdHash
                            || curId == ct.Pee.IdHash
                            || curId == ct.RecoverBreath.IdHash
                            || curId == ct.Die.IdHash
                            || curId == ct.Sleep.IdHash
                            || curId == ct.TravelTubeEntrance.IdHash
                            || curId == ct.SuitMarker.IdHash
                            || curId == ct.Checkpoint.IdHash
                            || curId == ct.RocketEnterExit.IdHash)
                        {
                            return false;
                        }
                    }
                }
            }

            return true;
        }

        private static int GetEyeCell(int footCell)
        {
            int above = Grid.CellAbove(footCell);
            return Grid.IsValidCell(above) && !Grid.IsSolidCell(above) ? above : footCell;
        }
    }

    /// <summary>
    /// High-priority compulsory reaction chore modeled after WaterDamageZap / ReactionMonitor:
    /// - Uses ChoreTypes.EmoteHighPriority + PriorityClass.compulsory so queued tasks cannot interrupt it.
    /// - Toggles GameTags.PreventChoreInterruption and stops Navigator immediately to hold the duplicant in place.
    /// - Spawns PopFX inside the animation Enter callback so PopFX and animation start on the exact same frame.
    /// </summary>
    public class MourningEmoteChore : Chore<MourningEmoteChore.StatesInstance>
    {
        private static readonly Precondition CanPlayPrecondition = new Precondition
        {
            id = "OniUtils_CanPlayMourningEmote",
            description = "当前状态无法触发哀悼反应",
            fn = delegate(ref Precondition.Context context, object data)
            {
                return MourningRework.CanPlayEmoteNow(context.consumerState.gameObject, context.chore);
            }
        };

        public class StatesInstance : GameStateMachine<States, StatesInstance, MourningEmoteChore, object>.GameInstance
        {
            public readonly KAnimFile primaryAnimFile;
            public readonly HashedString[] primaryAnims;
            public readonly KAnimFile secondaryAnimFile;
            public readonly HashedString[] secondaryAnims;
            public readonly string popFxText;
            public bool popFxShown;

            public StatesInstance(
                MourningEmoteChore master,
                GameObject emoter,
                Emote primaryEmote,
                Emote secondaryEmote,
                string popFxText)
                : base(master)
            {
                this.popFxText = popFxText;

                if (primaryEmote != null && primaryEmote.IsValid)
                {
                    primaryAnimFile = ResolveAnimFile(emoter, primaryEmote);
                    primaryEmote.CollectStepAnims(out primaryAnims, 1);
                }

                if (secondaryEmote != null && secondaryEmote.IsValid)
                {
                    secondaryAnimFile = ResolveAnimFile(emoter, secondaryEmote);
                    secondaryEmote.CollectStepAnims(out secondaryAnims, 1);
                }

                sm.emoter.Set(emoter, smi);
            }

            private static KAnimFile ResolveAnimFile(GameObject emoter, Emote emote)
            {
                if (emote.ManifestSwimAnimSet() != null
                    && emoter != null
                    && emoter.TryGetComponent(out Navigator nav)
                    && nav != null
                    && nav.CurrentNavType == NavType.Swim)
                {
                    return emote.ManifestSwimAnimSet();
                }
                return emote.AnimSet;
            }

            public void StopAndShowPopFx()
            {
                GameObject go = sm.emoter.Get(smi);
                if (go == null)
                {
                    return;
                }

                if (go.TryGetComponent(out Navigator nav) && nav != null && nav.IsMoving())
                {
                    nav.Stop(arrived_at_destination: false, play_idle: false);
                }

                if (!popFxShown && !string.IsNullOrEmpty(popFxText) && PopFXManager.Instance != null)
                {
                    PopFXManager.Instance.SpawnFX(
                        PopFXManager.Instance.sprite_Negative,
                        popFxText,
                        go.transform,
                        2.5f,
                        track_target: true);
                    popFxShown = true;
                }
            }
        }

        public class States : GameStateMachine<States, StatesInstance, MourningEmoteChore>
        {
            public TargetParameter emoter;
            public State primary;
            public State secondary;
            public State finish;

            public override void InitializeStates(out BaseState default_state)
            {
                default_state = primary;
                Target(emoter);

                root
                    .ToggleTag(GameTags.PreventChoreInterruption)
                    .Enter("StopAndShowMourningPopFx", smi => smi.StopAndShowPopFx());

                primary
                    .EnterTransition(finish, smi => smi.primaryAnimFile == null || smi.primaryAnims == null || smi.primaryAnims.Length == 0)
                    .ToggleAnims(smi => smi.primaryAnimFile)
                    .PlayAnims(smi => smi.primaryAnims, KAnim.PlayMode.Once)
                    .ScheduleGoTo(4f, secondary)
                    .OnAnimQueueComplete(secondary);

                secondary
                    .EnterTransition(finish, smi => smi.secondaryAnimFile == null || smi.secondaryAnims == null || smi.secondaryAnims.Length == 0)
                    .ToggleAnims(smi => smi.secondaryAnimFile)
                    .PlayAnims(smi => smi.secondaryAnims, KAnim.PlayMode.Once)
                    .ScheduleGoTo(5f, finish)
                    .OnAnimQueueComplete(finish);

                finish.ReturnSuccess();
            }
        }

        public MourningEmoteChore(
            IStateMachineTarget target,
            Emote primaryEmote,
            Emote secondaryEmote,
            string popFxText)
            : base(
                Db.Get().ChoreTypes.EmoteHighPriority,
                target,
                target.GetComponent<ChoreProvider>(),
                false,
                (System.Action<Chore>)null,
                (System.Action<Chore>)null,
                (System.Action<Chore>)null,
                PriorityScreen.PriorityClass.compulsory,
                5,
                false,
                true,
                0,
                false,
                ReportManager.ReportType.PersonalTime)
        {
            smi = new StatesInstance(this, target.gameObject, primaryEmote, secondaryEmote, popFxText);
            AddPrecondition(CanPlayPrecondition);
        }

        public override string ToString()
        {
            return "MourningEmoteChore";
        }
    }

    [SerializationConfig(KSerialization.MemberSerialization.OptIn)]
    public class MourningMemoryComponent : KMonoBehaviour, ISaveLoadable
    {
        private enum PendingReaction
        {
            None = 0,
            HeardNews = 1,
            SawCorpse = 2
        }

        [KSerialization.Serialize]
        private List<int> mournedCorpseIds = new List<int>();

        [KSerialization.Serialize]
        private List<int> activeMourningCorpseIds = new List<int>();

        private static readonly System.Action<object, object> OnCellChangedDelegate = (object component, object data) =>
        {
            ((MourningMemoryComponent)component).OnCellChanged();
        };

        private readonly HashSet<int> mournedCorpseIdSet = new HashSet<int>();
        private PendingReaction pendingReaction = PendingReaction.None;
        private MourningEmoteChore activeEmoteChore;
        private bool isFlushingReaction;
        private int cellChangedHandlerId = -1;

        [MyCmpGet]
        private KPrefabID prefabID = null;

        [MyCmpGet]
        private Health health = null;

        [MyCmpGet]
        private Effects effects = null;

        [MyCmpGet]
        private ChoreProvider choreProvider = null;

        [MyCmpGet]
        private Navigator navigator = null;

        public KPrefabID PrefabId
        {
            get
            {
                if (prefabID == null)
                {
                    prefabID = GetComponent<KPrefabID>();
                }
                return prefabID;
            }
        }

        protected override void OnSpawn()
        {
            base.OnSpawn();
            RebuildSet();
            cellChangedHandlerId = Subscribe((int)GameHashes.CellChanged, OnCellChangedDelegate, this);
            MourningRework.Register(this);
        }

        protected override void OnCleanUp()
        {
            if (cellChangedHandlerId != -1)
            {
                Unsubscribe(ref cellChangedHandlerId);
            }
            CancelPendingReaction();
            MourningRework.Unregister(this);
            base.OnCleanUp();
        }

        private void OnCellChanged()
        {
            if (isFlushingReaction)
            {
                return;
            }

            if (IsDeadOrCorpse())
            {
                MourningRework.CheckSightingForCorpse(this);
            }
            else
            {
                MourningRework.CheckSightingForViewer(this);
            }
        }

        public bool IsInsideTransitTube()
        {
            KPrefabID pid = PrefabId;
            if (pid != null && pid.HasTag(GameTags.InTransitTube))
            {
                return true;
            }

            if (navigator == null)
            {
                navigator = GetComponent<Navigator>();
            }

            return navigator != null && navigator.CurrentNavType == NavType.Tube;
        }

        private void RebuildSet()
        {
            mournedCorpseIdSet.Clear();
            if (mournedCorpseIds == null)
            {
                mournedCorpseIds = new List<int>();
            }
            if (activeMourningCorpseIds == null)
            {
                activeMourningCorpseIds = new List<int>();
            }

            for (int i = 0; i < mournedCorpseIds.Count; i++)
            {
                mournedCorpseIdSet.Add(mournedCorpseIds[i]);
            }
        }

        private void CancelPendingReaction()
        {
            pendingReaction = PendingReaction.None;
            if (activeEmoteChore != null && !activeEmoteChore.isComplete)
            {
                activeEmoteChore.Cancel("MourningMemory cleanup");
            }
            activeEmoteChore = null;
        }

        public bool IsDeadOrCorpse()
        {
            KPrefabID pid = PrefabId;
            return pid != null && (pid.HasTag(GameTags.Dead) || pid.HasTag(GameTags.Corpse));
        }

        public bool IsAliveAndAwake()
        {
            KPrefabID pid = PrefabId;
            if (pid == null || pid.HasTag(GameTags.Dead) || pid.HasTag(GameTags.Corpse) || pid.HasTag(GameTags.Asleep))
            {
                return false;
            }

            if (health == null)
            {
                health = GetComponent<Health>();
            }

            if (health != null && health.IsDefeated())
            {
                return false;
            }

            return true;
        }

        public bool HasMourned(int corpseId)
        {
            return mournedCorpseIdSet.Contains(corpseId);
        }

        public bool HasActiveMourningCorpses()
        {
            return activeMourningCorpseIds != null && activeMourningCorpseIds.Count > 0;
        }

        public void CopyActiveCorpseIdsTo(HashSet<int> target)
        {
            if (activeMourningCorpseIds == null || target == null)
            {
                return;
            }

            for (int i = 0; i < activeMourningCorpseIds.Count; i++)
            {
                target.Add(activeMourningCorpseIds[i]);
            }
        }

        public void SyncActiveState()
        {
            if (activeMourningCorpseIds != null && activeMourningCorpseIds.Count > 0)
            {
                if (effects == null)
                {
                    effects = GetComponent<Effects>();
                }

                if (effects == null || !effects.HasEffect(MourningRework.MourningEffectId))
                {
                    activeMourningCorpseIds.Clear();
                }
            }

            if (activeEmoteChore != null && activeEmoteChore.isComplete)
            {
                activeEmoteChore = null;
            }

            FlushPendingReaction();
        }

        public bool TriggerMourning(int corpseId, string sourceLabel, bool fromContagion)
        {
            if (corpseId == KPrefabID.InvalidInstanceID || mournedCorpseIdSet.Contains(corpseId))
            {
                return false;
            }

            if (effects == null)
            {
                effects = GetComponent<Effects>();
            }

            if (effects == null)
            {
                return false;
            }

            mournedCorpseIdSet.Add(corpseId);
            mournedCorpseIds.Add(corpseId);

            EffectInstance inst = effects.Add(MourningRework.MourningEffectId, should_save: true);
            if (inst == null)
            {
                return false;
            }

            if (!activeMourningCorpseIds.Contains(corpseId))
            {
                activeMourningCorpseIds.Add(corpseId);
            }

            PendingReaction reaction = fromContagion ? PendingReaction.HeardNews : PendingReaction.SawCorpse;
            if (reaction > pendingReaction)
            {
                pendingReaction = reaction;
            }

            Debug.Log($"[Oni-Utils][Mourning] {gameObject.GetProperName()} entered Mourning for corpse #{corpseId} ({sourceLabel})");
            return true;
        }

        public void FlushPendingReaction()
        {
            if (pendingReaction == PendingReaction.None || isFlushingReaction)
            {
                return;
            }

            if (activeEmoteChore != null && !activeEmoteChore.isComplete)
            {
                pendingReaction = PendingReaction.None;
                return;
            }

            if (!MourningRework.CanPlayEmoteNow(gameObject))
            {
                return;
            }

            if (choreProvider == null)
            {
                choreProvider = GetComponent<ChoreProvider>();
            }

            Db db = Db.Get();
            if (choreProvider == null || db == null || db.Emotes == null || db.Emotes.Minion == null || db.ChoreTypes == null)
            {
                pendingReaction = PendingReaction.None;
                return;
            }

            bool sawCorpse = pendingReaction == PendingReaction.SawCorpse;
            Emote primary = sawCorpse ? db.Emotes.Minion.Shock : db.Emotes.Minion.Disappointed;
            Emote secondary = sawCorpse ? db.Emotes.Minion.Cringe : null;
            string popFxText = sawCorpse ? "目睹尸骸" : "听说死讯";

            pendingReaction = PendingReaction.None;

            if (primary != null)
            {
                isFlushingReaction = true;
                try
                {
                    activeEmoteChore = new MourningEmoteChore(choreProvider, primary, secondary, popFxText);
                    if (TryGetComponent(out ChoreDriver driver) && driver != null
                        && TryGetComponent(out ChoreConsumer consumer) && consumer != null
                        && consumer.consumerState != null)
                    {
                        Chore.Precondition.Context ctx = new Chore.Precondition.Context(activeEmoteChore, consumer.consumerState, is_attempting_override: false);
                        driver.SetChore(ctx);
                    }
                    else if (Game.BrainScheduler != null && TryGetComponent(out MinionBrain brain) && brain != null)
                    {
                        Game.BrainScheduler.PrioritizeBrain(brain);
                    }
                }
                finally
                {
                    isFlushingReaction = false;
                }
            }
        }
    }

    [HarmonyPatch(typeof(BaseMinionConfig), nameof(BaseMinionConfig.BaseMinion))]
    public static class BaseMinionConfig_BaseMinion_MourningRework_Patch
    {
        public static void Postfix(GameObject __result)
        {
            if (__result != null)
            {
                __result.AddOrGet<MourningMemoryComponent>();
            }
        }
    }

    [HarmonyPatch(typeof(RoomProber), nameof(RoomProber.Sim1000ms))]
    public static class RoomProber_Sim1000ms_MourningRework_Patch
    {
        public static void Postfix()
        {
            MourningRework.Tick();
        }
    }

    [HarmonyPatch(typeof(DeathMonitor.Instance), nameof(DeathMonitor.Instance.ApplyDeath))]
    public static class DeathMonitor_ApplyDeath_MourningRework_Patch
    {
        public static void Postfix(DeathMonitor.Instance __instance)
        {
            if (__instance != null && __instance.IsDuplicant && __instance.gameObject != null
                && __instance.gameObject.TryGetComponent(out MourningMemoryComponent comp) && comp != null)
            {
                MourningRework.NotifyCorpseCreated(comp);
            }
        }
    }
}
