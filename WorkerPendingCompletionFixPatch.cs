using System;
using HarmonyLib;
using UnityEngine;

namespace OniUtils
{
    /// <summary>
    /// Fixes the vanilla ONI deadlock where high-skill duplicants finish a fast Workable
    /// (e.g. a tile under Lit Workspace) before MultitoolController.pre finishes its intro animation.
    ///
    /// MultitoolController only listened for GameHashes.WorkerPlayPostAnim inside `loop`, not `pre`,
    /// so the event was dropped and the worker stayed stuck in State.PendingCompletion until the
    /// 10-second safety timeout (`Time.time - workPendingCompletionTime > 10f`) forced CompleteWork().
    /// </summary>
    internal static class WorkerPendingCompletionFixHelper
    {
        internal static readonly AccessTools.FieldRef<StandardWorker, StateMachine.Instance> SmiRef =
            BindFieldRef<StateMachine.Instance>("smi");

        internal static readonly AccessTools.FieldRef<StandardWorker, float> PendingTimeRef =
            BindFieldRef<float>("workPendingCompletionTime");

        private const float DeadlockedLoopTimeoutSeconds = 0.25f;
        private const float VanillaTimeoutBypassSeconds = 11f;

        private static AccessTools.FieldRef<StandardWorker, T> BindFieldRef<T>(string fieldName)
        {
            try
            {
                return AccessTools.FieldRefAccess<StandardWorker, T>(fieldName);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Oni-Utils] WorkerPendingCompletionFix failed to bind StandardWorker.{fieldName}: {ex.Message}");
                return null;
            }
        }

        internal static void HandlePendingCompletion(StandardWorker worker)
        {
            if (worker == null || worker.GetState() != WorkerBase.State.PendingCompletion)
            {
                return;
            }

            if (SmiRef == null || PendingTimeRef == null)
            {
                return;
            }

            StateMachine.Instance smi = SmiRef(worker);

            // Guard A: MultitoolController missed WorkerPlayPostAnim while still in `pre` (or entered `loop` already pending).
            if (smi is MultitoolController.Instance mtSmi && !mtSmi.IsInsideState(mtSmi.sm.pst))
            {
                mtSmi.GoTo(mtSmi.sm.pst);
                DebugBridgeLogBuffer.Add(
                    "worker",
                    $"Forced MultitoolController -> pst for {worker.name} (was stuck in {mtSmi.GetCurrentState()?.name})");
                return;
            }

            // Guard B: Break out of any deadlocked Loop/Paused animation during PendingCompletion
            // so we don't stall for the full 10-second vanilla timeout.
            Workable workable = worker.GetWorkable();
            if (workable != null && workable.synchronizeAnims)
            {
                return;
            }

            KAnimControllerBase kbac = worker.GetComponent<KAnimControllerBase>();
            if (kbac == null || kbac.IsStopped())
            {
                return;
            }

            KAnim.PlayMode mode = kbac.GetMode();
            if (mode != KAnim.PlayMode.Loop && mode != KAnim.PlayMode.Paused)
            {
                return;
            }

            float pendingTime = PendingTimeRef(worker);
            if (Time.time - pendingTime > DeadlockedLoopTimeoutSeconds)
            {
                PendingTimeRef(worker) = Time.time - VanillaTimeoutBypassSeconds;
                DebugBridgeLogBuffer.Add(
                    "worker",
                    $"Cleared PendingCompletion {mode} deadlock for {worker.name} on {workable?.name ?? "null"} (anim={kbac.currentAnim})");
            }
        }
    }

    [HarmonyPatch(typeof(MultitoolController), "InitializeStates")]
    public static class MultitoolController_InitializeStates_PendingCompletionFixPatch
    {
        public static void Postfix(MultitoolController __instance)
        {
            if (__instance == null || __instance.pre == null || __instance.loop == null || __instance.pst == null)
            {
                return;
            }

            __instance.pre.EventTransition(
                GameHashes.WorkerPlayPostAnim,
                __instance.pst,
                (MultitoolController.Instance smi) =>
                {
                    WorkerBase wb = smi.GetComponent<WorkerBase>();
                    return wb != null && wb.GetState() == WorkerBase.State.PendingCompletion;
                });

            __instance.loop.Enter("OniUtils_CheckAlreadyPendingCompletion", (MultitoolController.Instance smi) =>
            {
                WorkerBase wb = smi.GetComponent<WorkerBase>();
                if (wb != null && wb.GetState() == WorkerBase.State.PendingCompletion)
                {
                    smi.GoTo(__instance.pst);
                }
            });
        }
    }

    [HarmonyPatch(typeof(StandardWorker), nameof(StandardWorker.Work), new[] { typeof(float) })]
    public static class StandardWorker_Work_PendingCompletionFixPatch
    {
        public static void Prefix(StandardWorker __instance)
        {
            WorkerPendingCompletionFixHelper.HandlePendingCompletion(__instance);
        }
    }
}
