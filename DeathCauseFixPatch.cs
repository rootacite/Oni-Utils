using System;
using HarmonyLib;
using KSerialization;
using UnityEngine;

namespace OniUtils
{
    /// <summary>
    /// Fixes vanilla ONI reporting Deaths.Slain ("死亡：被杀") for every HitPoints-depletion death
    /// (including scalding, frostbite, radbolt impacts, comet strikes, and unknown HP drains).
    /// Tracks the actual damage source via a ThreadStatic scope around vanilla damage callers,
    /// persists the last real damage cause across incapacitation save/load, and resolves the
    /// accurate Death in both Health.Kill and IncapacitationMonitor.GetCauseOfIncapacitation.
    /// </summary>
    public static class DeathCauseFix
    {
        public enum CauseKind
        {
            None = 0,
            Overheating = 1,
            Frozen = 2,
            HitByHighEnergyParticle = 3,
            Explosion = 4,
            Combat = 5,
            AcidCorrosion = 6,
            HClCorrosion = 7,
            NaOHCorrosion = 8,
            MoltenNaOHCorrosion = 9
        }

        [ThreadStatic]
        private static CauseKind currentCause;

        public static CauseKind CurrentCause => currentCause;

        public static void Push(CauseKind cause, out CauseKind prev)
        {
            prev = currentCause;
            currentCause = cause;
        }

        public static void Pop(CauseKind prev)
        {
            currentCause = prev;
        }

        public static Death ResolveDeath(CauseKind cause)
        {
            Database.Deaths deaths = Db.Get()?.Deaths;
            if (deaths == null)
            {
                return null;
            }

            switch (cause)
            {
                case CauseKind.Overheating:
                    return deaths.Overheating;
                case CauseKind.Frozen:
                    return deaths.Frozen;
                case CauseKind.HitByHighEnergyParticle:
                    return deaths.HitByHighEnergyParticle;
                case CauseKind.Explosion:
                    return deaths.Explosion;
                case CauseKind.Combat:
                    return deaths.Slain;
                case CauseKind.AcidCorrosion:
                    SulfurChemistryHazards.EnsureDbEntries();
                    return SulfurChemistryHazards.AcidCorrosionDeath ?? deaths.Generic;
                case CauseKind.HClCorrosion:
                    ChlorAlkaliHazards.EnsureDbEntries();
                    return ChlorAlkaliHazards.HClDeath ?? deaths.Generic;
                case CauseKind.NaOHCorrosion:
                    ChlorAlkaliHazards.EnsureDbEntries();
                    return ChlorAlkaliHazards.NaOHDeath ?? deaths.Generic;
                case CauseKind.MoltenNaOHCorrosion:
                    ChlorAlkaliHazards.EnsureDbEntries();
                    return ChlorAlkaliHazards.MoltenNaOHDeath ?? deaths.Generic;
                default:
                    return deaths.Generic;
            }
        }

        public static Death ResolveDeathForObject(GameObject go)
        {
            if (currentCause != CauseKind.None)
            {
                return ResolveDeath(currentCause);
            }

            if (go != null && go.TryGetComponent(out DeathCauseTrackerComponent tracker) && tracker != null)
            {
                return ResolveDeath((CauseKind)tracker.LastDamageCause);
            }

            return Db.Get()?.Deaths?.Generic;
        }
    }

    [SerializationConfig(KSerialization.MemberSerialization.OptIn)]
    public class DeathCauseTrackerComponent : KMonoBehaviour, ISaveLoadable
    {
        [KSerialization.Serialize]
        private int lastDamageCause;

        public int LastDamageCause => lastDamageCause;

        public void RecordDamageCause(DeathCauseFix.CauseKind cause)
        {
            if (cause != DeathCauseFix.CauseKind.None)
            {
                lastDamageCause = (int)cause;
            }
        }

        public void ClearCause()
        {
            lastDamageCause = (int)DeathCauseFix.CauseKind.None;
        }
    }

    [HarmonyPatch(typeof(BaseMinionConfig), nameof(BaseMinionConfig.BaseMinion))]
    public static class BaseMinionConfig_BaseMinion_DeathCauseFix_Patch
    {
        public static void Postfix(GameObject __result)
        {
            if (__result != null)
            {
                __result.AddOrGet<DeathCauseTrackerComponent>();
            }
        }
    }

    [HarmonyPatch(typeof(ScaldingMonitor), nameof(ScaldingMonitor.TakeScaldDamage))]
    public static class ScaldingMonitor_TakeScaldDamage_DeathCause_Patch
    {
        public static void Prefix(out DeathCauseFix.CauseKind __state)
        {
            DeathCauseFix.Push(DeathCauseFix.CauseKind.Overheating, out __state);
        }

        public static Exception Finalizer(Exception __exception, DeathCauseFix.CauseKind __state)
        {
            DeathCauseFix.Pop(__state);
            return __exception;
        }
    }

    [HarmonyPatch(typeof(ScaldingMonitor), nameof(ScaldingMonitor.TakeColdDamage))]
    public static class ScaldingMonitor_TakeColdDamage_DeathCause_Patch
    {
        public static void Prefix(out DeathCauseFix.CauseKind __state)
        {
            DeathCauseFix.Push(DeathCauseFix.CauseKind.Frozen, out __state);
        }

        public static Exception Finalizer(Exception __exception, DeathCauseFix.CauseKind __state)
        {
            DeathCauseFix.Pop(__state);
            return __exception;
        }
    }

