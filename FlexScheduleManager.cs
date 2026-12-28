using System;
using System.Collections.Generic;
using HarmonyLib;
using KSerialization;
using Klei.AI;
using UnityEngine;

namespace OniUtils
{
    public enum FlexDoubleBedroomStrategy
    {
        PreferMorale = 0,
        PreferSchedule = 1
    }

    public enum FlexRoleId
    {
        General = 0,
        Cook = 1,
        Farming = 2,
        Ranching = 3,
        Operating = 4,
        BuildDig = 5,
        Hauling = 6,
        Research = 7
    }

    [SerializationConfig(KSerialization.MemberSerialization.OptIn)]
    public sealed class FlexScheduleSaveComponent : KMonoBehaviour, ISaveLoadable
    {
        [KSerialization.Serialize]
        public List<int> enabledWorlds = new List<int>();

        [KSerialization.Serialize]
        public List<int> preferScheduleWorlds = new List<int>();

        public static FlexScheduleSaveComponent Instance { get; private set; }

        protected override void OnSpawn()
        {
            base.OnSpawn();
            Instance = this;
            FlexScheduleManager.SyncFromSave(enabledWorlds, preferScheduleWorlds);
        }

        protected override void OnCleanUp()
        {
            if (Instance == this)
            {
                Instance = null;
            }
            base.OnCleanUp();
        }
    }

    [SerializationConfig(KSerialization.MemberSerialization.OptIn)]
    public sealed class FlexDupeScheduleComponent : KMonoBehaviour, ISaveLoadable
    {
        public const int HistoryLength = 12;

        [KSerialization.Serialize]
        public bool hasEvaluated;

        [KSerialization.Serialize]
        public string currentGroupId = "Worktime";

        [KSerialization.Serialize]
        public string prevGroupId = "Worktime";

        [KSerialization.Serialize]
        public bool sleepLockActive;

        [KSerialization.Serialize]
        public int recreationLockRemaining;

        [KSerialization.Serialize]
        public int lastShowerCycle = -1;

        [KSerialization.Serialize]
        public string lastReason = "值班工作";

        [KSerialization.Serialize]
        public int lastEvaluatedCycle = -1;

        [KSerialization.Serialize]
        public int lastEvaluatedHour = -1;

        [KSerialization.Serialize]
        public List<string> recentGroupIds = new List<string>();

        [KSerialization.Serialize]
        public List<string> hourGroupIds = new List<string>();

        [KSerialization.Serialize]
        public List<int> hourCycles = new List<int>();

        [KSerialization.Serialize]
        public List<string> hourReasons = new List<string>();

        internal bool pendingDispatch;
        internal bool pendingChanged;

        public void EnsureHourSlots()
        {
            if (hourGroupIds == null)
            {
                hourGroupIds = new List<string>(24);
            }
            while (hourGroupIds.Count < 24)
            {
                hourGroupIds.Add(null);
            }

            if (hourCycles == null)
            {
                hourCycles = new List<int>(24);
            }
            while (hourCycles.Count < 24)
            {
                hourCycles.Add(-1);
            }

            if (hourReasons == null)
            {
                hourReasons = new List<string>(24);
            }
            while (hourReasons.Count < 24)
            {
                hourReasons.Add(null);
            }
        }

        public void RecordHour(int hour, int cycle, string groupId, string reason)
        {
            EnsureHourSlots();
            if (hour >= 0 && hour < 24)
            {
                hourGroupIds[hour] = groupId;
                hourCycles[hour] = cycle;
                hourReasons[hour] = reason;
            }
            RecordHistory(groupId);
        }

        public void RecordHistory(string groupId)
        {
            if (recentGroupIds == null)
            {
                recentGroupIds = new List<string>(HistoryLength);
            }

            recentGroupIds.Add(groupId);
            while (recentGroupIds.Count > HistoryLength)
            {
                recentGroupIds.RemoveAt(0);
            }
        }

        public void ResetRuntime()
        {
            pendingDispatch = false;
            pendingChanged = false;
        }
    }

    internal static class FlexScheduleManager
    {
        public const string GroupWorkId = "Worktime";
        public const string GroupRecId = "Recreation";
        public const string GroupSleepId = "Sleep";
        public const string GroupHygieneId = "Hygene";

        // Sleep debounce thresholds
        public const float SleepTriggerCritical = 0.20f;
        public const float SleepTriggerPreventive = 0.35f;
        public const float SleepWakeThreshold = 0.95f;
        public const float SleepSyncMoraleMaxStamina = 0.75f;
        public const float SleepSyncScheduleMaxStamina = 0.40f;

        // Calorie thresholds (kcal; ONI stores small calories = kcal * 1000)
        public const float CalorieEmergencyBreakSleep = 500f;
        public const float CalorieCritical = 1300f;
        public const float CaloriePreventive = 1800f;

        // Bladder thresholds (0..1)
        public const float BladderEmergencyBreakSleep = 0.98f;
        public const float BladderCriticalNormal = 0.80f;
        public const float BladderCriticalAccelerated = 0.60f;
        public const float BladderRateAccelFactor = 1.05f;

        // Stress thresholds (0..1) - never rest or stay in stress-rest below 60%
        public const float StressCritical = 0.60f;

        private sealed class DupeCandidate
        {
            public MinionIdentity Identity;
            public Schedulable Schedulable;
            public FlexDupeScheduleComponent Comp;
            public FlexRoleId Role;
            public float StaminaPct;
            public float CaloriesKcal;
            public float BladderPct;
            public bool BladderAccelerated;
            public float BladderThreshold;
            public float StressPct;
            public bool HasShowered;
            public bool IsEarlyBird;
            public bool IsNightOwl;
            public bool NeedsCompanionBuff;
            public bool Decided;
            public string NextGroupId;
            public string NextReason;
            public bool NextSleepLock;
            public int NextRecLock;
            public int NextShowerCycle;
            public float PreventiveUrgency;
            public bool WantsPreventiveSleep;
            public bool WantsPreventiveRec;
        }

