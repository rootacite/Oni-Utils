using System;
using System.Collections.Generic;
using HarmonyLib;
using KSerialization;
using STRINGS;
using UnityEngine;

namespace OniUtils
{
    /// <summary>
    /// Tracks whether a Duplicant/Bionic was marked for player attack so that death
    /// (even after dying animation or save/load) suppresses the colony-wide Mourning buff.
    /// </summary>
    [SerializationConfig(KSerialization.MemberSerialization.OptIn)]
    public class MinionHostileMarker : KMonoBehaviour, ISaveLoadable
    {
        [KSerialization.Serialize]
        private bool suppressMourning;

        public bool SuppressMourning
        {
            get => suppressMourning;
            set => suppressMourning = value;
        }

        public static bool ShouldSuppressMourning(GameObject go)
        {
            if (go == null)
            {
                return false;
            }

            return go.TryGetComponent<MinionHostileMarker>(out MinionHostileMarker marker) && marker.suppressMourning;
        }
    }

    internal static class MinionAttackHelper
    {
        public static bool IsMinion(GameObject go)
        {
            if (go == null)
            {
                return false;
            }

            return go.TryGetComponent<KPrefabID>(out KPrefabID pid) && pid.HasTag(GameTags.BaseMinion);
        }

        public static bool IsAliveAndActiveMinion(FactionAlignment alignment)
        {
            if (alignment == null || alignment.Alignment != FactionManager.FactionID.Duplicant)
            {
                return false;
            }

            if (alignment.kprefabID == null || !alignment.kprefabID.HasTag(GameTags.BaseMinion))
            {
                return false;
            }

            if (!alignment.canBePlayerTargeted || !alignment.IsAlignmentActive())
            {
                return false;
            }

            if (alignment.kprefabID.HasTag(GameTags.Dying) || alignment.kprefabID.HasTag(GameTags.Dead))
            {
                return false;
            }

            return alignment.health == null || !alignment.health.IsDefeated();
        }

        public static bool IsTargetedMinion(FactionAlignment alignment)
        {
            return IsAliveAndActiveMinion(alignment) && alignment.IsPlayerTargeted();
        }

        public static bool IsTargetedMinion(GameObject go)
        {
            if (go == null)
            {
                return false;
            }

            return go.TryGetComponent<FactionAlignment>(out FactionAlignment alignment) && IsTargetedMinion(alignment);
        }

        public static bool IsDyingOrDead(GameObject go)
        {
            if (go == null)
            {
                return true;
            }

            if (go.TryGetComponent<KPrefabID>(out KPrefabID pid)
                && (pid.HasTag(GameTags.Dying) || pid.HasTag(GameTags.Dead)))
            {
                return true;
            }

            if (go.TryGetComponent<Health>(out Health health) && health.IsDefeated())
            {
                return true;
            }

            return false;
        }

        public static GameObject FindNearestOtherLivingMinion(GameObject self)
        {
            if (self == null || Components.LiveMinionIdentities == null)
            {
                return null;
            }

            int selfWorldId = self.GetMyWorldId();
            Vector2 selfPos = self.transform.GetPosition();
            GameObject best = null;
            float bestDistSq = float.PositiveInfinity;

            List<MinionIdentity> minions = Components.LiveMinionIdentities.Items;
            for (int i = 0; i < minions.Count; i++)
            {
                MinionIdentity mi = minions[i];
                if (mi == null || mi.gameObject == self || mi.gameObject.GetMyWorldId() != selfWorldId)
                {
                    continue;
                }

                if (IsDyingOrDead(mi.gameObject))
                {
                    continue;
                }

                float distSq = Vector2.SqrMagnitude((Vector2)mi.transform.GetPosition() - selfPos);
                if (distSq < bestDistSq)
                {
                    bestDistSq = distSq;
                    best = mi.gameObject;
                }
            }

            return best;
        }

