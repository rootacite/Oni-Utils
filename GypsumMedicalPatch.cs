using System.Collections.Generic;
using HarmonyLib;
using Klei.AI;
using UnityEngine;

namespace OniUtils
{
    /// <summary>
    /// Adds Gypsum medical cast healing: when a Duplicant is injured (below max HP), another Duplicant
    /// automatically fetches 5 kg of Gypsum to them, granting +50% HitPoints recovery speed until healed.
    /// Uses a dedicated hidden child GameObject for the FetchChore target Storage so Duplicant carry
    /// storage and DropAll behavior are never polluted.
    /// </summary>
    public static class GypsumMedical
    {
        public const string GypsumCastEffectId = "OniUtils_GypsumCast";
        public const float GypsumCostKg = 5f;
        public const float CastDurationSec = 1800f; // 3 cycles

        public static void RegisterStrings()
        {
            Strings.Add("STRINGS.DUPLICANTS.MODIFIERS.ONIUTILS_GYPSUMCAST.NAME", "石膏固定");
            Strings.Add("STRINGS.DUPLICANTS.MODIFIERS.ONIUTILS_GYPSUMCAST.TOOLTIP",
                "使用石膏固定伤处，生命值回复速度提升 50%（痊愈后自动卸除）。");
        }

        public static void EnsureDbEntries()
        {
            Db db = Db.Get();
            if (db == null || db.effects == null)
            {
                return;
            }
            if (db.effects.TryGet(GypsumCastEffectId) != null)
            {
                return;
            }

            Effect effect = new Effect(
                GypsumCastEffectId,
                Strings.Get("STRINGS.DUPLICANTS.MODIFIERS.ONIUTILS_GYPSUMCAST.NAME"),
                Strings.Get("STRINGS.DUPLICANTS.MODIFIERS.ONIUTILS_GYPSUMCAST.TOOLTIP"),
                CastDurationSec,
                show_in_ui: true,
                trigger_floating_text: true,
                is_bad: false);
            effect.Add(new AttributeModifier(
                db.Amounts.HitPoints.deltaAttribute.Id,
                0.5f,
                Strings.Get("STRINGS.DUPLICANTS.MODIFIERS.ONIUTILS_GYPSUMCAST.NAME"),
                is_multiplier: true));
            db.effects.Add(effect);
        }
    }

    public class GypsumCastMonitor : KMonoBehaviour, ISim1000ms
    {
        [MyCmpGet] private Health health = null;
        [MyCmpGet] private Effects effects = null;

        private GameObject receiverGo;
        private Storage receiverStorage;
        private FetchChore activeChore;
        private int choreSpawnCell = -1;

        private static readonly Chore.Precondition NotSelfPrecondition = new Chore.Precondition
        {
            id = "OniUtils_GypsumNotSelf",
            description = "由其他复制人运送石膏",
            fn = delegate(ref Chore.Precondition.Context context, object data)
            {
                GameObject owner = data as GameObject;
                return owner == null || context.consumerState.gameObject != owner;
            }
        };

        private static readonly Chore.Precondition NotSweepArmPrecondition = new Chore.Precondition
        {
            id = "OniUtils_GypsumNotSweepArm",
            description = "需要复制人包扎",
            fn = delegate(ref Chore.Precondition.Context context, object data)
            {
                return !context.consumerState.hasSolidTransferArm;
            }
        };

        protected override void OnSpawn()
        {
            base.OnSpawn();
            receiverGo = new GameObject("OniUtils_GypsumReceiver");
            receiverGo.transform.SetParent(transform, worldPositionStays: false);
            receiverGo.transform.localPosition = Vector3.zero;
            receiverGo.AddComponent<KPrefabID>().PrefabTag = TagManager.Create("OniUtils_GypsumReceiver");
            receiverGo.AddComponent<Workable>(); // Provides IApproachable for FetchChore CanMoveTo
            receiverStorage = receiverGo.AddComponent<Storage>();
            receiverStorage.showInUI = false;
            receiverStorage.allowItemRemoval = false;
            receiverStorage.capacityKg = 20f;
            receiverStorage.SetDefaultStoredItemModifiers(Storage.StandardSealedStorage);
            receiverGo.SetActive(true);
        }