        private static readonly HashSet<int> EnabledWorlds = new HashSet<int>();
        private static readonly HashSet<int> PreferScheduleWorlds = new HashSet<int>();
        private static readonly HashSet<Shower> ActiveShowers = new HashSet<Shower>();

        private static readonly Dictionary<string, List<ScheduleBlockType>> CachedAllowedTypes =
            new Dictionary<string, List<ScheduleBlockType>>();

        private static readonly Dictionary<string, ScheduleBlock> CachedVirtualBlocks =
            new Dictionary<string, ScheduleBlock>();

        internal static bool InHourTransition;
        internal static int Version;

        public static void RegisterShower(Shower shower)
        {
            if (shower != null)
            {
                ActiveShowers.Add(shower);
            }
        }

        public static void UnregisterShower(Shower shower)
        {
            if (shower != null)
            {
                ActiveShowers.Remove(shower);
            }
        }

        public static void SyncFromSave(List<int> savedEnabled, List<int> savedPreferSchedule)
        {
            EnabledWorlds.Clear();
            PreferScheduleWorlds.Clear();
            CachedAllowedTypes.Clear();
            CachedVirtualBlocks.Clear();
            InHourTransition = false;

            if (savedEnabled != null)
            {
                for (int i = 0; i < savedEnabled.Count; i++)
                {
                    EnabledWorlds.Add(savedEnabled[i]);
                }
            }

            if (savedPreferSchedule != null)
            {
                for (int i = 0; i < savedPreferSchedule.Count; i++)
                {
                    PreferScheduleWorlds.Add(savedPreferSchedule[i]);
                }
            }

            Version++;
        }

        private static void PersistToSave()
        {
            FlexScheduleSaveComponent save = FlexScheduleSaveComponent.Instance;
            if (save == null)
            {
                return;
            }

            if (save.enabledWorlds == null)
            {
                save.enabledWorlds = new List<int>();
            }
            save.enabledWorlds.Clear();
            foreach (int w in EnabledWorlds)
            {
                save.enabledWorlds.Add(w);
            }

            if (save.preferScheduleWorlds == null)
            {
                save.preferScheduleWorlds = new List<int>();
            }
            save.preferScheduleWorlds.Clear();
            foreach (int w in PreferScheduleWorlds)
            {
                save.preferScheduleWorlds.Add(w);
            }
        }

        public static void Reset()
        {
            EnabledWorlds.Clear();
            PreferScheduleWorlds.Clear();
            ActiveShowers.Clear();
            CachedAllowedTypes.Clear();
            CachedVirtualBlocks.Clear();
            InHourTransition = false;
            Version++;
        }

        public static bool HasAnyEnabledWorld()
        {
            return EnabledWorlds.Count > 0;
        }

        public static bool IsWorldEnabled(int worldId)
        {
            return EnabledWorlds.Contains(worldId);
        }

        public static FlexDoubleBedroomStrategy GetDoubleBedroomStrategy(int worldId)
        {
            return PreferScheduleWorlds.Contains(worldId)
                ? FlexDoubleBedroomStrategy.PreferSchedule
                : FlexDoubleBedroomStrategy.PreferMorale;
        }

        public static void SetDoubleBedroomStrategy(int worldId, FlexDoubleBedroomStrategy strategy)
        {
            if (strategy == FlexDoubleBedroomStrategy.PreferSchedule)
            {
                PreferScheduleWorlds.Add(worldId);
            }
            else
            {
                PreferScheduleWorlds.Remove(worldId);
            }

            PersistToSave();
            Version++;
            FlexScheduleUI.NotifyChanged();
        }

        public static void SetWorldEnabled(int worldId, bool enabled)
        {
            if (worldId == 255)
            {
                return;
            }

            if (enabled)
            {
                EnabledWorlds.Add(worldId);
                PersistToSave();
                int currentHour = ScheduleManager.GetCurrentHour();
                int currentCycle = GameClock.Instance != null ? GameClock.Instance.GetCycle() : 0;
                EvaluateWorld(worldId, currentHour, currentCycle, dispatchImmediately: true);
            }
            else
            {
                EnabledWorlds.Remove(worldId);
                PersistToSave();
                RestoreWorldToVanillaSchedules(worldId);
            }

            Version++;
            FlexScheduleUI.NotifyChanged();
        }

        public static bool IsStandardMinion(MinionIdentity mi)
        {
            if (mi == null || mi.gameObject == null)
            {
                return false;
            }

            if (mi.model == GameTags.Minions.Models.Bionic)
            {
                return false;
            }

            if (mi.TryGetComponent(out KPrefabID kpid) && kpid != null)
            {
                if (kpid.HasTag(GameTags.Dead) || kpid.HasTag(GameTags.Dying))
                {
                    return false;
                }
            }

            return true;
        }

        public static bool IsMinionManaged(Schedulable schedulable)
        {
            if (schedulable == null || EnabledWorlds.Count == 0)
            {
                return false;
            }

            MinionIdentity mi = schedulable.GetComponent<MinionIdentity>();
            if (!IsStandardMinion(mi))
            {
                return false;
            }

            return EnabledWorlds.Contains(mi.GetMyWorldId());
        }

        public static bool TryIsAllowed(Schedulable schedulable, ScheduleBlockType blockType, out bool allowed)
        {
            allowed = false;
            if (!IsMinionManaged(schedulable) || blockType == null)
            {
                return false;
            }

            FlexDupeScheduleComponent comp = schedulable.GetComponent<FlexDupeScheduleComponent>();
            if (comp == null || !comp.hasEvaluated)
            {
                return false;
            }

            List<ScheduleBlockType> types = GetAllowedTypesForGroup(comp.currentGroupId);
            if (types == null)
            {
                return false;
            }

            for (int i = 0; i < types.Count; i++)
            {
                if (types[i] != null && types[i].IdHash == blockType.IdHash)
                {
                    allowed = true;
                    break;
                }
            }

            return true;
        }

