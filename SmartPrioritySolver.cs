using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Database;
using HarmonyLib;
using Klei.AI;
using UnityEngine;

namespace OniUtils
{
    public struct WorldFacilityStats
    {
        public int WorldId;
        public int MinionCount;
        public int EffectiveFarmPlotCount;
        public bool HasFarmStation;
        public int CreaturePenCount;
        public int RanchStationCount;
        public bool HasRanchDemand;
        public int PowerPlantCount;
        public int CookStationCount;
        public int ActiveCookStationCount;
        public int ResearchStationCount;
        public int IndustryMachineCount;
        public int ActiveIndustryMachineCount;
    }

    public struct ChoreGroupDemand
    {
        public int ExecutableCount;
        public int UnclaimedCount;
        public int ActiveCount;
        public float UrgencyScore;
        public int MaxUnclaimedPriority;
        public bool HasTopPriority;
    }

    public sealed class RoleShortageCandidate
    {
        public string RoleId;
        public string RoleName;
        public string SuggestedArchetypeId;
        public bool IsHardGap;
        public string Reason;
    }

    public sealed class SmartPriorityWorldReport
    {
        public int WorldId;
        public bool IsDynamic;
        public int MinionCount;
        public int ChangedCells;
        public int ShieldedCells;
        public int EffectiveFarmPlots;
        public int PowerPlants;
        public int RanchStations;
        public int CookQuota;
        public int FarmQuota;
        public int RanchQuota;
        public int EngineerQuota;
        public int LifeSupportQuota;
        public readonly Dictionary<HashedString, ChoreGroupDemand> Demands = new Dictionary<HashedString, ChoreGroupDemand>();
        public readonly List<RoleShortageCandidate> ShortageCandidates = new List<RoleShortageCandidate>();
        public string SummaryLine = string.Empty;
        public float UpdatedAtSimTime;
    }

    /// <summary>
    /// Per-asteroid smart priority planner and dynamic takeover scheduler.
    ///
    /// Task Taxonomy:
    ///   - MedicalAid: excluded from optimization, always kept at default (3).
    ///   - Category 3 (low-frequency / one-shot, polarized 5 or 0): Research, Art, Rocketry.
    ///   - Category 2 (daily operations): LifeSupport, Cook, MachineOperating, Farming, Ranching.
    ///   - Category 1 (player command): Combat, Toggle, Basekeeping, Build, Dig, Hauling.
    ///   - Category 1B (fallback): Storage (2 normally, 3 for dedicated haulers / idle fallback).
    /// </summary>
    internal static class SmartPrioritySolver
    {
        private sealed class DupeEntry
        {
            public MinionIdentity Identity;
            public int InstanceId;
            public ChoreConsumer Consumer;
            public MinionResume Resume;
            public Klei.AI.Attributes Attributes;
            public Effects Effects;
            public readonly Dictionary<HashedString, float> Scores = new Dictionary<HashedString, float>();
            public readonly Dictionary<HashedString, float> RelScores = new Dictionary<HashedString, float>();
            public readonly Dictionary<HashedString, bool> Disabled = new Dictionary<HashedString, bool>();
            public readonly Dictionary<HashedString, bool> Qualified = new Dictionary<HashedString, bool>();
            public readonly Dictionary<HashedString, int> TargetPriorities = new Dictionary<HashedString, int>();
            public readonly HashSet<HashedString> AssignedCat1Groups = new HashSet<HashedString>();
            public int Cat3AssignedCount;
            public int Cat2PrimaryCount;
            public int Cat1HighAssigned;
            public bool HasFlagshipCat1;
            public bool HasActiveCat2Duty;
            public bool HasLifeSupportDuty;
            public bool IsHaulerFocus;
            public float CookingAttr;
            public float BotanistAttr;
            public float MachineryAttr;
            public float LearningAttr;
            public float SpaceNavAttr;
            public bool HasCookPerk;
            public bool HasFarmPerk;
            public bool HasRanchPerk;
            public bool HasPowerTinkerPerk;
            public bool HasAdvResearchPerk;
            public bool HasRealRocketrySpec;
            public string AttrSummary = string.Empty;
            public string PerkSummary = string.Empty;
            public string ActiveChoreSummary = string.Empty;
            public readonly Dictionary<HashedString, int> PrevPriorities = new Dictionary<HashedString, int>();
            public readonly List<string> DecisionNotes = new List<string>();
        }

        private static readonly AccessTools.FieldRef<Effects, List<EffectInstance>> EffectsListRef =
            CreateEffectsListRef();

        private static readonly FieldInfo ClearableManagerField =
            AccessTools.Field(typeof(GlobalChoreProvider), "clearableManager");

        private static bool clearableReflectionInitialized;
        private static FieldInfo markedClearablesField;
        private static MethodInfo getDataListMethod;
        private static FieldInfo mcPickupableField;
        private static FieldInfo mcPrioritizableField;
        private static FieldInfo mcClearableField;

        private static readonly HashSet<string> RanchBuildingIds = new HashSet<string>(StringComparer.Ordinal)
        {
            "RanchStation",
            "ShearingStation",
            "MilkingStation"
        };

        private static readonly HashSet<string> CookBuildingIds = new HashSet<string>(StringComparer.Ordinal)
        {
            "CookingStation",
            "GourmetCookingStation",
            "MicrobeMusher",
            "Deepfryer",
            "SpiceGrinder"
        };

        private static readonly HashSet<string> ResearchBuildingIds = new HashSet<string>(StringComparer.Ordinal)
        {
            "ResearchCenter",
            "AdvancedResearchCenter",
            "CosmicResearchCenter",
            "NuclearResearchCenter",
            "OrbitalResearchCenter",
            "DLC1CosmicResearchCenter",
            "ClusterTelescope",
            "ClusterTelescopeEnclosed",
            "GeoTuner",
            "ArtifactAnalysisStation"
        };

        private static readonly HashSet<string> IndustryBuildingIds = new HashSet<string>(StringComparer.Ordinal)
        {
            "MetalRefinery",
            "RockCrusher",
            "GlassForge",
            "Polymerizer",
            "OilRefinery",
            "OxyliteRefinery",
            "Kiln",
            "ClothingFabricator",
            "SuitFabricator",
            "PowerControlStation",
            "ManualGenerator"
        };

        // Per-world incumbency cache for dynamic takeover hysteresis (worldId -> groupHash -> set of minion instanceIds)
        private static readonly Dictionary<int, Dictionary<HashedString, HashSet<int>>> PreviousDynamicOwners =
            new Dictionary<int, Dictionary<HashedString, HashSet<int>>>();

        private static readonly Dictionary<int, float> LastDynamicLogTime = new Dictionary<int, float>();
        private const float DynamicHeartbeatLogInterval = 30f;

        private static AccessTools.FieldRef<Effects, List<EffectInstance>> CreateEffectsListRef()
        {
            try
            {
                return AccessTools.FieldRefAccess<Effects, List<EffectInstance>>("effects");
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Oni-Utils] SmartPrioritySolver failed to bind Effects.effects: {ex.Message}");
                return null;
            }
        }

        public static void ClearHistory()
        {
            PreviousDynamicOwners.Clear();
            LastDynamicLogTime.Clear();
        }

        public static void ClearWorldHistory(int worldId)
        {
            PreviousDynamicOwners.Remove(worldId);
            LastDynamicLogTime.Remove(worldId);
        }

        public static SmartPriorityWorldReport RunSmartSet(int worldId)
        {
            return SolveAndApply(worldId, isDynamic: false);
        }

        public static SmartPriorityWorldReport RunDynamicTakeover(int worldId)
        {
            return SolveAndApply(worldId, isDynamic: true);
        }

        public static WorldFacilityStats ScanWorldFacilities(int worldId)
        {
            WorldFacilityStats stats = new WorldFacilityStats
            {
                WorldId = worldId
            };

            if (Components.LiveMinionIdentities != null)
            {
                List<MinionIdentity> minions = Components.LiveMinionIdentities.Items;
                for (int i = 0; i < minions.Count; i++)
                {
                    MinionIdentity m = minions[i];
                    if (m != null && !m.HasTag(GameTags.Dead) && m.GetMyWorldId() == worldId)
                    {
                        stats.MinionCount++;
                    }
                }
            }

            if (Components.PlantablePlots != null)
            {
                List<PlantablePlot> plots = Components.PlantablePlots.GetItems(worldId);
                if (plots != null)
                {
                    for (int i = 0; i < plots.Count; i++)
                    {
                        PlantablePlot plot = plots[i];
                        if (plot == null)
                        {
                            continue;
                        }

                        GameObject occupant = plot.Occupant;
                        if (occupant == null)
                        {
                            continue;
                        }

                        if (occupant.GetComponent<Crop>() != null
                            || occupant.GetComponent<HarvestDesignatable>() != null
                            || occupant.GetSMI<FertilizationMonitor.Instance>() != null)
                        {
                            stats.EffectiveFarmPlotCount++;
                        }
                    }
                }
            }

            if (Game.Instance != null && Game.Instance.roomProber != null && Game.Instance.roomProber.rooms != null)
            {
                RoomTypes rt = Db.Get().RoomTypes;
                List<Room> rooms = Game.Instance.roomProber.rooms;
                for (int i = 0; i < rooms.Count; i++)
                {
                    Room room = rooms[i];
                    if (room == null || room.roomType == null || room.buildings == null || room.buildings.Count == 0)
                    {
                        continue;
                    }

                    int roomWorldId = -1;
                    for (int b = 0; b < room.buildings.Count; b++)
                    {
                        KPrefabID bId = room.buildings[b];
                        if (bId != null)
                        {
                            roomWorldId = bId.GetMyWorldId();
                            break;
                        }
                    }

                    if (roomWorldId != worldId)
                    {
                        continue;
                    }

                    if (room.roomType == rt.Farm)
                    {
                        stats.HasFarmStation = true;
                    }
                    else if (room.roomType == rt.CreaturePen)
                    {
                        stats.CreaturePenCount++;
                    }
                    else if (room.roomType == rt.PowerPlant)
                    {
                        stats.PowerPlantCount++;
                    }
                }
            }

            if (Components.BuildingCompletes != null)
            {
                List<BuildingComplete> buildings = Components.BuildingCompletes.Items;
                for (int i = 0; i < buildings.Count; i++)
                {
                    BuildingComplete bc = buildings[i];
                    if (bc == null || bc.Def == null || bc.GetMyWorldId() != worldId)
                    {
                        continue;
                    }

                    string prefabId = bc.Def.PrefabID;
                    if (RanchBuildingIds.Contains(prefabId))
                    {
                        stats.RanchStationCount++;
                    }
                    else if (CookBuildingIds.Contains(prefabId))
                    {
                        stats.CookStationCount++;
                        if (IsBuildingWorkReady(bc))
                        {
                            stats.ActiveCookStationCount++;
                        }
                    }
                    else if (ResearchBuildingIds.Contains(prefabId))
                    {
                        stats.ResearchStationCount++;
                    }
                    else if (IndustryBuildingIds.Contains(prefabId))
                    {
                        stats.IndustryMachineCount++;
                        if (IsBuildingWorkReady(bc))
                        {
                            stats.ActiveIndustryMachineCount++;
                        }
                    }
                }
            }

            stats.HasRanchDemand = stats.CreaturePenCount > 0 || stats.RanchStationCount > 0;
            return stats;
        }

        private static bool IsBuildingWorkReady(BuildingComplete bc)
        {
            if (bc == null)
            {
                return false;
            }

            BuildingEnabledButton beb = bc.GetComponent<BuildingEnabledButton>();
            if (beb != null && !beb.IsEnabled)
            {
                return false;
            }

            ComplexFabricator fab = bc.GetComponent<ComplexFabricator>();
            if (fab != null)
            {
                return fab.HasAnyOrder;
            }

            return true;
        }

        public static Dictionary<HashedString, ChoreGroupDemand> ScanWorldChoreDemand(int worldId)
        {
            Dictionary<HashedString, ChoreGroupDemand> demands = new Dictionary<HashedString, ChoreGroupDemand>();
            if (GlobalChoreProvider.Instance == null || ClusterManager.Instance == null)
            {
                return demands;
            }

            WorldContainer wc = ClusterManager.Instance.GetWorld(worldId);
            int parentWorldId = wc != null ? wc.ParentWorldId : worldId;
            MinionGroupProber prober = MinionGroupProber.Get();
            ChoreGroups cg = Db.Get().ChoreGroups;
            HashSet<int> seenChoreIds = new HashSet<int>();

            if (GlobalChoreProvider.Instance.choreWorldMap != null
                && GlobalChoreProvider.Instance.choreWorldMap.TryGetValue(parentWorldId, out List<Chore> worldChores)
                && worldChores != null)
            {
                for (int i = 0; i < worldChores.Count; i++)
                {
                    AccumulateChoreDemand(worldChores[i], worldId, wc, prober, cg, demands, seenChoreIds, isFetch: false, forceClaimed: false);
                }
            }

            if (GlobalChoreProvider.Instance.fetchMap != null
                && GlobalChoreProvider.Instance.fetchMap.TryGetValue(parentWorldId, out List<FetchChore> worldFetches)
                && worldFetches != null)
            {
                for (int i = 0; i < worldFetches.Count; i++)
                {
                    AccumulateChoreDemand(worldFetches[i], worldId, wc, prober, cg, demands, seenChoreIds, isFetch: true, forceClaimed: false);
                }

                // Sweep (Clearable) commands are stored in ClearableManager.markedClearables rather than
                // choreWorldMap/fetchMap, and dynamically materialize as ChoreTypes.Transport (Basekeeping + Hauling).
                AccumulateMarkedClearableDemand(worldId, worldFetches, prober, cg, demands);
            }

            // Include active in-flight chores (captures BuildFetch[Build/Hauling] currently claimed by dupes,
            // since claimed FetchChores are removed from fetchMap while running).
            if (Components.LiveMinionIdentities != null)
            {
                List<MinionIdentity> minions = Components.LiveMinionIdentities.Items;
                for (int i = 0; i < minions.Count; i++)
                {
                    MinionIdentity mi = minions[i];
                    if (mi == null || mi.HasTag(GameTags.Dead) || mi.GetMyWorldId() != worldId)
                    {
                        continue;
                    }
                    ChoreConsumer cc = mi.GetComponent<ChoreConsumer>();
                    Chore cur = (cc != null && cc.choreDriver != null) ? cc.choreDriver.GetCurrentChore() : null;
                    if (cur != null && !cur.isNull)
                    {
                        AccumulateChoreDemand(cur, worldId, wc, prober, cg, demands, seenChoreIds, isFetch: cur is FetchChore, forceClaimed: true);
                    }
                }
            }

            return demands;
        }

