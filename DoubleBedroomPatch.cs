using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using KSerialization;
using Klei.AI;
using STRINGS;
using UnityEngine;

namespace OniUtils
{
    public static class DoubleBedroom
    {
        public const string RoomTypeId = "OniUtils_DoubleBedroom";
        public const string RoomEffectId = "RoomDoubleBedroom";
        public const string CompanionEffectId = "OniUtils_DoubleBedroomCompanion";
        public const string BedroomStaminaEffectId = "BedroomStamina";
        public const string LuxuryBarracksStaminaEffectId = "LuxuryBarracksStamina";

        public const float CompanionEffectDurationSeconds = 900f; // 1.5 cycles
        public const float OverlapThresholdSeconds = 25f; // 1 schedule block / 1 in-game hour (600s / 24)

        private static readonly MethodInfo UpgradePathsSetter =
            AccessTools.PropertySetter(typeof(RoomType), nameof(RoomType.upgrade_paths));

        private static RoomConstraints.Constraint luxuryBedDoubleConstraint;

        public static RoomConstraints.Constraint LuxuryBedDoubleConstraint
        {
            get
            {
                if (luxuryBedDoubleConstraint == null)
                {
                    luxuryBedDoubleConstraint = new RoomConstraints.Constraint(
                        (KPrefabID bc) => bc != null && bc.HasTag(RoomConstraints.ConstraintTags.LuxuryBedType),
                        (Room room) =>
                        {
                            if (room == null || room.buildings == null)
                            {
                                return false;
                            }

                            int count = 0;
                            List<KPrefabID> buildings = room.buildings;
                            for (int i = 0; i < buildings.Count; i++)
                            {
                                KPrefabID b = buildings[i];
                                if (b != null && b.HasTag(RoomConstraints.ConstraintTags.LuxuryBedType))
                                {
                                    count++;
                                }
                            }

                            return count == 2;
                        },
                        1,
                        "两张舒适的床",
                        "房间内必须正好有两张舒适的床");
                }

                return luxuryBedDoubleConstraint;
            }
        }

        public static void RegisterEffectsAndRoomType(Db db)
        {
            if (db == null || db.effects == null || db.RoomTypes == null)
            {
                return;
            }

            RegisterEffects(db);
            RegisterRoomType(db);
        }

        private static void RegisterEffects(Db db)
        {
            if (!db.effects.Exists(RoomEffectId))
            {
                Effect roomBedroom = db.effects.TryGet("RoomBedroom");
                float duration = roomBedroom != null ? roomBedroom.duration : 600f;
                string stompGroup = roomBedroom != null ? roomBedroom.stompGroup : "RoomSleep";
                int stompPriority = roomBedroom != null ? roomBedroom.stompPriority : 0;

                Effect roomDoubleEffect = new Effect(
                    RoomEffectId,
                    "双人卧室",
                    "该复制人最近在双人卧室中休息过。",
                    duration,
                    show_in_ui: true,
                    trigger_floating_text: false,
                    is_bad: false,
                    emote: null,
                    emote_cooldown: -1f,
                    max_initial_delay: 0f,
                    stompGroup: stompGroup);
                roomDoubleEffect.stompPriority = stompPriority;
                roomDoubleEffect.Add(new AttributeModifier(db.Attributes.QualityOfLife.Id, 2f, "双人卧室"));
                db.effects.Add(roomDoubleEffect);
            }

            if (!db.effects.Exists(CompanionEffectId))
            {
                Effect companionEffect = new Effect(
                    CompanionEffectId,
                    "相伴入眠",
                    "该复制人曾与合拍的室友在双人卧室中共眠。",
                    CompanionEffectDurationSeconds,
                    show_in_ui: true,
                    trigger_floating_text: true,
                    is_bad: false);
                companionEffect.Add(new AttributeModifier(db.Attributes.QualityOfLife.Id, 2f, "相伴入眠"));
                db.effects.Add(companionEffect);
            }
        }