        public static bool TryGetCurrentScheduleBlock(Schedulable schedulable, out ScheduleBlock block)
        {
            block = null;
            if (!IsMinionManaged(schedulable))
            {
                return false;
            }

            FlexDupeScheduleComponent comp = schedulable.GetComponent<FlexDupeScheduleComponent>();
            if (comp == null || !comp.hasEvaluated)
            {
                return false;
            }

            string groupId = string.IsNullOrEmpty(comp.currentGroupId) ? GroupWorkId : comp.currentGroupId;
            if (!CachedVirtualBlocks.TryGetValue(groupId, out block) || block == null)
            {
                ScheduleGroup group = Db.Get()?.ScheduleGroups?.Get(groupId) ?? Db.Get()?.ScheduleGroups?.Worktime;
                if (group == null)
                {
                    return false;
                }

                block = new ScheduleBlock(group.Name, group.Id);
                CachedVirtualBlocks[groupId] = block;
            }

            return true;
        }

        public static bool TryGetPreviousGroupId(Schedulable schedulable, out string prevGroupId)
        {
            prevGroupId = null;
            if (!IsMinionManaged(schedulable))
            {
                return false;
            }

            FlexDupeScheduleComponent comp = schedulable.GetComponent<FlexDupeScheduleComponent>();
            if (comp == null || !comp.hasEvaluated)
            {
                return false;
            }

            prevGroupId = comp.prevGroupId;
            return !string.IsNullOrEmpty(prevGroupId);
        }

        public static List<ScheduleBlockType> GetAllowedTypesForGroup(string groupId)
        {
            if (string.IsNullOrEmpty(groupId) || Db.Get() == null || Db.Get().ScheduleGroups == null)
            {
                return null;
            }

            if (CachedAllowedTypes.TryGetValue(groupId, out List<ScheduleBlockType> cached))
            {
                return cached;
            }

            ScheduleGroup group = Db.Get().ScheduleGroups.Get(groupId);
            if (group == null)
            {
                group = Db.Get().ScheduleGroups.Worktime;
            }

            List<ScheduleBlockType> types = group != null ? group.allowedTypes : null;
            if (types != null)
            {
                CachedAllowedTypes[groupId] = types;
            }

            return types;
        }

        public static string GetRoleDisplayName(FlexRoleId role)
        {
            switch (role)
            {
                case FlexRoleId.Cook: return "烹饪";
                case FlexRoleId.Farming: return "耕种";
                case FlexRoleId.Ranching: return "养殖";
                case FlexRoleId.Operating: return "操作";
                case FlexRoleId.BuildDig: return "建挖";
                case FlexRoleId.Hauling: return "供应";
                case FlexRoleId.Research: return "研究";
                default: return "通用";
            }
        }

        public static FlexRoleId ClassifyPrimaryRole(MinionIdentity mi)
        {
            if (mi == null)
            {
                return FlexRoleId.General;
            }

            Attributes attrs = mi.gameObject.GetAttributes();
            MinionResume resume = mi.GetComponent<MinionResume>();
            if (attrs == null)
            {
                return FlexRoleId.General;
            }

            float GetAttr(string id)
            {
                AttributeInstance inst = attrs.Get(id);
                return inst != null ? inst.GetTotalValue() : 0f;
            }

            float GetApt(string skillGroupId)
            {
                if (resume == null || resume.AptitudeBySkillGroup == null)
                {
                    return 0f;
                }

                return resume.AptitudeBySkillGroup.TryGetValue(new HashedString(skillGroupId), out float val) && val > 0f ? 2f : 0f;
            }

            ChoreConsumer consumer = mi.GetComponent<ChoreConsumer>();
            int GetPrio(ChoreGroup grp)
            {
                if (grp == null)
                {
                    return 0;
                }
                if (consumer != null && !consumer.IsPermittedByTraits(grp))
                {
                    return 0;
                }
                return consumer != null ? consumer.GetPersonalPriority(grp) : 3;
            }

            Database.ChoreGroups cg = Db.Get().ChoreGroups;
            FlexRoleId bestRole = FlexRoleId.General;
            float bestScore = 0.01f;

            void ConsiderGroup(FlexRoleId role, ChoreGroup grp, float attrAndApt, float bias = 0f)
            {
                int prio = GetPrio(grp);
                if (prio <= 0)
                {
                    return;
                }

                float score = prio * 100f + attrAndApt + bias;
                if (score > bestScore)
                {
                    bestScore = score;
                    bestRole = role;
                }
            }

            ConsiderGroup(FlexRoleId.Cook, cg.Cook, GetAttr("Cooking") + GetApt("Cooking"), 1.5f);
            ConsiderGroup(FlexRoleId.Farming, cg.Farming, GetAttr("Botanist") + GetApt("Farming"), 1.0f);
            ConsiderGroup(FlexRoleId.Ranching, cg.Ranching, GetAttr("Ranching") + GetApt("Ranching"), 1.5f);
            ConsiderGroup(FlexRoleId.Operating, cg.MachineOperating, GetAttr("Machinery") + GetApt("Technicals"));
            ConsiderGroup(FlexRoleId.BuildDig, cg.Build, GetAttr("Construction") + GetApt("Building"));
            ConsiderGroup(FlexRoleId.BuildDig, cg.Dig, GetAttr("Digging") + GetApt("Mining"));
            ConsiderGroup(FlexRoleId.Hauling, cg.Hauling, GetAttr("Strength") + GetApt("Hauling"));
            ConsiderGroup(FlexRoleId.Hauling, cg.Basekeeping, GetAttr("Strength") + GetApt("Basekeeping"));
            ConsiderGroup(FlexRoleId.Research, cg.Research, GetAttr("Learning") + GetApt("Research"), -0.5f);

            return bestRole;
        }

        private static int CountUsableShowers(int worldId)
        {
            int count = 0;
            List<Shower> stale = null;
            foreach (Shower s in ActiveShowers)
            {
                if (s == null || s.gameObject == null)
                {
                    if (stale == null)
                    {
                        stale = new List<Shower>();
                    }
                    stale.Add(s);
                    continue;
                }

                if (s.GetMyWorldId() != worldId)
                {
                    continue;
                }

                Operational op = s.GetComponent<Operational>();
                if (op != null && op.IsFunctional)
                {
                    count++;
                }
            }

            if (stale != null)
            {
                for (int i = 0; i < stale.Count; i++)
                {
                    ActiveShowers.Remove(stale[i]);
                }
            }

            return count;
        }

