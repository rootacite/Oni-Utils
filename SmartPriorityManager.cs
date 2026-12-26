using System.Collections.Generic;
using System.Text;
using Database;
using HarmonyLib;
using KSerialization;
using UnityEngine;

namespace OniUtils
{
    [SerializationConfig(KSerialization.MemberSerialization.OptIn)]
    public sealed class SmartPrioritySaveComponent : KMonoBehaviour, ISaveLoadable, ISim1000ms
    {
        private const float DynamicTickIntervalSeconds = 3.0f;

        [Serialize]
        public List<int> dynamicEnabledWorlds = new List<int>();

        public static SmartPrioritySaveComponent Instance { get; private set; }

        private float accumulator;

        protected override void OnSpawn()
        {
            base.OnSpawn();
            Instance = this;
            SmartPriorityManager.SyncFromSave(dynamicEnabledWorlds);
        }

        protected override void OnCleanUp()
        {
            if (Instance == this)
            {
                Instance = null;
            }
            base.OnCleanUp();
        }

        public void Sim1000ms(float dt)
        {
            accumulator += dt;
            if (accumulator < DynamicTickIntervalSeconds)
            {
                return;
            }

            accumulator = 0f;
            SmartPriorityManager.TickAllEnabledWorlds();
        }
    }

    internal static class SmartPriorityManager
    {
        private static readonly HashSet<int> EnabledWorlds = new HashSet<int>();
        private static readonly Dictionary<int, SmartPriorityWorldReport> LastReports =
            new Dictionary<int, SmartPriorityWorldReport>();

        public static void SyncFromSave(List<int> savedWorldIds)
        {
            EnabledWorlds.Clear();
            LastReports.Clear();
            SmartPrioritySolver.ClearHistory();
            SmartPriorityShortageNotifier.Reset();

            if (savedWorldIds == null)
            {
                return;
            }

            for (int i = 0; i < savedWorldIds.Count; i++)
            {
                EnabledWorlds.Add(savedWorldIds[i]);
            }
        }

        private static void PersistToSave()
        {
            if (SmartPrioritySaveComponent.Instance == null)
            {
                return;
            }

            List<int> list = SmartPrioritySaveComponent.Instance.dynamicEnabledWorlds;
            if (list == null)
            {
                list = new List<int>();
                SmartPrioritySaveComponent.Instance.dynamicEnabledWorlds = list;
            }

            list.Clear();
            foreach (int worldId in EnabledWorlds)
            {
                list.Add(worldId);
            }
        }

        public static bool IsDynamicEnabled(int worldId)
        {
            return EnabledWorlds.Contains(worldId);
        }

        public static List<int> GetEnabledWorldIds()
        {
            return new List<int>(EnabledWorlds);
        }

        public static bool TryGetLastReport(int worldId, out SmartPriorityWorldReport report)
        {
            return LastReports.TryGetValue(worldId, out report);
        }

        public static bool HasAnyDynamicEnabledWorld()
        {
            return EnabledWorlds.Count > 0;
        }

        public static bool IsMinionControlledByDynamic(MinionIdentity mi)
        {
            if (mi == null)
            {
                return false;
            }

            return EnabledWorlds.Contains(mi.GetMyWorldId());
        }

        public static void SetDynamicEnabled(int worldId, bool enabled)
        {
            if (enabled)
            {
                EnabledWorlds.Add(worldId);
                PersistToSave();

                SmartPriorityWorldReport report = SmartPrioritySolver.RunDynamicTakeover(worldId);
                LastReports[worldId] = report;
                SmartPriorityShortageNotifier.UpdateWorld(worldId, report);
                SmartPriorityUI.NotifyWorldPrioritiesUpdated(worldId);
            }
            else
            {
                EnabledWorlds.Remove(worldId);
                SmartPrioritySolver.ClearWorldHistory(worldId);
                SmartPriorityShortageNotifier.ClearWorld(worldId);
                PersistToSave();
                SmartPriorityUI.NotifyWorldPrioritiesUpdated(worldId);
            }
        }

        public static SmartPriorityWorldReport RunSmartSet(int worldId)
        {
            SmartPriorityWorldReport report = SmartPrioritySolver.RunSmartSet(worldId);
            LastReports[worldId] = report;
            SmartPriorityUI.NotifyWorldPrioritiesUpdated(worldId);
            return report;
        }