        private static void RegisterRoomType(Db db)
        {
            RoomType existing = db.RoomTypes.GetRoomTypeForID(RoomTypeId);
            if (existing != null)
            {
                AppendUpgradePath(db.RoomTypes.Bedroom, existing);
                AppendUpgradePath(db.RoomTypes.Barracks, existing);
                return;
            }

            RoomType doubleBedroom = new RoomType(
                RoomTypeId,
                "双人卧室",
                "一座供两位复制人共同居住的精致卧室。\n\n在双人卧室中休息可提升复制人的士气。",
                "在双人卧室中休息可提升士气。\n\n与合拍的室友共眠满 1 小时后醒来可获得额外士气加成，但睡眠体力恢复速率降低。",
                ROOMS.TYPES.PRIVATE_BEDROOM.EFFECT,
                db.RoomTypeCategories.Sleep,
                LuxuryBedDoubleConstraint,
                new RoomConstraints.Constraint[]
                {
                    RoomConstraints.NO_COTS,
                    RoomConstraints.MINIMUM_SIZE_24,
                    RoomConstraints.MAXIMUM_SIZE_64,
                    RoomConstraints.CEILING_HEIGHT_4,
                    RoomConstraints.DECORATIVE_ITEM_2,
                    RoomConstraints.NO_INDUSTRIAL_MACHINERY,
                    RoomConstraints.IS_BACKWALLED
                },
                new RoomDetails.Detail[]
                {
                    RoomDetails.SIZE,
                    RoomDetails.BUILDING_COUNT
                },
                priority: 1,
                upgrade_paths: null,
                single_assignee: false,
                priority_building_use: false,
                effects: new[] { RoomEffectId },
                sortKey: 5);

            db.RoomTypes.Add(doubleBedroom);
            AppendUpgradePath(db.RoomTypes.Bedroom, doubleBedroom);
            AppendUpgradePath(db.RoomTypes.Barracks, doubleBedroom);
        }

        private static void AppendUpgradePath(RoomType source, RoomType target)
        {
            if (source == null || target == null)
            {
                return;
            }

            if (UpgradePathsSetter == null)
            {
                Debug.LogWarning("[Oni-Utils] Failed to find RoomType.upgrade_paths setter.");
                return;
            }

            RoomType[] current = source.upgrade_paths;
            if (current != null)
            {
                for (int i = 0; i < current.Length; i++)
                {
                    if (current[i] == target)
                    {
                        return;
                    }
                }

                RoomType[] next = new RoomType[current.Length + 1];
                Array.Copy(current, next, current.Length);
                next[current.Length] = target;
                UpgradePathsSetter.Invoke(source, new object[] { next });
            }
            else
            {
                UpgradePathsSetter.Invoke(source, new object[] { new[] { target } });
            }
        }

        public static bool IsDoubleBedroom(Room room)
        {
            return room != null && room.roomType != null && room.roomType.Id == RoomTypeId;
        }

        public static Room GetRoomOfObject(GameObject go)
        {
            if (go == null || Game.Instance == null || Game.Instance.roomProber == null)
            {
                return null;
            }

            return Game.Instance.roomProber.GetRoomOfGameObject(go);
        }

        public static string NormalizeGender(MinionIdentity mi)
        {
            if (mi == null || string.IsNullOrWhiteSpace(mi.genderStringKey))
            {
                return "NB";
            }

            return mi.genderStringKey.Trim().ToUpperInvariant();
        }

        public static bool AreGendersCompatible(MinionIdentity a, MinionIdentity b)
        {
            if (a == null || b == null)
            {
                return false;
            }

            string ga = NormalizeGender(a);
            string gb = NormalizeGender(b);

            if (ga == "NB" && gb == "NB")
            {
                return true;
            }

            return (ga == "MALE" && gb == "FEMALE") || (ga == "FEMALE" && gb == "MALE");
        }

        public static bool IsAliveStandardMinion(MinionIdentity mi, out DoubleBedroomCompanionComponent comp)
        {
            comp = null;
            if (mi == null || mi.gameObject == null)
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

            return mi.TryGetComponent(out comp) && comp != null;
        }

        public static bool HasActiveBuffFromOther(MinionIdentity holder, MinionIdentity candidate)
        {
            if (!IsAliveStandardMinion(holder, out DoubleBedroomCompanionComponent holderComp))
            {
                return false;
            }

            Effects effects = holder.GetComponent<Effects>();
            if (effects == null || !effects.HasEffect(CompanionEffectId))
            {
                holderComp.buffPartner = null;
                return false;
            }

            MinionIdentity bound = holderComp.buffPartner != null ? holderComp.buffPartner.Get() : null;
            if (bound != null && bound == candidate)
            {
                return false;
            }

            return true;
        }