        internal static Dictionary<MinionIdentity, MinionIdentity> GetDoubleBedroomPairsSnapshot(int worldId)
        {
            return BuildDoubleBedroomPairs(worldId);
        }

        private static Dictionary<MinionIdentity, MinionIdentity> BuildDoubleBedroomPairs(int worldId)
        {
            Dictionary<MinionIdentity, MinionIdentity> pairs = new Dictionary<MinionIdentity, MinionIdentity>();
            if (Components.NormalBeds == null)
            {
                return pairs;
            }

            List<Sleepable> beds = Components.NormalBeds.GetItems(worldId);
            if (beds == null || beds.Count < 2)
            {
                return pairs;
            }

            Dictionary<Room, List<MinionIdentity>> ownersByRoom = new Dictionary<Room, List<MinionIdentity>>();
            for (int i = 0; i < beds.Count; i++)
            {
                Sleepable s = beds[i];
                if (s == null || s.gameObject == null)
                {
                    continue;
                }

                KPrefabID kpid = s.GetComponent<KPrefabID>();
                if (kpid == null || !kpid.HasTag(RoomConstraints.ConstraintTags.LuxuryBedType))
                {
                    continue;
                }

                Room room = DoubleBedroom.GetRoomOfObject(s.gameObject);
                if (!DoubleBedroom.IsDoubleBedroom(room))
                {
                    continue;
                }

                Assignable assignable = s.assignable;
                if (assignable == null || assignable.assignee == null)
                {
                    continue;
                }

                MinionIdentity owner = ResolveAssigneeMinion(assignable.assignee);
                if (!IsStandardMinion(owner) || owner.GetMyWorldId() != worldId)
                {
                    continue;
                }

                if (!ownersByRoom.TryGetValue(room, out List<MinionIdentity> list))
                {
                    list = new List<MinionIdentity>(2);
                    ownersByRoom[room] = list;
                }

                if (!list.Contains(owner))
                {
                    list.Add(owner);
                }
            }

            foreach (KeyValuePair<Room, List<MinionIdentity>> kv in ownersByRoom)
            {
                List<MinionIdentity> list = kv.Value;
                if (list.Count != 2)
                {
                    continue;
                }

                MinionIdentity a = list[0];
                MinionIdentity b = list[1];
                if (!DoubleBedroom.AreGendersCompatible(a, b))
                {
                    continue;
                }

                if (DoubleBedroom.HasActiveBuffFromOther(a, b) || DoubleBedroom.HasActiveBuffFromOther(b, a))
                {
                    continue;
                }

                pairs[a] = b;
                pairs[b] = a;
            }

            return pairs;
        }

        private static MinionIdentity ResolveAssigneeMinion(IAssignableIdentity assignee)
        {
            if (assignee == null)
            {
                return null;
            }

            if (assignee is MinionIdentity directMi)
            {
                return directMi;
            }

            if (assignee is MinionAssignablesProxy proxy)
            {
                GameObject targetGo = proxy.GetTargetGameObject();
                return targetGo != null ? targetGo.GetComponent<MinionIdentity>() : null;
            }

            Ownables sole = assignee.GetSoleOwner();
            if (sole != null)
            {
                if (sole.TryGetComponent(out MinionAssignablesProxy soleProxy))
                {
                    GameObject targetGo = soleProxy.GetTargetGameObject();
                    return targetGo != null ? targetGo.GetComponent<MinionIdentity>() : null;
                }

                return sole.GetComponent<MinionIdentity>();
            }

            return null;
        }

        private static bool NeedsCompanionBuffRefresh(MinionIdentity mi)
        {
            Effects effects = mi.GetComponent<Effects>();
            if (effects == null)
            {
                return false;
            }

            EffectInstance inst = effects.Get(DoubleBedroom.CompanionEffectId);
            return inst == null || inst.GetTimeRemaining() < 300f;
        }

        public static void EvaluateAllEnabledWorldsForNewHour(int currentHour)
        {
            if (EnabledWorlds.Count == 0 || ClusterManager.Instance == null)
            {
                return;
            }

            int currentCycle = GameClock.Instance != null ? GameClock.Instance.GetCycle() : 0;
            List<int> worldIds = new List<int>(EnabledWorlds);
            for (int i = 0; i < worldIds.Count; i++)
            {
                int worldId = worldIds[i];
                if (ClusterManager.Instance.GetWorld(worldId) == null)
                {
                    continue;
                }

                EvaluateWorld(worldId, currentHour, currentCycle, dispatchImmediately: false);
            }

            Version++;
        }