    [HarmonyPatch(typeof(HighEnergyParticle), nameof(HighEnergyParticle.CheckCollision))]
    public static class HighEnergyParticle_CheckCollision_DeathCause_Patch
    {
        public static void Prefix(out DeathCauseFix.CauseKind __state)
        {
            DeathCauseFix.Push(DeathCauseFix.CauseKind.HitByHighEnergyParticle, out __state);
        }

        public static Exception Finalizer(Exception __exception, DeathCauseFix.CauseKind __state)
        {
            DeathCauseFix.Pop(__state);
            return __exception;
        }
    }

    [HarmonyPatch(typeof(Comet), "DamageThings")]
    public static class Comet_DamageThings_DeathCause_Patch
    {
        public static void Prefix(out DeathCauseFix.CauseKind __state)
        {
            DeathCauseFix.Push(DeathCauseFix.CauseKind.Explosion, out __state);
        }

        public static Exception Finalizer(Exception __exception, DeathCauseFix.CauseKind __state)
        {
            DeathCauseFix.Pop(__state);
            return __exception;
        }
    }

    [HarmonyPatch(typeof(Hit), "DeliverHit")]
    public static class Hit_DeliverHit_DeathCause_Patch
    {
        public static void Prefix(out DeathCauseFix.CauseKind __state)
        {
            DeathCauseFix.Push(DeathCauseFix.CauseKind.Combat, out __state);
        }

        public static Exception Finalizer(Exception __exception, DeathCauseFix.CauseKind __state)
        {
            DeathCauseFix.Pop(__state);
            return __exception;
        }
    }

    [HarmonyPatch(typeof(Health), nameof(Health.Damage))]
    public static class Health_Damage_DeathCause_Patch
    {
        public static void Prefix(Health __instance, float amount)
        {
            if (__instance == null || amount <= 0f || DeathCauseFix.CurrentCause == DeathCauseFix.CauseKind.None)
            {
                return;
            }

            if (__instance.TryGetComponent(out DeathCauseTrackerComponent tracker) && tracker != null)
            {
                tracker.RecordDamageCause(DeathCauseFix.CurrentCause);
            }
        }
    }

    [HarmonyPatch(typeof(Health), "OnRecover")]
    public static class Health_OnRecover_DeathCause_Patch
    {
        public static void Postfix(Health __instance)
        {
            if (__instance != null && __instance.TryGetComponent(out DeathCauseTrackerComponent tracker) && tracker != null)
            {
                tracker.ClearCause();
            }
        }
    }

    [HarmonyPatch(typeof(Health), "Kill")]
    public static class Health_Kill_DeathCause_Patch
    {
        public static bool Prefix(Health __instance)
        {
            if (__instance == null)
            {
                return true;
            }

            DeathMonitor.Instance smi = __instance.gameObject.GetSMI<DeathMonitor.Instance>();
            if (smi != null)
            {
                Death cause = DeathCauseFix.ResolveDeathForObject(__instance.gameObject);
                if (cause != null)
                {
                    smi.Kill(cause);
                    return false;
                }
            }

            return true;
        }
    }

    [HarmonyPatch(typeof(IncapacitationMonitor.Instance), nameof(IncapacitationMonitor.Instance.GetCauseOfIncapacitation))]
    public static class IncapacitationMonitor_GetCauseOfIncapacitation_DeathCause_Patch
    {
        public static void Postfix(IncapacitationMonitor.Instance __instance, ref Death __result)
        {
            if (__instance == null || __instance.gameObject == null)
            {
                return;
            }

            Health health = __instance.GetComponent<Health>();
            if (health == null || health.CauseOfIncapacitation != GameTags.HitPointsDepleted)
            {
                return;
            }

            Death resolved = DeathCauseFix.ResolveDeathForObject(__instance.gameObject);
            if (resolved != null)
            {
                __result = resolved;
            }
        }
    }

    [HarmonyPatch(typeof(DeathMonitor.Instance), nameof(DeathMonitor.Instance.ApplyDeath))]
    public static class DeathMonitor_ApplyDeath_DeathCause_Patch
    {
        public static void Prefix(DeathMonitor.Instance __instance)
        {
            if (__instance == null || !__instance.IsDuplicant || __instance.sm == null)
            {
                return;
            }

            if (__instance.sm.death.Get(__instance) == null)
            {
                Death fallback = DeathCauseFix.ResolveDeathForObject(__instance.gameObject);
                if (fallback != null)
                {
                    __instance.sm.death.Set(fallback, __instance);
                }
            }
        }
    }

    // Defensive guard against missing custom Death resources or destroyed targets on old-save notifications.
    [HarmonyPatch(typeof(DeathMessage), nameof(DeathMessage.GetMessageBody))]
    public static class DeathMessage_GetMessageBody_SafeGuard_Patch
    {
        public static bool Prefix(DeathMessage __instance, ref string __result)
        {
            if (__instance == null)
            {
                __result = string.Empty;
                return false;
            }
            ResourceRef<Death> deathRef = Traverse.Create(__instance).Field("death").GetValue<ResourceRef<Death>>();
            Death death = deathRef != null ? deathRef.Get() : null;
            if (death == null)
            {
                death = Db.Get()?.Deaths?.Generic;
            }
            string desc = death != null && death.description != null ? death.description : "{Target}死了。";
            MessageTarget target = __instance.GetTarget();
            string targetName = target != null ? target.GetName() : "复制人";
            __result = desc.Replace("{Target}", targetName);
            return false;
        }
    }
}