        public static void TickAllEnabledWorlds()
        {
            if (EnabledWorlds.Count == 0 || ClusterManager.Instance == null)
            {
                return;
            }

            List<int> staleWorlds = null;
            List<int> worldIds = new List<int>(EnabledWorlds);

            for (int i = 0; i < worldIds.Count; i++)
            {
                int worldId = worldIds[i];
                if (ClusterManager.Instance.GetWorld(worldId) == null)
                {
                    if (staleWorlds == null)
                    {
                        staleWorlds = new List<int>();
                    }
                    staleWorlds.Add(worldId);
                    continue;
                }

                SmartPriorityWorldReport report = SmartPrioritySolver.RunDynamicTakeover(worldId);
                LastReports[worldId] = report;
                SmartPriorityShortageNotifier.UpdateWorld(worldId, report);
                SmartPriorityUI.NotifyWorldPrioritiesUpdated(worldId);
            }

            if (staleWorlds != null)
            {
                for (int i = 0; i < staleWorlds.Count; i++)
                {
                    EnabledWorlds.Remove(staleWorlds[i]);
                    LastReports.Remove(staleWorlds[i]);
                    SmartPrioritySolver.ClearWorldHistory(staleWorlds[i]);
                    SmartPriorityShortageNotifier.ClearWorld(staleWorlds[i]);
                }
                PersistToSave();
            }
        }

        public static string GetWorldSummaryTooltip(int worldId, bool forDynamicButton)
        {
            bool dynamicOn = IsDynamicEnabled(worldId);
            StringBuilder sb = new StringBuilder();

            if (forDynamicButton)
            {
                sb.Append(dynamicOn ? "<b>动态接管：已开启（已锁定手动修改）</b>" : "<b>动态接管：已关闭</b>");
                sb.Append("\n每 3 秒根据实时属性（含 Buff/增幅块）与可达可执行任务紧迫度动态调整本小行星优先级。");
                sb.Append("\n接管期间将禁止手动修改本小行星复制人的优先级，且不会将正在执行的任务降为 ×。");
                sb.Append("\n点击").Append(dynamicOn ? "关闭接管并解锁手动编辑。" : "开启接管并立即调度一次。");
            }
            else
            {
                sb.Append("<b>智能设置（一次性排班）</b>");
                sb.Append("\n按本小行星复制人常驻能力与设施数量（≥8人至少2厨、有耕地至少2农、有牧场至少2牧、发电厂数量一半向上取整为工程师、维生优先高运动、医疗保持默认3）一次性设置优先级。");
            }

            if (LastReports.TryGetValue(worldId, out SmartPriorityWorldReport report) && report != null)
            {
                sb.Append("\n\n").Append(report.SummaryLine);
                if (report.Demands.Count > 0)
                {
                    ChoreGroups cg = Db.Get().ChoreGroups;
                    sb.Append("\n<b>当前可达任务：</b>");
                    bool any = false;
                    foreach (ChoreGroup grp in cg.resources)
                    {
                        if (grp == null || !grp.userPrioritizable)
                        {
                            continue;
                        }
                        if (report.Demands.TryGetValue(grp.IdHash, out ChoreGroupDemand d) && d.ExecutableCount > 0)
                        {
                            if (any)
                            {
                                sb.Append(" · ");
                            }
                            sb.Append(grp.Name).Append(' ').Append(d.ExecutableCount);
                            if (d.HasTopPriority)
                            {
                                sb.Append("!!");
                            }
                            any = true;
                        }
                    }
                    if (!any)
                    {
                        sb.Append("无待办任务");
                    }
                }
            }
            else
            {
                WorldFacilityStats fac = SmartPrioritySolver.ScanWorldFacilities(worldId);
                sb.Append($"\n\n当前设施：复制人 {fac.MinionCount} · 有效耕地 {fac.EffectiveFarmPlotCount} · 发电厂 {fac.PowerPlantCount} · 牧场建筑 {fac.RanchStationCount}");
            }

            return sb.ToString();
        }

        public static void Reset()
        {
            EnabledWorlds.Clear();
            LastReports.Clear();
            SmartPrioritySolver.ClearHistory();
            SmartPriorityShortageNotifier.Reset();
        }
    }

    internal static class SmartPriorityShortageNotifier
    {
        private sealed class ShortageState
        {
            public string Key;
            public int WorldId;
            public string RoleId;
            public string RoleName;
            public string SuggestedArchetypeId;
            public bool IsHardGap;
            public string LatestReason;
            public float FirstDetectedSimTime = -1f;
            public float ClearStartSimTime = -1f;
            public float SnoozedUntilSimTime = -1f;
            public Notification ActiveNotification;
        }