        public static void EvaluateWorld(int worldId, int currentHour, int currentCycle, bool dispatchImmediately)
        {
            if (Components.LiveMinionIdentities == null || Db.Get() == null)
            {
                return;
            }

            List<MinionIdentity> minions = Components.LiveMinionIdentities.Items;
            List<DupeCandidate> candidates = new List<DupeCandidate>(minions.Count);
            Dictionary<MinionIdentity, DupeCandidate> byIdentity = new Dictionary<MinionIdentity, DupeCandidate>();

            for (int i = 0; i < minions.Count; i++)
            {
                MinionIdentity mi = minions[i];
                if (!IsStandardMinion(mi) || mi.GetMyWorldId() != worldId)
                {
                    continue;
                }

                Schedulable schedulable = mi.GetComponent<Schedulable>();
                if (schedulable == null)
                {
                    continue;
                }

                FlexDupeScheduleComponent comp = mi.gameObject.AddOrGet<FlexDupeScheduleComponent>();
                AmountInstance stamina = Db.Get().Amounts.Stamina.Lookup(mi.gameObject);
                AmountInstance calories = Db.Get().Amounts.Calories.Lookup(mi.gameObject);
                AmountInstance bladder = Db.Get().Amounts.Bladder.Lookup(mi.gameObject);
                AmountInstance stress = Db.Get().Amounts.Stress.Lookup(mi.gameObject);
                Effects effects = mi.GetComponent<Effects>();
                Traits traits = mi.GetComponent<Traits>();

                float staminaPct = stamina != null && stamina.GetMax() > 0f ? stamina.value / stamina.GetMax() : 1f;
                float caloriesKcal = calories != null ? calories.value / 1000f : 4000f;
                float bladderPct = bladder != null && bladder.GetMax() > 0f ? bladder.value / bladder.GetMax() : 0f;
                float baseBladderRate = TUNING.DUPLICANTSTATS.STANDARD.BaseStats.BLADDER_INCREASE_PER_SECOND;
                float bladderDelta = bladder != null ? bladder.GetDelta() : baseBladderRate;
                bool bladderAccelerated = bladderDelta > baseBladderRate * BladderRateAccelFactor;
                float bladderThreshold = bladderAccelerated ? BladderCriticalAccelerated : BladderCriticalNormal;
                float stressPct = stress != null && stress.GetMax() > 0f ? stress.value / stress.GetMax() : 0f;

                DupeCandidate cand = new DupeCandidate
                {
                    Identity = mi,
                    Schedulable = schedulable,
                    Comp = comp,
                    Role = ClassifyPrimaryRole(mi),
                    StaminaPct = staminaPct,
                    CaloriesKcal = caloriesKcal,
                    BladderPct = bladderPct,
                    BladderAccelerated = bladderAccelerated,
                    BladderThreshold = bladderThreshold,
                    StressPct = stressPct,
                    HasShowered = effects != null && effects.HasEffect(Shower.SHOWER_EFFECT),
                    IsEarlyBird = traits != null && traits.HasTrait("EarlyBird"),
                    IsNightOwl = traits != null && traits.HasTrait("NightOwl"),
                    NeedsCompanionBuff = NeedsCompanionBuffRefresh(mi),
                    NextGroupId = GroupWorkId,
                    NextReason = "值班工作",
                    NextSleepLock = comp.sleepLockActive,
                    NextRecLock = comp.recreationLockRemaining,
                    NextShowerCycle = comp.lastShowerCycle
                };

                candidates.Add(cand);
                byIdentity[mi] = cand;
            }

            if (candidates.Count == 0)
            {
                return;
            }

            int showerCount = CountUsableShowers(worldId);
            int showersAssignedThisHour = 0;
            FlexDoubleBedroomStrategy strategy = GetDoubleBedroomStrategy(worldId);
            Dictionary<MinionIdentity, MinionIdentity> pairs = BuildDoubleBedroomPairs(worldId);

            // Step 1: Hard debounce locks & Step 2: Critical physiological red lines
            for (int i = 0; i < candidates.Count; i++)
            {
                DupeCandidate c = candidates[i];
                FlexDupeScheduleComponent comp = c.Comp;
                bool wasSleeping = comp.hasEvaluated && comp.currentGroupId == GroupSleepId;

                // Emergency override even while locked in sleep
                if (wasSleeping || comp.sleepLockActive)
                {
                    if (c.CaloriesKcal < CalorieEmergencyBreakSleep)
                    {
                        Assign(c, GroupRecId, "濒死进食", sleepLock: false, recLock: 1);
                        continue;
                    }
                    if (c.BladderPct >= BladderEmergencyBreakSleep)
                    {
                        Assign(c, GroupRecId, "极限如厕", sleepLock: false, recLock: 0);
                        continue;
                    }

                    if (c.StaminaPct < SleepWakeThreshold)
                    {
                        int pct = Mathf.RoundToInt(c.StaminaPct * 100f);
                        Assign(c, GroupSleepId, $"补觉({pct}%→95%)", sleepLock: true, recLock: 0);
                        continue;
                    }

                    // Recovered >= 95%, clear sleep lock
                    c.NextSleepLock = false;
                }

                // Emergency sleep interrupts even recreation lock
                if (c.StaminaPct < 0.15f)
                {
                    int pct = Mathf.RoundToInt(c.StaminaPct * 100f);
                    Assign(c, GroupSleepId, $"体力告警({pct}%)", sleepLock: true, recLock: 0);
                    continue;
                }

                // Consecutive recreation lock (exit early once fed, relieved, and stress < 60%)
                if (comp.recreationLockRemaining > 0)
                {
                    bool stillNeedsRec = c.StressPct >= StressCritical
                        || c.CaloriesKcal < 2200f
                        || c.BladderPct >= 0.40f;
                    if (stillNeedsRec)
                    {
                        Assign(c, GroupRecId, c.StressPct >= StressCritical ? "减压休整" : "连续休整", sleepLock: false, recLock: comp.recreationLockRemaining - 1);
                        continue;
                    }

                    c.NextRecLock = 0;
                }

                // Critical red lines (ignore shift quota)
                if (c.StaminaPct < SleepTriggerCritical)
                {
                    int pct = Mathf.RoundToInt(c.StaminaPct * 100f);
                    Assign(c, GroupSleepId, $"体力告警({pct}%)", sleepLock: true, recLock: 0);
                    continue;
                }

                if (c.CaloriesKcal < CalorieCritical)
                {
                    Assign(c, GroupRecId, "防饿进食", sleepLock: false, recLock: 1);
                    continue;
                }

                if (c.BladderPct >= c.BladderThreshold)
                {
                    Assign(c, GroupRecId, c.BladderAccelerated ? "疾急如厕" : "内急如厕", sleepLock: false, recLock: 0);
                    continue;
                }

                if (c.StressPct >= StressCritical)
                {
                    Assign(c, GroupRecId, "减压休整", sleepLock: false, recLock: 2);
                    continue;
                }
            }

            // Step 3: Daily shower guarantee (staggered by available shower count)
            if (showerCount > 0)
            {
                List<DupeCandidate> showerCandidates = new List<DupeCandidate>();
                for (int i = 0; i < candidates.Count; i++)
                {
                    DupeCandidate c = candidates[i];
                    if (c.Decided || c.NextShowerCycle >= currentCycle)
                    {
                        continue;
                    }

                    bool justWoke = c.Comp.hasEvaluated && c.Comp.currentGroupId == GroupSleepId;
                    bool inDowntime = c.Comp.hasEvaluated && c.Comp.currentGroupId == GroupRecId;
                    bool lateFallback = currentHour >= 18;
                    if (justWoke || inDowntime || lateFallback || !c.HasShowered)
                    {
                        showerCandidates.Add(c);
                    }
                }

                showerCandidates.Sort((a, b) =>
                {
                    int pa = (!a.HasShowered ? 2 : 0) + (a.Comp.currentGroupId == GroupSleepId ? 1 : 0);
                    int pb = (!b.HasShowered ? 2 : 0) + (b.Comp.currentGroupId == GroupSleepId ? 1 : 0);
                    return pb.CompareTo(pa);
                });

                for (int i = 0; i < showerCandidates.Count && showersAssignedThisHour < showerCount; i++)
                {
                    DupeCandidate c = showerCandidates[i];
                    c.NextShowerCycle = currentCycle;
                    Assign(c, GroupHygieneId, "淋浴错峰", sleepLock: false, recLock: 0);
                    showersAssignedThisHour++;
                }
            }

            // Helper counts per role for staggering
            Dictionary<FlexRoleId, int> roleTotals = new Dictionary<FlexRoleId, int>();
            Dictionary<FlexRoleId, int> roleWorking = new Dictionary<FlexRoleId, int>();
            void CountRoles()
            {
                roleTotals.Clear();
                roleWorking.Clear();
                for (int i = 0; i < candidates.Count; i++)
                {
                    DupeCandidate c = candidates[i];
                    roleTotals.TryGetValue(c.Role, out int t);
                    roleTotals[c.Role] = t + 1;
                    if (!c.Decided || c.NextGroupId == GroupWorkId)
                    {
                        roleWorking.TryGetValue(c.Role, out int w);
                        roleWorking[c.Role] = w + 1;
                    }
                }
            }

            CountRoles();

            // Step 4: Double bedroom roommate sleep sync
            for (int i = 0; i < candidates.Count; i++)
            {
                DupeCandidate c = candidates[i];
                if (c.Decided || !pairs.TryGetValue(c.Identity, out MinionIdentity partnerId))
                {
                    continue;
                }

                if (!byIdentity.TryGetValue(partnerId, out DupeCandidate partner))
                {
                    continue;
                }

                bool partnerSleeping = partner.Decided && partner.NextGroupId == GroupSleepId;
                if (!partnerSleeping)
                {
                    continue;
                }

                bool eitherNeedsBuff = c.NeedsCompanionBuff || partner.NeedsCompanionBuff;
                if (strategy == FlexDoubleBedroomStrategy.PreferMorale)
                {
                    if (eitherNeedsBuff && c.StaminaPct < SleepSyncMoraleMaxStamina)
                    {
                        Assign(c, GroupSleepId, "室友同眠", sleepLock: c.StaminaPct < 0.50f, recLock: 0);
                        CountRoles();
                    }
                }
                else
                {
                    // PreferSchedule: only sync if stamina <= 40% AND role won't be vacated
                    bool canLeaveRole = roleTotals.TryGetValue(c.Role, out int total) && total >= 2
                        && roleWorking.TryGetValue(c.Role, out int working) && working >= 2;
                    if (c.StaminaPct < SleepSyncScheduleMaxStamina && (canLeaveRole || total <= 1))
                    {
                        Assign(c, GroupSleepId, "室友同眠", sleepLock: true, recLock: 0);
                        CountRoles();
                    }
                }
            }

            // Step 5: Preventive needs with role staggering
            List<DupeCandidate> preventive = new List<DupeCandidate>();
            for (int i = 0; i < candidates.Count; i++)
            {
                DupeCandidate c = candidates[i];
                if (c.Decided)
                {
                    continue;
                }

                float sleepThreshold = SleepTriggerPreventive;
                if (c.IsEarlyBird && currentHour >= 20)
                {
                    sleepThreshold += 0.08f;
                }
                else if (c.IsNightOwl && (currentHour >= 21 || currentHour < 6))
                {
                    sleepThreshold -= 0.05f;
                }

                float sleepUrgency = c.StaminaPct < sleepThreshold ? (sleepThreshold - c.StaminaPct) * 3f : 0f;
                float calUrgency = c.CaloriesKcal < CaloriePreventive ? (CaloriePreventive - c.CaloriesKcal) / 500f : 0f;
                float recUrgency = calUrgency;

                if (sleepUrgency > 0f || recUrgency > 0f)
                {
                    c.WantsPreventiveSleep = sleepUrgency >= recUrgency && sleepUrgency > 0f;
                    c.WantsPreventiveRec = !c.WantsPreventiveSleep && recUrgency > 0f;
                    c.PreventiveUrgency = Mathf.Max(sleepUrgency, recUrgency);
                    preventive.Add(c);
                }
            }

            preventive.Sort((a, b) => b.PreventiveUrgency.CompareTo(a.PreventiveUrgency));
            for (int i = 0; i < preventive.Count; i++)
            {
                DupeCandidate c = preventive[i];
                roleTotals.TryGetValue(c.Role, out int total);
                roleWorking.TryGetValue(c.Role, out int working);

                if (total >= 2 && working <= 1)
                {
                    Assign(c, GroupWorkId, "倒班值守", sleepLock: false, recLock: 0);
                    continue;
                }

                if (c.WantsPreventiveSleep)
                {
                    int pct = Mathf.RoundToInt(c.StaminaPct * 100f);
                    Assign(c, GroupSleepId, $"预防补觉({pct}%)", sleepLock: true, recLock: 0);
                }
                else
                {
                    string reason = c.CaloriesKcal < CaloriePreventive ? "预防进食" : "例行如厕";
                    int recLock = c.CaloriesKcal < CaloriePreventive ? 1 : 0;
                    Assign(c, GroupRecId, reason, sleepLock: false, recLock: recLock);
                }

                CountRoles();
            }

            // Step 6: Default to Worktime
            for (int i = 0; i < candidates.Count; i++)
            {
                DupeCandidate c = candidates[i];
                if (!c.Decided)
                {
                    Assign(c, GroupWorkId, "值班工作", sleepLock: false, recLock: 0);
                }
            }

            // Commit to components
            for (int i = 0; i < candidates.Count; i++)
            {
                DupeCandidate c = candidates[i];
                FlexDupeScheduleComponent comp = c.Comp;
                string oldGroup = comp.currentGroupId;
                bool changed = !comp.hasEvaluated || oldGroup != c.NextGroupId;

                comp.prevGroupId = comp.hasEvaluated ? comp.currentGroupId : c.NextGroupId;
                comp.currentGroupId = c.NextGroupId;
                comp.sleepLockActive = c.NextSleepLock;
                comp.recreationLockRemaining = c.NextRecLock;
                comp.lastShowerCycle = c.NextShowerCycle;
                comp.lastReason = c.NextReason;
                comp.lastEvaluatedCycle = currentCycle;
                comp.lastEvaluatedHour = currentHour;
                comp.hasEvaluated = true;
                comp.RecordHour(currentHour, currentCycle, c.NextGroupId, c.NextReason);

                if (dispatchImmediately)
                {
                    Schedule vanillaSched = ScheduleManager.Instance != null ? ScheduleManager.Instance.GetSchedule(c.Schedulable) : null;
                    if (vanillaSched != null)
                    {
                        if (changed)
                        {
                            c.Schedulable.OnScheduleBlocksChanged(vanillaSched);
                        }
                        c.Schedulable.OnScheduleBlocksTick(vanillaSched);
                    }
                    comp.pendingDispatch = false;
                    comp.pendingChanged = false;
                }
                else
                {
                    comp.pendingDispatch = true;
                    comp.pendingChanged = changed;
                }
            }
        }