        public static void CollectOtherLivingMinionCells(GameObject self, List<int> outCells)
        {
            outCells.Clear();
            if (self == null || Components.LiveMinionIdentities == null)
            {
                return;
            }

            int selfWorldId = self.GetMyWorldId();
            List<MinionIdentity> minions = Components.LiveMinionIdentities.Items;
            for (int i = 0; i < minions.Count; i++)
            {
                MinionIdentity mi = minions[i];
                if (mi == null || mi.gameObject == self || mi.gameObject.GetMyWorldId() != selfWorldId)
                {
                    continue;
                }

                if (IsDyingOrDead(mi.gameObject))
                {
                    continue;
                }

                int cell = Grid.PosToCell(mi.transform.GetPosition());
                if (Grid.IsValidCell(cell))
                {
                    outCells.Add(cell);
                }
            }
        }

        public static void RefreshWorldMinionThreats(GameObject sourceMinion)
        {
            if (sourceMinion == null || Components.LiveMinionIdentities == null)
            {
                return;
            }

            int worldId = sourceMinion.GetMyWorldId();
            List<MinionIdentity> minions = Components.LiveMinionIdentities.Items;
            for (int i = 0; i < minions.Count; i++)
            {
                MinionIdentity mi = minions[i];
                if (mi == null || mi.gameObject.GetMyWorldId() != worldId)
                {
                    continue;
                }

                ThreatMonitor.Instance threatSmi = mi.GetSMI<ThreatMonitor.Instance>();
                if (threatSmi != null && threatSmi.IsRunning())
                {
                    threatSmi.RefreshThreat(null);
                }
            }
        }
    }

    /// <summary>
    /// Custom flee chore used by a player-targeted Duplicant/Bionic so it runs away from
    /// ALL other living Duplicants on the same world instead of only a single attacker,
    /// without spamming the vanilla Fleeing colony notification every replan.
    /// </summary>
    public class FleeAllMinionsChore : Chore<FleeAllMinionsChore.StatesInstance>
    {
        private const int MaxFloodFillCells = 400;
        private const float ReplanCloseThreatDist = 3.5f;
        private const float MinRunTimeBeforeReplan = 1.0f;

        public class StatesInstance : GameStateMachine<States, StatesInstance, FleeAllMinionsChore, object>.GameInstance
        {
            public readonly List<int> threatCells = new List<int>();
            public float runElapsed;

            public StatesInstance(FleeAllMinionsChore master)
                : base(master)
            {
            }
        }

        public class States : GameStateMachine<States, StatesInstance, FleeAllMinionsChore>
        {
            public TargetParameter self;
            public TargetParameter fleeToTarget;

            public State planFleeRoute;
            public ApproachSubState<IApproachable> flee;
            public State cower;
            public State end;