        private static void EnsureClearableReflection(object clearableManager)
        {
            if (clearableReflectionInitialized || clearableManager == null)
            {
                return;
            }
            clearableReflectionInitialized = true;

            try
            {
                Type cmType = clearableManager.GetType();
                markedClearablesField = AccessTools.Field(cmType, "markedClearables");
                if (markedClearablesField == null)
                {
                    return;
                }

                Type vecType = markedClearablesField.FieldType;
                getDataListMethod = AccessTools.Method(vecType, "GetDataList", Type.EmptyTypes);
                if (vecType.IsGenericType)
                {
                    Type elemType = vecType.GetGenericArguments()[0];
                    mcPickupableField = AccessTools.Field(elemType, "pickupable");
                    mcPrioritizableField = AccessTools.Field(elemType, "prioritizable");
                    mcClearableField = AccessTools.Field(elemType, "clearable");
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Oni-Utils][SmartPriority] Failed to bind ClearableManager reflection: {ex.Message}");
            }
        }

        private static bool IsCellReachableWithOffsets(MinionGroupProber prober, int cell, IReadOnlyList<CellOffset> offsets)
        {
            if (prober == null)
            {
                return true;
            }
            if (!Grid.IsValidCell(cell))
            {
                return false;
            }
            if (offsets != null && offsets.Count > 0)
            {
                for (int o = 0; o < offsets.Count; o++)
                {
                    int c = Grid.OffsetCell(cell, offsets[o]);
                    if (Grid.IsValidCell(c) && prober.IsReachable(c))
                    {
                        return true;
                    }
                }
                return false;
            }
            return prober.IsReachable(cell);
        }

        private static void AccumulateMarkedClearableDemand(
            int worldId,
            List<FetchChore> worldFetches,
            MinionGroupProber prober,
            ChoreGroups cg,
            Dictionary<HashedString, ChoreGroupDemand> demands)
        {
            if (GlobalChoreProvider.Instance == null || ClearableManagerField == null || cg.Basekeeping == null || worldFetches == null || worldFetches.Count == 0)
            {
                return;
            }

            try
            {
                object clearableManager = ClearableManagerField.GetValue(GlobalChoreProvider.Instance);
                if (clearableManager == null)
                {
                    return;
                }

                EnsureClearableReflection(clearableManager);
                if (markedClearablesField == null || getDataListMethod == null || mcPickupableField == null)
                {
                    return;
                }

                object vec = markedClearablesField.GetValue(clearableManager);
                if (vec == null)
                {
                    return;
                }

                IList dataList = getDataListMethod.Invoke(vec, null) as IList;
                if (dataList == null || dataList.Count == 0)
                {
                    return;
                }

                // Collect valid, reachable fetch destinations on this asteroid once.
                List<FetchChore> reachableDestinations = new List<FetchChore>();
                for (int i = 0; i < worldFetches.Count; i++)
                {
                    FetchChore fc = worldFetches[i];
                    if (fc == null || fc.isNull || fc.driver != null || fc.destination == null || fc.gameObject == null)
                    {
                        continue;
                    }
                    if (fc.gameObject.GetMyWorldId() != worldId)
                    {
                        continue;
                    }
                    if (fc.automatable != null && fc.automatable.GetAutomationOnly())
                    {
                        continue;
                    }

                    int destCell = Grid.PosToCell(fc.destination);
                    if (!IsCellReachableWithOffsets(prober, destCell, fc.destination.GetOffsets(destCell)))
                    {
                        continue;
                    }

                    reachableDestinations.Add(fc);
                }

                if (reachableDestinations.Count == 0)
                {
                    return;
                }

                HashedString tidyHash = cg.Basekeeping.IdHash;
                for (int i = 0; i < dataList.Count; i++)
                {
                    object entry = dataList[i];
                    if (entry == null)
                    {
                        continue;
                    }

                    Pickupable pickupable = mcPickupableField.GetValue(entry) as Pickupable;
                    if (pickupable == null || pickupable.gameObject == null || pickupable.IsEntombed || pickupable.UnreservedFetchAmount <= 0f)
                    {
                        continue;
                    }
                    if (pickupable.gameObject.GetMyWorldId() != worldId)
                    {
                        continue;
                    }
                    if (PriorityDagManager.HasAnyBlockedNodes
                        && pickupable.KPrefabID != null
                        && PriorityDagManager.IsNodeBlockedThreadSafe(pickupable.KPrefabID.InstanceID))
                    {
                        continue;
                    }

                    int cell = Grid.IsValidCell(pickupable.cachedCell) ? pickupable.cachedCell : Grid.PosToCell(pickupable);
                    if (!IsCellReachableWithOffsets(prober, cell, pickupable.GetOffsets(cell)))
                    {
                        continue;
                    }

                    bool hasDestination = false;
                    for (int j = 0; j < reachableDestinations.Count; j++)
                    {
                        FetchChore fc = reachableDestinations[j];
                        if (FetchManager.IsFetchablePickup(pickupable, fc, fc.destination))
                        {
                            hasDestination = true;
                            break;
                        }
                    }

                    if (!hasDestination)
                    {
                        continue;
                    }

                    Prioritizable prioritizable = mcPrioritizableField != null ? (mcPrioritizableField.GetValue(entry) as Prioritizable) : null;
                    PrioritySetting mp = prioritizable != null ? prioritizable.GetMasterPriority() : Chore.DefaultPrioritySetting;
                    bool isTop = mp.priority_class == PriorityScreen.PriorityClass.topPriority;
                    float baseWeight = GetUrgencyWeight(mp);
                    int effPrio = isTop
                        ? 10
                        : (mp.priority_class == PriorityScreen.PriorityClass.high ? 10 : mp.priority_value);

                    demands.TryGetValue(tidyHash, out ChoreGroupDemand d);
                    d.ExecutableCount++;
                    d.UnclaimedCount++;
                    if (effPrio > d.MaxUnclaimedPriority)
                    {
                        d.MaxUnclaimedPriority = effPrio;
                    }
                    d.UrgencyScore += baseWeight;
                    if (isTop)
                    {
                        d.HasTopPriority = true;
                    }
                    demands[tidyHash] = d;
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Oni-Utils][SmartPriority] Failed to scan markedClearables: {ex.Message}");
            }
        }

        private static void AccumulateChoreDemand(
            Chore chore,
            int worldId,
            WorldContainer wc,
            MinionGroupProber prober,
            ChoreGroups cg,
            Dictionary<HashedString, ChoreGroupDemand> demands,
            HashSet<int> seenChoreIds,
            bool isFetch,
            bool forceClaimed)
        {
            if (chore == null || chore.isNull || chore.gameObject == null || chore.choreType == null)
            {
                return;
            }

            if (chore.choreType.groups == null || chore.choreType.groups.Length == 0)
            {
                return;
            }

            if (!forceClaimed && chore.gameObject.GetMyWorldId() != worldId)
            {
                return;
            }

            if (!forceClaimed && PriorityDagManager.HasAnyBlockedNodes && PriorityDagManager.IsChoreBlockedByDagThreadSafe(chore))
            {
                return;
            }

            FetchChore fc = isFetch ? (chore as FetchChore) : null;
            if (!forceClaimed && fc != null)
            {
                if (fc.automatable != null && fc.automatable.GetAutomationOnly())
                {
                    return;
                }

                if (fc.destination == null)
                {
                    return;
                }

                // Skip unfulfillable missing-resource fetch chores (e.g., 48 blueprints waiting for absent steel/plastic).
                if (wc != null && wc.worldInventory != null && fc.tags != null && fc.tags.Count > 0)
                {
                    bool hasAnyMaterial = false;
                    foreach (Tag tag in fc.tags)
                    {
                        if (wc.worldInventory.GetTotalAmount(tag, includeRelatedWorlds: false) > 0f)
                        {
                            hasAnyMaterial = true;
                            break;
                        }
                    }
                    if (!hasAnyMaterial)
                    {
                        return;
                    }
                }
            }

            if (!forceClaimed && prober != null)
            {
                int cell;
                IReadOnlyList<CellOffset> offsets;
                if (fc != null && fc.destination != null)
                {
                    cell = Grid.PosToCell(fc.destination);
                    if (!Grid.IsValidCell(cell))
                    {
                        return;
                    }
                    offsets = fc.destination.GetOffsets(cell);
                }
                else
                {
                    cell = Grid.PosToCell(chore.gameObject);
                    if (!Grid.IsValidCell(cell))
                    {
                        return;
                    }
                    offsets = OffsetGroups.Use;
                    if (chore.target != null && chore.target.gameObject != null)
                    {
                        IApproachable approachable = chore.target.gameObject.GetComponent<IApproachable>();
                        if (approachable != null)
                        {
                            IReadOnlyList<CellOffset> appOffsets = approachable.GetOffsets();
                            if (appOffsets != null && appOffsets.Count > 0)
                            {
                                offsets = appOffsets;
                            }
                            int targetCell = approachable.GetCell();
                            if (Grid.IsValidCell(targetCell))
                            {
                                cell = targetCell;
                            }
                        }
                    }
                }

                bool reachable = false;
                if (offsets != null && offsets.Count > 0)
                {
                    for (int o = 0; o < offsets.Count; o++)
                    {
                        int c = Grid.OffsetCell(cell, offsets[o]);
                        if (Grid.IsValidCell(c) && prober.IsReachable(c))
                        {
                            reachable = true;
                            break;
                        }
                    }
                }
                else
                {
                    reachable = prober.IsReachable(cell);
                }

                if (!reachable)
                {
                    return;
                }
            }

            // Record chore ID only after passing all filters so a filtered chore in the map pass
            // never blocks the forceClaimed active-minion pass.
            if (!seenChoreIds.Add(chore.id))
            {
                return;
            }

            PrioritySetting mp = chore.masterPriority;
            bool isTop = mp.priority_class == PriorityScreen.PriorityClass.topPriority;
            float baseWeight = GetUrgencyWeight(mp);
            bool isClaimed = forceClaimed || chore.driver != null;

            ChoreGroup[] groups = chore.choreType.groups;
            for (int g = 0; g < groups.Length; g++)
            {
                ChoreGroup group = groups[g];
                if (group == null || !group.userPrioritizable)
                {
                    continue;
                }

                float mult = 1f;
                if (group == cg.Combat)
                {
                    mult = 2.2f;
                }
                else if (group == cg.LifeSupport)
                {
                    mult = 1.6f;
                }
                else if (group == cg.Toggle)
                {
                    mult = 1.3f;
                }

                demands.TryGetValue(group.IdHash, out ChoreGroupDemand d);
                d.ExecutableCount++;
                if (isClaimed)
                {
                    d.ActiveCount++;
                }
                else
                {
                    d.UnclaimedCount++;
                    int effPrio = isTop
                        ? 10
                        : (mp.priority_class == PriorityScreen.PriorityClass.high ? 10 : mp.priority_value);
                    if (effPrio > d.MaxUnclaimedPriority)
                    {
                        d.MaxUnclaimedPriority = effPrio;
                    }
                }
                d.UrgencyScore += baseWeight * mult;
                if (isTop)
                {
                    d.HasTopPriority = true;
                }
                demands[group.IdHash] = d;
            }
        }

        private static float GetUrgencyWeight(PrioritySetting mp)
        {
            if (mp.priority_class == PriorityScreen.PriorityClass.topPriority)
            {
                return 12f;
            }
            if (mp.priority_class == PriorityScreen.PriorityClass.high)
            {
                return 5f;
            }
            switch (mp.priority_value)
            {
                case 9: return 3.6f;
                case 8: return 2.4f;
                case 7: return 1.6f;
                case 6: return 1.1f;
                case 5: return 0.8f;
                default: return 0.35f;
            }
        }