        private static void Assign(DupeCandidate c, string groupId, string reason, bool sleepLock, int recLock)
        {
            c.Decided = true;
            c.NextGroupId = groupId;
            c.NextReason = reason;
            c.NextSleepLock = sleepLock;
            c.NextRecLock = recLock;
        }

        public static void DispatchPendingHourEvents()
        {
            if (Components.LiveMinionIdentities == null || ScheduleManager.Instance == null)
            {
                return;
            }

            List<MinionIdentity> minions = Components.LiveMinionIdentities.Items;
            for (int i = 0; i < minions.Count; i++)
            {
                MinionIdentity mi = minions[i];
                if (mi == null || !mi.TryGetComponent(out FlexDupeScheduleComponent comp) || comp == null || !comp.pendingDispatch)
                {
                    continue;
                }

                bool changed = comp.pendingChanged;
                comp.pendingDispatch = false;
                comp.pendingChanged = false;

                if (!IsStandardMinion(mi) || !EnabledWorlds.Contains(mi.GetMyWorldId()))
                {
                    continue;
                }

                Schedulable schedulable = mi.GetComponent<Schedulable>();
                if (schedulable == null)
                {
                    continue;
                }

                Schedule vanillaSched = ScheduleManager.Instance.GetSchedule(schedulable);
                if (vanillaSched == null)
                {
                    continue;
                }

                if (changed)
                {
                    schedulable.OnScheduleBlocksChanged(vanillaSched);
                }

                schedulable.OnScheduleBlocksTick(vanillaSched);
            }

            FlexScheduleUI.NotifyChanged();
        }