            public override void InitializeStates(out BaseState default_state)
            {
                default_state = planFleeRoute;
                root.ToggleStatusItem(Db.Get().DuplicantStatusItems.Fleeing, null);

                planFleeRoute.Enter((StatesInstance smi) =>
                {
                    smi.master.DestroyCurrentLocator();

                    GameObject selfGo = self.Get(smi);
                    if (selfGo == null || !MinionAttackHelper.IsTargetedMinion(selfGo))
                    {
                        smi.GoTo(end);
                        return;
                    }

                    MinionAttackHelper.CollectOtherLivingMinionCells(selfGo, smi.threatCells);
                    if (smi.threatCells.Count == 0)
                    {
                        smi.GoTo(end);
                        return;
                    }

                    int startCell = Grid.PosToCell(selfGo);
                    int bestCell = FloodFill.FindBest(
                        (int cell) => smi.master.RateCell(cell, startCell, smi.threatCells),
                        (int cell) => smi.master.CanFleeTo(cell)
                            ? FloodFill.BoundaryCheckResult.Continue
                            : FloodFill.BoundaryCheckResult.Halt,
                        startCell,
                        MaxFloodFillCells);

                    if (bestCell != -1 && bestCell != startCell)
                    {
                        GameObject locator = ChoreHelpers.CreateLocator("GoToLocator", Grid.CellToPos(bestCell));
                        locator.name = "FleeAllMinionsLocator";
                        smi.sm.fleeToTarget.Set(locator, smi);
                        smi.runElapsed = 0f;
                        smi.GoTo(flee);
                    }
                    else
                    {
                        smi.GoTo(cower);
                    }
                });

                flee.InitializeStates(self, fleeToTarget, cower, cower, null, NavigationTactics.ReduceTravelDistance)
                    .ToggleAnims("anim_loco_run_insane_kanim", 2f)
                    .Update((StatesInstance smi, float dt) =>
                    {
                        smi.runElapsed += dt;
                        if (smi.runElapsed < MinRunTimeBeforeReplan)
                        {
                            return;
                        }

                        GameObject selfGo = self.Get(smi);
                        if (selfGo == null || !MinionAttackHelper.IsTargetedMinion(selfGo))
                        {
                            smi.GoTo(end);
                            return;
                        }

                        MinionAttackHelper.CollectOtherLivingMinionCells(selfGo, smi.threatCells);
                        int selfCell = Grid.PosToCell(selfGo);
                        float nearestDist = MinionAttackHelper.IsDyingOrDead(selfGo)
                            ? float.PositiveInfinity
                            : GetNearestDistance(selfCell, smi.threatCells);

                        if (nearestDist <= ReplanCloseThreatDist)
                        {
                            smi.GoTo(planFleeRoute);
                        }
                    }, UpdateRate.SIM_1000ms);

                cower.ToggleAnims("anim_cringe_kanim", 4f)
                    .PlayAnim("cringe_pre")
                    .QueueAnim("cringe_loop")
                    .QueueAnim("cringe_pst")
                    .ScheduleGoTo(1.5f, planFleeRoute);

                end.Enter((StatesInstance smi) =>
                {
                    smi.StopSM("stopped");
                });
            }
        }

        private readonly Navigator nav;

        public FleeAllMinionsChore(IStateMachineTarget target)
            : base(
                Db.Get().ChoreTypes.Flee,
                target,
                target.GetComponent<ChoreProvider>(),
                false,
                (Action<Chore>)null,
                (Action<Chore>)null,
                (Action<Chore>)null,
                PriorityScreen.PriorityClass.compulsory,
                5,
                false,
                true,
                0,
                false,
                ReportManager.ReportType.WorkTime)
        {
            smi = new StatesInstance(this);
            smi.sm.self.Set(gameObject, smi);
            nav = gameObject.GetComponent<Navigator>();
        }

        private static float GetNearestDistance(int cell, List<int> threatCells)
        {
            if (threatCells == null || threatCells.Count == 0 || !Grid.IsValidCell(cell))
            {
                return float.PositiveInfinity;
            }

            float minDist = float.PositiveInfinity;
            for (int i = 0; i < threatCells.Count; i++)
            {
                float d = Grid.GetCellDistance(cell, threatCells[i]);
                if (d < minDist)
                {
                    minDist = d;
                }
            }
            return minDist;
        }

        private float RateCell(int cell, int startCell, List<int> threatCells)
        {
            if (nav == null || !nav.CanReach(cell))
            {
                return -1f;
            }

            float minDist = float.PositiveInfinity;
            float sumDist = 0f;
            for (int i = 0; i < threatCells.Count; i++)
            {
                float d = Grid.GetCellDistance(cell, threatCells[i]);
                if (d < minDist)
                {
                    minDist = d;
                }
                sumDist += d;
            }

            float avgDist = sumDist / threatCells.Count;
            float score = minDist * 10f + avgDist;

            // Slightly discourage standing still if an equally good escape tile exists nearby
            if (cell == startCell)
            {
                score -= 0.5f;
            }

            return score;
        }

        private bool CanFleeTo(int cell)
        {
            if (nav == null)
            {
                return false;
            }

            return nav.CanReach(cell)
                || nav.CanReach(Grid.OffsetCell(cell, -1, -1))
                || nav.CanReach(Grid.OffsetCell(cell, 1, -1))
                || nav.CanReach(Grid.OffsetCell(cell, -1, 1))
                || nav.CanReach(Grid.OffsetCell(cell, 1, 1));
        }