        protected override void OnCleanUp()
        {
            CancelActiveChore();
            if (receiverGo != null)
            {
                Util.KDestroyGameObject(receiverGo);
                receiverGo = null;
                receiverStorage = null;
            }
            base.OnCleanUp();
        }

        public void Sim1000ms(float dt)
        {
            if (health == null || effects == null || receiverStorage == null || !CalciumCarbonateElements.EnsureIndices())
            {
                return;
            }

            if (health.IsDefeated())
            {
                CancelActiveChore();
                return;
            }

            if (health.hitPoints >= health.maxHitPoints - 0.1f)
            {
                CancelActiveChore();
                if (effects.HasEffect(GypsumMedical.GypsumCastEffectId))
                {
                    effects.Remove(GypsumMedical.GypsumCastEffectId);
                }
                return;
            }

            float delivered = receiverStorage.GetAmountAvailable(CalciumCarbonateElements.GypsumTag);
            if (delivered >= GypsumMedical.GypsumCostKg - 0.05f)
            {
                GypsumMedical.EnsureDbEntries();
                receiverStorage.ConsumeIgnoringDisease(CalciumCarbonateElements.GypsumTag, GypsumMedical.GypsumCostKg);
                effects.Add(GypsumMedical.GypsumCastEffectId, should_save: true);
                if (PopFXManager.Instance != null)
                {
                    PopFXManager.Instance.SpawnFX(PopFXManager.Instance.sprite_Plus, "石膏固定 (+50% 恢复)", transform, Vector3.up);
                }
                CancelActiveChore();
                return;
            }

            if (effects.HasEffect(GypsumMedical.GypsumCastEffectId))
            {
                CancelActiveChore();
                return;
            }

            if (activeChore != null && activeChore.isComplete)
            {
                activeChore = null;
            }

            int curCell = Grid.PosToCell(transform.position);
            if (activeChore != null && activeChore.driver == null && Grid.IsValidCell(choreSpawnCell) && Grid.IsValidCell(curCell))
            {
                int dist = Mathf.Abs(Grid.CellColumn(curCell) - Grid.CellColumn(choreSpawnCell))
                    + Mathf.Abs(Grid.CellRow(curCell) - Grid.CellRow(choreSpawnCell));
                if (dist > 4)
                {
                    CancelActiveChore();
                }
            }

            if (activeChore != null || !Grid.IsValidCell(curCell))
            {
                return;
            }

            WorldContainer world = ClusterManager.Instance != null ? ClusterManager.Instance.GetWorld(gameObject.GetMyWorldId()) : null;
            if (world == null || world.worldInventory == null)
            {
                return;
            }
            if (world.worldInventory.GetAmount(CalciumCarbonateElements.GypsumTag, includeRelatedWorlds: false) < GypsumMedical.GypsumCostKg)
            {
                return;
            }

            choreSpawnCell = curCell;
            activeChore = new FetchChore(
                Db.Get().ChoreTypes.DoctorFetch,
                receiverStorage,
                GypsumMedical.GypsumCostKg,
                new HashSet<Tag> { CalciumCarbonateElements.GypsumTag },
                FetchChore.MatchCriteria.MatchID,
                Tag.Invalid,
                operational_requirement: Operational.State.None);
            activeChore.AddPrecondition(NotSelfPrecondition, gameObject);
            activeChore.AddPrecondition(NotSweepArmPrecondition, null);
        }

        private void CancelActiveChore()
        {
            if (activeChore != null)
            {
                activeChore.Cancel("GypsumCastMonitor");
                activeChore = null;
            }
            choreSpawnCell = -1;
        }
    }

    [HarmonyPatch(typeof(Db), nameof(Db.Initialize))]
    public static class Db_Initialize_GypsumMedical_Patch
    {
        public static void Postfix()
        {
            GypsumMedical.RegisterStrings();
            GypsumMedical.EnsureDbEntries();
        }
    }

    [HarmonyPatch(typeof(MinionConfig), nameof(MinionConfig.CreatePrefab))]
    public static class MinionConfig_CreatePrefab_GypsumMedical_Patch
    {
        public static void Postfix(GameObject __result)
        {
            if (__result != null)
            {
                __result.AddOrGet<GypsumCastMonitor>();
            }
        }
    }
}