        public static bool CanTriggerCompanionMorale(MinionIdentity receiver, MinionIdentity provider)
        {
            if (receiver == null || provider == null || receiver == provider)
            {
                return false;
            }

            if (!IsAliveStandardMinion(receiver, out _) || !IsAliveStandardMinion(provider, out _))
            {
                return false;
            }

            if (!AreGendersCompatible(receiver, provider))
            {
                return false;
            }

            if (HasActiveBuffFromOther(provider, receiver))
            {
                return false;
            }

            if (HasActiveBuffFromOther(receiver, provider))
            {
                return false;
            }

            return true;
        }

        public static MinionIdentity FindSleepingPartnerInRoom(Room room, MinionIdentity self)
        {
            if (room == null || room.buildings == null || self == null)
            {
                return null;
            }

            List<KPrefabID> buildings = room.buildings;
            for (int i = 0; i < buildings.Count; i++)
            {
                KPrefabID b = buildings[i];
                if (b == null || !b.HasTag(RoomConstraints.ConstraintTags.LuxuryBedType))
                {
                    continue;
                }

                Sleepable sleepable = b.GetComponent<Sleepable>();
                if (sleepable == null || sleepable.worker == null)
                {
                    continue;
                }

                MinionIdentity other = sleepable.worker.GetComponent<MinionIdentity>();
                if (other != null && other != self && IsAliveStandardMinion(other, out _))
                {
                    return other;
                }
            }

            return null;
        }

        public static void RefreshRoomStaminaEffects(Room room)
        {
            if (!IsDoubleBedroom(room) || room.buildings == null)
            {
                return;
            }

            List<KPrefabID> buildings = room.buildings;
            for (int i = 0; i < buildings.Count; i++)
            {
                KPrefabID b = buildings[i];
                if (b == null || !b.HasTag(RoomConstraints.ConstraintTags.LuxuryBedType))
                {
                    continue;
                }

                Sleepable sleepable = b.GetComponent<Sleepable>();
                if (sleepable == null || sleepable.worker == null)
                {
                    continue;
                }

                if (!sleepable.worker.TryGetComponent(out DoubleBedroomCompanionComponent comp) || comp == null)
                {
                    continue;
                }

                if (!comp.isSleepingInDoubleBedroom)
                {
                    continue;
                }

                MinionIdentity self = comp.GetComponent<MinionIdentity>();
                MinionIdentity partner = FindSleepingPartnerInRoom(room, self);
                comp.ApplyStaminaEffectForState(partner);
            }
        }
    }

    [SerializationConfig(KSerialization.MemberSerialization.OptIn)]
    public sealed class DoubleBedroomCompanionComponent : KMonoBehaviour, ISaveLoadable, ISim1000ms
    {
        [KSerialization.Serialize]
        public Ref<MinionIdentity> buffPartner;

        internal bool isSleepingInDoubleBedroom;
        internal Sleepable currentSleepable;
        internal Sleepable lastCheckedSleepable;
        internal MinionIdentity sessionPartner;
        internal float sessionOverlapSeconds;
        internal bool sessionQualified;
        internal string appliedStaminaEffectId;

        private MinionIdentity minionIdentity;
        private Effects effects;

        protected override void OnSpawn()
        {
            base.OnSpawn();
            minionIdentity = GetComponent<MinionIdentity>();
            effects = GetComponent<Effects>();
            PruneStalePartnerRef();
        }

        protected override void OnCleanUp()
        {
            ClearAppliedStaminaEffects();
            ResetSession();
            base.OnCleanUp();
        }

        public void BeginSleepSession(Sleepable sleepable, Room room)
        {
            if (sleepable == null || !DoubleBedroom.IsDoubleBedroom(room))
            {
                return;
            }

            isSleepingInDoubleBedroom = true;
            currentSleepable = sleepable;
            lastCheckedSleepable = sleepable;
            sessionPartner = null;
            sessionOverlapSeconds = 0f;
            sessionQualified = false;
            appliedStaminaEffectId = null;

            DoubleBedroom.RefreshRoomStaminaEffects(room);
        }

