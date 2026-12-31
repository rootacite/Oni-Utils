using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace OniUtils
{
    /// <summary>
    /// Closes the corpse-logistics loop:
    ///   1. Exposes dead Duplicant corpses under category tag GameTags.Corpse ("尸体") in SolidConduitInbox
    ///      (运输装载器) so auto-sweepers can load them onto conveyor rails (1 corpse = 1 unit = 30 kg per rail tile).
    ///   2. Strictly blocks living Duplicants from ever being picked up by auto-sweepers or FetchChores.
    ///   3. Adds an unmanned recipe to MilkPress (植物粉碎机): 1 unit Duplicant -> 30 kg Meat (no Duplicant operator required).
    /// </summary>
    public static class CorpseConveyable
    {
        public static string CorpseToMeatRecipeId { get; private set; }
        public const float CorpseMeatYieldKg = 30f;
        public const float CorpseProcessTimeSec = 20f;

        public static void RegisterStrings()
        {
            Strings.Add("STRINGS.MISC.TAGS.CORPSE", "尸体");
            Strings.Add("STRINGS.BUILDINGS.PREFABS.MILKPRESS.CORPSE_TO_MEAT_DESC",
                "自动粉碎 1 单位复制人尸体，产出 30 千克肉（无需复制人操作）。");
        }

        public static bool IsMinionPrefabTag(Tag tag)
        {
            return tag == MinionConfig.ID || tag == BionicMinionConfig.ID;
        }

        public static bool IsMinionEntity(KPrefabID prefabID)
        {
            return prefabID != null && (IsMinionPrefabTag(prefabID.PrefabTag) || prefabID.HasTag(GameTags.BaseMinion));
        }

        // Thread-safe tag check (safe inside GlobalJobManager worker threads such as SolidTransferArm.AsyncUpdate).
        public static bool IsDeadCorpseTags(KPrefabID prefabID)
        {
            return prefabID != null
                && prefabID.HasTag(GameTags.Corpse)
                && prefabID.HasTag(GameTags.Dead)
                && !prefabID.HasTag(GameTags.Dying);
        }

        // Main-thread ground-truth check including DeathMonitor state machine.
        public static bool IsDeadCorpse(KPrefabID prefabID)
        {
            if (!IsDeadCorpseTags(prefabID))
            {
                return false;
            }
            DeathMonitor.Instance dm = prefabID.GetSMI<DeathMonitor.Instance>();
            return dm == null || dm.IsDead();
        }

        public static void EnsureCorpseDiscovered(KPrefabID prefabID)
        {
            if (prefabID == null || DiscoveredResources.Instance == null)
            {
                return;
            }
            if (!prefabID.HasTag(GameTags.Corpse))
            {
                return;
            }
            if (IsMinionPrefabTag(prefabID.PrefabTag))
            {
                DiscoveredResources.Instance.Discover(prefabID.PrefabTag, GameTags.Corpse);
            }
        }

        public static void ScanExistingCorpses()
        {
            if (DiscoveredResources.Instance == null || Components.MinionIdentities == null)
            {
                return;
            }
            List<MinionIdentity> items = Components.MinionIdentities.Items;
            for (int i = 0; i < items.Count; i++)
            {
                MinionIdentity mi = items[i];
                if (mi == null) continue;
                KPrefabID pid = mi.GetComponent<KPrefabID>();
                if (pid != null && pid.HasTag(GameTags.Corpse))
                {
                    EnsureCorpseDiscovered(pid);
                }
            }
        }

        internal static void RegisterMilkPressRecipe()
        {
            ComplexRecipe.RecipeElement[] inputs =
            {
                new ComplexRecipe.RecipeElement(MinionConfig.ID, 1f)
            };
            ComplexRecipe.RecipeElement[] outputs =
            {
                new ComplexRecipe.RecipeElement(
                    MeatConfig.ID,
                    CorpseMeatYieldKg,
                    ComplexRecipe.RecipeElement.TemperatureOperation.AverageTemperature,
                    storeElement: false)
            };
            CorpseToMeatRecipeId = ComplexRecipeManager.MakeRecipeID("MilkPress", inputs, outputs);
            if (ComplexRecipeManager.Get().GetRecipe(CorpseToMeatRecipeId) == null)
            {
                new ComplexRecipe(CorpseToMeatRecipeId, inputs, outputs)
                {
                    time = CorpseProcessTimeSec,
                    description = Strings.Get("STRINGS.BUILDINGS.PREFABS.MILKPRESS.CORPSE_TO_MEAT_DESC"),
                    nameDisplay = ComplexRecipe.RecipeNameDisplay.Custom,
                    customName = "复制人尸体 → 肉 (30 千克)",
                    customSpritePrefabID = MeatConfig.ID,
                    fabricators = new List<Tag> { TagManager.Create("MilkPress") },
                    sortOrder = 999
                };
            }
        }

        public static bool IsCorpseRecipe(ComplexRecipe recipe)
        {
            return recipe != null && !string.IsNullOrEmpty(CorpseToMeatRecipeId) && recipe.id == CorpseToMeatRecipeId;
        }
    }

    /// <summary>
    /// Drives the MilkPress corpse->meat recipe automatically without needing a Duplicant operator,
    /// leaving all vanilla MilkPress recipes Duplicant-operated.
    /// </summary>
    public class MilkPressAutoCorpseController : KMonoBehaviour, ISim200ms
    {
        [MyCmpGet] private ComplexFabricator fabricator = null;
        [MyCmpGet] private Operational operational = null;

        private ProgressBar autoProgressBar;

        protected override void OnCleanUp()
        {
            HideProgressBar();
            base.OnCleanUp();
        }

        public void Sim200ms(float dt)
        {
            if (fabricator == null || operational == null)
            {
                HideProgressBar();
                return;
            }

            ComplexRecipe active = fabricator.CurrentWorkingOrder;
            if (!operational.IsOperational || !CorpseConveyable.IsCorpseRecipe(active))
            {
                HideProgressBar();
                return;
            }

            ShowProgressBar();
            float step = dt / Mathf.Max(0.1f, active.time);
            fabricator.OrderProgress += step;
            operational.SetActive(true);

            if (fabricator.OrderProgress >= 1f)
            {
                HideProgressBar();
                fabricator.CompleteWorkingOrder();
            }
        }

        private void ShowProgressBar()
        {
            if (autoProgressBar == null)
            {
                autoProgressBar = ProgressBar.CreateProgressBar(gameObject, () => fabricator != null ? fabricator.OrderProgress : 0f);
            }
            if (autoProgressBar != null)
            {
                autoProgressBar.enabled = true;
                autoProgressBar.SetVisibility(true);
            }
        }

        private void HideProgressBar()
        {
            if (autoProgressBar != null)
            {
                autoProgressBar.SetVisibility(false);
                autoProgressBar.enabled = false;
            }
        }
    }

    // 1. Add GameTags.Corpse to Conveyor Loader (运输装载器) filter list and discover existing corpses on old saves.
    [HarmonyPatch(typeof(SolidConduitInboxConfig), nameof(SolidConduitInboxConfig.DoPostConfigureComplete))]
    public static class SolidConduitInboxConfig_DoPostConfigureComplete_Corpse_Patch
    {
        public static void Postfix(GameObject go)
        {
            if (go == null) return;
            Storage storage = go.GetComponent<Storage>();
            if (storage != null && storage.storageFilters != null && !storage.storageFilters.Contains(GameTags.Corpse))
            {
                storage.storageFilters.Add(GameTags.Corpse);
            }
        }
    }

    [HarmonyPatch(typeof(SolidConduitInbox), "OnSpawn")]
    public static class SolidConduitInbox_OnSpawn_Corpse_Patch
    {
        public static void Prefix(SolidConduitInbox __instance)
        {
            if (__instance == null) return;
            Storage storage = __instance.GetComponent<Storage>();
            if (storage != null && storage.storageFilters != null && !storage.storageFilters.Contains(GameTags.Corpse))
            {
                storage.storageFilters.Add(GameTags.Corpse);
            }
            CorpseConveyable.ScanExistingCorpses();
        }
    }

    // 2. Discover dead Duplicant corpse under GameTags.Corpse as soon as DeathMonitor applies death.
    [HarmonyPatch(typeof(DeathMonitor.Instance), nameof(DeathMonitor.Instance.ApplyDeath))]
    public static class DeathMonitor_ApplyDeath_DiscoverCorpse_Patch
    {
        public static void Postfix(DeathMonitor.Instance __instance)
        {
            if (__instance == null || !__instance.IsDuplicant) return;
            KPrefabID pid = __instance.GetComponent<KPrefabID>();
            if (pid != null)
            {
                CorpseConveyable.EnsureCorpseDiscovered(pid);
            }
        }
    }

    // 3. Auto-sweeper relevance: allow dead corpses ONLY, never living/dying Duplicants.
    [HarmonyPatch(typeof(SolidTransferArm), "IsPickupableRelevantToMyInterests")]
    public static class SolidTransferArm_IsPickupableRelevant_Corpse_Patch
    {
        public static bool Prefix(SolidTransferArm __instance, KPrefabID prefabID, int storage_cell, ref bool __result)
        {
            if (prefabID == null || !CorpseConveyable.IsMinionEntity(prefabID))
            {
                return true;
            }
            __result = CorpseConveyable.IsDeadCorpseTags(prefabID) && __instance.IsCellReachable(storage_cell);
            return false;
        }
    }

    // 3b. Hard worker-thread-safe gate on Pickupable.CouldBePickedUpByTransferArm so living/dying Duplicants
    // can never enter any Auto-Sweeper candidate list.
    [HarmonyPatch(typeof(Pickupable), nameof(Pickupable.CouldBePickedUpByTransferArm), new[] { typeof(int) })]
    public static class Pickupable_CouldBePickedUpByTransferArm_Corpse_Patch
    {
        public static void Postfix(Pickupable __instance, ref bool __result)
        {
            if (!__result || __instance == null || __instance.KPrefabID == null)
            {
                return;
            }
            if (CorpseConveyable.IsMinionEntity(__instance.KPrefabID)
                && !CorpseConveyable.IsDeadCorpseTags(__instance.KPrefabID))
            {
                __result = false;
            }
        }
    }

    // 4. Hard safety gates: FetchManager and FetchAreaChore NEVER treat a living/dying Duplicant as a fetchable item.
    [HarmonyPatch(typeof(FetchManager), nameof(FetchManager.IsFetchablePickup))]
    public static class FetchManager_IsFetchablePickup_Corpse_Patch
    {
        public static void Postfix(Pickupable pickup, ref bool __result)
        {
            if (!__result || pickup == null || pickup.KPrefabID == null)
            {
                return;
            }
            if (CorpseConveyable.IsMinionEntity(pickup.KPrefabID)
                && !CorpseConveyable.IsDeadCorpse(pickup.KPrefabID))
            {
                __result = false;
            }
        }
    }

    [HarmonyPatch(
        typeof(FetchManager),
        nameof(FetchManager.IsFetchablePickup_Exclude),
        new[] { typeof(KPrefabID), typeof(Storage), typeof(float), typeof(HashSet<Tag>), typeof(Tag[]), typeof(Storage) })]
    public static class FetchManager_IsFetchablePickup_Exclude_Corpse_Patch
    {
        public static void Postfix(KPrefabID pickup_id, ref bool __result)
        {
            if (!__result || pickup_id == null)
            {
                return;
            }
            if (CorpseConveyable.IsMinionEntity(pickup_id)
                && !CorpseConveyable.IsDeadCorpse(pickup_id))
            {
                __result = false;
            }
        }
    }

    [HarmonyPatch(typeof(FetchAreaChore), "IsPickupableStillValidForChore")]
    public static class FetchAreaChore_IsPickupableStillValid_Corpse_Patch
    {
        public static void Postfix(Pickupable pickupable, ref bool __result)
        {
            if (!__result || pickupable == null || pickupable.KPrefabID == null)
            {
                return;
            }
            if (CorpseConveyable.IsMinionEntity(pickupable.KPrefabID)
                && !CorpseConveyable.IsDeadCorpse(pickupable.KPrefabID))
            {
                Debug.Log($"[Oni-Utils][Corpse] Blocked living/dying Duplicant from FetchAreaChore delivery: {pickupable.name}");
                __result = false;
            }
        }
    }

    // 4b. Replace missing "?" UI sprite for Minion / BionicMinion corpse filters with the Duplicant headshot sprite.
    [HarmonyPatch(typeof(Def), nameof(Def.GetUISprite), new[] { typeof(object), typeof(string), typeof(bool) })]
    public static class Def_GetUISprite_Corpse_Patch
    {
        public static bool Prefix(object item, ref Tuple<Sprite, Color> __result)
        {
            Tag tag = Tag.Invalid;
            if (item is Tag t)
            {
                tag = t;
            }
            else if (item is GameObject go && go != null)
            {
                KPrefabID kpid = go.GetComponent<KPrefabID>();
                if (kpid != null && CorpseConveyable.IsMinionPrefabTag(kpid.PrefabTag))
                {
                    tag = kpid.PrefabTag;
                }
            }

            if (!tag.IsValid || !CorpseConveyable.IsMinionPrefabTag(tag))
            {
                return true;
            }

            Sprite sprite = BaseMinionConfig.GetSpriteForMinionModel(tag);
            if (sprite == null)
            {
                sprite = Assets.GetSprite("ui_duplicant_minion_selection");
            }
            if (sprite == null)
            {
                return true;
            }

            __result = new Tuple<Sprite, Color>(sprite, Color.white);
            return false;
        }
    }

    // 5. MilkPress corpse->meat recipe + auto-operation controller.
    [HarmonyPatch(typeof(MilkPressConfig), nameof(MilkPressConfig.ConfigureBuildingTemplate))]
    public static class MilkPressConfig_ConfigureBuildingTemplate_Corpse_Patch
    {
        public static void Postfix(GameObject go)
        {
            if (go == null) return;
            go.AddOrGet<MilkPressAutoCorpseController>();
            CorpseConveyable.RegisterMilkPressRecipe();
        }
    }

    // Suppress operator WorkChore when the corpse recipe is active on MilkPress.
    [HarmonyPatch(typeof(ComplexFabricator), "UpdateChore")]
    public static class ComplexFabricator_UpdateChore_CorpseAuto_Patch
    {
        private static readonly MethodInfo CancelChoreMethod =
            typeof(ComplexFabricator).GetMethod("CancelChore", BindingFlags.Instance | BindingFlags.NonPublic);

        public static bool Prefix(ComplexFabricator __instance)
        {
            if (__instance == null || !CorpseConveyable.IsCorpseRecipe(__instance.CurrentWorkingOrder))
            {
                return true;
            }
            if (__instance.GetComponent<MilkPressAutoCorpseController>() == null)
            {
                return true;
            }
            CancelChoreMethod?.Invoke(__instance, null);
            return false;
        }
    }

    // Report HasWorker = true while MilkPress is auto-grinding a corpse so operational/status displays stay active.
    [HarmonyPatch(typeof(ComplexFabricator), nameof(ComplexFabricator.HasWorker), MethodType.Getter)]
    public static class ComplexFabricator_HasWorker_CorpseAuto_Patch
    {
        public static void Postfix(ComplexFabricator __instance, ref bool __result)
        {
            if (__result || __instance == null || !CorpseConveyable.IsCorpseRecipe(__instance.CurrentWorkingOrder))
            {
                return;
            }
            if (__instance.GetComponent<MilkPressAutoCorpseController>() != null)
            {
                __result = true;
            }
        }
    }

    // 6. Stop dead Duplicant corpses from falling under gravity while stored (loader/carried) or riding conveyor rails.
    // Vanilla FallWhenDeadMonitor never checks GameTags.Stored because Grave immediately destroys the corpse on delivery.
    [HarmonyPatch(typeof(FallWhenDeadMonitor.Instance), nameof(FallWhenDeadMonitor.Instance.IsFalling))]
    public static class FallWhenDeadMonitor_IsFalling_Stored_Patch
    {
        public static void Postfix(FallWhenDeadMonitor.Instance __instance, ref bool __result)
        {
            if (__result && __instance != null && __instance.HasTag(GameTags.Stored))
            {
                __result = false;
            }
        }
    }

    [HarmonyPatch(typeof(FallWhenDeadMonitor), nameof(FallWhenDeadMonitor.InitializeStates))]
    public static class FallWhenDeadMonitor_InitializeStates_Stored_Patch
    {
        public static void Postfix(FallWhenDeadMonitor __instance)
        {
            if (__instance == null || __instance.falling == null || __instance.standing == null)
            {
                return;
            }
            __instance.falling
                .TagTransition(GameTags.Stored, __instance.standing)
                .Transition(__instance.standing, (FallWhenDeadMonitor.Instance smi) => smi.HasTag(GameTags.Stored));
        }
    }

    [HarmonyPatch(typeof(Pickupable), nameof(Pickupable.OnStore))]
    public static class Pickupable_OnStore_ClearCorpseGravity_Patch
    {
        public static void Postfix(Pickupable __instance, object data)
        {
            if (__instance == null || __instance.KPrefabID == null)
            {
                return;
            }
            bool isStored = data is Storage || (data != null && data is Boxed<bool> boxed && boxed.value);
            if (!isStored || !CorpseConveyable.IsMinionPrefabTag(__instance.KPrefabID.PrefabTag))
            {
                return;
            }
            if (GameComps.Gravities != null && GameComps.Gravities.Has(__instance.gameObject))
            {
                GameComps.Gravities.Remove(__instance.gameObject);
            }
        }
    }
}