        private static SmartPriorityWorldReport SolveAndApply(int worldId, bool isDynamic)
        {
            WorldFacilityStats fac = ScanWorldFacilities(worldId);
            Dictionary<HashedString, ChoreGroupDemand> demands = isDynamic
                ? ScanWorldChoreDemand(worldId)
                : new Dictionary<HashedString, ChoreGroupDemand>();

            SmartPriorityWorldReport report = new SmartPriorityWorldReport
            {
                WorldId = worldId,
                IsDynamic = isDynamic,
                EffectiveFarmPlots = fac.EffectiveFarmPlotCount,
                PowerPlants = fac.PowerPlantCount,
                RanchStations = fac.RanchStationCount,
                UpdatedAtSimTime = GameClock.Instance != null ? GameClock.Instance.GetTime() : 0f
            };

            foreach (KeyValuePair<HashedString, ChoreGroupDemand> kv in demands)
            {
                report.Demands[kv.Key] = kv.Value;
            }

            List<DupeEntry> dupes = CollectWorldDupes(worldId, useLiveAttributes: isDynamic);
            report.MinionCount = dupes.Count;
            if (dupes.Count == 0)
            {
                report.SummaryLine = "该小行星暂无可调度的复制人";
                return report;
            }

            ChoreGroups cg = Db.Get().ChoreGroups;
            ComputeRelativeScores(dupes, cg);
            List<ChoreGroup> cat3Groups = new List<ChoreGroup>(3) { cg.Art, cg.Research };
            if (cg.Rocketry != null)
            {
                cat3Groups.Add(cg.Rocketry);
            }

            ChoreGroup[] cat2Groups =
            {
                cg.Cook,
                cg.Farming,
                cg.Ranching,
                cg.MachineOperating,
                cg.LifeSupport
            };

            ChoreGroup[] cat1Groups =
            {
                cg.Combat,
                cg.Toggle,
                cg.Basekeeping,
                cg.Build,
                cg.Dig,
                cg.Hauling
            };

            // Baseline: MedicalAid always 3 (default); Storage 2; others start at 2 (Cat3 starts at 0)
            for (int i = 0; i < dupes.Count; i++)
            {
                DupeEntry d = dupes[i];
                SetTargetIfAllowed(d, cg.MedicalAid, ChoreConsumer.PRIORITY_FLAT);
                SetTargetIfAllowed(d, cg.Storage, ChoreConsumer.PRIORITY_LOW);

                for (int g = 0; g < cat3Groups.Count; g++)
                {
                    SetTargetIfAllowed(d, cat3Groups[g], ChoreConsumer.PRIORITY_DISABLED);
                }
                for (int g = 0; g < cat2Groups.Length; g++)
                {
                    int baseVal = cat2Groups[g] == cg.LifeSupport
                        ? ChoreConsumer.PRIORITY_FLAT
                        : ChoreConsumer.PRIORITY_LOW;
                    SetTargetIfAllowed(d, cat2Groups[g], baseVal);
                }
                for (int g = 0; g < cat1Groups.Length; g++)
                {
                    SetTargetIfAllowed(d, cat1Groups[g], ChoreConsumer.PRIORITY_LOW);
                }
            }

            Dictionary<HashedString, HashSet<int>> prevOwners = isDynamic
                ? GetOrCreateWorldHistory(worldId)
                : null;
            Dictionary<HashedString, HashSet<int>> nextOwners = isDynamic
                ? new Dictionary<HashedString, HashSet<int>>()
                : null;

            int n = dupes.Count;
            List<string> underfillNotes = new List<string>();

            // --- Category 3: Polarized (5 or 0) with Competence Gates (allow under-fill) ---
            int artTarget = CountEligible(dupes, cg.Art, requireQualified: true) == 0 ? 0 : (n >= 12 ? 2 : 1);
            int artQuota = AssignCat3(dupes, cg, cg.Art, artTarget,
                requireQualified: true, isDynamic, demands, prevOwners, nextOwners,
                competenceGate: null, underfillNotes);

            int rocketQuota = 0;
            if (cg.Rocketry != null)
            {
                WorldContainer wc = ClusterManager.Instance != null ? ClusterManager.Instance.GetWorld(worldId) : null;
                bool isRocketInterior = wc != null && wc.IsModuleInterior;
                int qualifiedPilots = CountEligible(dupes, cg.Rocketry, requireQualified: true);
                bool hasRockDemand = isDynamic
                    && demands.TryGetValue(cg.Rocketry.IdHash, out ChoreGroupDemand rockDem)
                    && rockDem.ExecutableCount > 0;
                int rocketTarget;
                if (qualifiedPilots == 0)
                {
                    rocketTarget = 0;
                }
                else if (isRocketInterior)
                {
                    rocketTarget = Math.Min(qualifiedPilots, n >= 4 ? 2 : 1);
                }
                else
                {
                    rocketTarget = Math.Min(qualifiedPilots, n >= 8 ? 2 : 1);
                    if (isDynamic
                        && demands.TryGetValue(cg.Rocketry.IdHash, out ChoreGroupDemand rockDem2)
                        && rockDem2.ExecutableCount >= 2)
                    {
                        rocketTarget = Math.Min(qualifiedPilots, Math.Min(3, Math.Max(rocketTarget, rockDem2.ExecutableCount)));
                    }
                }

                rocketQuota = AssignCat3(dupes, cg, cg.Rocketry, rocketTarget,
                    requireQualified: true, isDynamic, demands, prevOwners, nextOwners,
                    competenceGate: isRocketInterior
                        ? (Func<DupeEntry, int, bool>)null
                        : ((d, picked) => d.HasRealRocketrySpec || hasRockDemand),
                    underfillNotes);
            }

            int researchTarget = (n >= 8 && fac.ResearchStationCount >= 2) ? 2 : 1;
            int researchQuota = AssignCat3(dupes, cg, cg.Research, researchTarget,
                requireQualified: false, isDynamic, demands, prevOwners, nextOwners,
                competenceGate: (d, picked) => picked == 0 || d.LearningAttr >= 5f || d.HasAdvResearchPerk || d.RelScores[cg.Research.IdHash] >= 0.4f,
                underfillNotes);

            // --- Category 2: Active-Facility Quotas + Opportunity Cost + Under-Fill Gates ---
            bool hasCookDemand = isDynamic && demands.TryGetValue(cg.Cook.IdHash, out ChoreGroupDemand cd) && cd.ExecutableCount > 0;
            int cookMandatory = 0;
            int cookTargetMax = 0;
            if (fac.ActiveCookStationCount > 0 || hasCookDemand)
            {
                cookMandatory = n >= 8 ? 2 : 1;
                cookTargetMax = (n >= 14 && fac.ActiveCookStationCount >= 3)
                    ? 3
                    : ((n >= 5 && fac.ActiveCookStationCount >= 2) ? 2 : cookMandatory);
                if (isDynamic && demands.TryGetValue(cg.Cook.IdHash, out ChoreGroupDemand cd2)
                    && (cd2.HasTopPriority || cd2.UnclaimedCount >= 8))
                {
                    cookTargetMax = Math.Min(n, cookTargetMax + 1);
                }
            }

            int farmMandatory = (fac.EffectiveFarmPlotCount > 0 || fac.HasFarmStation) ? 2 : 0;
            int farmTargetMax = farmMandatory > 0 ? Math.Max(2, fac.EffectiveFarmPlotCount / 24) : 0;
            if (isDynamic && farmTargetMax > 0 && demands.TryGetValue(cg.Farming.IdHash, out ChoreGroupDemand fd)
                && (fd.HasTopPriority || fd.UnclaimedCount >= 12))
            {
                farmTargetMax = Math.Min(n, farmTargetMax + 1);
            }

            int ranchMandatory = fac.HasRanchDemand ? 2 : 0;
            int ranchTargetMax = ranchMandatory > 0 ? Math.Max(2, fac.RanchStationCount) : 0;
            if (isDynamic && ranchTargetMax > 0 && demands.TryGetValue(cg.Ranching.IdHash, out ChoreGroupDemand rhd)
                && (rhd.HasTopPriority || rhd.UnclaimedCount >= 6))
            {
                ranchTargetMax = Math.Min(n, ranchTargetMax + 1);
            }

            int engMandatory = fac.PowerPlantCount > 0
                ? Math.Max(1, (int)Math.Ceiling(fac.PowerPlantCount / 2.0))
                : (fac.ActiveIndustryMachineCount > 0 ? 1 : 0);
            int engTargetMax = engMandatory;
            if (isDynamic && engTargetMax > 0 && demands.TryGetValue(cg.MachineOperating.IdHash, out ChoreGroupDemand ed)
                && (ed.HasTopPriority || ed.UnclaimedCount >= Math.Max(4, engTargetMax * 3)))
            {
                engTargetMax = Math.Min(n, engTargetMax + 1);
            }

            int lifeSupportTarget = Math.Max(1, (int)Math.Ceiling(n / 4.0));
            if (isDynamic && demands.TryGetValue(cg.LifeSupport.IdHash, out ChoreGroupDemand ld)
                && (ld.HasTopPriority || ld.UnclaimedCount >= Math.Max(4, lifeSupportTarget * 3)))
            {
                lifeSupportTarget = Math.Min(n, lifeSupportTarget + 1);
            }

            // Assign Cook -> Ranching -> Farming -> MachineOperating -> LifeSupport
            report.CookQuota = AssignCat2(dupes, cg, cg.Cook, cookTargetMax, isDynamic, demands, prevOwners, nextOwners,
                (d, picked) => picked < cookMandatory || d.CookingAttr >= 8f || (d.HasCookPerk && d.CookingAttr >= 6f && ComputeOpportunityCost(d, cg.Cook.IdHash, cg) < 4f),
                underfillNotes);
            report.RanchQuota = AssignCat2(dupes, cg, cg.Ranching, ranchTargetMax, isDynamic, demands, prevOwners, nextOwners,
                (d, picked) => picked < ranchMandatory || d.HasRanchPerk,
                underfillNotes);
            report.FarmQuota = AssignCat2(dupes, cg, cg.Farming, farmTargetMax, isDynamic, demands, prevOwners, nextOwners,
                (d, picked) => picked < farmMandatory || d.BotanistAttr >= 8f || d.HasFarmPerk,
                underfillNotes);
            report.EngineerQuota = AssignCat2(dupes, cg, cg.MachineOperating, engTargetMax, isDynamic, demands, prevOwners, nextOwners,
                (d, picked) => picked < engMandatory || d.MachineryAttr >= 8f || d.HasPowerTinkerPerk,
                underfillNotes);
            report.LifeSupportQuota = AssignCat2(dupes, cg, cg.LifeSupport, lifeSupportTarget, isDynamic, demands, prevOwners, nextOwners,
                competenceGate: null,
                underfillNotes);

            // --- Category 1: Player Command Cap (<=2 high per dupe) + Anti-Idle Guarantee ---
            string cat1BudgetLog = AssignCat1AndStorage(dupes, cg, cat1Groups, isDynamic, demands, prevOwners, nextOwners);

            if (isDynamic)
            {
                PreviousDynamicOwners[worldId] = nextOwners;
            }

            // --- Apply with Non-Interruption Shield ---
            int changed = 0;
            int shielded = 0;
            for (int i = 0; i < dupes.Count; i++)
            {
                DupeEntry d = dupes[i];
                Chore currentChore = d.Consumer.choreDriver != null
                    ? d.Consumer.choreDriver.GetCurrentChore()
                    : null;
                ChoreGroup[] activeGroups = (currentChore != null && currentChore.choreType != null)
                    ? currentChore.choreType.groups
                    : null;
                if (currentChore != null && currentChore.choreType != null)
                {
                    string grpList = activeGroups != null && activeGroups.Length > 0
                        ? string.Join("/", Array.ConvertAll(activeGroups, g => g != null ? g.Id : "?"))
                        : "none";
                    d.ActiveChoreSummary = $"{currentChore.choreType.Id}[{grpList}]";
                }
                else
                {
                    d.ActiveChoreSummary = "idle";
                }

                List<ChoreGroup> allGroups = cg.resources;
                for (int g = 0; g < allGroups.Count; g++)
                {
                    ChoreGroup group = allGroups[g];
                    if (group == null || !group.userPrioritizable)
                    {
                        continue;
                    }

                    HashedString gh = group.IdHash;
                    if (d.Disabled[gh] || !d.TargetPriorities.TryGetValue(gh, out int rawTarget))
                    {
                        continue;
                    }

                    int target = Mathf.Clamp(rawTarget, ChoreConsumer.PRIORITY_DISABLED, ChoreConsumer.PRIORITY_VERYHIGH);
                    int current = d.Consumer.GetPersonalPriority(group);
                    d.PrevPriorities[gh] = current;

                    // Non-interruption shield: never disable (0) a ChoreGroup the duplicant is actively performing.
                    if (isDynamic && target == ChoreConsumer.PRIORITY_DISABLED && activeGroups != null && ContainsGroup(activeGroups, group))
                    {
                        target = ChoreConsumer.PRIORITY_VERYLOW;
                        d.TargetPriorities[gh] = target;
                        d.DecisionNotes.Add($"Shield:{group.Id}");
                        shielded++;
                    }

                    if (target != current)
                    {
                        d.Consumer.SetPersonalPriority(group, target);
                        changed++;
                    }
                }
            }

            report.ChangedCells = changed;
            report.ShieldedCells = shielded;

            if (isDynamic && dupes.Count > 0)
            {
                EvaluateRoleShortages(dupes, fac, demands, report, cg, cookMandatory, farmMandatory, ranchMandatory, engMandatory);
            }

            report.SummaryLine = BuildSummaryLine(report, fac, isDynamic);

            MaybeLogDecisionDump(
                worldId,
                isDynamic,
                fac,
                report,
                artQuota,
                rocketQuota,
                researchQuota,
                demands,
                cat1BudgetLog,
                underfillNotes,
                dupes,
                cg);

            return report;
        }

        private static ChoreGroupDemand GetDemand(Dictionary<HashedString, ChoreGroupDemand> demands, ChoreGroup grp)
        {
            if (demands == null || grp == null)
            {
                return default;
            }
            return demands.TryGetValue(grp.IdHash, out ChoreGroupDemand d) ? d : default;
        }

        private static int CountCapable(List<DupeEntry> dupes, ChoreGroup grp)
        {
            if (grp == null)
            {
                return 0;
            }
            HashedString h = grp.IdHash;
            int count = 0;
            for (int i = 0; i < dupes.Count; i++)
            {
                if (!dupes[i].Disabled[h])
                {
                    count++;
                }
            }
            return count;
        }

        private static int CountHighAssigned(List<DupeEntry> dupes, ChoreGroup grp)
        {
            if (grp == null)
            {
                return 0;
            }
            HashedString h = grp.IdHash;
            int count = 0;
            for (int i = 0; i < dupes.Count; i++)
            {
                DupeEntry d = dupes[i];
                if (!d.Disabled[h] && d.TargetPriorities.TryGetValue(h, out int p) && p >= ChoreConsumer.PRIORITY_HIGH)
                {
                    count++;
                }
            }
            return count;
        }

        private static string GetSuggestedArchetypeId(ChoreGroup grp, ChoreGroups cg)
        {
            if (grp == null || cg == null) return string.Empty;
            if (grp == cg.Build) return "Building";
            if (grp == cg.Dig) return "Mining";
            if (grp == cg.Hauling) return "Hauling";
            if (grp == cg.Basekeeping) return "Basekeeping";
            if (grp == cg.Cook) return "Cooking";
            if (grp == cg.Farming) return "Farming";
            if (grp == cg.Ranching) return "Ranching";
            if (grp == cg.MachineOperating) return "Technicals";
            if (grp == cg.LifeSupport) return "Suits";
            if (grp == cg.Research) return "Research";
            if (grp == cg.Art) return "Art";
            if (cg.Rocketry != null && grp == cg.Rocketry) return "Rocketry";
            return string.Empty;
        }