        private void DestroyCurrentLocator()
        {
            GameObject loc = smi.sm.fleeToTarget.Get(smi);
            if (loc != null)
            {
                ChoreHelpers.DestroyLocator(loc);
                smi.sm.fleeToTarget.Set(null, smi);
            }
        }

        protected override void OnStateMachineStop(string reason, StateMachine.Status status)
        {
            DestroyCurrentLocator();
            base.OnStateMachineStop(reason, status);
        }
    }

    [HarmonyPatch(typeof(BaseMinionConfig), nameof(BaseMinionConfig.BaseMinion))]
    public static class BaseMinionConfig_BaseMinion_HostileMarker_Patch
    {
        public static void Postfix(GameObject __result)
        {
            if (__result != null)
            {
                __result.AddOrGet<MinionHostileMarker>();
            }
        }
    }

    [HarmonyPatch(typeof(AttackTool), nameof(AttackTool.MarkForAttack))]
    public static class AttackTool_MarkForAttack_Minion_Patch
    {
        public static void Postfix(Vector2 min, Vector2 max, bool mark)
        {
            if (!mark || Components.FactionAlignments == null)
            {
                return;
            }

            foreach (FactionAlignment item in Components.FactionAlignments.Items)
            {
                if (item.IsNullOrDestroyed() || !MinionAttackHelper.IsAliveAndActiveMinion(item))
                {
                    continue;
                }

                Vector2 pos = Grid.PosToXY(item.transform.GetPosition());
                if (pos.x < min.x || pos.x >= max.x || pos.y < min.y || pos.y >= max.y)
                {
                    continue;
                }

                item.SetPlayerTargeted(state: true);
                Prioritizable prioritizable = item.GetComponent<Prioritizable>();
                if (prioritizable != null && ToolMenu.Instance != null && ToolMenu.Instance.PriorityScreen != null)
                {
                    prioritizable.SetMasterPriority(ToolMenu.Instance.PriorityScreen.GetLastSelectedPriority());
                }
            }
        }
    }

    [HarmonyPatch(typeof(FactionAlignment), "OnRefreshUserMenu")]
    public static class FactionAlignment_OnRefreshUserMenu_Minion_Patch
    {
        public static void Postfix(FactionAlignment __instance)
        {
            if (__instance == null || !MinionAttackHelper.IsAliveAndActiveMinion(__instance))
            {
                return;
            }

            if (Game.Instance == null || Game.Instance.userMenu == null)
            {
                return;
            }

            bool targeted = __instance.IsPlayerTargeted();
            KIconButtonMenu.ButtonInfo button = !targeted
                ? new KIconButtonMenu.ButtonInfo(
                    "action_attack",
                    UI.USERMENUACTIONS.ATTACK.NAME,
                    () => __instance.SetPlayerTargeted(state: true),
                    Action.NumActions,
                    null,
                    null,
                    null,
                    UI.USERMENUACTIONS.ATTACK.TOOLTIP)
                : new KIconButtonMenu.ButtonInfo(
                    "action_attack",
                    UI.USERMENUACTIONS.CANCELATTACK.NAME,
                    () => __instance.SetPlayerTargeted(state: false),
                    Action.NumActions,
                    null,
                    null,
                    null,
                    UI.USERMENUACTIONS.CANCELATTACK.TOOLTIP);

            Game.Instance.userMenu.AddButton(__instance.gameObject, button);
        }
    }

    [HarmonyPatch(typeof(FactionAlignment), nameof(FactionAlignment.SetPlayerTargeted))]
    public static class FactionAlignment_SetPlayerTargeted_Minion_Patch
    {
        public static void Postfix(FactionAlignment __instance, bool state)
        {
            if (__instance == null || !MinionAttackHelper.IsMinion(__instance.gameObject))
            {
                return;
            }

            MinionHostileMarker marker = __instance.gameObject.AddOrGet<MinionHostileMarker>();
            if (state)
            {
                marker.SuppressMourning = true;
            }
            else if (!MinionAttackHelper.IsDyingOrDead(__instance.gameObject))
            {
                marker.SuppressMourning = false;
            }

            MinionAttackHelper.RefreshWorldMinionThreats(__instance.gameObject);
        }
    }

