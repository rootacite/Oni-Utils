using System;
using System.Collections.Generic;
using Database;
using HarmonyLib;
using Klei.AI;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace OniUtils
{
    public sealed class SmartChoreRoutingParams
    {
        [JsonProperty("personalStepSeconds")]
        public float PersonalStepSeconds { get; set; } = 22.0f;

        [JsonProperty("masterStepSeconds")]
        public float MasterStepSeconds { get; set; } = 10.0f;

        [JsonProperty("travelTimeWeight")]
        public float TravelTimeWeight { get; set; } = 1.0f;

        [JsonProperty("workTimeWeight")]
        public float WorkTimeWeight { get; set; } = 0.45f;

        [JsonProperty("quickJobBonusSeconds")]
        public float QuickJobBonusSeconds { get; set; } = 18.0f;

        [JsonProperty("quickMoveMaxSeconds")]
        public float QuickMoveMaxSeconds { get; set; } = 4.0f;

        [JsonProperty("quickWorkMaxSeconds")]
        public float QuickWorkMaxSeconds { get; set; } = 4.0f;

        [JsonProperty("specialistProtectionSeconds")]
        public float SpecialistProtectionSeconds { get; set; } = 20.0f;

        [JsonProperty("chainHandoffBonusSeconds")]
        public float ChainHandoffBonusSeconds { get; set; } = 80.0f;

        [JsonProperty("chainLocalityBonusSeconds")]
        public float ChainLocalityBonusSeconds { get; set; } = 24.0f;

        [JsonProperty("chainRadiusTiles")]
        public int ChainRadiusTiles { get; set; } = 5;

        [JsonProperty("chainMemoryWindowSeconds")]
        public float ChainMemoryWindowSeconds { get; set; } = 8.0f;

        [JsonProperty("chainReservationTtlSeconds")]
        public float ChainReservationTtlSeconds { get; set; } = 6.0f;

        [JsonProperty("chainBuildMaxWorkSeconds")]
        public float ChainBuildMaxWorkSeconds { get; set; } = 20.0f;

        [JsonProperty("localMaterialRadius")]
        public int LocalMaterialRadius { get; set; } = 6;

        [JsonProperty("localMaterialMinCostSavings")]
        public int LocalMaterialMinCostSavings { get; set; } = 2;

        [JsonProperty("agingStartSeconds")]
        public float AgingStartSeconds { get; set; } = 30.0f;

        [JsonProperty("agingSecondsPerSecond")]
        public float AgingSecondsPerSecond { get; set; } = 0.15f;

        [JsonProperty("agingMaxBonusSeconds")]
        public float AgingMaxBonusSeconds { get; set; } = 35.0f;

        [JsonProperty("longContinuousWorkSeconds")]
        public float LongContinuousWorkSeconds { get; set; } = 25.0f;
    }

    public enum ChainWorkKind
    {
        Dig,
        Deconstruct,
        BuildFetch,
        Build
    }

    public sealed class DupeChainMemory
    {
        [JsonProperty("dupeInstanceId")]
        public int DupeInstanceId { get; set; }

        [JsonProperty("dupeName")]
        public string DupeName { get; set; }

        [JsonProperty("worldId")]
        public int WorldId { get; set; }

        [JsonProperty("cell")]
        public int Cell { get; set; }

        [JsonProperty("kind")]
        public ChainWorkKind Kind { get; set; }

        [JsonProperty("recordedSimTime")]
        public float RecordedSimTime { get; set; }
    }

    public sealed class TargetReservation
    {
        [JsonProperty("targetInstanceId")]
        public int TargetInstanceId { get; set; }

        [JsonProperty("targetName")]
        public string TargetName { get; set; }

        [JsonProperty("ownerDupeId")]
        public int OwnerDupeId { get; set; }

        [JsonProperty("ownerName")]
        public string OwnerName { get; set; }

        [JsonProperty("worldId")]
        public int WorldId { get; set; }

        [JsonProperty("cell")]
        public int Cell { get; set; }

        [JsonProperty("allowFetch")]
        public bool AllowFetch { get; set; }

        [JsonProperty("allowBuild")]
        public bool AllowBuild { get; set; }

        [JsonProperty("allowDig")]
        public bool AllowDig { get; set; }

        [JsonProperty("allowDeconstruct")]
        public bool AllowDeconstruct { get; set; }

        [JsonProperty("reason")]
        public string Reason { get; set; }

        [JsonProperty("createdSimTime")]
        public float CreatedSimTime { get; set; }

        [JsonProperty("expireSimTime")]
        public float ExpireSimTime { get; set; }
    }

    public sealed class RoutingCandidateSnapshot
    {
        [JsonProperty("choreId")]
        public int ChoreId { get; set; }

        [JsonProperty("choreType")]
        public string ChoreType { get; set; }

        [JsonProperty("target")]
        public string Target { get; set; }

        [JsonProperty("band")]
        public int Band { get; set; }

        [JsonProperty("utility")]
        public float Utility { get; set; }

        [JsonProperty("personal")]
        public int Personal { get; set; }

        [JsonProperty("master")]
        public int Master { get; set; }

        [JsonProperty("tMove")]
        public float TMove { get; set; }

        [JsonProperty("tWork")]
        public float TWork { get; set; }

        [JsonProperty("bSpec")]
        public float BSpec { get; set; }

        [JsonProperty("bQuick")]
        public float BQuick { get; set; }

        [JsonProperty("bChain")]
        public float BChain { get; set; }

        [JsonProperty("bAge")]
        public float BAge { get; set; }

        [JsonProperty("reserved")]
        public string ReservedStatus { get; set; }
    }

    public sealed class RoutingDecisionRecord
    {
        [JsonProperty("simTime")]
        public float SimTime { get; set; }

        [JsonProperty("cycle")]
        public int Cycle { get; set; }

        [JsonProperty("dupeName")]
        public string DupeName { get; set; }

        [JsonProperty("worldId")]
        public int WorldId { get; set; }

        [JsonProperty("candidateCount")]
        public int CandidateCount { get; set; }

        [JsonProperty("changedFromVanilla")]
        public bool ChangedFromVanilla { get; set; }

        [JsonProperty("vanillaTop")]
        public string VanillaTop { get; set; }

        [JsonProperty("chosen")]
        public string Chosen { get; set; }

        [JsonProperty("topCandidates")]
        public List<RoutingCandidateSnapshot> TopCandidates { get; set; }
    }

    public sealed class RecallDebugEvent
    {
        [JsonProperty("simTime")]
        public float SimTime { get; set; }

        [JsonProperty("dupe")]
        public string DupeName { get; set; }

        [JsonProperty("targetCell")]
        public int TargetCell { get; set; }

        [JsonProperty("distToTarget")]
        public int DistToTarget { get; set; }

        [JsonProperty("chore")]
        public string ChoreLabel { get; set; }

        [JsonProperty("outcome")]
        public string Outcome { get; set; }

        [JsonProperty("reason")]
        public string Reason { get; set; }
    }

    /// <summary>
    /// Smart Chore Routing MVP:
    /// - Layer 1: Continuous utility scoring (priority-to-seconds budget, true PathGrid-scaled travel time, work time, quick-job bonus, aging, specialist protection).
    /// - Layer 3: Full bidirectional Dig / Deconstruct / BuildFetch / Build craft-chain stickiness, short-TTL soft target reservations, safe empty-handed chain recall, and local material pickup preference.
    /// </summary>
    internal static class SmartChoreRouter
    {
        private const int DecisionBufferCapacity = 200;
        private const int RecallEventBufferCapacity = 30;
        private const int MaxFirstSeenEntries = 4000;
        private const float PruneIntervalSeconds = 30.0f;
        private const float PathGridCostPerTile = 10.0f;
        private const int NearbyOverrideCostThreshold = 40; // 4 tiles in PathGrid units
        private const float BaseMoveTilesPerSec = 2.0f;
        private const float RecentWorkRecallWindowSeconds = 7.0f;
        private const int RecentWorkMatchRadiusTiles = 3;
        private const int RecallMaxDistanceTiles = 15;
        private const int CurrentTargetMinDistanceTiles = 6;
        private const int SameAreaDeliverySkipTiles = 3;
        private const float MinSanitizedFloat = -1e9f;
        private const float MaxSanitizedFloat = 1e9f;

        private struct ScoredContext
        {
            public Chore.Precondition.Context Context;
            public int Band;
            public float Utility;
            public int ChoreId;
            public float TMove;
            public float TWork;
            public float BSpec;
            public float BQuick;
            public float BChain;
            public float BAge;
            public string ReservedStatus;
        }

        private static readonly HashSet<string> SpecialistGroupIds = new HashSet<string>(StringComparer.Ordinal)
        {
            "Cook",
            "Farming",
            "Ranching",
            "MachineOperating",
            "Research",
            "Art",
            "Rocketry"
        };

        private static readonly HashSet<string> ChainStickyChoreTypes = new HashSet<string>(StringComparer.Ordinal)
        {
            "Dig",
            "BuildDig",
            "BuildUproot",
            "BuildFetch",
            "Build",
            "Deconstruct",
            "Mop",
            "Repair",
            "EmptyPipe",
            "Disinfect",
            "Toggle"
        };

        private static readonly ObjectLayer[] ConstructableLayers =
        {
            ObjectLayer.Building,
            ObjectLayer.FoundationTile,
            ObjectLayer.ReplacementTile
        };

        private static readonly CellOffset[] CrossOffsets =
        {
            new CellOffset(0, 0),
            new CellOffset(1, 0),
            new CellOffset(-1, 0),
            new CellOffset(0, 1),
            new CellOffset(0, -1)
        };

        public static SmartChoreRoutingParams Params { get; } = new SmartChoreRoutingParams();

        private static readonly Dictionary<int, DupeChainMemory> ChainMemories = new Dictionary<int, DupeChainMemory>();
        private static readonly Dictionary<int, TargetReservation> Reservations = new Dictionary<int, TargetReservation>();
        private static readonly Dictionary<int, float> ChoreFirstSeen = new Dictionary<int, float>();
        private static readonly Queue<RoutingDecisionRecord> DecisionRing = new Queue<RoutingDecisionRecord>(DecisionBufferCapacity);
        private static readonly Queue<RecallDebugEvent> RecallEventRing = new Queue<RecallDebugEvent>(RecallEventBufferCapacity);
        private static readonly List<Pickupable> LocalPickupCandidates = new List<Pickupable>(32);

        private static ScoredContext[] sortBuffer = new ScoredContext[64];
        private static float lastPruneSimTime = -100f;

        // Tracks the Duplicant currently inside FetchAreaChore.StatesInstance.DeliverComplete
        internal static GameObject ActiveDeliverer;

        // Telemetry counters
        public static long TotalEvaluations { get; private set; }
        public static long ReorderedDecisions { get; private set; }
        public static long LocalMaterialOverrides { get; private set; }
        public static long ChainHandoffHits { get; private set; }
        public static long SoftReservationYields { get; private set; }
        public static long ChainRecalls { get; private set; }

        public static int ActiveReservationsCount => Reservations.Count;

        public static void Reset()
        {
            ChainMemories.Clear();
            Reservations.Clear();
            ChoreFirstSeen.Clear();
            DecisionRing.Clear();
            RecallEventRing.Clear();
            LocalPickupCandidates.Clear();
            ActiveDeliverer = null;
            lastPruneSimTime = -100f;
            ResetStatsOnly();
        }

        public static void ResetStatsOnly()
        {
            TotalEvaluations = 0;
            ReorderedDecisions = 0;
            LocalMaterialOverrides = 0;
            ChainHandoffHits = 0;
            SoftReservationYields = 0;
            ChainRecalls = 0;
            DecisionRing.Clear();
            RecallEventRing.Clear();
        }

        public static void ApplyParamPatch(JObject body)
        {
            if (body == null) return;

            Params.PersonalStepSeconds = ReadFloat(body, "personalStepSeconds", Params.PersonalStepSeconds, 0f, 300f);
            Params.MasterStepSeconds = ReadFloat(body, "masterStepSeconds", Params.MasterStepSeconds, 0f, 200f);
            Params.TravelTimeWeight = ReadFloat(body, "travelTimeWeight", Params.TravelTimeWeight, 0f, 20f);
            Params.WorkTimeWeight = ReadFloat(body, "workTimeWeight", Params.WorkTimeWeight, 0f, 20f);
            Params.QuickJobBonusSeconds = ReadFloat(body, "quickJobBonusSeconds", Params.QuickJobBonusSeconds, 0f, 200f);
            Params.QuickMoveMaxSeconds = ReadFloat(body, "quickMoveMaxSeconds", Params.QuickMoveMaxSeconds, 0f, 60f);
            Params.QuickWorkMaxSeconds = ReadFloat(body, "quickWorkMaxSeconds", Params.QuickWorkMaxSeconds, 0f, 60f);
            Params.SpecialistProtectionSeconds = ReadFloat(body, "specialistProtectionSeconds", Params.SpecialistProtectionSeconds, 0f, 200f);
            Params.ChainHandoffBonusSeconds = ReadFloat(body, "chainHandoffBonusSeconds", Params.ChainHandoffBonusSeconds, 0f, 500f);
            Params.ChainLocalityBonusSeconds = ReadFloat(body, "chainLocalityBonusSeconds", Params.ChainLocalityBonusSeconds, 0f, 200f);
            Params.ChainRadiusTiles = ReadInt(body, "chainRadiusTiles", Params.ChainRadiusTiles, 1, 20);
            Params.ChainMemoryWindowSeconds = ReadFloat(body, "chainMemoryWindowSeconds", Params.ChainMemoryWindowSeconds, 0f, 60f);
            Params.ChainReservationTtlSeconds = ReadFloat(body, "chainReservationTtlSeconds", Params.ChainReservationTtlSeconds, 0f, 30f);
            Params.ChainBuildMaxWorkSeconds = ReadFloat(body, "chainBuildMaxWorkSeconds", Params.ChainBuildMaxWorkSeconds, 1f, 120f);
            Params.LocalMaterialRadius = ReadInt(body, "localMaterialRadius", Params.LocalMaterialRadius, 1, 16);
            Params.LocalMaterialMinCostSavings = ReadInt(body, "localMaterialMinCostSavings", Params.LocalMaterialMinCostSavings, 0, 100);
            Params.AgingStartSeconds = ReadFloat(body, "agingStartSeconds", Params.AgingStartSeconds, 0f, 600f);
            Params.AgingSecondsPerSecond = ReadFloat(body, "agingSecondsPerSecond", Params.AgingSecondsPerSecond, 0f, 10f);
            Params.AgingMaxBonusSeconds = ReadFloat(body, "agingMaxBonusSeconds", Params.AgingMaxBonusSeconds, 0f, 300f);
            Params.LongContinuousWorkSeconds = ReadFloat(body, "longContinuousWorkSeconds", Params.LongContinuousWorkSeconds, 1f, 300f);

            DebugBridgeLogBuffer.Add("routing", "Updated SmartChoreRoutingParams via debug endpoint.");
        }

        private static float ReadFloat(JObject body, string key, float fallback, float minVal, float maxVal)
        {
            JToken tok = body[key];
            if (tok == null) return fallback;
            float val = tok.Value<float>();
            if (float.IsNaN(val) || float.IsInfinity(val)) return fallback;
            return Mathf.Clamp(val, minVal, maxVal);
        }

        private static int ReadInt(JObject body, string key, int fallback, int minVal, int maxVal)
        {
            JToken tok = body[key];
            if (tok == null) return fallback;
            return Mathf.Clamp(tok.Value<int>(), minVal, maxVal);
        }

        private static float GetNowSimTime()
        {
            return GameClock.Instance != null ? GameClock.Instance.GetTime() : Time.unscaledTime;
        }

        private static int GetCurrentCycle()
        {
            return GameClock.Instance != null ? GameClock.Instance.GetCycle() + 1 : 0;
        }

        private static float Sanitize(float v)
        {
            if (float.IsNaN(v)) return 0f;
            if (float.IsPositiveInfinity(v) || v > MaxSanitizedFloat) return MaxSanitizedFloat;
            if (float.IsNegativeInfinity(v) || v < MinSanitizedFloat) return MinSanitizedFloat;
            return v;
        }

        private static void PruneIfNeeded(float now)
        {
            if (now - lastPruneSimTime < PruneIntervalSeconds && ChoreFirstSeen.Count <= MaxFirstSeenEntries)
            {
                return;
            }
            lastPruneSimTime = now;

            if (ChoreFirstSeen.Count > MaxFirstSeenEntries)
            {
                float cutoff = now - 600f;
                List<int> removeKeys = null;
                foreach (KeyValuePair<int, float> kv in ChoreFirstSeen)
                {
                    if (kv.Value < cutoff)
                    {
                        if (removeKeys == null) removeKeys = new List<int>();
                        removeKeys.Add(kv.Key);
                    }
                }
                if (removeKeys != null)
                {
                    for (int i = 0; i < removeKeys.Count; i++)
                    {
                        ChoreFirstSeen.Remove(removeKeys[i]);
                    }
                }
                if (ChoreFirstSeen.Count > MaxFirstSeenEntries)
                {
                    ChoreFirstSeen.Clear();
                }
            }

            if (ChainMemories.Count > 0)
            {
                float memCutoff = now - Mathf.Max(Params.ChainMemoryWindowSeconds, 10f);
                List<int> deadMem = null;
                foreach (KeyValuePair<int, DupeChainMemory> kv in ChainMemories)
                {
                    if (kv.Value.RecordedSimTime < memCutoff)
                    {
                        if (deadMem == null) deadMem = new List<int>();
                        deadMem.Add(kv.Key);
                    }
                }
                if (deadMem != null)
                {
                    for (int i = 0; i < deadMem.Count; i++)
                    {
                        ChainMemories.Remove(deadMem[i]);
                    }
                }
            }

            if (Reservations.Count > 0)
            {
                List<int> deadRes = null;
                foreach (KeyValuePair<int, TargetReservation> kv in Reservations)
                {
                    if (now > kv.Value.ExpireSimTime)
                    {
                        if (deadRes == null) deadRes = new List<int>();
                        deadRes.Add(kv.Key);
                    }
                }
                if (deadRes != null)
                {
                    for (int i = 0; i < deadRes.Count; i++)
                    {
                        Reservations.Remove(deadRes[i]);
                    }
                }
            }
        }

        private static bool IsLiveDuplicant(GameObject go, out ChoreConsumer consumer, out MinionIdentity identity)
        {
            consumer = null;
            identity = null;
            if (go == null) return false;
            if (go.HasTag(GameTags.Dead)) return false;
            identity = go.GetComponent<MinionIdentity>();
            if (identity == null) return false;
            consumer = go.GetComponent<ChoreConsumer>();
            return consumer != null;
        }

        private static bool IsDupeAllowedWork(GameObject go)
        {
            if (go == null) return false;
            WorldContainer world = go.GetMyWorld();
            if (world == null) return false;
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

        private static bool CanDupeDoGroup(ChoreConsumer consumer, ChoreGroup group)
        {
            if (consumer == null || group == null) return false;
            if (consumer.GetPersonalPriority(group) <= 0) return false;
            return consumer.IsPermittedByTraits(group) && consumer.IsPermittedByUser(group);
        }

        private static float GetMoveSpeedTilesPerSec(GameObject dupeGo)
        {
            if (dupeGo == null) return BaseMoveTilesPerSec;
            Klei.AI.Attributes attrs = dupeGo.GetAttributes();
            if (attrs != null)
            {
                AttributeInstance ath = attrs.Get("Athletics");
                if (ath != null)
                {
                    float bonus = Mathf.Max(-0.5f, ath.GetTotalValue() * 0.1f);
                    return BaseMoveTilesPerSec * (1f + bonus);
                }
            }
            return BaseMoveTilesPerSec;
        }

        private static float ComputeEffectiveMoveSeconds(Chore.Precondition.Context ctx, ChoreConsumerState state, float moveSpeed)
        {
            float effectiveCost = Math.Max(0f, ctx.cost);

            if (ctx.chore is FetchChore fc && fc.destination != null && ctx.data is Pickupable p && state?.navigator != null)
            {
                int costDupeToPickup = state.navigator.GetNavigationCost(p);
                float pickupToDestCost = Manhattan(Grid.PosToCell(p), Grid.PosToCell(fc.destination)) * 11f;
                if (costDupeToPickup >= 0)
                {
                    effectiveCost = costDupeToPickup + pickupToDestCost;
                }
                else
                {
                    effectiveCost = Math.Max(0f, ctx.cost) * 0.5f + pickupToDestCost;
                }
            }

            return (effectiveCost / PathGridCostPerTile) / moveSpeed;
        }

        private static float EstimateChoreWorkTime(Chore chore, WorkerBase worker)
        {
            if (chore == null || chore.gameObject == null)
            {
                return Params.LongContinuousWorkSeconds * 0.5f;
            }

            string ctId = chore.choreType != null ? chore.choreType.Id : string.Empty;
            if (ctId == "BuildFetch" || ctId == "StorageFetch" || ctId == "Fetch" || ctId == "FetchCritical" || ctId == "FoodFetch" || ctId == "FabricateFetch" || ctId == "FarmFetch" || ctId == "RanchFetch" || ctId == "DoctorFetch" || ctId == "PowerFetch")
            {
                return 1.5f;
            }

            Diggable dig = chore.gameObject.GetComponent<Diggable>();
            if (dig != null)
            {
                float approx = dig.GetApproximateDigTime();
                if (!float.IsNaN(approx) && !float.IsInfinity(approx) && approx >= 0f)
                {
                    float remaining = approx * Mathf.Clamp01(1f - dig.GetPercentComplete());
                    float eff = SafeGetEfficiency(dig, worker);
                    return Mathf.Min(Params.LongContinuousWorkSeconds, remaining / eff);
                }
            }

            Workable workable = chore.gameObject.GetComponent<Workable>();
            if (workable != null)
            {
                float wt = workable.WorkTimeRemaining;
                if (float.IsInfinity(wt) || float.IsNaN(wt) || wt <= 0f)
                {
                    wt = workable.GetWorkTime();
                }

                if (float.IsInfinity(wt) || float.IsNaN(wt) || wt <= 0f || wt > 600f)
                {
                    return Params.LongContinuousWorkSeconds;
                }

                float eff = SafeGetEfficiency(workable, worker);
                return Mathf.Min(Params.LongContinuousWorkSeconds, wt / eff);
            }

            return 4.0f;
        }

        private static float EstimateBuildWorkTime(GameObject dupeGo, Constructable constructable)
        {
            if (constructable == null) return 999f;
            float wt = constructable.WorkTimeRemaining;
            if (float.IsInfinity(wt) || float.IsNaN(wt) || wt <= 0f)
            {
                wt = constructable.GetWorkTime();
            }
            if (float.IsInfinity(wt) || float.IsNaN(wt) || wt <= 0f)
            {
                wt = 4.0f;
            }
            WorkerBase worker = dupeGo != null ? dupeGo.GetComponent<WorkerBase>() : null;
            float eff = SafeGetEfficiency(constructable, worker);
            return wt / eff;
        }

        private static float SafeGetEfficiency(Workable workable, WorkerBase worker)
        {
            if (workable == null || worker == null) return 1.0f;
            try
            {
                float eff = workable.GetEfficiencyMultiplier(worker);
                if (float.IsNaN(eff) || float.IsInfinity(eff) || eff <= 0.1f)
                {
                    return 1.0f;
                }
                return eff;
            }
            catch
            {
                return 1.0f;
            }
        }

        private static int Manhattan(int cellA, int cellB)
        {
            if (!Grid.IsValidCell(cellA) || !Grid.IsValidCell(cellB))
            {
                return 9999;
            }
            Grid.CellToXY(cellA, out int ax, out int ay);
            Grid.CellToXY(cellB, out int bx, out int by);
            return Math.Abs(ax - bx) + Math.Abs(ay - by);
        }

        private static bool IsSpecialistChore(Chore chore)
        {
            ChoreGroup[] groups = chore?.choreType?.groups;
            if (groups == null) return false;
            for (int i = 0; i < groups.Length; i++)
            {
                if (groups[i] != null && SpecialistGroupIds.Contains(groups[i].Id))
                {
                    return true;
                }
            }
            return false;
        }

        private static int BaseBandForClass(PriorityScreen.PriorityClass pc)
        {
            switch (pc)
            {
                case PriorityScreen.PriorityClass.compulsory: return 4;
                case PriorityScreen.PriorityClass.topPriority: return 3;
                case PriorityScreen.PriorityClass.personalNeeds: return 2;
                case PriorityScreen.PriorityClass.high: return 1;
                case PriorityScreen.PriorityClass.basic: return 0;
                case PriorityScreen.PriorityClass.idle: return -2;
                default: return 0;
            }
        }

        private static bool ReservationMatchesChoreType(TargetReservation res, string ctId)
        {
            if (res == null || string.IsNullOrEmpty(ctId)) return false;
            if (ctId == "BuildFetch") return res.AllowFetch;
            if (ctId == "Build") return res.AllowBuild;
            if (ctId == "Dig" || ctId == "BuildDig") return res.AllowDig;
            if (ctId == "Deconstruct") return res.AllowDeconstruct;
            return false;
        }

        private static bool ValidateReservation(TargetReservation res, float now)
        {
            if (res == null) return false;
            if (now > res.ExpireSimTime) return false;

            GameObject ownerGo = FindLiveDupeById(res.OwnerDupeId);
            if (ownerGo == null || ownerGo.HasTag(GameTags.Dead))
            {
                return false;
            }

            if (ownerGo.GetMyWorldId() != res.WorldId)
            {
                return false;
            }

            if (!IsDupeAllowedWork(ownerGo))
            {
                return false;
            }

            StaminaMonitor.Instance stamina = ownerGo.GetSMI<StaminaMonitor.Instance>();
            if (stamina != null && stamina.IsInsideState(stamina.sm.sleepy.sleeping))
            {
                return false;
            }

            int ownerCell = Grid.PosToCell(ownerGo);
            int dist = Manhattan(ownerCell, res.Cell);
            if (dist > 12)
            {
                ChoreDriver drv = ownerGo.GetComponent<ChoreDriver>();
                Chore cur = drv != null ? drv.GetCurrentChore() : null;
                if (cur != null && cur.gameObject != null && cur.gameObject.GetInstanceID() != res.TargetInstanceId)
                {
                    return false;
                }
            }

            return true;
        }

        private static void RecordChainMemory(GameObject dupeGo, int cell, ChainWorkKind kind)
        {
            if (!IsLiveDuplicant(dupeGo, out _, out MinionIdentity mi))
            {
                return;
            }

            int dupeId = dupeGo.GetInstanceID();
            ChainMemories[dupeId] = new DupeChainMemory
            {
                DupeInstanceId = dupeId,
                DupeName = mi.GetProperName(),
                WorldId = dupeGo.GetMyWorldId(),
                Cell = cell,
                Kind = kind,
                RecordedSimTime = GetNowSimTime()
            };
        }

        private static void CreateReservation(
            GameObject targetGo,
            GameObject ownerGo,
            string ownerName,
            int cell,
            bool allowFetch,
            bool allowBuild,
            bool allowDig,
            bool allowDeconstruct,
            string reason)
        {
            if (targetGo == null || ownerGo == null) return;
            if (!allowFetch && !allowBuild && !allowDig && !allowDeconstruct) return;

            if (targetGo.TryGetComponent<KPrefabID>(out KPrefabID targetPid))
            {
                if (PriorityDagManager.HasAnyBlockedNodes && PriorityDagManager.IsNodeBlockedThreadSafe(targetPid.InstanceID))
                {
                    allowBuild = false;
                    allowDig = false;
                    allowDeconstruct = false;
                    if (!allowFetch)
                    {
                        return;
                    }
                }
            }

            if (ownerGo.TryGetComponent<KPrefabID>(out KPrefabID ownerPid)
                && PriorityDagManager.HasActiveContinuityLeaseForOther(targetGo, ownerPid.InstanceID))
            {
                return;
            }

            float now = GetNowSimTime();
            int targetId = targetGo.GetInstanceID();
            Reservations[targetId] = new TargetReservation
            {
                TargetInstanceId = targetId,
                TargetName = targetGo.name,
                OwnerDupeId = ownerGo.GetInstanceID(),
                OwnerName = ownerName,
                WorldId = targetGo.GetMyWorldId(),
                Cell = cell,
                AllowFetch = allowFetch,
                AllowBuild = allowBuild,
                AllowDig = allowDig,
                AllowDeconstruct = allowDeconstruct,
                Reason = reason,
                CreatedSimTime = now,
                ExpireSimTime = now + Params.ChainReservationTtlSeconds
            };
        }

        private static void ReserveNearbyPendingTargets(GameObject dupeGo, ChoreConsumer consumer, MinionIdentity mi, int cell, string reasonPrefix)
        {
            ChoreGroups cg = Db.Get().ChoreGroups;
            bool canHaul = CanDupeDoGroup(consumer, cg.Hauling);
            bool canBuild = CanDupeDoGroup(consumer, cg.Build);
            bool canDig = CanDupeDoGroup(consumer, cg.Dig);
            if (!canHaul && !canBuild && !canDig)
            {
                return;
            }

            for (int o = 0; o < CrossOffsets.Length; o++)
            {
                int checkCell = Grid.OffsetCell(cell, CrossOffsets[o]);
                if (!Grid.IsValidCell(checkCell)) continue;

                for (int l = 0; l < ConstructableLayers.Length; l++)
                {
                    GameObject obj = Grid.Objects[checkCell, (int)ConstructableLayers[l]];
                    if (obj == null) continue;

                    Constructable constructable = obj.GetComponent<Constructable>();
                    if (constructable != null && (canHaul || canBuild))
                    {
                        bool allowBuild = canBuild && EstimateBuildWorkTime(dupeGo, constructable) <= Params.ChainBuildMaxWorkSeconds;
                        CreateReservation(obj, dupeGo, mi.GetProperName(), checkCell, canHaul, allowBuild, false, false, $"{reasonPrefix}ToConstructable");
                    }

                    Deconstructable deconstructable = obj.GetComponent<Deconstructable>();
                    if (deconstructable != null && canBuild && deconstructable.IsMarkedForDeconstruction())
                    {
                        CreateReservation(obj, dupeGo, mi.GetProperName(), checkCell, false, false, false, true, $"{reasonPrefix}ToDeconstruct");
                    }
                }

                if (canDig)
                {
                    Diggable nearbyDig = Diggable.GetDiggable(checkCell);
                    if (nearbyDig != null && nearbyDig.gameObject != null)
                    {
                        CreateReservation(nearbyDig.gameObject, dupeGo, mi.GetProperName(), checkCell, false, false, true, false, $"{reasonPrefix}ToDig");
                    }
                }
            }
        }

        private static DupeChainMemory FindRecentWorkerForNewTarget(int targetCell, int worldId, ChoreGroup requiredGroup, ChoreGroup altGroup, out GameObject dupeGo, out ChoreConsumer consumer)
        {
            dupeGo = null;
            consumer = null;
            if (ChainMemories.Count == 0)
            {
                return null;
            }

            float now = GetNowSimTime();
            DupeChainMemory bestMem = null;
            int bestDist = int.MaxValue;
            GameObject bestDupe = null;
            ChoreConsumer bestConsumer = null;

            foreach (KeyValuePair<int, DupeChainMemory> kv in ChainMemories)
            {
                DupeChainMemory mem = kv.Value;
                if (mem.WorldId != worldId) continue;
                if (now - mem.RecordedSimTime > RecentWorkRecallWindowSeconds) continue;

                int dist = Manhattan(mem.Cell, targetCell);
                if (dist > RecentWorkMatchRadiusTiles || dist >= bestDist) continue;

                GameObject candidateGo = FindLiveDupeById(mem.DupeInstanceId);
                if (!IsLiveDuplicant(candidateGo, out ChoreConsumer candConsumer, out _)) continue;
                if (!IsDupeAllowedWork(candidateGo)) continue;

                bool ok = CanDupeDoGroup(candConsumer, requiredGroup) || (altGroup != null && CanDupeDoGroup(candConsumer, altGroup));
                if (!ok) continue;

                bestDist = dist;
                bestMem = mem;
                bestDupe = candidateGo;
                bestConsumer = candConsumer;
            }

            dupeGo = bestDupe;
            consumer = bestConsumer;
            return bestMem;
        }

        private static void RecordRecallEvent(string dupeName, int targetCell, int dist, string choreLabel, string outcome, string reason)
        {
            if (RecallEventRing.Count >= RecallEventBufferCapacity)
            {
                RecallEventRing.Dequeue();
            }
            RecallEventRing.Enqueue(new RecallDebugEvent
            {
                SimTime = (float)Math.Round(GetNowSimTime(), 2),
                DupeName = dupeName ?? "?",
                TargetCell = targetCell,
                DistToTarget = dist,
                ChoreLabel = choreLabel ?? "none",
                Outcome = outcome,
                Reason = reason ?? ""
            });
        }

        private static void TryRecallRecentWorker(GameObject dupeGo, int targetCell, string reason)
        {
            if (dupeGo == null || !Grid.IsValidCell(targetCell))
            {
                return;
            }

            MinionIdentity mi = dupeGo.GetComponent<MinionIdentity>();
            string name = mi != null ? mi.GetProperName() : dupeGo.name;
            if (dupeGo.HasTag(GameTags.Dead))
            {
                RecordRecallEvent(name, targetCell, -1, "none", "skip", "dead");
                return;
            }

            int dupeCell = Grid.PosToCell(dupeGo);
            int distToTarget = Manhattan(dupeCell, targetCell);
            if (distToTarget > RecallMaxDistanceTiles)
            {
                RecordRecallEvent(name, targetCell, distToTarget, "none", "skip", $"dist>{RecallMaxDistanceTiles}");
                return;
            }

            StaminaMonitor.Instance stamina = dupeGo.GetSMI<StaminaMonitor.Instance>();
            if (stamina != null && stamina.IsInsideState(stamina.sm.sleepy.sleeping))
            {
                RecordRecallEvent(name, targetCell, distToTarget, "sleep", "skip", "sleeping");
                return;
            }

            if (!IsDupeAllowedWork(dupeGo))
            {
                RecordRecallEvent(name, targetCell, distToTarget, "schedule", "skip", "offDuty");
                return;
            }

            ChoreDriver driver = dupeGo.GetComponent<ChoreDriver>();
            if (driver == null)
            {
                RecordRecallEvent(name, targetCell, distToTarget, "none", "skip", "noDriver");
                return;
            }

            Chore cur = driver.GetCurrentChore();
            if (cur == null)
            {
                RecordRecallEvent(name, targetCell, distToTarget, "idle", "skip", "alreadyIdle");
                return;
            }

            string curLabel = $"{cur.choreType?.Id}@{cur.gameObject?.name}";
            if (cur.masterPriority.priority_class != PriorityScreen.PriorityClass.basic)
            {
                RecordRecallEvent(name, targetCell, distToTarget, curLabel, "skip", $"class={cur.masterPriority.priority_class}");
                return;
            }

            if (PriorityDagManager.IsDuplicantOnDagContinuity(dupeGo, cur) || PriorityDagManager.HasOutgoingEdges(cur))
            {
                RecordRecallEvent(name, targetCell, distToTarget, curLabel, "skip", "dagProtected");
                return;
            }

            Navigator nav = dupeGo.GetComponent<Navigator>();
            if (nav == null || !nav.IsMoving())
            {
                RecordRecallEvent(name, targetCell, distToTarget, curLabel, "skip", "notMoving");
                return;
            }

            if (cur is FetchAreaChore fac)
            {
                // Safe empty-handed recall only while moving toward pickup with an empty storage
                if (!fac.IsFetching || fac.IsDelivering || fac.smi == null || !fac.smi.IsInsideState(fac.smi.sm.fetching.movetopickupable))
                {
                    RecordRecallEvent(name, targetCell, distToTarget, curLabel, "skip", "fetchNotMovingToPickup");
                    return;
                }

                Storage dupeStorage = dupeGo.GetComponent<Storage>();
                if (dupeStorage != null && !dupeStorage.IsEmpty())
                {
                    RecordRecallEvent(name, targetCell, distToTarget, curLabel, "skip", "storageNotEmpty");
                    return;
                }

                List<FetchAreaChore.StatesInstance.Delivery> deliveries = fac.smi.deliveries;
                if (deliveries != null)
                {
                    for (int i = 0; i < deliveries.Count; i++)
                    {
                        Storage dest = deliveries[i].destination;
                        if (dest != null && Manhattan(Grid.PosToCell(dest), targetCell) <= SameAreaDeliverySkipTiles)
                        {
                            RecordRecallEvent(name, targetCell, distToTarget, curLabel, "skip", "alreadyDeliveringNearby");
                            return;
                        }
                    }
                }

                GameObject fetchTarget = fac.GetFetchTarget;
                if (fetchTarget == null)
                {
                    RecordRecallEvent(name, targetCell, distToTarget, curLabel, "skip", "noFetchTarget");
                    return;
                }

                int distToPickup = Manhattan(dupeCell, Grid.PosToCell(fetchTarget));
                if (distToPickup <= CurrentTargetMinDistanceTiles)
                {
                    RecordRecallEvent(name, targetCell, distToTarget, curLabel, "skip", $"pickupClose({distToPickup})");
                    return;
                }
            }
            else if (cur is FetchChore)
            {
                RecordRecallEvent(name, targetCell, distToTarget, curLabel, "skip", "rawFetchChore");
                return;
            }
            else
            {
                GameObject curTargetGo = (!cur.target.isNull && cur.target.gameObject != null) ? cur.target.gameObject : cur.gameObject;
                if (curTargetGo == null)
                {
                    RecordRecallEvent(name, targetCell, distToTarget, curLabel, "skip", "noCurTarget");
                    return;
                }

                int curTargetCell = Grid.PosToCell(curTargetGo);
                int distToCur = Manhattan(dupeCell, curTargetCell);
                if (distToCur <= CurrentTargetMinDistanceTiles)
                {
                    RecordRecallEvent(name, targetCell, distToTarget, curLabel, "skip", $"curTargetClose({distToCur})");
                    return;
                }
            }

            driver.StopChore();
            ChainRecalls++;
            RecordRecallEvent(name, targetCell, distToTarget, curLabel, "recalled", reason);
            DebugBridgeLogBuffer.Add("routing", $"ChainRecall {name} (dist={distToTarget}) from {curLabel} -> cell {targetCell} ({reason})");
        }

        internal static void OnDigCompleted(Diggable diggable, WorkerBase worker)
        {
            if (!ModConfig.Current.EnableSmartChoreRouting || diggable == null || worker == null)
            {
                return;
            }

            GameObject dupeGo = worker.gameObject;
            if (!IsLiveDuplicant(dupeGo, out ChoreConsumer consumer, out MinionIdentity mi))
            {
                return;
            }

            int cell = diggable.GetCell();
            if (!Grid.IsValidCell(cell))
            {
                cell = Grid.PosToCell(diggable.gameObject);
            }

            if (!IsDupeAllowedWork(dupeGo))
            {
                return;
            }

            RecordChainMemory(dupeGo, cell, ChainWorkKind.Dig);
            ReserveNearbyPendingTargets(dupeGo, consumer, mi, cell, "Dig");
        }

        internal static void OnDeconstructCompleted(Deconstructable deconstructable, WorkerBase worker)
        {
            if (deconstructable != null && deconstructable.gameObject != null)
            {
                Reservations.Remove(deconstructable.gameObject.GetInstanceID());
            }

            if (!ModConfig.Current.EnableSmartChoreRouting || deconstructable == null || worker == null)
            {
                return;
            }

            GameObject dupeGo = worker.gameObject;
            if (!IsLiveDuplicant(dupeGo, out ChoreConsumer consumer, out MinionIdentity mi))
            {
                return;
            }

            if (!IsDupeAllowedWork(dupeGo))
            {
                return;
            }

            int cell = Grid.PosToCell(deconstructable.gameObject);
            RecordChainMemory(dupeGo, cell, ChainWorkKind.Deconstruct);
            ReserveNearbyPendingTargets(dupeGo, consumer, mi, cell, "Deconstruct");
        }

        internal static void OnDeconstructQueued(Deconstructable deconstructable)
        {
            if (!ModConfig.Current.EnableSmartChoreRouting || deconstructable == null || deconstructable.gameObject == null)
            {
                return;
            }

            if (!deconstructable.IsMarkedForDeconstruction())
            {
                return;
            }

            int targetCell = Grid.PosToCell(deconstructable.gameObject);
            int worldId = deconstructable.gameObject.GetMyWorldId();
            DupeChainMemory mem = FindRecentWorkerForNewTarget(targetCell, worldId, Db.Get().ChoreGroups.Build, null, out GameObject dupeGo, out _);
            if (mem != null && dupeGo != null)
            {
                CreateReservation(deconstructable.gameObject, dupeGo, mem.DupeName, targetCell, false, false, false, true, "RecentWorkDeconstruct");
                TryRecallRecentWorker(dupeGo, targetCell, "RecentWorkDeconstruct");
            }
        }

        internal static void OnDiggableSpawned(Diggable diggable)
        {
            if (!ModConfig.Current.EnableSmartChoreRouting || diggable == null || diggable.gameObject == null)
            {
                return;
            }

            int targetCell = diggable.GetCell();
            if (!Grid.IsValidCell(targetCell))
            {
                targetCell = Grid.PosToCell(diggable.gameObject);
            }
            int worldId = diggable.gameObject.GetMyWorldId();
            DupeChainMemory mem = FindRecentWorkerForNewTarget(targetCell, worldId, Db.Get().ChoreGroups.Dig, null, out GameObject dupeGo, out _);
            if (mem != null && dupeGo != null)
            {
                CreateReservation(diggable.gameObject, dupeGo, mem.DupeName, targetCell, false, false, true, false, "RecentWorkDig");
                TryRecallRecentWorker(dupeGo, targetCell, "RecentWorkDig");
            }
        }

        internal static void OnConstructableSpawned(Constructable constructable)
        {
            if (!ModConfig.Current.EnableSmartChoreRouting || constructable == null || constructable.gameObject == null)
            {
                return;
            }

            int targetCell = Grid.PosToCell(constructable.gameObject);
            int worldId = constructable.gameObject.GetMyWorldId();
            ChoreGroups cg = Db.Get().ChoreGroups;
            DupeChainMemory mem = FindRecentWorkerForNewTarget(targetCell, worldId, cg.Build, cg.Hauling, out GameObject dupeGo, out ChoreConsumer consumer);
            if (mem != null && dupeGo != null)
            {
                bool allowFetch = CanDupeDoGroup(consumer, cg.Hauling);
                bool allowBuild = CanDupeDoGroup(consumer, cg.Build) && EstimateBuildWorkTime(dupeGo, constructable) <= Params.ChainBuildMaxWorkSeconds;
                CreateReservation(constructable.gameObject, dupeGo, mem.DupeName, targetCell, allowFetch, allowBuild, false, false, "RecentWorkBlueprint");
                TryRecallRecentWorker(dupeGo, targetCell, "RecentWorkBlueprint");
            }
        }

        internal static void OnConstructableFetchComplete(Constructable constructable)
        {
            if (!ModConfig.Current.EnableSmartChoreRouting || constructable == null || constructable.gameObject == null)
            {
                return;
            }

            GameObject delivererGo = ActiveDeliverer;
            if (!IsLiveDuplicant(delivererGo, out ChoreConsumer consumer, out MinionIdentity mi))
            {
                return;
            }

            if (!IsDupeAllowedWork(delivererGo))
            {
                return;
            }

            int cell = Grid.PosToCell(constructable.gameObject);
            RecordChainMemory(delivererGo, cell, ChainWorkKind.BuildFetch);

            ChoreGroup buildGroup = Db.Get().ChoreGroups.Build;
            if (!CanDupeDoGroup(consumer, buildGroup))
            {
                return;
            }

            float estBuild = EstimateBuildWorkTime(delivererGo, constructable);
            if (estBuild <= Params.ChainBuildMaxWorkSeconds)
            {
                CreateReservation(constructable.gameObject, delivererGo, mi.GetProperName(), cell, false, true, false, false, "FetchToBuildHandoff");
            }
        }

        internal static void OnConstructableCompleted(Constructable constructable, WorkerBase worker)
        {
            if (constructable != null && constructable.gameObject != null)
            {
                Reservations.Remove(constructable.gameObject.GetInstanceID());
            }

            if (!ModConfig.Current.EnableSmartChoreRouting || constructable == null || worker == null)
            {
                return;
            }

            int cell = Grid.PosToCell(constructable.gameObject);
            RecordChainMemory(worker.gameObject, cell, ChainWorkKind.Build);
        }

        private static GameObject FindLiveDupeById(int instanceId)
        {
            foreach (MinionIdentity mi in Components.LiveMinionIdentities.Items)
            {
                if (mi != null && mi.gameObject != null && mi.gameObject.GetInstanceID() == instanceId)
                {
                    return mi.gameObject;
                }
            }
            return null;
        }

        private static string CheckSoftReservation(Chore.Precondition.Context ctx, int dupeId, float now, out int resAction)
        {
            // resAction: 0 = none, 1 = mine (handoff bonus), 2 = yield to other owner
            resAction = 0;
            Chore chore = ctx.chore;
            if (chore == null || chore.gameObject == null) return null;

            string ctId = chore.choreType != null ? chore.choreType.Id : string.Empty;
            if (ctId != "BuildFetch" && ctId != "Build" && ctId != "Dig" && ctId != "BuildDig" && ctId != "Deconstruct")
            {
                return null;
            }

            int targetId = chore.gameObject.GetInstanceID();
            if (!Reservations.TryGetValue(targetId, out TargetReservation res))
            {
                return null;
            }

            if (!ValidateReservation(res, now))
            {
                Reservations.Remove(targetId);
                return null;
            }

            if (!ReservationMatchesChoreType(res, ctId))
            {
                return null;
            }

            if (res.OwnerDupeId == dupeId)
            {
                resAction = 1;
                return "mine";
            }

            if (ctx.cost > NearbyOverrideCostThreshold)
            {
                resAction = 2;
                return $"yield:{res.OwnerName}";
            }

            return "nearbyOverride";
        }

        internal static void RerankForChooseChore(ChoreConsumer consumer, List<Chore.Precondition.Context> succeededContexts)
        {
            if (!ModConfig.Current.EnableSmartChoreRouting)
            {
                return;
            }

            if (consumer == null || succeededContexts == null || succeededContexts.Count == 0)
            {
                return;
            }

            ChoreConsumerState state = consumer.consumerState;
            if (state == null || state.resume == null || state.hasSolidTransferArm)
            {
                return;
            }

            // Never nudge off-duty duplicants toward work chores (except Red Alert, handled inside IsDupeAllowedWork).
            if (!IsDupeAllowedWork(consumer.gameObject))
            {
                return;
            }

            float now = GetNowSimTime();
            PruneIfNeeded(now);

            int dupeId = consumer.gameObject.GetInstanceID();
            int dupePrefabId = state.prefabid != null ? state.prefabid.InstanceID : KPrefabID.InvalidInstanceID;
            Chore currentChore = consumer.choreDriver != null ? consumer.choreDriver.GetCurrentChore() : null;
            bool isCurrentIdle = currentChore != null && currentChore.masterPriority.priority_class == PriorityScreen.PriorityClass.idle;

            // When interrupting an active non-idle chore: strip far-away candidates reserved for another dupe (blocks !! steals),
            // unless this dupe holds the DAG continuity lease for that chore.
            if (currentChore != null && !isCurrentIdle)
            {
                if (Reservations.Count == 0 && succeededContexts.Count <= 1)
                {
                    return;
                }

                for (int i = succeededContexts.Count - 1; i >= 0; i--)
                {
                    Chore.Precondition.Context ctx = succeededContexts[i];
                    if (!ctx.IsSuccess() || ctx.chore == null) continue;
                    CheckSoftReservation(ctx, dupeId, now, out int resAction);
                    if (resAction == 2
                        && PriorityDagManager.GetContinuityStatusThreadSafe(ctx.chore, dupePrefabId) != DagContinuityStatus.Preferred)
                    {
                        succeededContexts.RemoveAt(i);
                        SoftReservationYields++;
                    }
                }

                int topCount = 0;
                for (int i = 0; i < succeededContexts.Count; i++)
                {
                    if (succeededContexts[i].IsSuccess() && succeededContexts[i].masterPriority.priority_class == PriorityScreen.PriorityClass.topPriority)
                    {
                        topCount++;
                    }
                }

                if (topCount <= 1)
                {
                    return;
                }
            }

            int count = succeededContexts.Count;
            if (count <= 1)
            {
                return;
            }

            if (sortBuffer.Length < count)
            {
                sortBuffer = new ScoredContext[Math.Max(count, sortBuffer.Length * 2)];
            }

            float moveSpeed = GetMoveSpeedTilesPerSec(consumer.gameObject);
            WorkerBase worker = state.worker;

            DupeChainMemory mem = null;
            if (ChainMemories.TryGetValue(dupeId, out DupeChainMemory rawMem))
            {
                if (now - rawMem.RecordedSimTime <= Params.ChainMemoryWindowSeconds && rawMem.WorldId == consumer.gameObject.GetMyWorldId())
                {
                    mem = rawMem;
                }
                else
                {
                    ChainMemories.Remove(dupeId);
                }
            }

            int validCount = 0;
            int vanillaTopIdx = -1;
            for (int i = 0; i < count; i++)
            {
                if (succeededContexts[i].IsSuccess())
                {
                    validCount++;
                    vanillaTopIdx = i;
                }
            }

            if (validCount <= 1)
            {
                return;
            }

            Chore.Precondition.Context vanillaTopCtx = succeededContexts[vanillaTopIdx];

            for (int i = 0; i < count; i++)
            {
                Chore.Precondition.Context ctx = succeededContexts[i];
                if (!ctx.IsSuccess() || ctx.chore == null)
                {
                    sortBuffer[i] = new ScoredContext
                    {
                        Context = ctx,
                        Band = -100,
                        Utility = -1e8f,
                        ChoreId = ctx.chore != null ? ctx.chore.id : -1
                    };
                    continue;
                }

                Chore chore = ctx.chore;
                int baseBand = BaseBandForClass(ctx.masterPriority.priority_class);
                int effectiveBand = baseBand;
                string ctId = chore.choreType != null ? chore.choreType.Id : string.Empty;

                if (!ChoreFirstSeen.TryGetValue(chore.id, out float firstSeen))
                {
                    firstSeen = now;
                    ChoreFirstSeen[chore.id] = now;
                }

                float tMove = ComputeEffectiveMoveSeconds(ctx, state, moveSpeed);
                float tWork = EstimateChoreWorkTime(chore, worker);
                float bSpec = (ctx.personalPriority == 5 && IsSpecialistChore(chore)) ? Params.SpecialistProtectionSeconds : 0f;

                float bQuick = 0f;
                if (tMove <= Params.QuickMoveMaxSeconds && tWork <= Params.QuickWorkMaxSeconds && baseBand == 0)
                {
                    bQuick = Params.QuickJobBonusSeconds;
                }

                float bChain = 0f;
                DagContinuityStatus dagStatus = PriorityDagManager.GetContinuityStatusThreadSafe(chore, dupePrefabId);
                string reservedStatus = CheckSoftReservation(ctx, dupeId, now, out int resAction);
                if (resAction == 1)
                {
                    bChain = Params.ChainHandoffBonusSeconds;
                }
                else if (resAction == 2)
                {
                    if (dagStatus != DagContinuityStatus.Preferred)
                    {
                        // Stay strictly above idle (-2) so a dupe never goes idle waiting on a soft reservation.
                        effectiveBand = -1;
                        SoftReservationYields++;
                    }
                }

                // Locality bonus for staying at the same workface even without explicit target reservation
                if (bChain <= 0f && mem != null && ChainStickyChoreTypes.Contains(ctId) && chore.gameObject != null)
                {
                    int choreCell = Grid.PosToCell(chore.gameObject);
                    int dist = Manhattan(mem.Cell, choreCell);
                    if (dist <= Params.ChainRadiusTiles)
                    {
                        float distFactor = 1f - (dist / (float)(Params.ChainRadiusTiles + 1));
                        bChain = Params.ChainLocalityBonusSeconds * Mathf.Clamp01(distFactor);
                    }
                }

                float bAge = 0f;
                float waitSec = now - firstSeen;
                if (waitSec > Params.AgingStartSeconds && baseBand == 0)
                {
                    bAge = Mathf.Min(Params.AgingMaxBonusSeconds, (waitSec - Params.AgingStartSeconds) * Params.AgingSecondsPerSecond);
                }

                float bDagSoftYield = (dagStatus == DagContinuityStatus.SoftYieldToOther && effectiveBand == 0) ? -42.5f : 0f;

                float utility = 0f;
                if (effectiveBand == 0 || effectiveBand == 3)
                {
                    float tieBreak = ctx.priority * 0.001f + ctx.priorityMod * 0.01f + ctx.consumerPriority * 0.01f;
                    utility = ctx.personalPriority * Params.PersonalStepSeconds
                        + ctx.masterPriority.priority_value * Params.MasterStepSeconds
                        + bSpec
                        - Params.TravelTimeWeight * tMove
                        - Params.WorkTimeWeight * tWork
                        + bQuick
                        + bChain
                        + bAge
                        + bDagSoftYield
                        + tieBreak;
                }

                sortBuffer[i] = new ScoredContext
                {
                    Context = ctx,
                    Band = effectiveBand,
                    Utility = Sanitize(utility),
                    ChoreId = chore.id,
                    TMove = Sanitize(tMove),
                    TWork = Sanitize(tWork),
                    BSpec = Sanitize(bSpec),
                    BQuick = Sanitize(bQuick),
                    BChain = Sanitize(bChain),
                    BAge = Sanitize(bAge),
                    ReservedStatus = reservedStatus
                };
            }

            Array.Sort(sortBuffer, 0, count, ScoredContextComparer.Instance);

            for (int i = 0; i < count; i++)
            {
                succeededContexts[i] = sortBuffer[i].Context;
            }

            if (currentChore == null || isCurrentIdle)
            {
                ScoredContext chosen = sortBuffer[count - 1];
                bool changed = vanillaTopCtx.chore != null && chosen.Context.chore != null && vanillaTopCtx.chore.id != chosen.Context.chore.id;

                TotalEvaluations++;
                if (changed)
                {
                    ReorderedDecisions++;
                }
                if (string.Equals(chosen.ReservedStatus, "mine", StringComparison.Ordinal))
                {
                    ChainHandoffHits++;
                }

                if (chosen.Band != -2 || changed)
                {
                    RecordDecision(now, consumer, validCount, changed, vanillaTopCtx, chosen, count);
                }
            }
        }

        private sealed class ScoredContextComparer : IComparer<ScoredContext>
        {
            public static readonly ScoredContextComparer Instance = new ScoredContextComparer();

            public int Compare(ScoredContext a, ScoredContext b)
            {
                int cmpBand = a.Band.CompareTo(b.Band);
                if (cmpBand != 0) return cmpBand;

                // Preserve 100% exact vanilla ordering for personalNeeds / high / compulsory / idle (zero float precision loss)
                if (a.Band != 0 && a.Band != 3)
                {
                    return a.Context.CompareTo(b.Context);
                }

                int cmpUtil = a.Utility.CompareTo(b.Utility);
                if (cmpUtil != 0) return cmpUtil;

                return a.ChoreId.CompareTo(b.ChoreId);
            }
        }

        private static string FormatChoreLabel(Chore chore)
        {
            if (chore == null) return "null";
            string ct = chore.choreType != null ? chore.choreType.Id : "?";
            string tgt = chore.gameObject != null ? chore.gameObject.name : "?";
            return $"{ct}@{tgt}(#{chore.id},p{chore.masterPriority.priority_value})";
        }

        private static void RecordDecision(float now, ChoreConsumer consumer, int validCount, bool changed, Chore.Precondition.Context vanillaTop, ScoredContext chosen, int count)
        {
            int take = Math.Min(5, validCount);
            List<RoutingCandidateSnapshot> top = new List<RoutingCandidateSnapshot>(take);
            for (int i = count - 1; i >= 0 && top.Count < take; i--)
            {
                ScoredContext sc = sortBuffer[i];
                if (!sc.Context.IsSuccess() || sc.Context.chore == null) continue;
                top.Add(new RoutingCandidateSnapshot
                {
                    ChoreId = sc.ChoreId,
                    ChoreType = sc.Context.chore.choreType?.Id,
                    Target = sc.Context.chore.gameObject?.name,
                    Band = sc.Band,
                    Utility = (float)Math.Round(sc.Utility, 2),
                    Personal = sc.Context.personalPriority,
                    Master = sc.Context.masterPriority.priority_value,
                    TMove = (float)Math.Round(sc.TMove, 2),
                    TWork = (float)Math.Round(sc.TWork, 2),
                    BSpec = (float)Math.Round(sc.BSpec, 2),
                    BQuick = (float)Math.Round(sc.BQuick, 2),
                    BChain = (float)Math.Round(sc.BChain, 2),
                    BAge = (float)Math.Round(sc.BAge, 2),
                    ReservedStatus = sc.ReservedStatus
                });
            }

            MinionIdentity mi = consumer.GetComponent<MinionIdentity>();
            if (DecisionRing.Count >= DecisionBufferCapacity)
            {
                DecisionRing.Dequeue();
            }

            DecisionRing.Enqueue(new RoutingDecisionRecord
            {
                SimTime = (float)Math.Round(now, 2),
                Cycle = GetCurrentCycle(),
                DupeName = mi != null ? mi.GetProperName() : consumer.name,
                WorldId = consumer.gameObject.GetMyWorldId(),
                CandidateCount = validCount,
                ChangedFromVanilla = changed,
                VanillaTop = FormatChoreLabel(vanillaTop.chore),
                Chosen = FormatChoreLabel(chosen.Context.chore),
                TopCandidates = top
            });
        }

        internal static Pickupable TrySelectLocalFetchTarget(FetchChore chore, ChoreConsumerState consumerState)
        {
            if (chore == null || chore.destination == null || consumerState == null || consumerState.consumer == null)
            {
                return null;
            }

            Pickupable vanilla = Game.Instance.fetchManager.FindFetchTarget(chore.destination, chore);

            int radius = Params.LocalMaterialRadius;
            int destCell = Grid.PosToCell(chore.destination);
            Grid.CellToXY(destCell, out int dx, out int dy);

            LocalPickupCandidates.Clear();
            int dupeInstanceId = consumerState.prefabid != null ? consumerState.prefabid.InstanceID : consumerState.gameObject.GetInstanceID();

            GameScenePartitioner.Instance.ReadonlyVisitEntries<object>(
                dx - radius,
                dy - radius,
                radius * 2 + 1,
                radius * 2 + 1,
                GameScenePartitioner.Instance.pickupablesLayer,
                (object obj, object _) =>
                {
                    Pickupable p = obj as Pickupable;
                    if (p == null || p.IsEntombed || p.KPrefabID == null)
                    {
                        return Util.IterationInstruction.Continue;
                    }
                    if (!p.CouldBePickedUpByMinion(dupeInstanceId))
                    {
                        return Util.IterationInstruction.Continue;
                    }
                    if (!FetchManager.IsFetchablePickup(p, chore, chore.destination))
                    {
                        return Util.IterationInstruction.Continue;
                    }
                    LocalPickupCandidates.Add(p);
                    return LocalPickupCandidates.Count >= 24 ? Util.IterationInstruction.Halt : Util.IterationInstruction.Continue;
                },
                null);

            if (LocalPickupCandidates.Count == 0)
            {
                return vanilla;
            }

            Pickupable bestLocal = null;
            int bestLocalTotal = int.MaxValue;
            float needed = Math.Max(0.01f, chore.originalAmount);

            for (int i = 0; i < LocalPickupCandidates.Count; i++)
            {
                Pickupable p = LocalPickupCandidates[i];
                if (!consumerState.consumer.GetNavigationCost(p, out int costToPickup))
                {
                    continue;
                }
                int pickupCell = Grid.PosToCell(p);
                int total = costToPickup + Manhattan(pickupCell, destCell) * 10;

                // Slightly favor stacks that can satisfy the request in one trip (4 tiles in PathGrid units)
                if (p.UnreservedFetchAmount < needed * 0.99f)
                {
                    total += 40;
                }

                if (total < bestLocalTotal)
                {
                    bestLocalTotal = total;
                    bestLocal = p;
                }
            }

            LocalPickupCandidates.Clear();

            if (bestLocal == null)
            {
                return vanilla;
            }

            if (vanilla == null || vanilla == bestLocal)
            {
                return bestLocal;
            }

            if (!consumerState.consumer.GetNavigationCost(vanilla, out int vanillaCostToPickup))
            {
                LocalMaterialOverrides++;
                return bestLocal;
            }

            int vanillaTotal = vanillaCostToPickup + Manhattan(Grid.PosToCell(vanilla), destCell) * 10;
            int minSavings = Params.LocalMaterialMinCostSavings * 10;
            if (bestLocalTotal + minSavings <= vanillaTotal)
            {
                bool localIsTinyCrumb = bestLocal.UnreservedFetchAmount < needed * 0.1f && vanilla.UnreservedFetchAmount >= needed * 0.5f;
                if (!localIsTinyCrumb || bestLocalTotal + 150 <= vanillaTotal)
                {
                    LocalMaterialOverrides++;
                    return bestLocal;
                }
            }

            return vanilla;
        }

        public static List<TargetReservation> GetActiveReservations()
        {
            float now = GetNowSimTime();
            List<TargetReservation> result = new List<TargetReservation>();
            List<int> expired = null;

            foreach (KeyValuePair<int, TargetReservation> kv in Reservations)
            {
                if (!ValidateReservation(kv.Value, now))
                {
                    if (expired == null) expired = new List<int>();
                    expired.Add(kv.Key);
                    continue;
                }
                result.Add(kv.Value);
            }

            if (expired != null)
            {
                for (int i = 0; i < expired.Count; i++)
                {
                    Reservations.Remove(expired[i]);
                }
            }

            return result;
        }

        public static List<DupeChainMemory> GetChainMemories()
        {
            return new List<DupeChainMemory>(ChainMemories.Values);
        }

        public static List<RoutingDecisionRecord> GetRecentDecisions(int limit, string dupeFilter, bool changedOnly)
        {
            if (limit < 1) limit = 1;
            if (limit > DecisionBufferCapacity) limit = DecisionBufferCapacity;

            RoutingDecisionRecord[] all = DecisionRing.ToArray();
            List<RoutingDecisionRecord> result = new List<RoutingDecisionRecord>();

            for (int i = all.Length - 1; i >= 0 && result.Count < limit; i--)
            {
                RoutingDecisionRecord rec = all[i];
                if (changedOnly && !rec.ChangedFromVanilla) continue;
                if (!string.IsNullOrEmpty(dupeFilter) &&
                    (string.IsNullOrEmpty(rec.DupeName) || rec.DupeName.IndexOf(dupeFilter, StringComparison.OrdinalIgnoreCase) < 0))
                {
                    continue;
                }
                result.Add(rec);
            }

            result.Reverse();
            return result;
        }

        public static List<RecallDebugEvent> GetRecentRecallEvents()
        {
            return new List<RecallDebugEvent>(RecallEventRing);
        }
    }

    [HarmonyPatch(typeof(ChoreConsumer), "ChooseChore")]
    public static class ChoreConsumer_ChooseChore_SmartRoutingPatch
    {
        public static void Prefix(ChoreConsumer __instance, List<Chore.Precondition.Context> succeeded_contexts)
        {
            SmartChoreRouter.RerankForChooseChore(__instance, succeeded_contexts);
        }
    }

    [HarmonyPatch(typeof(Diggable), "OnSpawn")]
    public static class Diggable_OnSpawn_SmartRoutingPatch
    {
        public static void Postfix(Diggable __instance)
        {
            SmartChoreRouter.OnDiggableSpawned(__instance);
        }
    }

    [HarmonyPatch(typeof(Diggable), "OnStopWork")]
    public static class Diggable_OnStopWork_SmartRoutingPatch
    {
        private static readonly AccessTools.FieldRef<Diggable, bool> DigCompleteRef =
            AccessTools.FieldRefAccess<Diggable, bool>("isDigComplete");

        public static void Postfix(Diggable __instance, WorkerBase worker)
        {
            if (__instance != null && DigCompleteRef(__instance))
            {
                SmartChoreRouter.OnDigCompleted(__instance, worker);
            }
        }
    }

    [HarmonyPatch(typeof(Deconstructable), "QueueDeconstruction", new[] { typeof(bool) })]
    public static class Deconstructable_QueueDeconstruction_SmartRoutingPatch
    {
        public static void Postfix(Deconstructable __instance)
        {
            SmartChoreRouter.OnDeconstructQueued(__instance);
        }
    }

    [HarmonyPatch(typeof(Deconstructable), "OnCompleteWork")]
    public static class Deconstructable_OnCompleteWork_SmartRoutingPatch
    {
        public static void Postfix(Deconstructable __instance, WorkerBase worker)
        {
            SmartChoreRouter.OnDeconstructCompleted(__instance, worker);
        }
    }

    [HarmonyPatch(typeof(Constructable), "OnSpawn")]
    public static class Constructable_OnSpawn_SmartRoutingPatch
    {
        public static void Postfix(Constructable __instance)
        {
            SmartChoreRouter.OnConstructableSpawned(__instance);
        }
    }

    [HarmonyPatch(typeof(FetchAreaChore.StatesInstance), "DeliverComplete")]
    public static class FetchAreaChore_DeliverComplete_SmartRoutingPatch
    {
        public static void Prefix(FetchAreaChore.StatesInstance __instance, out GameObject __state)
        {
            __state = SmartChoreRouter.ActiveDeliverer;
            if (__instance != null)
            {
                SmartChoreRouter.ActiveDeliverer = __instance.sm.fetcher.Get(__instance);
            }
        }

        public static void Finalizer(GameObject __state)
        {
            SmartChoreRouter.ActiveDeliverer = __state;
        }
    }

    [HarmonyPatch(typeof(Constructable), "OnFetchListComplete")]
    public static class Constructable_OnFetchListComplete_SmartRoutingPatch
    {
        public static void Postfix(Constructable __instance)
        {
            SmartChoreRouter.OnConstructableFetchComplete(__instance);
        }
    }

    [HarmonyPatch(typeof(Constructable), "OnCompleteWork")]
    public static class Constructable_OnCompleteWork_SmartRoutingPatch
    {
        public static void Postfix(Constructable __instance, WorkerBase worker)
        {
            SmartChoreRouter.OnConstructableCompleted(__instance, worker);
        }
    }

    [HarmonyPatch(typeof(FetchChore), nameof(FetchChore.FindFetchTarget))]
    public static class FetchChore_FindFetchTarget_SmartRoutingPatch
    {
        public static bool Prefix(FetchChore __instance, ChoreConsumerState consumer_state, ref Pickupable __result)
        {
            if (!ModConfig.Current.EnableSmartChoreRouting
                || __instance == null
                || __instance.destination == null
                || consumer_state == null
                || consumer_state.hasSolidTransferArm
                || consumer_state.resume == null
                || consumer_state.consumer == null
                || !Game.IsOnMainThread())
            {
                return true;
            }

            __result = SmartChoreRouter.TrySelectLocalFetchTarget(__instance, consumer_state);
            return false;
        }
    }
}