        private static void EvaluateRoleShortages(
            List<DupeEntry> dupes,
            WorldFacilityStats fac,
            Dictionary<HashedString, ChoreGroupDemand> demands,
            SmartPriorityWorldReport report,
            ChoreGroups cg,
            int cookMandatory,
            int farmMandatory,
            int ranchMandatory,
            int engMandatory)
        {
            HashSet<string> flaggedIds = new HashSet<string>(StringComparer.Ordinal);

            void AddShortage(ChoreGroup grp, bool isHardGap, string reason)
            {
                if (grp == null || flaggedIds.Contains(grp.Id))
                {
                    return;
                }
                flaggedIds.Add(grp.Id);
                report.ShortageCandidates.Add(new RoleShortageCandidate
                {
                    RoleId = grp.Id,
                    RoleName = grp.Name,
                    SuggestedArchetypeId = GetSuggestedArchetypeId(grp, cg),
                    IsHardGap = isHardGap,
                    Reason = reason
                });
            }

            int qualifiedRanchers = 0;
            int qualifiedArtists = 0;
            int qualifiedPilots = 0;
            int qualifiedPowerTinkerers = 0;
            for (int i = 0; i < dupes.Count; i++)
            {
                DupeEntry d = dupes[i];
                if (cg.Ranching != null && !d.Disabled[cg.Ranching.IdHash] && d.HasRanchPerk)
                {
                    qualifiedRanchers++;
                }
                if (cg.Art != null && !d.Disabled[cg.Art.IdHash] && d.Qualified[cg.Art.IdHash])
                {
                    qualifiedArtists++;
                }
                if (cg.Rocketry != null && !d.Disabled[cg.Rocketry.IdHash] && d.Qualified[cg.Rocketry.IdHash])
                {
                    qualifiedPilots++;
                }
                if (cg.MachineOperating != null && !d.Disabled[cg.MachineOperating.IdHash] && d.HasPowerTinkerPerk)
                {
                    qualifiedPowerTinkerers++;
                }
            }

            // --- Hard capability / mandatory quota gaps ---
            ChoreGroupDemand ranchDem = GetDemand(demands, cg.Ranching);
            if (fac.HasRanchDemand && qualifiedRanchers == 0 && (fac.RanchStationCount > 0 || ranchDem.ExecutableCount > 0))
            {
                AddShortage(cg.Ranching, true, $"已有牧场设施（{fac.RanchStationCount} 座），但无人拥有畜牧技能");
            }

            ChoreGroupDemand artDem = GetDemand(demands, cg.Art);
            if (artDem.UnclaimedCount >= 2 && qualifiedArtists == 0)
            {
                AddShortage(cg.Art, true, $"待办装饰任务 {artDem.UnclaimedCount} 项，无人拥有艺术技能");
            }

            if (cg.Rocketry != null)
            {
                ChoreGroupDemand rockDem = GetDemand(demands, cg.Rocketry);
                if (rockDem.UnclaimedCount >= 1 && qualifiedPilots == 0)
                {
                    AddShortage(cg.Rocketry, true, $"待办火箭任务 {rockDem.UnclaimedCount} 项，无人拥有驾驶技能");
                }
            }

            ChoreGroupDemand resDem = GetDemand(demands, cg.Research);
            if (resDem.UnclaimedCount >= 1 && CountCapable(dupes, cg.Research) == 0)
            {
                AddShortage(cg.Research, true, $"待办研究任务 {resDem.UnclaimedCount} 项，无人可从事研究");
            }

            ChoreGroupDemand cookDem = GetDemand(demands, cg.Cook);
            if ((fac.ActiveCookStationCount > 0 || cookDem.UnclaimedCount >= 2) && report.CookQuota < cookMandatory)
            {
                AddShortage(cg.Cook, true, $"烹饪配额 {report.CookQuota}/{cookMandatory}，可用厨师不足");
            }

            ChoreGroupDemand farmDem = GetDemand(demands, cg.Farming);
            if ((fac.EffectiveFarmPlotCount >= 8 || fac.HasFarmStation) && report.FarmQuota < farmMandatory)
            {
                AddShortage(cg.Farming, true, $"耕种配额 {report.FarmQuota}/{farmMandatory}（耕地 {fac.EffectiveFarmPlotCount} 格）");
            }

            ChoreGroupDemand engDem = GetDemand(demands, cg.MachineOperating);
            if (fac.PowerPlantCount > 0 && (qualifiedPowerTinkerers == 0 || report.EngineerQuota < engMandatory))
            {
                string reason = qualifiedPowerTinkerers == 0
                    ? $"已有 {fac.PowerPlantCount} 座发电厂，但无人拥有工程师调校技能"
                    : $"操作员配额 {report.EngineerQuota}/{engMandatory}（发电厂 {fac.PowerPlantCount} 座）";
                AddShortage(cg.MachineOperating, true, reason);
            }

            ChoreGroup[] coreCapableGroups = { cg.Build, cg.Dig, cg.Hauling, cg.Basekeeping, cg.LifeSupport };
            for (int i = 0; i < coreCapableGroups.Length; i++)
            {
                ChoreGroup grp = coreCapableGroups[i];
                ChoreGroupDemand dem = GetDemand(demands, grp);
                if (dem.UnclaimedCount >= 2 && CountCapable(dupes, grp) == 0)
                {
                    AddShortage(grp, true, $"待办{grp.Name}任务 {dem.UnclaimedCount} 项，无人可从事该职责");
                }
            }

            // --- Severe workload backlog ---
            if (cookDem.UnclaimedCount >= Math.Max(6, report.CookQuota * 4))
            {
                AddShortage(cg.Cook, false, $"未认领烹饪任务积压 {cookDem.UnclaimedCount} 项（当前配置 {report.CookQuota} 人）");
            }

            if (farmDem.UnclaimedCount >= Math.Max(12, report.FarmQuota * 6)
                || (fac.EffectiveFarmPlotCount > Math.Max(1, report.FarmQuota) * 26 && farmDem.UnclaimedCount >= 8))
            {
                AddShortage(cg.Farming, false, $"未认领耕种任务积压 {farmDem.UnclaimedCount} 项（耕地 {fac.EffectiveFarmPlotCount} 格，配置 {report.FarmQuota} 人）");
            }

            if (ranchDem.UnclaimedCount >= Math.Max(4, report.RanchQuota * 3))
            {
                AddShortage(cg.Ranching, false, $"未认领养殖任务积压 {ranchDem.UnclaimedCount} 项（当前配置 {report.RanchQuota} 人）");
            }

            if (engDem.UnclaimedCount >= Math.Max(6, report.EngineerQuota * 4))
            {
                AddShortage(cg.MachineOperating, false, $"未认领操作任务积压 {engDem.UnclaimedCount} 项（当前配置 {report.EngineerQuota} 人）");
            }

            ChoreGroupDemand lifeDem = GetDemand(demands, cg.LifeSupport);
            if (lifeDem.UnclaimedCount >= Math.Max(5, report.LifeSupportQuota * 3))
            {
                AddShortage(cg.LifeSupport, false, $"未认领维生任务积压 {lifeDem.UnclaimedCount} 项（当前配置 {report.LifeSupportQuota} 人）");
            }

            int buildHigh = CountHighAssigned(dupes, cg.Build);
            ChoreGroupDemand buildDem = GetDemand(demands, cg.Build);
            if (buildDem.UnclaimedCount >= Math.Max(14, buildHigh * 7))
            {
                AddShortage(cg.Build, false, $"未认领建造任务积压 {buildDem.UnclaimedCount} 项（高优 {buildHigh} 人）");
            }

            int digHigh = CountHighAssigned(dupes, cg.Dig);
            ChoreGroupDemand digDem = GetDemand(demands, cg.Dig);
            if (digDem.UnclaimedCount >= Math.Max(18, digHigh * 9))
            {
                AddShortage(cg.Dig, false, $"未认领挖掘任务积压 {digDem.UnclaimedCount} 项（高优 {digHigh} 人）");
            }

            int haulHigh = CountHighAssigned(dupes, cg.Hauling);
            ChoreGroupDemand haulDem = GetDemand(demands, cg.Hauling);
            if (haulDem.UnclaimedCount >= Math.Max(22, haulHigh * 10)
                && (haulDem.MaxUnclaimedPriority >= 6 || haulHigh <= 1))
            {
                AddShortage(cg.Hauling, false, $"未认领供应任务积压 {haulDem.UnclaimedCount} 项（高优 {haulHigh} 人）");
            }

            int tidyHigh = CountHighAssigned(dupes, cg.Basekeeping);
            ChoreGroupDemand tidyDem = GetDemand(demands, cg.Basekeeping);
            if (tidyDem.UnclaimedCount >= Math.Max(14, tidyHigh * 7))
            {
                AddShortage(cg.Basekeeping, false, $"未认领整理任务积压 {tidyDem.UnclaimedCount} 项（高优 {tidyHigh} 人）");
            }
        }