        public void EndSleepSession(Sleepable sleepable)
        {
            lastCheckedSleepable = null;
            if (!isSleepingInDoubleBedroom)
            {
                return;
            }

            if (currentSleepable != null && sleepable != null && currentSleepable != sleepable)
            {
                return;
            }

            Room room = DoubleBedroom.GetRoomOfObject(sleepable != null ? sleepable.gameObject : (currentSleepable != null ? currentSleepable.gameObject : null));
            bool qualified = sessionQualified;
            MinionIdentity partner = sessionPartner;

            ClearAppliedStaminaEffects();
            ResetSession();

            if (minionIdentity == null)
            {
                minionIdentity = GetComponent<MinionIdentity>();
            }
            if (effects == null)
            {
                effects = GetComponent<Effects>();
            }

            if (qualified && partner != null && effects != null && DoubleBedroom.CanTriggerCompanionMorale(minionIdentity, partner))
            {
                effects.Add(DoubleBedroom.CompanionEffectId, should_save: true);
                buffPartner = new Ref<MinionIdentity>(partner);

                if (SpecialTraits.HasSpecialTrait(partner.gameObject, SpecialTraits.NaturalBeautyId))
                {
                    effects.Add(SpecialTraits.EffectNaturalBeautyRoommateId, should_save: true);
                }
            }

            if (DoubleBedroom.IsDoubleBedroom(room))
            {
                DoubleBedroom.RefreshRoomStaminaEffects(room);
            }
        }

        public void Sim1000ms(float dt)
        {
            if (!isSleepingInDoubleBedroom)
            {
                PruneStalePartnerRef();
                return;
            }

            if (currentSleepable == null || currentSleepable.worker == null || currentSleepable.worker.gameObject != gameObject)
            {
                ClearAppliedStaminaEffects();
                ResetSession();
                return;
            }

            Room room = DoubleBedroom.GetRoomOfObject(currentSleepable.gameObject);
            if (!DoubleBedroom.IsDoubleBedroom(room))
            {
                ClearAppliedStaminaEffects();
                ResetSession();
                return;
            }

            if (minionIdentity == null)
            {
                minionIdentity = GetComponent<MinionIdentity>();
            }

            MinionIdentity partner = DoubleBedroom.FindSleepingPartnerInRoom(room, minionIdentity);
            if (partner != null && DoubleBedroom.CanTriggerCompanionMorale(minionIdentity, partner))
            {
                if (!sessionQualified)
                {
                    if (sessionPartner != partner)
                    {
                        sessionPartner = partner;
                        sessionOverlapSeconds = 0f;
                    }

                    sessionOverlapSeconds += dt;
                    if (sessionOverlapSeconds >= DoubleBedroom.OverlapThresholdSeconds)
                    {
                        sessionQualified = true;
                    }
                }
            }

            ApplyStaminaEffectForState(partner);
        }

        internal void ApplyStaminaEffectForState(MinionIdentity partner)
        {
            if (effects == null)
            {
                effects = GetComponent<Effects>();
            }
            if (minionIdentity == null)
            {
                minionIdentity = GetComponent<MinionIdentity>();
            }
            if (effects == null || minionIdentity == null)
            {
                return;
            }

            bool qualifiesForMorale = sessionQualified || (partner != null && DoubleBedroom.CanTriggerCompanionMorale(minionIdentity, partner));
            string desiredEffectId = qualifiesForMorale
                ? DoubleBedroom.LuxuryBarracksStaminaEffectId
                : DoubleBedroom.BedroomStaminaEffectId;
            string oppositeEffectId = qualifiesForMorale
                ? DoubleBedroom.BedroomStaminaEffectId
                : DoubleBedroom.LuxuryBarracksStaminaEffectId;

            if (appliedStaminaEffectId == desiredEffectId && effects.HasEffect(desiredEffectId) && !effects.HasEffect(oppositeEffectId))
            {
                return;
            }

            if (effects.HasEffect(oppositeEffectId))
            {
                effects.Remove(oppositeEffectId);
            }

            if (!effects.HasEffect(desiredEffectId))
            {
                effects.Add(desiredEffectId, should_save: false);
            }

            appliedStaminaEffectId = desiredEffectId;
        }