        private const float HardGapDwellSeconds = 30f;
        private const float OverloadDwellSeconds = 90f;
        private const float ClearDwellSeconds = 15f;
        private const float DismissSnoozeSeconds = 600f;

        private static readonly Dictionary<string, ShortageState> States = new Dictionary<string, ShortageState>();
        private static NotificationManager subscribedManager;
        private static bool isRemovingInternally;

        private static float GetSimTime()
        {
            return GameClock.Instance != null ? GameClock.Instance.GetTime() : 0f;
        }

        private static void EnsureSubscribed()
        {
            NotificationManager mgr = NotificationManager.Instance;
            if (mgr == null || ReferenceEquals(mgr, subscribedManager))
            {
                return;
            }

            if (subscribedManager != null)
            {
                subscribedManager.notificationRemoved -= OnNotificationRemoved;
            }

            subscribedManager = mgr;
            subscribedManager.notificationRemoved += OnNotificationRemoved;
        }

        private static void OnNotificationRemoved(Notification notification)
        {
            if (isRemovingInternally || notification == null)
            {
                return;
            }

            float now = GetSimTime();
            foreach (ShortageState state in States.Values)
            {
                if (ReferenceEquals(state.ActiveNotification, notification))
                {
                    state.ActiveNotification = null;
                    state.FirstDetectedSimTime = -1f;
                    state.ClearStartSimTime = -1f;
                    state.SnoozedUntilSimTime = now + DismissSnoozeSeconds;
                    break;
                }
            }
        }

        private static void RemoveActiveNotification(ShortageState state)
        {
            if (state == null || state.ActiveNotification == null)
            {
                return;
            }

            Notification notif = state.ActiveNotification;
            state.ActiveNotification = null;
            isRemovingInternally = true;
            try
            {
                if (NotificationManager.Instance != null)
                {
                    notif.Clear();
                }
            }
            finally
            {
                isRemovingInternally = false;
            }
        }

        private static string GetWorldDisplayName(int worldId)
        {
            if (ClusterManager.Instance != null)
            {
                WorldContainer wc = ClusterManager.Instance.GetWorld(worldId);
                if (wc != null)
                {
                    return wc.GetProperName();
                }
            }
            return $"小行星 {worldId}";
        }

        private static string BuildNotificationTooltip(List<Notification> notifications, object _)
        {
            StringBuilder sb = new StringBuilder();
            string archetypeHint = null;
            for (int i = 0; i < notifications.Count; i++)
            {
                if (notifications[i]?.tooltipData is ShortageState state)
                {
                    if (sb.Length > 0)
                    {
                        sb.Append('\n');
                    }
                    sb.Append("• ").Append(GetWorldDisplayName(state.WorldId)).Append("：").Append(state.LatestReason);
                    if (string.IsNullOrEmpty(archetypeHint) && !string.IsNullOrEmpty(state.SuggestedArchetypeId))
                    {
                        archetypeHint = PrintingPodBiasHelper.GetArchetypeShortLabel(state.SuggestedArchetypeId);
                    }
                }
            }

            if (!string.IsNullOrEmpty(archetypeHint))
            {
                sb.Append($"\n\n可在打印舱倾向中选择「复制人 · {archetypeHint}」补充人手。");
            }
            sb.Append("\n点击打开优先级面板。");
            return sb.ToString();
        }

        private static void OnNotificationClicked(object data)
        {
            if (data is ShortageState state && ClusterManager.Instance != null && ClusterManager.Instance.activeWorldId != state.WorldId)
            {
                WorldContainer wc = ClusterManager.Instance.GetWorld(state.WorldId);
                if (wc != null)
                {
                    Vector3 center = new Vector3(
                        wc.WorldOffset.x + wc.WorldSize.x * 0.5f,
                        wc.WorldOffset.y + wc.WorldSize.y * 0.5f,
                        -40f);
                    GameUtil.FocusCameraOnWorld(state.WorldId, center);
                }
            }

            if (ManagementMenu.Instance != null)
            {
                ManagementMenu.Instance.OpenPriorities();
            }
        }