        private static string BuildSummaryLine(SmartPriorityWorldReport report, WorldFacilityStats fac, bool isDynamic)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append(isDynamic ? "动态接管运行中" : "已执行智能设置");
            sb.Append($" · 复制人 {report.MinionCount}");
            sb.Append($" | 厨{report.CookQuota} 农{report.FarmQuota}(地{fac.EffectiveFarmPlotCount})");
            sb.Append($" 牧{report.RanchQuota} 工{report.EngineerQuota}(电厂{fac.PowerPlantCount})");
            sb.Append($" 维{report.LifeSupportQuota} | 医疗默认(3)");
            if (isDynamic && report.ShieldedCells > 0)
            {
                sb.Append($" | 护盾保护 {report.ShieldedCells} 项");
            }
            return sb.ToString();
        }

        private static float ComputeOpportunityCost(DupeEntry d, HashedString targetHash, ChoreGroups cg)
        {
            float bestOtherRel = 0f;
            ChoreGroup[] productive =
            {
                cg.Build, cg.Dig, cg.Hauling, cg.Basekeeping,
                cg.Cook, cg.Farming, cg.Ranching, cg.MachineOperating,
                cg.Research, cg.Art
            };

            for (int i = 0; i < productive.Length; i++)
            {
                ChoreGroup g = productive[i];
                if (g == null)
                {
                    continue;
                }
                HashedString h = g.IdHash;
                if (h == targetHash || d.Disabled[h])
                {
                    continue;
                }
                float rel = d.RelScores[h];
                if (rel > 0.6f && rel > bestOtherRel)
                {
                    bestOtherRel = rel;
                }
            }

            return Math.Max(0f, bestOtherRel - d.RelScores[targetHash]) * 6.0f;
        }

        private static int AssignCat3(
            List<DupeEntry> dupes,
            ChoreGroups cg,
            ChoreGroup group,
            int quota,
            bool requireQualified,
            bool isDynamic,
            Dictionary<HashedString, ChoreGroupDemand> demands,
            Dictionary<HashedString, HashSet<int>> prevOwners,
            Dictionary<HashedString, HashSet<int>> nextOwners,
            Func<DupeEntry, int, bool> competenceGate,
            List<string> underfillNotes)
        {
            if (group == null || quota <= 0)
            {
                return 0;
            }

            HashedString hash = group.IdHash;
            HashSet<int> prev = GetPrevSet(prevOwners, hash);
            List<DupeEntry> candidates = new List<DupeEntry>();

            for (int i = 0; i < dupes.Count; i++)
            {
                DupeEntry d = dupes[i];
                if (d.Disabled[hash])
                {
                    continue;
                }
                if (requireQualified && !d.Qualified[hash])
                {
                    continue;
                }
                candidates.Add(d);
            }

            candidates.Sort((a, b) =>
            {
                float sa = ComputeCat3SelectionScore(a, hash, cg, prev);
                float sb = ComputeCat3SelectionScore(b, hash, cg, prev);
                int cmp = sb.CompareTo(sa);
                return cmp != 0 ? cmp : a.InstanceId.CompareTo(b.InstanceId);
            });

            int pickMax = Math.Min(quota, candidates.Count);
            int picked = 0;
            HashSet<int> chosen = isDynamic ? new HashSet<int>() : null;

            for (int i = 0; i < candidates.Count && picked < pickMax; i++)
            {
                DupeEntry d = candidates[i];
                if (competenceGate != null && !competenceGate(d, picked))
                {
                    continue;
                }
                SetTargetIfAllowed(d, group, ChoreConsumer.PRIORITY_VERYHIGH);
                d.Cat3AssignedCount++;
                chosen?.Add(d.InstanceId);
                picked++;
            }

            if (picked < quota)
            {
                underfillNotes.Add($"{group.Id}:{picked}/{quota}");
            }

            if (isDynamic && nextOwners != null)
            {
                nextOwners[hash] = chosen;
            }

            return picked;
        }

        private static float ComputeCat3SelectionScore(DupeEntry d, HashedString hash, ChoreGroups cg, HashSet<int> prev)
        {
            float score = d.Scores[hash] - ComputeOpportunityCost(d, hash, cg) * 0.6f;
            score -= d.Cat3AssignedCount * 7.5f;
            if (prev != null && prev.Contains(d.InstanceId))
            {
                score += Math.Max(1.5f, Math.Abs(score) * 0.15f);
            }
            return score;
        }

        private static int AssignCat2(
            List<DupeEntry> dupes,
            ChoreGroups cg,
            ChoreGroup group,
            int quota,
            bool isDynamic,
            Dictionary<HashedString, ChoreGroupDemand> demands,
            Dictionary<HashedString, HashSet<int>> prevOwners,
            Dictionary<HashedString, HashSet<int>> nextOwners,
            Func<DupeEntry, int, bool> competenceGate,
            List<string> underfillNotes)
        {
            if (group == null || quota <= 0)
            {
                return 0;
            }

            HashedString hash = group.IdHash;
            bool isLifeSupport = group == cg.LifeSupport;
            HashSet<int> prev = GetPrevSet(prevOwners, hash);
            bool hasDemand = false;
            bool isUrgent = false;
            if (isDynamic && demands.TryGetValue(hash, out ChoreGroupDemand dem))
            {
                hasDemand = dem.ExecutableCount > 0;
                isUrgent = dem.HasTopPriority || (isLifeSupport && dem.UnclaimedCount >= 2);
            }

            List<DupeEntry> candidates = new List<DupeEntry>();
            for (int i = 0; i < dupes.Count; i++)
            {
                DupeEntry d = dupes[i];
                if (!d.Disabled[hash])
                {
                    candidates.Add(d);
                }
            }

            candidates.Sort((a, b) =>
            {
                float sa = ComputeCat2SelectionScore(a, hash, cg, !isLifeSupport, prev);
                float sb = ComputeCat2SelectionScore(b, hash, cg, !isLifeSupport, prev);
                int cmp = sb.CompareTo(sa);
                return cmp != 0 ? cmp : a.InstanceId.CompareTo(b.InstanceId);
            });

            int pickMax = Math.Min(quota, candidates.Count);
            int picked = 0;
            HashSet<int> chosen = isDynamic ? new HashSet<int>() : null;

            for (int i = 0; i < candidates.Count && picked < pickMax; i++)
            {
                DupeEntry d = candidates[i];
                if (competenceGate != null && !competenceGate(d, picked))
                {
                    continue;
                }

                int target;
                bool countAsActiveDuty = false;

                if (isLifeSupport)
                {
                    target = (isDynamic && isUrgent)
                        ? ChoreConsumer.PRIORITY_VERYHIGH
                        : ChoreConsumer.PRIORITY_HIGH;
                    d.HasLifeSupportDuty = true;
                }
                else if (isDynamic)
                {
                    // Keep core Cat 2 specialists at ^^ even while idle so they respond instantly
                    // to newly ripened crops / queued orders without flickering; only count as active
                    // duty when real chores exist so idle specialists still get expanded Cat 1 slots.
                    target = ChoreConsumer.PRIORITY_VERYHIGH;
                    countAsActiveDuty = hasDemand;
                }
                else
                {
                    target = ChoreConsumer.PRIORITY_VERYHIGH;
                    countAsActiveDuty = true;
                }

                SetTargetIfAllowed(d, group, target);
                if (countAsActiveDuty)
                {
                    d.HasActiveCat2Duty = true;
                    d.Cat2PrimaryCount++;
                }
                chosen?.Add(d.InstanceId);
                picked++;
            }

            if (picked < quota)
            {
                underfillNotes.Add($"{group.Id}:{picked}/{quota}");
            }

            if (isDynamic && nextOwners != null)
            {
                nextOwners[hash] = chosen;
            }

            return picked;
        }

        private static float ComputeCat2SelectionScore(DupeEntry d, HashedString hash, ChoreGroups cg, bool applyOppCost, HashSet<int> prev)
        {
            float score = d.Scores[hash] + d.RelScores[hash] * 3.0f;
            if (applyOppCost)
            {
                score -= ComputeOpportunityCost(d, hash, cg);
            }
            score -= d.Cat2PrimaryCount * 5.0f;
            if (d.Cat3AssignedCount > 0)
            {
                score -= d.Cat3AssignedCount * 2.0f;
            }
            if (prev != null && prev.Contains(d.InstanceId))
            {
                score += Math.Max(1.5f, Math.Abs(score) * 0.15f);
            }
            return score;
        }

        private static int GetCapHighCat1(DupeEntry d)
        {
            if (d.Cat2PrimaryCount >= 2)
            {
                return 0;
            }
            if (d.Cat2PrimaryCount == 1)
            {
                return 1;
            }
            return 2;
        }

        private static string AssignCat1AndStorage(
            List<DupeEntry> dupes,
            ChoreGroups cg,
            ChoreGroup[] cat1Groups,
            bool isDynamic,
            Dictionary<HashedString, ChoreGroupDemand> demands,
            Dictionary<HashedString, HashSet<int>> prevOwners,
            Dictionary<HashedString, HashSet<int>> nextOwners)
        {
            Dictionary<HashedString, int> coveredAtLeast3 = new Dictionary<HashedString, int>();
            Dictionary<HashedString, int> desiredSlots = new Dictionary<HashedString, int>();
            Dictionary<HashedString, int> assignedSlots = new Dictionary<HashedString, int>();
            for (int g = 0; g < cat1Groups.Length; g++)
            {
                HashedString h = cat1Groups[g].IdHash;
                coveredAtLeast3[h] = 0;
                desiredSlots[h] = 0;
                assignedSlots[h] = 0;
            }

            int totalHighSlots = 0;
            bool anyActiveWorkInWorld = false;
            for (int i = 0; i < dupes.Count; i++)
            {
                totalHighSlots += GetCapHighCat1(dupes[i]);
            }

            if (isDynamic)
            {
                foreach (KeyValuePair<HashedString, ChoreGroupDemand> kv in demands)
                {
                    if (kv.Value.ExecutableCount > 0)
                    {
                        anyActiveWorkInWorld = true;
                        break;
                    }
                }
            }

            // Flagship Protection (Static & Dynamic): dedicated command workers (Cat2PrimaryCount == 0)
            // with a standout core specialty (RelScore >= 0.70) reserve their primary ^^ slot for it.
            ChoreGroup[] coreCat1Groups = { cg.Build, cg.Dig, cg.Hauling, cg.Basekeeping };
            for (int i = 0; i < dupes.Count; i++)
            {
                DupeEntry d = dupes[i];
                if (d.Cat2PrimaryCount != 0 || GetCapHighCat1(d) <= 0)
                {
                    continue;
                }

                ChoreGroup bestSpecialty = null;
                float bestFlagScore = float.MinValue;
                float bestRawRel = 0f;
                for (int g = 0; g < coreCat1Groups.Length; g++)
                {
                    ChoreGroup grp = coreCat1Groups[g];
                    HashedString h = grp.IdHash;
                    if (d.Disabled[h])
                    {
                        continue;
                    }
                    float rawRel = d.RelScores[h];
                    if (rawRel < 0.70f)
                    {
                        continue;
                    }

                    float activeBonus = 0f;
                    if (isDynamic && demands.TryGetValue(h, out ChoreGroupDemand fd) && fd.ExecutableCount > 0)
                    {
                        activeBonus = 0.35f + (fd.UrgencyScore >= 10f ? 0.25f : 0f);
                    }
                    float flagScore = rawRel + activeBonus - (grp == cg.Basekeeping ? 0.30f : 0f);

                    if (bestSpecialty == null || flagScore > bestFlagScore
                        || (Mathf.Approximately(flagScore, bestFlagScore) && d.Scores[h] > d.Scores[bestSpecialty.IdHash]))
                    {
                        bestFlagScore = flagScore;
                        bestRawRel = rawRel;
                        bestSpecialty = grp;
                    }
                }

                if (bestSpecialty != null)
                {
                    HashedString bh = bestSpecialty.IdHash;
                    SetTargetIfAllowed(d, bestSpecialty, ChoreConsumer.PRIORITY_VERYHIGH);
                    d.AssignedCat1Groups.Add(bh);
                    d.Cat1HighAssigned++;
                    d.HasFlagshipCat1 = true;
                    d.DecisionNotes.Add($"Flagship:{bestSpecialty.Id}(rel={bestRawRel:F2})");
                    assignedSlots[bh]++;
                    coveredAtLeast3[bh]++;
                    if (bestSpecialty == cg.Hauling || bestSpecialty == cg.Basekeeping)
                    {
                        d.IsHaulerFocus = true;
                    }
                    if (isDynamic && nextOwners != null)
                    {
                        AddToOwnerSet(nextOwners, bh, d.InstanceId);
                    }
                }
            }

            // Dynamic Burst Dispatch: promote the best responder(s) for active unclaimed Basekeeping / Toggle
            // to ^^ BEFORE Hauling drains remaining slots (and step down a Flagship:Hauling dupe to ^ if covered),
            // preventing Mop / Repair / EmptyPipe / Toggle chores from starving behind infinite Hauling streams.
            HashSet<HashedString> burstHandled = new HashSet<HashedString>();
            if (isDynamic)
            {
                ChoreGroup[] burstGroups = { cg.Basekeeping, cg.Toggle };
                HashedString haulHash = cg.Hauling.IdHash;

                for (int b = 0; b < burstGroups.Length; b++)
                {
                    ChoreGroup grp = burstGroups[b];
                    if (grp == null)
                    {
                        continue;
                    }

                    HashedString h = grp.IdHash;
                    if (!demands.TryGetValue(h, out ChoreGroupDemand bd) || bd.UnclaimedCount <= 0)
                    {
                        continue;
                    }

                    bool shouldBurst = bd.HasTopPriority
                        || bd.MaxUnclaimedPriority >= 7
                        || bd.UnclaimedCount >= 2
                        || bd.UrgencyScore >= 2.0f;
                    if (!shouldBurst)
                    {
                        continue;
                    }

                    int burstCount = (bd.HasTopPriority || bd.UnclaimedCount >= 6) ? 2 : 1;
                    HashSet<int> prev = GetPrevSet(prevOwners, h);
                    List<DupeEntry> burstCandidates = new List<DupeEntry>();

                    for (int i = 0; i < dupes.Count; i++)
                    {
                        DupeEntry d = dupes[i];
                        if (d.Disabled[h] || d.AssignedCat1Groups.Contains(h) || d.Cat1HighAssigned >= GetCapHighCat1(d))
                        {
                            continue;
                        }

                        bool holdsFlagshipHaul = d.TargetPriorities.TryGetValue(haulHash, out int curHaul)
                            && curHaul == ChoreConsumer.PRIORITY_VERYHIGH;
                        if (holdsFlagshipHaul && !bd.HasTopPriority && bd.MaxUnclaimedPriority < 8)
                        {
                            bool hasOtherHauler = false;
                            for (int j = 0; j < dupes.Count; j++)
                            {
                                DupeEntry o = dupes[j];
                                if (o != d && !o.Disabled[haulHash] && GetCapHighCat1(o) > 0)
                                {
                                    hasOtherHauler = true;
                                    break;
                                }
                            }
                            if (!hasOtherHauler)
                            {
                                continue;
                            }
                        }

                        burstCandidates.Add(d);
                    }

                    burstCandidates.Sort((x, y) =>
                    {
                        bool xDed = x.Cat2PrimaryCount == 0;
                        bool yDed = y.Cat2PrimaryCount == 0;
                        if (xDed != yDed)
                        {
                            return yDed.CompareTo(xDed);
                        }
                        float sx = ComputeCat1RoleScore(x, h, prev);
                        float sy = ComputeCat1RoleScore(y, h, prev);
                        int cmp = sy.CompareTo(sx);
                        return cmp != 0 ? cmp : x.InstanceId.CompareTo(y.InstanceId);
                    });

                    int take = Math.Min(burstCount, burstCandidates.Count);
                    for (int k = 0; k < take; k++)
                    {
                        DupeEntry d = burstCandidates[k];

                        // If stepping in from Flagship:Hauling, demote their Hauling to ^ so the burst task runs #1
                        // while other haulers retain Hauling = ^^.
                        if (d.TargetPriorities.TryGetValue(haulHash, out int curHaul)
                            && curHaul == ChoreConsumer.PRIORITY_VERYHIGH)
                        {
                            bool hasOtherHauler = false;
                            for (int j = 0; j < dupes.Count; j++)
                            {
                                DupeEntry o = dupes[j];
                                if (o != d && !o.Disabled[haulHash] && GetCapHighCat1(o) > 0)
                                {
                                    hasOtherHauler = true;
                                    break;
                                }
                            }
                            if (hasOtherHauler || bd.HasTopPriority || bd.MaxUnclaimedPriority >= 8)
                            {
                                SetTargetIfAllowed(d, cg.Hauling, ChoreConsumer.PRIORITY_HIGH);
                                d.DecisionNotes.Add($"StepDown:Hauling=^");
                            }
                        }

                        SetTargetIfAllowed(d, grp, ChoreConsumer.PRIORITY_VERYHIGH);
                        d.AssignedCat1Groups.Add(h);
                        d.Cat1HighAssigned++;
                        d.HasFlagshipCat1 = true;
                        assignedSlots[h]++;
                        coveredAtLeast3[h]++;
                        if (grp == cg.Basekeeping)
                        {
                            d.IsHaulerFocus = true;
                        }
                        d.DecisionNotes.Add($"Burst:{grp.Id}=^^(p{bd.MaxUnclaimedPriority})");
                        if (nextOwners != null)
                        {
                            AddToOwnerSet(nextOwners, h, d.InstanceId);
                        }
                    }

                    if (take > 0)
                    {
                        burstHandled.Add(h);
                    }
                }
            }

            int remainingSlots = 0;
            for (int i = 0; i < dupes.Count; i++)
            {
                remainingSlots += Math.Max(0, GetCapHighCat1(dupes[i]) - dupes[i].Cat1HighAssigned);
            }

            // Specialist-First Pass 1 Ordering:
            //   Tier 1: Emergencies (TopPriority / active Combat)
            //   Tier 2: Specialized Commands (Build, Dig) — pick specialists BEFORE Hauling drains them
            //   Tier 3: Generalist Commands (Hauling, Basekeeping, Toggle)
            List<ChoreGroup> groupOrder = new List<ChoreGroup>(cat1Groups.Length);
            if (isDynamic)
            {
                List<ChoreGroup> tier1 = new List<ChoreGroup>();
                List<ChoreGroup> tier2 = new List<ChoreGroup>();
                List<ChoreGroup> tier3 = new List<ChoreGroup>();

                for (int g = 0; g < cat1Groups.Length; g++)
                {
                    ChoreGroup grp = cat1Groups[g];
                    if (burstHandled.Contains(grp.IdHash))
                    {
                        continue;
                    }
                    if (!demands.TryGetValue(grp.IdHash, out ChoreGroupDemand dem) || dem.ExecutableCount <= 0)
                    {
                        continue;
                    }
                    if (dem.HasTopPriority || grp == cg.Combat)
                    {
                        tier1.Add(grp);
                    }
                    else if (grp == cg.Build || grp == cg.Dig)
                    {
                        tier2.Add(grp);
                    }
                    else
                    {
                        tier3.Add(grp);
                    }
                }

                Comparison<ChoreGroup> byUrgency = (a, b) =>
                {
                    demands.TryGetValue(a.IdHash, out ChoreGroupDemand da);
                    demands.TryGetValue(b.IdHash, out ChoreGroupDemand db);
                    int cmp = db.UrgencyScore.CompareTo(da.UrgencyScore);
                    return cmp != 0 ? cmp : string.Compare(a.Id, b.Id, StringComparison.Ordinal);
                };
                tier1.Sort(byUrgency);
                tier2.Sort(byUrgency);
                tier3.Sort(byUrgency);

                int slotsLeft = remainingSlots;

                // Tier 1 budgets
                for (int g = 0; g < tier1.Count && slotsLeft > 0; g++)
                {
                    ChoreGroup grp = tier1[g];
                    demands.TryGetValue(grp.IdHash, out ChoreGroupDemand dem);
                    int want = Math.Min(slotsLeft, Math.Max(1, Math.Min(dem.ExecutableCount, 2)));
                    desiredSlots[grp.IdHash] = want;
                    slotsLeft -= want;
                    groupOrder.Add(grp);
                }

                // Tier 2 budgets (Build/Dig specialists before Hauling!)
                int tier2Pool = Math.Max(tier2.Count, slotsLeft / 2);
                for (int g = 0; g < tier2.Count && slotsLeft > 0; g++)
                {
                    ChoreGroup grp = tier2[g];
                    demands.TryGetValue(grp.IdHash, out ChoreGroupDemand dem);
                    int want = Math.Min(slotsLeft, Math.Max(1, Math.Min(dem.ExecutableCount, Math.Max(2, tier2Pool / Math.Max(1, tier2.Count - g)))));
                    desiredSlots[grp.IdHash] = want;
                    tier2Pool = Math.Max(0, tier2Pool - want);
                    slotsLeft -= want;
                    groupOrder.Add(grp);
                }

                // Tier 3 budgets (Hauling/Basekeeping/Toggle share remaining slots)
                float tier3Urg = 0f;
                for (int g = 0; g < tier3.Count; g++)
                {
                    demands.TryGetValue(tier3[g].IdHash, out ChoreGroupDemand dem);
                    tier3Urg += Math.Max(0.5f, dem.UrgencyScore);
                }
                int tier3Allocated = 0;
                for (int g = 0; g < tier3.Count; g++)
                {
                    ChoreGroup grp = tier3[g];
                    demands.TryGetValue(grp.IdHash, out ChoreGroupDemand dem);
                    int capByTask = Math.Max(1, Math.Min(dem.ExecutableCount, dupes.Count));
                    int share = tier3Urg > 0f
                        ? Mathf.RoundToInt(slotsLeft * (Math.Max(0.5f, dem.UrgencyScore) / tier3Urg))
                        : 0;
                    int want = slotsLeft > 0 ? Math.Min(capByTask, Math.Max(1, share)) : 0;
                    desiredSlots[grp.IdHash] = want;
                    tier3Allocated += want;
                    groupOrder.Add(grp);
                }
                int idx = tier3.Count - 1;
                while (tier3Allocated > slotsLeft && idx >= 0)
                {
                    HashedString h = tier3[idx].IdHash;
                    if (desiredSlots[h] > 1)
                    {
                        desiredSlots[h]--;
                        tier3Allocated--;
                    }
                    idx--;
                }
            }
            else
            {
                // Static mode: specialist-first balanced coverage (Dig/Build -> Hauling/Basekeeping).
                groupOrder.Add(cg.Dig);
                groupOrder.Add(cg.Build);
                groupOrder.Add(cg.Hauling);
                groupOrder.Add(cg.Basekeeping);

                int perCore = totalHighSlots >= 4 ? totalHighSlots / 4 : 1;
                int extra = totalHighSlots >= 4 ? totalHighSlots % 4 : 0;
                for (int g = 0; g < groupOrder.Count; g++)
                {
                    int want = perCore + (g < extra ? 1 : 0);
                    desiredSlots[groupOrder[g].IdHash] = want;
                }
            }

            // Pass 1: Colony-wide role-first assignment for each ordered Cat 1 group.
            for (int g = 0; g < groupOrder.Count; g++)
            {
                ChoreGroup grp = groupOrder[g];
                HashedString h = grp.IdHash;
                int want = desiredSlots[h];
                if (want <= 0)
                {
                    continue;
                }

                ChoreGroupDemand dem = default;
                bool isTop = false;
                if (isDynamic && demands.TryGetValue(h, out dem))
                {
                    isTop = dem.HasTopPriority || (grp == cg.Combat && dem.ExecutableCount > 0);
                }

                bool isSpecialistTier = !isTop && (grp == cg.Build || grp == cg.Dig);
                int needMore = Math.Max(0, isDynamic ? want : want - assignedSlots[h]);
                if (needMore <= 0)
                {
                    continue;
                }

                HashSet<int> prev = GetPrevSet(prevOwners, h);
                List<DupeEntry> candidates = new List<DupeEntry>();
                List<DupeEntry> fallbackCandidates = new List<DupeEntry>();

                for (int i = 0; i < dupes.Count; i++)
                {
                    DupeEntry d = dupes[i];
                    if (d.Disabled[h] || d.AssignedCat1Groups.Contains(h) || d.Cat1HighAssigned >= GetCapHighCat1(d))
                    {
                        continue;
                    }

                    if (isDynamic && isSpecialistTier && d.RelScores[h] < 0.20f && d.Scores[h] < 12f)
                    {
                        d.DecisionNotes.Add($"SkipSpec:{grp.Id}(s={d.Scores[h]:F1},r={d.RelScores[h]:F2})");
                        fallbackCandidates.Add(d);
                    }
                    else if (isDynamic && !PassesCompetenceFloor(d, grp, cat1Groups, isTop, demands))
                    {
                        d.DecisionNotes.Add($"SkipFloor:{grp.Id}(s={d.Scores[h]:F1},r={d.RelScores[h]:F2})");
                        fallbackCandidates.Add(d);
                    }
                    else
                    {
                        candidates.Add(d);
                    }
                }

                Comparison<DupeEntry> cmpCandidates = (a, b) =>
                {
                    float sa = ComputeCat1RoleScore(a, h, prev);
                    float sb = ComputeCat1RoleScore(b, h, prev);
                    int cmp = sb.CompareTo(sa);
                    return cmp != 0 ? cmp : a.InstanceId.CompareTo(b.InstanceId);
                };

                candidates.Sort(cmpCandidates);
                if (candidates.Count == 0 && assignedSlots[h] == 0 && fallbackCandidates.Count > 0)
                {
                    fallbackCandidates.Sort(cmpCandidates);
                    candidates.Add(fallbackCandidates[0]);
                }

                int take = Math.Min(needMore, candidates.Count);
                for (int k = 0; k < take; k++)
                {
                    DupeEntry d = candidates[k];
                    bool giveVeryHigh = (d.Cat2PrimaryCount == 0 && !d.HasFlagshipCat1) || isTop;
                    int target = giveVeryHigh ? ChoreConsumer.PRIORITY_VERYHIGH : ChoreConsumer.PRIORITY_HIGH;

                    SetTargetIfAllowed(d, grp, target);
                    d.AssignedCat1Groups.Add(h);
                    d.Cat1HighAssigned++;
                    if (target == ChoreConsumer.PRIORITY_VERYHIGH)
                    {
                        d.HasFlagshipCat1 = true;
                    }
                    d.DecisionNotes.Add($"P1:{grp.Id}={FormatPrioSym(target)}");
                    assignedSlots[h]++;
                    coveredAtLeast3[h]++;
                    if (grp == cg.Hauling || grp == cg.Basekeeping)
                    {
                        d.IsHaulerFocus = true;
                    }
                    if (isDynamic && nextOwners != null)
                    {
                        AddToOwnerSet(nextOwners, h, d.InstanceId);
                    }
                }
            }

            // Static mode safety net: if no dupe has Basekeeping = ^^ and at least 2 dupes hold Hauling = ^^,
            // promote the best Basekeeping assignee to ^^ (stepping their Hauling to ^) so Mop/Repair never starves.
            if (!isDynamic)
            {
                HashedString tidyHash = cg.Basekeeping.IdHash;
                HashedString haulHash = cg.Hauling.IdHash;
                int tidyVeryHigh = 0;
                int haulVeryHigh = 0;
                DupeEntry bestTidyPromote = null;
                float bestTidyScore = float.MinValue;

                for (int i = 0; i < dupes.Count; i++)
                {
                    DupeEntry d = dupes[i];
                    if (d.TargetPriorities.TryGetValue(tidyHash, out int tp))
                    {
                        if (tp == ChoreConsumer.PRIORITY_VERYHIGH)
                        {
                            tidyVeryHigh++;
                        }
                        else if (tp == ChoreConsumer.PRIORITY_HIGH && d.Scores[tidyHash] > bestTidyScore)
                        {
                            bestTidyScore = d.Scores[tidyHash];
                            bestTidyPromote = d;
                        }
                    }
                    if (d.TargetPriorities.TryGetValue(haulHash, out int hp) && hp == ChoreConsumer.PRIORITY_VERYHIGH)
                    {
                        haulVeryHigh++;
                    }
                }

                if (tidyVeryHigh == 0 && haulVeryHigh >= 2 && bestTidyPromote != null)
                {
                    if (bestTidyPromote.TargetPriorities.TryGetValue(haulHash, out int bhp) && bhp == ChoreConsumer.PRIORITY_VERYHIGH)
                    {
                        SetTargetIfAllowed(bestTidyPromote, cg.Hauling, ChoreConsumer.PRIORITY_HIGH);
                    }
                    SetTargetIfAllowed(bestTidyPromote, cg.Basekeeping, ChoreConsumer.PRIORITY_VERYHIGH);
                    bestTidyPromote.HasFlagshipCat1 = true;
                    bestTidyPromote.DecisionNotes.Add("StaticPromote:Basekeeping=^^");
                }
            }

            // Pass 2: Fill remaining high slots & secondary (-) / (v) + Anti-Idle & Storage fallback.
            for (int i = 0; i < dupes.Count; i++)
            {
                DupeEntry d = dupes[i];
                int capHigh = GetCapHighCat1(d);

                List<ChoreGroup> unassigned = new List<ChoreGroup>(cat1Groups.Length);
                for (int g = 0; g < cat1Groups.Length; g++)
                {
                    ChoreGroup grp = cat1Groups[g];
                    if (!d.Disabled[grp.IdHash] && !d.AssignedCat1Groups.Contains(grp.IdHash))
                    {
                        unassigned.Add(grp);
                    }
                }

                if (unassigned.Count == 0 && d.AssignedCat1Groups.Count == 0)
                {
                    // Rare trait lock edge case: ensure Storage stays enabled as fallback.
                    SetTargetIfAllowed(d, cg.Storage, ChoreConsumer.PRIORITY_FLAT);
                    continue;
                }

                unassigned.Sort((a, b) =>
                {
                    float sa = ComputeCat1FallbackScore(d, a, cg, isDynamic, demands);
                    float sb = ComputeCat1FallbackScore(d, b, cg, isDynamic, demands);
                    int cmp = sb.CompareTo(sa);
                    return cmp != 0 ? cmp : string.Compare(a.Id, b.Id, StringComparison.Ordinal);
                });

                // Fill leftover high slots up to capHigh.
                int uIdx = 0;
                while (d.Cat1HighAssigned < capHigh && uIdx < unassigned.Count)
                {
                    ChoreGroup grp = unassigned[uIdx++];
                    HashedString h = grp.IdHash;

                    bool giveVeryHigh = d.Cat2PrimaryCount == 0 && !d.HasFlagshipCat1;
                    int target = giveVeryHigh ? ChoreConsumer.PRIORITY_VERYHIGH : ChoreConsumer.PRIORITY_HIGH;

                    SetTargetIfAllowed(d, grp, target);
                    d.AssignedCat1Groups.Add(h);
                    d.Cat1HighAssigned++;
                    if (target == ChoreConsumer.PRIORITY_VERYHIGH)
                    {
                        d.HasFlagshipCat1 = true;
                    }
                    d.DecisionNotes.Add($"P2:{grp.Id}={FormatPrioSym(target)}");
                    coveredAtLeast3[h]++;
                    if (grp == cg.Hauling || grp == cg.Basekeeping)
                    {
                        d.IsHaulerFocus = true;
                    }
                    if (isDynamic && nextOwners != null)
                    {
                        AddToOwnerSet(nextOwners, h, d.InstanceId);
                    }
                }

                // Assign up to 2 best remaining groups to - (3), guaranteeing >= 2 total Cat 1 >= 3 (or >= 1 if trait-restricted).
                int flatAssigned = 0;
                for (int r = uIdx; r < unassigned.Count; r++)
                {
                    ChoreGroup grp = unassigned[r];
                    HashedString h = grp.IdHash;
                    bool keepAtFlat = flatAssigned < 2
                        || (d.AssignedCat1Groups.Count + flatAssigned) < 2;

                    if (keepAtFlat)
                    {
                        SetTargetIfAllowed(d, grp, ChoreConsumer.PRIORITY_FLAT);
                        flatAssigned++;
                        coveredAtLeast3[h]++;
                    }
                    else
                    {
                        SetTargetIfAllowed(d, grp, ChoreConsumer.PRIORITY_LOW);
                    }
                }

                // Category 1B: Storage fallback (2 normally, 3 for haulers or idle dynamic mode).
                int storagePrio = (d.IsHaulerFocus || (isDynamic && !anyActiveWorkInWorld))
                    ? ChoreConsumer.PRIORITY_FLAT
                    : ChoreConsumer.PRIORITY_LOW;
                SetTargetIfAllowed(d, cg.Storage, storagePrio);
            }

            // Guarantee every Cat 1 group has at least 1 dupe >= 3 on this asteroid (unless all dupes disabled).
            for (int g = 0; g < cat1Groups.Length; g++)
            {
                ChoreGroup grp = cat1Groups[g];
                HashedString h = grp.IdHash;
                if (coveredAtLeast3[h] > 0)
                {
                    continue;
                }

                DupeEntry bestFallback = null;
                float bestScore = float.MinValue;
                for (int i = 0; i < dupes.Count; i++)
                {
                    DupeEntry d = dupes[i];
                    if (d.Disabled[h])
                    {
                        continue;
                    }
                    float s = d.Scores[h] + d.RelScores[h] * 4f - d.Cat2PrimaryCount * 3f;
                    if (s > bestScore)
                    {
                        bestScore = s;
                        bestFallback = d;
                    }
                }

                if (bestFallback != null && bestFallback.TargetPriorities.TryGetValue(h, out int cur) && cur < ChoreConsumer.PRIORITY_FLAT)
                {
                    SetTargetIfAllowed(bestFallback, grp, ChoreConsumer.PRIORITY_FLAT);
                    bestFallback.DecisionNotes.Add($"Cover:{grp.Id}=-");
                }
            }

            StringBuilder budgetSb = new StringBuilder();
            budgetSb.Append($"totalHigh={totalHighSlots} rem={remainingSlots}");
            for (int g = 0; g < cat1Groups.Length; g++)
            {
                ChoreGroup grp = cat1Groups[g];
                HashedString h = grp.IdHash;
                if (desiredSlots[h] > 0 || assignedSlots[h] > 0)
                {
                    budgetSb.Append($" {grp.Id}:want={desiredSlots[h]}/got={assignedSlots[h]}");
                }
            }
            return budgetSb.ToString();
        }

        private static bool PassesCompetenceFloor(
            DupeEntry d,
            ChoreGroup grp,
            ChoreGroup[] cat1Groups,
            bool isTop,
            Dictionary<HashedString, ChoreGroupDemand> demands)
        {
            if (isTop)
            {
                return true;
            }

            HashedString h = grp.IdHash;
            if (d.RelScores[h] >= -0.5f || d.Scores[h] >= 8f)
            {
                return true;
            }

            for (int i = 0; i < cat1Groups.Length; i++)
            {
                ChoreGroup other = cat1Groups[i];
                if (other == grp)
                {
                    continue;
                }
                HashedString oh = other.IdHash;
                if (!d.Disabled[oh] && d.RelScores[oh] > 0.5f)
                {
                    return false;
                }
            }

            return true;
        }

        private static float ComputeCat1RoleScore(DupeEntry d, HashedString h, HashSet<int> prev)
        {
            float score = d.Scores[h] + d.RelScores[h] * 5.0f + (d.Cat2PrimaryCount == 0 ? 2.5f : 0f);
            if (prev != null && prev.Contains(d.InstanceId))
            {
                score += Math.Max(1.5f, Math.Abs(score) * 0.15f);
            }
            return score;
        }

        private static float ComputeCat1FallbackScore(
            DupeEntry d,
            ChoreGroup grp,
            ChoreGroups cg,
            bool isDynamic,
            Dictionary<HashedString, ChoreGroupDemand> demands)
        {
            HashedString h = grp.IdHash;
            float score = d.RelScores[h] * 5.0f + d.Scores[h] * 0.4f;
            if (isDynamic)
            {
                if (demands.TryGetValue(h, out ChoreGroupDemand dem) && dem.ExecutableCount > 0)
                {
                    score += 4.0f;
                }
            }
            else if (grp == cg.Combat || grp == cg.Toggle)
            {
                // Combat/Toggle are reactive bursts; slightly lower preference for occupying static high slots.
                score -= 3.5f;
            }
            return score;
        }

        private static void ComputeRelativeScores(List<DupeEntry> dupes, ChoreGroups cg)
        {
            if (dupes.Count == 0)
            {
                return;
            }

            foreach (ChoreGroup group in cg.resources)
            {
                if (group == null || !group.userPrioritizable)
                {
                    continue;
                }

                HashedString h = group.IdHash;
                float sum = 0f;
                int count = 0;
                for (int i = 0; i < dupes.Count; i++)
                {
                    if (!dupes[i].Disabled[h])
                    {
                        sum += dupes[i].Scores[h];
                        count++;
                    }
                }

                if (count == 0)
                {
                    for (int i = 0; i < dupes.Count; i++)
                    {
                        dupes[i].RelScores[h] = 0f;
                    }
                    continue;
                }

                float mean = sum / count;
                float sqSum = 0f;
                for (int i = 0; i < dupes.Count; i++)
                {
                    if (!dupes[i].Disabled[h])
                    {
                        float diff = dupes[i].Scores[h] - mean;
                        sqSum += diff * diff;
                    }
                }

                float std = Math.Max(2.0f, Mathf.Sqrt(sqSum / count));
                for (int i = 0; i < dupes.Count; i++)
                {
                    dupes[i].RelScores[h] = dupes[i].Disabled[h]
                        ? 0f
                        : Mathf.Clamp((dupes[i].Scores[h] - mean) / std, -3f, 3f);
                }
            }
        }

        private static List<DupeEntry> CollectWorldDupes(int worldId, bool useLiveAttributes)
        {
            List<DupeEntry> list = new List<DupeEntry>();
            if (Components.LiveMinionIdentities == null)
            {
                return list;
            }

            List<MinionIdentity> items = Components.LiveMinionIdentities.Items;
            for (int i = 0; i < items.Count; i++)
            {
                MinionIdentity mi = items[i];
                if (mi == null || mi.HasTag(GameTags.Dead) || mi.GetMyWorldId() != worldId)
                {
                    continue;
                }

                ChoreConsumer consumer = mi.GetComponent<ChoreConsumer>();
                if (consumer == null)
                {
                    continue;
                }

                DupeEntry entry = new DupeEntry
                {
                    Identity = mi,
                    InstanceId = mi.GetInstanceID(),
                    Consumer = consumer,
                    Resume = mi.GetComponent<MinionResume>(),
                    Attributes = mi.GetAttributes(),
                    Effects = mi.GetComponent<Effects>()
                };

                EvaluateDuplicantCapabilities(entry, useLiveAttributes);
                list.Add(entry);
            }

            return list;
        }

        private static void EvaluateDuplicantCapabilities(DupeEntry d, bool useLiveAttributes)
        {
            ChoreGroups cg = Db.Get().ChoreGroups;
            SkillPerks sp = Db.Get().SkillPerks;
            SkillGroups sg = Db.Get().SkillGroups;
            Database.Attributes attrs = Db.Get().Attributes;

            Dictionary<string, float> timedBuffDelta = null;
            if (!useLiveAttributes && d.Effects != null && EffectsListRef != null)
            {
                List<EffectInstance> activeEffects = EffectsListRef(d.Effects);
                if (activeEffects != null && activeEffects.Count > 0)
                {
                    timedBuffDelta = new Dictionary<string, float>(StringComparer.Ordinal);
                    for (int i = 0; i < activeEffects.Count; i++)
                    {
                        EffectInstance inst = activeEffects[i];
                        if (inst == null || inst.effect == null || inst.effect.duration <= 0f || inst.timeRemaining <= 0f)
                        {
                            continue;
                        }
                        List<AttributeModifier> mods = inst.effect.SelfModifiers;
                        if (mods == null)
                        {
                            continue;
                        }
                        for (int m = 0; m < mods.Count; m++)
                        {
                            AttributeModifier mod = mods[m];
                            if (mod == null || mod.IsMultiplier || string.IsNullOrEmpty(mod.AttributeId))
                            {
                                continue;
                            }
                            timedBuffDelta.TryGetValue(mod.AttributeId, out float prevDelta);
                            timedBuffDelta[mod.AttributeId] = prevDelta + mod.Value;
                        }
                    }
                }
            }

            float Attr(Klei.AI.Attribute a)
            {
                if (d.Attributes == null || a == null)
                {
                    return 0f;
                }
                AttributeInstance inst = d.Attributes.Get(a);
                if (inst == null)
                {
                    return 0f;
                }
                float val = inst.GetTotalValue();
                if (!useLiveAttributes && timedBuffDelta != null && timedBuffDelta.TryGetValue(a.Id, out float delta))
                {
                    val -= delta;
                }
                return val;
            }

            bool Perk(SkillPerk perk)
            {
                return d.Resume != null && perk != null && d.Resume.HasPerk(perk);
            }

            float Apt(SkillGroup group)
            {
                if (d.Resume == null || group == null || d.Resume.AptitudeBySkillGroup == null)
                {
                    return 0f;
                }
                return d.Resume.AptitudeBySkillGroup.TryGetValue(group.IdHash, out float val) ? val : 0f;
            }

            float athletics = Attr(attrs.Athletics);
            float strength = Attr(attrs.Strength);
            float digging = Attr(attrs.Digging);
            float construction = Attr(attrs.Construction);
            float learning = Attr(attrs.Learning);
            float cooking = Attr(attrs.Cooking);
            float botanist = Attr(attrs.Botanist);
            float ranching = Attr(attrs.Ranching);
            float machinery = Attr(attrs.Machinery);
            float art = Attr(attrs.Art);
            float spaceNav = Attr(attrs.SpaceNavigation);

            d.CookingAttr = cooking;
            d.BotanistAttr = botanist;
            d.MachineryAttr = machinery;
            d.LearningAttr = learning;
            d.SpaceNavAttr = spaceNav;
            d.HasCookPerk = Perk(sp.CanElectricGrill) || Perk(sp.CanGasRange) || Perk(sp.CanDeepFry);
            d.HasFarmPerk = Perk(sp.CanFarmTinker);
            d.HasRanchPerk = Perk(sp.CanUseRanchStation);
            d.HasPowerTinkerPerk = Perk(sp.CanPowerTinker);
            d.HasAdvResearchPerk = Perk(sp.AllowAdvancedResearch) || Perk(sp.AllowInterstellarResearch) || Perk(sp.AllowNuclearResearch) || Perk(sp.AllowOrbitalResearch);
            d.HasRealRocketrySpec = spaceNav > 0f || Perk(sp.IncreaseRocketSpeedSmall) || Perk(sp.FasterSpaceFlight) || Perk(sp.CanMissionControl);

            d.AttrSummary = $"Ath={athletics:0.#} Str={strength:0.#} Dig={digging:0.#} Bld={construction:0.#} "
                + $"Lrn={learning:0.#} Cok={cooking:0.#} Bot={botanist:0.#} Ran={ranching:0.#} "
                + $"Mch={machinery:0.#} Art={art:0.#} Spc={spaceNav:0.#}";

            List<string> perks = new List<string>(8);
            if (Perk(sp.CanArt)) perks.Add(Perk(sp.CanArtGreat) ? "Art3" : (Perk(sp.CanArtOkay) ? "Art2" : "Art1"));
            if (Perk(sp.CanUseRocketControlStation) || Perk(sp.CanUseRockets))
                perks.Add((Perk(sp.IncreaseRocketSpeedSmall) || Perk(sp.FasterSpaceFlight)) ? "Pilot2" : "Pilot1");
            if (Perk(sp.CanMissionControl)) perks.Add("MC");
            if (Perk(sp.AllowAdvancedResearch)) perks.Add("AdvRes");
            if (Perk(sp.CanGasRange)) perks.Add("Gas");
            else if (Perk(sp.CanElectricGrill)) perks.Add("Grill");
            if (Perk(sp.CanFarmTinker)) perks.Add("FarmT");
            if (Perk(sp.CanUseRanchStation)) perks.Add("Ranch");
            if (Perk(sp.CanPowerTinker)) perks.Add("PowT");
            if (Perk(sp.ConveyorBuild)) perks.Add("Conv");
            if (Perk(sp.CanDigSuperDuperHard)) perks.Add("Dig3");
            else if (Perk(sp.CanDigNearlyImpenetrable)) perks.Add("Dig2");
            else if (Perk(sp.CanDigVeryFirm)) perks.Add("Dig1");
            if (Perk(sp.IncreaseCarryAmountMedium)) perks.Add("Car2");
            else if (Perk(sp.IncreaseCarryAmountSmall)) perks.Add("Car1");
            if (Perk(sp.CanDoPlumbing)) perks.Add("Plumb");
            d.PerkSummary = perks.Count > 0 ? string.Join(",", perks) : "none";

            foreach (ChoreGroup group in cg.resources)
            {
                if (group != null && group.userPrioritizable)
                {
                    d.Disabled[group.IdHash] = d.Consumer.IsChoreGroupDisabled(group);
                    d.Qualified[group.IdHash] = true;
                    d.Scores[group.IdHash] = 0f;
                }
            }

            // Art (gated by CanArt)
            bool canArt = Perk(sp.CanArt);
            d.Qualified[cg.Art.IdHash] = canArt;
            d.Scores[cg.Art.IdHash] = canArt
                ? art + (Perk(sp.CanArtGreat) ? 12f : (Perk(sp.CanArtOkay) ? 6f : (Perk(sp.CanArtUgly) ? 2f : 0f))) + Apt(sg.Art) * 1.5f
                : 0f;

            // Rocketry (gated by CanUseRocketControlStation || CanUseRockets)
            if (cg.Rocketry != null)
            {
                bool canPilot = Perk(sp.CanUseRocketControlStation) || Perk(sp.CanUseRockets);
                d.Qualified[cg.Rocketry.IdHash] = canPilot;
                d.Scores[cg.Rocketry.IdHash] = canPilot
                    ? spaceNav
                        + (Perk(sp.IncreaseRocketSpeedSmall) ? 8f : 0f)
                        + (Perk(sp.FasterSpaceFlight) ? 8f : 0f)
                        + (Perk(sp.CanMissionControl) ? 6f : 0f)
                        + Apt(sg.Rocketry) * 1.5f
                    : 0f;
            }

            // Research
            d.Scores[cg.Research.IdHash] = learning
                + (Perk(sp.AllowAdvancedResearch) ? 6f : 0f)
                + (Perk(sp.AllowInterstellarResearch) ? 5f : 0f)
                + (Perk(sp.AllowNuclearResearch) ? 4f : 0f)
                + (Perk(sp.AllowOrbitalResearch) ? 4f : 0f)
                + (Perk(sp.AllowGeyserTuning) ? 3f : 0f)
                + (Perk(sp.CanUseClusterTelescope) || Perk(sp.CanUseClusterTelescopeEnclosed) ? 3f : 0f)
                + Apt(sg.Research) * 1.2f;

            // Cook
            d.Scores[cg.Cook.IdHash] = cooking
                + (Perk(sp.CanElectricGrill) ? 6f : 0f)
                + (Perk(sp.CanGasRange) ? 5f : 0f)
                + (Perk(sp.CanDeepFry) ? 3.5f : 0f)
                + (Perk(sp.CanSpiceGrinder) ? 2.5f : 0f)
                + Apt(sg.Cooking) * 1.2f;

            // Farming
            d.Scores[cg.Farming.IdHash] = botanist
                + (Perk(sp.CanFarmTinker) ? 6f : 0f)
                + (Perk(sp.CanFarmStation) ? 3.5f : 0f)
                + (Perk(sp.CanIdentifyMutantSeeds) ? 2.5f : 0f)
                + Apt(sg.Farming) * 1.2f;

            // Ranching (strongly prefer CanUseRanchStation)
            d.Scores[cg.Ranching.IdHash] = ranching
                + (Perk(sp.CanUseRanchStation) ? 14f : 0f)
                + (Perk(sp.CanWrangleCreatures) ? 5f : 0f)
                + (Perk(sp.CanUseMilkingStation) ? 3.5f : 0f)
                + Apt(sg.Ranching) * 1.2f;

            // MachineOperating (strongly prefer CanPowerTinker)
            d.Scores[cg.MachineOperating.IdHash] = machinery
                + (Perk(sp.CanPowerTinker) ? 10f : 0f)
                + (Perk(sp.ConveyorBuild) ? 6f : 0f)
                + (Perk(sp.CanBuildAdvancedPower) ? 3.5f : 0f)
                + (Perk(sp.CanCraftElectronics) ? 3.5f : 0f)
                + Apt(sg.Technicals) * 1.2f;

            // LifeSupport (normalized, strictly prioritizes high Athletics per user rule #2)
            d.Scores[cg.LifeSupport.IdHash] = athletics * 0.85f + strength * 0.15f + Apt(sg.Suits) * 0.8f;

            // Build
            d.Scores[cg.Build.IdHash] = construction
                + (Perk(sp.ConveyorBuild) ? 4f : 0f)
                + (Perk(sp.CanDemolish) ? 2.5f : 0f)
                + Apt(sg.Building) * 1.2f;

            // Dig
            d.Scores[cg.Dig.IdHash] = digging
                + (Perk(sp.CanDigVeryFirm) ? 2f : 0f)
                + (Perk(sp.CanDigNearlyImpenetrable) ? 2.5f : 0f)
                + (Perk(sp.CanDigSuperDuperHard) ? 3f : 0f)
                + (Perk(sp.CanDigRadioactiveMaterials) ? 2f : 0f)
                + Apt(sg.Mining) * 1.2f;

            // Hauling (normalized so weights sum to 1.0)
            d.Scores[cg.Hauling.IdHash] = strength * 0.72f + athletics * 0.28f
                + (Perk(sp.IncreaseCarryAmountMedium) ? 3.5f : (Perk(sp.IncreaseCarryAmountSmall) ? 2f : 0f))
                + Apt(sg.Hauling) * 1.2f;

            // Basekeeping (normalized so weights sum to 1.0)
            d.Scores[cg.Basekeeping.IdHash] = strength * 0.65f + athletics * 0.35f
                + (Perk(sp.CanDoPlumbing) ? 3.5f : 0f)
                + Apt(sg.Basekeeping) * 1.2f;

            // Toggle (normalized)
            d.Scores[cg.Toggle.IdHash] = athletics * 0.85f + strength * 0.15f;

            // Combat (normalized)
            d.Scores[cg.Combat.IdHash] = digging * 0.60f + athletics * 0.40f
                + (Perk(sp.ExosuitExpertise) ? 2f : 0f);

            // Storage (normalized fallback)
            d.Scores[cg.Storage.IdHash] = strength * 0.70f + athletics * 0.30f + Apt(sg.Hauling) * 0.8f;
        }

        private static void SetTargetIfAllowed(DupeEntry d, ChoreGroup group, int value)
        {
            if (group == null || !group.userPrioritizable || d.Disabled[group.IdHash])
            {
                return;
            }
            d.TargetPriorities[group.IdHash] = value;
        }

        private static int CountEligible(List<DupeEntry> dupes, ChoreGroup group, bool requireQualified)
        {
            if (group == null)
            {
                return 0;
            }
            int count = 0;
            for (int i = 0; i < dupes.Count; i++)
            {
                if (dupes[i].Disabled[group.IdHash])
                {
                    continue;
                }
                if (requireQualified && !dupes[i].Qualified[group.IdHash])
                {
                    continue;
                }
                count++;
            }
            return count;
        }

        private static bool ContainsGroup(ChoreGroup[] groups, ChoreGroup target)
        {
            for (int i = 0; i < groups.Length; i++)
            {
                if (groups[i] == target)
                {
                    return true;
                }
            }
            return false;
        }

        private static Dictionary<HashedString, HashSet<int>> GetOrCreateWorldHistory(int worldId)
        {
            if (!PreviousDynamicOwners.TryGetValue(worldId, out Dictionary<HashedString, HashSet<int>> map))
            {
                map = new Dictionary<HashedString, HashSet<int>>();
                PreviousDynamicOwners[worldId] = map;
            }
            return map;
        }

        private static HashSet<int> GetPrevSet(Dictionary<HashedString, HashSet<int>> prevOwners, HashedString hash)
        {
            if (prevOwners == null)
            {
                return null;
            }
            return prevOwners.TryGetValue(hash, out HashSet<int> set) ? set : null;
        }

        private static void MaybeLogDecisionDump(
            int worldId,
            bool isDynamic,
            WorldFacilityStats fac,
            SmartPriorityWorldReport report,
            int artQuota,
            int rocketQuota,
            int researchQuota,
            Dictionary<HashedString, ChoreGroupDemand> demands,
            string cat1BudgetLog,
            List<string> underfillNotes,
            List<DupeEntry> dupes,
            ChoreGroups cg)
        {
            float now = report.UpdatedAtSimTime;
            if (isDynamic)
            {
                bool hasLoggedBefore = LastDynamicLogTime.TryGetValue(worldId, out float lastTime);
                bool heartbeatDue = !hasLoggedBefore || (now - lastTime) >= DynamicHeartbeatLogInterval;
                if (report.ChangedCells == 0 && report.ShieldedCells == 0 && !heartbeatDue)
                {
                    return;
                }
                LastDynamicLogTime[worldId] = now;
            }

            string worldName = $"world{worldId}";
            if (ClusterManager.Instance != null)
            {
                WorldContainer wc = ClusterManager.Instance.GetWorld(worldId);
                if (wc != null)
                {
                    ClusterGridEntity cge = wc.GetComponent<ClusterGridEntity>();
                    if (cge != null && !string.IsNullOrEmpty(cge.Name))
                    {
                        worldName = CircuitPowerAnalyzer.StripFormatting(cge.Name);
                    }
                    if (wc.IsModuleInterior)
                    {
                        worldName += "[Rocket]";
                    }
                }
            }

            int cycle = GameClock.Instance != null ? GameClock.Instance.GetCycle() + 1 : 0;
            StringBuilder sb = new StringBuilder(4096);
            sb.AppendLine($"[Oni-Utils][SmartPriority] === {(isDynamic ? "DYNAMIC" : "SMART")} world={worldId}({worldName}) cycle={cycle} t={now:F1} dupes={dupes.Count} changed={report.ChangedCells} shielded={report.ShieldedCells} ===");
            sb.AppendLine($"  FAC: farmPlots={fac.EffectiveFarmPlotCount} farmSt={fac.HasFarmStation} pens={fac.CreaturePenCount} ranchBld={fac.RanchStationCount} powerPlants={fac.PowerPlantCount} cookSt={fac.ActiveCookStationCount}/{fac.CookStationCount} resSt={fac.ResearchStationCount} ind={fac.ActiveIndustryMachineCount}/{fac.IndustryMachineCount}");
            sb.AppendLine($"  QUOTA: Art={artQuota} Rock={rocketQuota} Res={researchQuota} Cook={report.CookQuota} Farm={report.FarmQuota} Ranch={report.RanchQuota} Eng={report.EngineerQuota} Life={report.LifeSupportQuota} | {cat1BudgetLog}");
            if (underfillNotes != null && underfillNotes.Count > 0)
            {
                sb.AppendLine($"  UNDERFILL: {string.Join(" ", underfillNotes)}");
            }

            if (isDynamic)
            {
                sb.Append("  DEMAND:");
                bool anyDemand = false;
                foreach (ChoreGroup grp in cg.resources)
                {
                    if (grp == null || !grp.userPrioritizable)
                    {
                        continue;
                    }
                    if (demands.TryGetValue(grp.IdHash, out ChoreGroupDemand d) && d.ExecutableCount > 0)
                    {
                        string maxPStr = d.UnclaimedCount > 0 ? $",maxP={d.MaxUnclaimedPriority}" : string.Empty;
                        sb.Append($" {grp.Id}(exec={d.ExecutableCount},uncl={d.UnclaimedCount},act={d.ActiveCount},urg={d.UrgencyScore:F1}{maxPStr}{(d.HasTopPriority ? ",TOP" : string.Empty)})");
                        anyDemand = true;
                    }
                }
                if (!anyDemand)
                {
                    sb.Append(" none");
                }
                sb.AppendLine();
            }

            ChoreGroup[] orderedCols = BuildOrderedDebugColumns(cg);
            for (int i = 0; i < dupes.Count; i++)
            {
                DupeEntry d = dupes[i];
                string name = d.Identity != null ? d.Identity.GetProperName() : $"#{d.InstanceId}";
                sb.AppendLine($"  DUPE [{name}] cat3={d.Cat3AssignedCount} cat2={d.Cat2PrimaryCount} cap1={GetCapHighCat1(d)} hi1={d.Cat1HighAssigned} flag={d.HasFlagshipCat1} life={d.HasLifeSupportDuty} haul={d.IsHaulerFocus} chore={d.ActiveChoreSummary}");
                sb.AppendLine($"    ATTR: {d.AttrSummary} | PERKS: {d.PerkSummary}");

                sb.Append("    SCORE:");
                for (int c = 0; c < orderedCols.Length; c++)
                {
                    ChoreGroup grp = orderedCols[c];
                    if (grp == null || grp == cg.MedicalAid)
                    {
                        continue;
                    }
                    HashedString h = grp.IdHash;
                    if (d.Disabled[h])
                    {
                        sb.Append($" {ShortGroupTag(grp, cg)}=DIS");
                    }
                    else
                    {
                        sb.Append($" {ShortGroupTag(grp, cg)}={d.Scores[h]:F1}({d.RelScores[h]:+0.0;-0.0;0.0})");
                    }
                }
                sb.AppendLine();

                sb.Append("    PRIO:");
                for (int c = 0; c < orderedCols.Length; c++)
                {
                    ChoreGroup grp = orderedCols[c];
                    if (grp == null)
                    {
                        continue;
                    }
                    HashedString h = grp.IdHash;
                    if (d.Disabled[h])
                    {
                        sb.Append($" {ShortGroupTag(grp, cg)}=DIS");
                        continue;
                    }
                    int cur = d.TargetPriorities.TryGetValue(h, out int tv) ? tv : d.Consumer.GetPersonalPriority(grp);
                    int prev = d.PrevPriorities.TryGetValue(h, out int pv) ? pv : cur;
                    if (prev != cur)
                    {
                        sb.Append($" {ShortGroupTag(grp, cg)}={FormatPrioSym(prev)}->{FormatPrioSym(cur)}");
                    }
                    else
                    {
                        sb.Append($" {ShortGroupTag(grp, cg)}={FormatPrioSym(cur)}");
                    }
                }
                sb.AppendLine();

                if (d.DecisionNotes.Count > 0)
                {
                    sb.AppendLine($"    NOTE: {string.Join(" | ", d.DecisionNotes)}");
                }
            }

            Debug.Log(sb.ToString());
        }

        private static ChoreGroup[] BuildOrderedDebugColumns(ChoreGroups cg)
        {
            if (cg.Rocketry != null)
            {
                return new[]
                {
                    cg.Combat, cg.LifeSupport, cg.Toggle, cg.MedicalAid, cg.Rocketry,
                    cg.Basekeeping, cg.Cook, cg.Art, cg.Research, cg.MachineOperating,
                    cg.Farming, cg.Ranching, cg.Build, cg.Dig, cg.Hauling, cg.Storage
                };
            }

            return new[]
            {
                cg.Combat, cg.LifeSupport, cg.Toggle, cg.MedicalAid,
                cg.Basekeeping, cg.Cook, cg.Art, cg.Research, cg.MachineOperating,
                cg.Farming, cg.Ranching, cg.Build, cg.Dig, cg.Hauling, cg.Storage
            };
        }

        private static string ShortGroupTag(ChoreGroup grp, ChoreGroups cg)
        {
            if (grp == cg.Combat) return "Cbt";
            if (grp == cg.LifeSupport) return "Life";
            if (grp == cg.Toggle) return "Tog";
            if (grp == cg.MedicalAid) return "Med";
            if (cg.Rocketry != null && grp == cg.Rocketry) return "Rock";
            if (grp == cg.Basekeeping) return "Tidy";
            if (grp == cg.Cook) return "Cook";
            if (grp == cg.Art) return "Art";
            if (grp == cg.Research) return "Res";
            if (grp == cg.MachineOperating) return "Op";
            if (grp == cg.Farming) return "Farm";
            if (grp == cg.Ranching) return "Ranch";
            if (grp == cg.Build) return "Bld";
            if (grp == cg.Dig) return "Dig";
            if (grp == cg.Hauling) return "Haul";
            if (grp == cg.Storage) return "Stor";
            return grp.Id;
        }

        private static string FormatPrioSym(int prio)
        {
            switch (prio)
            {
                case 0: return "x";
                case 1: return "vv";
                case 2: return "v";
                case 3: return "-";
                case 4: return "^";
                case 5: return "^^";
                default: return prio.ToString();
            }
        }

        private static void AddToOwnerSet(Dictionary<HashedString, HashSet<int>> map, HashedString hash, int instanceId)
        {
            if (!map.TryGetValue(hash, out HashSet<int> set))
            {
                set = new HashSet<int>();
                map[hash] = set;
            }
            set.Add(instanceId);
        }
    }
}