    [HarmonyPatch(typeof(ThreatMonitor.Instance), nameof(ThreatMonitor.Instance.WillFight))]
    public static class ThreatMonitor_WillFight_TargetedMinion_Patch
    {
        public static bool Prefix(ThreatMonitor.Instance __instance, ref bool __result)
        {
            if (__instance != null && MinionAttackHelper.IsTargetedMinion(__instance.alignment))
            {
                __result = false;
                return false;
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(ThreatMonitor.Instance), nameof(ThreatMonitor.Instance.CheckForThreats))]
    public static class ThreatMonitor_CheckForThreats_TargetedMinion_Patch
    {
        public static bool Prefix(ThreatMonitor.Instance __instance, ref bool __result)
        {
            if (__instance == null || __instance.isMasterNull)
            {
                return true;
            }

            if (!MinionAttackHelper.IsTargetedMinion(__instance.alignment))
            {
                return true;
            }

            GameObject threat = MinionAttackHelper.FindNearestOtherLivingMinion(__instance.gameObject);
            __instance.SetMainThreat(threat);
            __result = threat != null;
            return false;
        }
    }

    [HarmonyPatch(typeof(ThreatMonitor.Instance), "GotoThreatResponse")]
    public static class ThreatMonitor_GotoThreatResponse_TargetedMinion_Patch
    {
        public static bool Prefix(ThreatMonitor.Instance __instance)
        {
            if (__instance == null || __instance.isMasterNull || !MinionAttackHelper.IsTargetedMinion(__instance.alignment))
            {
                return true;
            }

            __instance.GoTo(__instance.sm.threatened.duplicant.ShoudFlee);
            return false;
        }
    }

    [HarmonyPatch(typeof(ThreatMonitor), "CreateFleeChore")]
    public static class ThreatMonitor_CreateFleeChore_TargetedMinion_Patch
    {
        public static bool Prefix(ThreatMonitor.Instance smi, ref Chore __result)
        {
            if (smi == null || smi.isMasterNull || !MinionAttackHelper.IsTargetedMinion(smi.alignment))
            {
                return true;
            }

            __result = new FleeAllMinionsChore(smi.master);
            return false;
        }
    }

    [HarmonyPatch(typeof(Health), nameof(Health.OnHealthChanged))]
    public static class Health_OnHealthChanged_TargetedMinion_Patch
    {
        public struct IncapState
        {
            public bool WasChanged;
            public bool OriginalCanBeIncapacitated;
        }

        public static void Prefix(Health __instance, out IncapState __state)
        {
            __state = default;
            if (__instance == null || !__instance.canBeIncapacitated)
            {
                return;
            }

            if (MinionAttackHelper.IsTargetedMinion(__instance.gameObject))
            {
                __state.WasChanged = true;
                __state.OriginalCanBeIncapacitated = __instance.canBeIncapacitated;
                __instance.canBeIncapacitated = false;
            }
        }

        public static void Postfix(Health __instance, ref IncapState __state)
        {
            if (__state.WasChanged && __instance != null)
            {
                __instance.canBeIncapacitated = __state.OriginalCanBeIncapacitated;
            }
        }
    }

    [HarmonyPatch(typeof(MinionModifiers), "OnDeath")]
    public static class MinionModifiers_OnDeath_SuppressMourning_Patch
    {
        public static bool Prefix(MinionModifiers __instance)
        {
            if (__instance != null && MinionHostileMarker.ShouldSuppressMourning(__instance.gameObject))
            {
                Debug.Log($"[Oni-Utils] Suppressing Mourning buff for player-targeted duplicant: {__instance.name}");
                return false;
            }
            return true;
        }
    }
}