        public static void UpdateWorld(int worldId, SmartPriorityWorldReport report)
        {
            if (report == null || NotificationManager.Instance == null)
            {
                return;
            }

            EnsureSubscribed();
            float now = report.UpdatedAtSimTime > 0f ? report.UpdatedAtSimTime : GetSimTime();
            HashSet<string> presentKeys = new HashSet<string>();

            for (int i = 0; i < report.ShortageCandidates.Count; i++)
            {
                RoleShortageCandidate c = report.ShortageCandidates[i];
                if (c == null || string.IsNullOrEmpty(c.RoleId))
                {
                    continue;
                }

                string key = $"{worldId}:{c.RoleId}";
                presentKeys.Add(key);

                if (!States.TryGetValue(key, out ShortageState state))
                {
                    state = new ShortageState
                    {
                        Key = key,
                        WorldId = worldId,
                        RoleId = c.RoleId
                    };
                    States[key] = state;
                }

                state.RoleName = c.RoleName;
                state.SuggestedArchetypeId = c.SuggestedArchetypeId;
                state.IsHardGap = c.IsHardGap;
                state.LatestReason = c.Reason;
                state.ClearStartSimTime = -1f;

                if (state.FirstDetectedSimTime < 0f)
                {
                    state.FirstDetectedSimTime = now;
                }

                float dwell = state.IsHardGap ? HardGapDwellSeconds : OverloadDwellSeconds;
                if (state.ActiveNotification == null
                    && now >= state.SnoozedUntilSimTime
                    && (now - state.FirstDetectedSimTime) >= dwell)
                {
                    Notification notif = new Notification(
                        $"人手不足：{state.RoleName}",
                        NotificationType.Neutral,
                        BuildNotificationTooltip,
                        state,
                        expires: false,
                        delay: 0f,
                        custom_click_callback: OnNotificationClicked,
                        custom_click_data: state,
                        click_focus: null,
                        volume_attenuation: true,
                        clear_on_click: false,
                        show_dismiss_button: true);
                    notif.playSound = false;
                    state.ActiveNotification = notif;
                    NotificationManager.Instance.AddNotification(notif);
                }
            }

            List<ShortageState> worldStates = new List<ShortageState>();
            foreach (ShortageState s in States.Values)
            {
                if (s.WorldId == worldId && !presentKeys.Contains(s.Key))
                {
                    worldStates.Add(s);
                }
            }

            for (int i = 0; i < worldStates.Count; i++)
            {
                ShortageState s = worldStates[i];
                if (s.ActiveNotification != null)
                {
                    if (s.ClearStartSimTime < 0f)
                    {
                        s.ClearStartSimTime = now;
                    }
                    else if ((now - s.ClearStartSimTime) >= ClearDwellSeconds)
                    {
                        RemoveActiveNotification(s);
                        s.FirstDetectedSimTime = -1f;
                        s.ClearStartSimTime = -1f;
                    }
                }
                else
                {
                    s.FirstDetectedSimTime = -1f;
                    s.ClearStartSimTime = -1f;
                }
            }
        }

        public static List<object> GetActiveShortages(int worldId)
        {
            List<object> list = new List<object>();
            foreach (ShortageState s in States.Values)
            {
                if (s.WorldId == worldId && s.ActiveNotification != null)
                {
                    list.Add(new
                    {
                        roleId = s.RoleId,
                        roleName = s.RoleName,
                        suggestedArchetypeId = s.SuggestedArchetypeId,
                        isHardGap = s.IsHardGap,
                        reason = s.LatestReason
                    });
                }
            }
            return list;
        }

        public static void ClearWorld(int worldId)
        {
            List<string> keys = new List<string>();
            foreach (KeyValuePair<string, ShortageState> kv in States)
            {
                if (kv.Value.WorldId == worldId)
                {
                    RemoveActiveNotification(kv.Value);
                    keys.Add(kv.Key);
                }
            }

            for (int i = 0; i < keys.Count; i++)
            {
                States.Remove(keys[i]);
            }
        }

        public static void Reset()
        {
            foreach (ShortageState s in States.Values)
            {
                RemoveActiveNotification(s);
            }
            States.Clear();

            if (subscribedManager != null)
            {
                subscribedManager.notificationRemoved -= OnNotificationRemoved;
                subscribedManager = null;
            }
        }
    }

    [HarmonyPatch(typeof(SaveGame), "OnPrefabInit")]
    public static class SaveGame_OnPrefabInit_SmartPriorityPatch
    {
        public static void Postfix(SaveGame __instance)
        {
            if (__instance != null)
            {
                __instance.gameObject.AddOrGet<SmartPrioritySaveComponent>();
            }
        }
    }
}