        private static void RestoreWorldToVanillaSchedules(int worldId)
        {
            if (Components.LiveMinionIdentities == null || ScheduleManager.Instance == null)
            {
                return;
            }

            List<MinionIdentity> minions = Components.LiveMinionIdentities.Items;
            for (int i = 0; i < minions.Count; i++)
            {
                MinionIdentity mi = minions[i];
                if (mi == null || mi.GetMyWorldId() != worldId)
                {
                    continue;
                }

                if (mi.TryGetComponent(out FlexDupeScheduleComponent comp) && comp != null)
                {
                    comp.sleepLockActive = false;
                    comp.recreationLockRemaining = 0;
                    comp.pendingDispatch = false;
                    comp.pendingChanged = false;
                }

                Schedulable schedulable = mi.GetComponent<Schedulable>();
                if (schedulable == null)
                {
                    continue;
                }

                Schedule vanillaSched = ScheduleManager.Instance.GetSchedule(schedulable);
                if (vanillaSched != null)
                {
                    schedulable.OnScheduleBlocksChanged(vanillaSched);
                }
            }
        }
    }

    [HarmonyPatch(typeof(SaveGame), "OnPrefabInit")]
    public static class SaveGame_OnPrefabInit_FlexSchedule_Patch
    {
        public static void Postfix(SaveGame __instance)
        {
            if (__instance != null)
            {
                __instance.gameObject.AddOrGet<FlexScheduleSaveComponent>();
            }
        }
    }

    [HarmonyPatch(typeof(MinionConfig), nameof(MinionConfig.CreatePrefab))]
    public static class MinionConfig_CreatePrefab_FlexSchedule_Patch
    {
        public static void Postfix(GameObject __result)
        {
            if (__result != null)
            {
                __result.AddOrGet<FlexDupeScheduleComponent>();
            }
        }
    }

    [HarmonyPatch(typeof(Shower), "OnSpawn")]
    public static class Shower_OnSpawn_FlexSchedule_Patch
    {
        public static void Postfix(Shower __instance)
        {
            FlexScheduleManager.RegisterShower(__instance);
        }
    }

    [HarmonyPatch(typeof(ScheduleManager), nameof(ScheduleManager.IsAllowed))]
    public static class ScheduleManager_IsAllowed_FlexSchedule_Patch
    {
        public static bool Prefix(Schedulable schedulable, ScheduleBlockType schedule_block_type, ref bool __result)
        {
            if (FlexScheduleManager.TryIsAllowed(schedulable, schedule_block_type, out bool allowed))
            {
                __result = allowed;
                return false;
            }

            return true;
        }
    }

    [HarmonyPatch(typeof(ScheduleManager), nameof(ScheduleManager.Sim33ms))]
    public static class ScheduleManager_Sim33ms_FlexSchedule_Patch
    {
        private static readonly AccessTools.FieldRef<ScheduleManager, int> LastHourRef =
            AccessTools.FieldRefAccess<ScheduleManager, int>("lastHour");