        internal void ClearAppliedStaminaEffects()
        {
            if (effects == null)
            {
                effects = GetComponent<Effects>();
            }

            if (effects != null)
            {
                if (effects.HasEffect(DoubleBedroom.BedroomStaminaEffectId))
                {
                    effects.Remove(DoubleBedroom.BedroomStaminaEffectId);
                }
                if (effects.HasEffect(DoubleBedroom.LuxuryBarracksStaminaEffectId))
                {
                    effects.Remove(DoubleBedroom.LuxuryBarracksStaminaEffectId);
                }
            }

            appliedStaminaEffectId = null;
        }

        private void ResetSession()
        {
            isSleepingInDoubleBedroom = false;
            currentSleepable = null;
            sessionPartner = null;
            sessionOverlapSeconds = 0f;
            sessionQualified = false;
            appliedStaminaEffectId = null;
        }

        private void PruneStalePartnerRef()
        {
            if (buffPartner == null)
            {
                return;
            }

            if (effects == null)
            {
                effects = GetComponent<Effects>();
            }

            if (effects == null || !effects.HasEffect(DoubleBedroom.CompanionEffectId))
            {
                buffPartner = null;
            }
        }
    }

    [HarmonyPatch(typeof(Db), nameof(Db.Initialize))]
    public static class Db_Initialize_DoubleBedroom_Patch
    {
        public static void Postfix(Db __instance)
        {
            DoubleBedroom.RegisterEffectsAndRoomType(__instance);
        }
    }

    [HarmonyPatch(typeof(MinionConfig), nameof(MinionConfig.CreatePrefab))]
    public static class MinionConfig_CreatePrefab_DoubleBedroom_Patch
    {
        public static void Postfix(GameObject __result)
        {
            if (__result != null)
            {
                __result.AddOrGet<DoubleBedroomCompanionComponent>();
            }
        }
    }

    [HarmonyPatch(typeof(Sleepable), "OnStartWork")]
    public static class Sleepable_OnStartWork_DoubleBedroom_Patch
    {
        public static void Postfix(Sleepable __instance, WorkerBase worker)
        {
            if (__instance == null || worker == null)
            {
                return;
            }

            if (!worker.TryGetComponent(out DoubleBedroomCompanionComponent comp) || comp == null)
            {
                return;
            }

            if (__instance.GetComponent<Bed>() == null)
            {
                comp.lastCheckedSleepable = __instance;
                return;
            }

            Room room = DoubleBedroom.GetRoomOfObject(__instance.gameObject);
            if (DoubleBedroom.IsDoubleBedroom(room))
            {
                comp.BeginSleepSession(__instance, room);
            }
            else
            {
                comp.lastCheckedSleepable = __instance;
            }
        }
    }

    [HarmonyPatch(typeof(Sleepable), "OnWorkTick")]
    public static class Sleepable_OnWorkTick_DoubleBedroom_Patch
    {
        public static void Postfix(Sleepable __instance, WorkerBase worker)
        {
            if (__instance == null || worker == null)
            {
                return;
            }

            if (!worker.TryGetComponent(out DoubleBedroomCompanionComponent comp) || comp == null)
            {
                return;
            }

            if (comp.isSleepingInDoubleBedroom || comp.lastCheckedSleepable == __instance)
            {
                return;
            }

            comp.lastCheckedSleepable = __instance;
            if (__instance.GetComponent<Bed>() == null)
            {
                return;
            }

            Room room = DoubleBedroom.GetRoomOfObject(__instance.gameObject);
            if (DoubleBedroom.IsDoubleBedroom(room))
            {
                comp.BeginSleepSession(__instance, room);
            }
        }
    }

    [HarmonyPatch(typeof(Sleepable), "OnStopWork")]
    public static class Sleepable_OnStopWork_DoubleBedroom_Patch
    {
        public static void Prefix(Sleepable __instance, WorkerBase worker)
        {
            if (worker == null)
            {
                return;
            }

            if (worker.TryGetComponent(out DoubleBedroomCompanionComponent comp) && comp != null)
            {
                comp.EndSleepSession(__instance);
            }
        }
    }
}