        public static void Prefix(ScheduleManager __instance)
        {
            if (__instance == null || !FlexScheduleManager.HasAnyEnabledWorld())
            {
                return;
            }

            int currentHour = ScheduleManager.GetCurrentHour();
            if (currentHour != LastHourRef(__instance))
            {
                FlexScheduleManager.InHourTransition = true;
                FlexScheduleManager.EvaluateAllEnabledWorldsForNewHour(currentHour);
            }
        }

        public static void Postfix()
        {
            if (FlexScheduleManager.InHourTransition)
            {
                FlexScheduleManager.InHourTransition = false;
                FlexScheduleManager.DispatchPendingHourEvents();
            }
        }
    }

    [HarmonyPatch(typeof(Schedule), nameof(Schedule.Tick))]
    public static class Schedule_Tick_FlexSchedule_Patch
    {
        private static readonly AccessTools.FieldRef<Schedule, int> ProgressTimetableIdxRef =
            AccessTools.FieldRefAccess<Schedule, int>("progressTimetableIdx");

        public static bool Prefix(Schedule __instance)
        {
            if (__instance == null || !FlexScheduleManager.HasAnyEnabledWorld())
            {
                return true;
            }

            List<Ref<Schedulable>> assigned = __instance.GetAssigned();
            bool hasManaged = false;
            bool hasUnmanaged = false;
            for (int i = 0; i < assigned.Count; i++)
            {
                Schedulable s = assigned[i].Get();
                if (s == null)
                {
                    continue;
                }

                if (FlexScheduleManager.IsMinionManaged(s))
                {
                    hasManaged = true;
                }
                else
                {
                    hasUnmanaged = true;
                }
            }

            if (!hasManaged)
            {
                return true;
            }

            // Mirror vanilla timetable rotation so turning Flex Schedule off restores accurate progress
            ScheduleBlock currentBlock = __instance.GetCurrentScheduleBlock();
            ScheduleBlock prevBlock = __instance.GetBlock(__instance.GetPreviousBlockIdx());
            if (__instance.GetCurrentBlockIdx() % 24 == 0)
            {
                int count = __instance.GetBlocks().Count;
                int nextIdx = ProgressTimetableIdxRef(__instance) + 1;
                if (count > 0 && nextIdx >= count / 24)
                {
                    nextIdx = 0;
                }
                ProgressTimetableIdxRef(__instance) = nextIdx;
                if (ScheduleScreen.Instance != null)
                {
                    ScheduleScreen.Instance.OnChangeCurrentTimetable();
                }
            }

            // Only notify and alarm for unmanaged dupes (e.g. Bionics or dupes on unmanaged worlds)
            if (hasUnmanaged)
            {
                bool typesChanged = !Schedule.AreScheduleTypesIdentical(currentBlock.allowed_types, prevBlock.allowed_types);
                if (typesChanged)
                {
                    ScheduleGroup curGroup = Db.Get().ScheduleGroups.FindGroupForScheduleTypes(currentBlock.allowed_types);
                    ScheduleGroup prevGroup = Db.Get().ScheduleGroups.FindGroupForScheduleTypes(prevBlock.allowed_types);
                    if (__instance.alarmActivated && curGroup != null && prevGroup != null && prevGroup.alarm != curGroup.alarm)
                    {
                        ScheduleManager.Instance.PlayScheduleAlarm(__instance, currentBlock, curGroup.alarm);
                    }

                    for (int i = 0; i < assigned.Count; i++)
                    {
                        Schedulable s = assigned[i].Get();
                        if (s != null && !FlexScheduleManager.IsMinionManaged(s))
                        {
                            s.OnScheduleBlocksChanged(__instance);
                        }
                    }
                }

                for (int i = 0; i < assigned.Count; i++)
                {
                    Schedulable s = assigned[i].Get();
                    if (s != null && !FlexScheduleManager.IsMinionManaged(s))
                    {
                        s.OnScheduleBlocksTick(__instance);
                    }
                }
            }

            return false;
        }
    }

    [HarmonyPatch(typeof(RecreationTimeMonitor.Instance), nameof(RecreationTimeMonitor.Instance.OnScheduleBlocksTick))]
    public static class RecreationTimeMonitor_OnScheduleBlocksTick_FlexSchedule_Patch
    {
        private static readonly AccessTools.FieldRef<RecreationTimeMonitor.Instance, Schedulable> SchedulableRef =
            AccessTools.FieldRefAccess<RecreationTimeMonitor.Instance, Schedulable>("schedulable");

        public static bool Prefix(RecreationTimeMonitor.Instance __instance)
        {
            if (__instance == null || !FlexScheduleManager.HasAnyEnabledWorld())
            {
                return true;
            }

            Schedulable schedulable = SchedulableRef(__instance);
            if (!FlexScheduleManager.TryGetPreviousGroupId(schedulable, out string prevGroupId))
            {
                return true;
            }

            if (prevGroupId == Db.Get().ScheduleGroups.Recreation.Id)
            {
                __instance.moraleAddedTimes.Add(GameClock.Instance.GetTime());
            }

            return false;
        }
    }

    [HarmonyPatch(typeof(ChoreConsumerState), nameof(ChoreConsumerState.Refresh))]
    public static class ChoreConsumerState_Refresh_FlexSchedule_Patch
    {
        public static void Postfix(ChoreConsumerState __instance)
        {
            if (__instance != null && FlexScheduleManager.TryGetCurrentScheduleBlock(__instance.schedulable, out ScheduleBlock block))
            {
                __instance.scheduleBlock = block;
            }
        }
    }

    [HarmonyPatch(typeof(ChoreConsumerState), MethodType.Constructor, new[] { typeof(ChoreConsumer) })]
    public static class ChoreConsumerState_Ctor_FlexSchedule_Patch
    {
        public static void Postfix(ChoreConsumerState __instance)
        {
            if (__instance != null && FlexScheduleManager.TryGetCurrentScheduleBlock(__instance.schedulable, out ScheduleBlock block))
            {
                __instance.scheduleBlock = block;
            }
        }
    }
}
