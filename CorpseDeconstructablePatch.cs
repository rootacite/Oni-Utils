using System;
using System.Collections.Generic;
using HarmonyLib;
using KSerialization;
using STRINGS;
using TUNING;
using UnityEngine;

namespace OniUtils
{
    /// <summary>
    /// Allows dead Duplicant and Bionic Duplicant corpses to be marked for Deconstruction ([X]).
    /// - Standard Duplicant corpse -> 30 kg Meat
    /// - Bionic Duplicant corpse   -> 30 kg Steel
    /// Living duplicants and stored/carried corpses are strictly ignored.
    /// </summary>
    [SerializationConfig(KSerialization.MemberSerialization.OptIn)]
    public class CorpseDeconstructable : Workable, ISaveLoadable
    {
        public const float YieldMassKg = 30f;
        private const float DeconstructWorkTime = 10f;
        private const float FallbackTemperatureK = 293.15f;

        private static readonly Vector2 InitialVelocityRange = new Vector2(0.5f, 4f);
        private static readonly CellOffset[] SingleCellOffsets = { new CellOffset(0, 0) };

        private static readonly List<CorpseDeconstructable> ActiveInstances = new List<CorpseDeconstructable>();

        private static readonly Action<object, object> OnRefreshUserMenuDelegate = (object component, object data) =>
        {
            ((CorpseDeconstructable)component).OnRefreshUserMenu();
        };

        private static readonly Action<object, object> OnCancelDelegate = (object component, object data) =>
        {
            ((CorpseDeconstructable)component).CancelDeconstruction();
        };

        private static readonly Action<object, object> OnStoreDelegate = (object component, object data) =>
        {
            ((CorpseDeconstructable)component).OnStore();
        };

        [MyCmpGet]
        private KPrefabID prefabID = null;

        [MyCmpGet]
        private MinionIdentity minionIdentity = null;

        [MyCmpGet]
        private PrimaryElement primaryElement = null;

        [MyCmpGet]
        private KSelectable selectable = null;

        [KSerialization.Serialize]
        private bool isMarkedForDeconstruction;

        private Chore chore;
        private bool destroyed;
        private bool prioritizableRefAdded;

        public bool IsMarkedForDeconstruction => chore != null;

        public static void ClearActiveList()
        {
            ActiveInstances.Clear();
        }

        public static void MarkCorpseAtCell(int cell, PrioritySetting priority)
        {
            for (int i = ActiveInstances.Count - 1; i >= 0; i--)
            {
                CorpseDeconstructable corpse = ActiveInstances[i];
                if (corpse == null)
                {
                    ActiveInstances.RemoveAt(i);
                    continue;
                }

                if (!corpse.IsDeconstructableCorpse())
                {
                    continue;
                }

                if (Grid.PosToCell(corpse.transform.GetPosition()) != cell)
                {
                    continue;
                }

                corpse.QueueDeconstruction(userTriggered: true);

                if (corpse.chore != null && !corpse.destroyed)
                {
                    Prioritizable prioritizable = corpse.GetComponent<Prioritizable>();
                    if (prioritizable != null)
                    {
                        prioritizable.SetMasterPriority(priority);
                    }
                }
            }
        }

        public static void CancelCorpseAtCell(int cell)
        {
            for (int i = ActiveInstances.Count - 1; i >= 0; i--)
            {
                CorpseDeconstructable corpse = ActiveInstances[i];
                if (corpse == null)
                {
                    ActiveInstances.RemoveAt(i);
                    continue;
                }

                if (Grid.PosToCell(corpse.transform.GetPosition()) != cell)
                {
                    continue;
                }

                corpse.CancelDeconstruction();
            }
        }

        public bool IsBionic()
        {
            if (minionIdentity != null && minionIdentity.model == GameTags.Minions.Models.Bionic)
            {
                return true;
            }

            if (prefabID != null)
            {
                return prefabID.HasTag(GameTags.Minions.Models.Bionic)
                    || prefabID.PrefabID() == BionicMinionConfig.ID;
            }

            return false;
        }

        public bool IsDeconstructableCorpse()
        {
            if (this == null || destroyed || gameObject == null)
            {
                return false;
            }

            if (prefabID == null)
            {
                prefabID = GetComponent<KPrefabID>();
            }

            if (prefabID == null)
            {
                return false;
            }

            if (!prefabID.HasTag(GameTags.Corpse) && !prefabID.HasTag(GameTags.Dead))
            {
                return false;
            }

            // Do not allow deconstructing a corpse currently carried or stored inside a container/grave
            if (prefabID.HasTag(GameTags.Stored))
            {
                return false;
            }

            return true;
        }

        protected override void OnPrefabInit()
        {
            base.OnPrefabInit();
            faceTargetWhenWorking = true;
            synchronizeAnims = false;
            workerStatusItem = Db.Get().DuplicantStatusItems.Deconstructing;
            attributeConverter = Db.Get().AttributeConverters.ConstructionSpeed;
            attributeExperienceMultiplier = DUPLICANTSTATS.ATTRIBUTE_LEVELING.MOST_DAY_EXPERIENCE;
            minimumAttributeMultiplier = 0.75f;
            skillExperienceSkillGroup = Db.Get().SkillGroups.Building.Id;
            skillExperienceMultiplier = SKILLS.MOST_DAY_EXPERIENCE;
            multitoolContext = "build";
            multitoolHitEffectTag = EffectConfigs.BuildSplashId;
            workingPstComplete = null;
            workingPstFailed = null;
            SetWorkTime(DeconstructWorkTime);
        }

        protected override void OnSpawn()
        {
            base.OnSpawn();
            SetOffsetTable(OffsetGroups.BuildReachabilityTable(SingleCellOffsets, OffsetGroups.InvertedStandardTable, null));

            Subscribe(493375141, OnRefreshUserMenuDelegate, this);
            Subscribe(2127324410, OnCancelDelegate, this);
            Subscribe((int)GameHashes.OnStore, OnStoreDelegate, this);

            Movable movable = GetComponent<Movable>();
            if (movable != null)
            {
                movable.onDeliveryComplete -= OnCorpseDelivered;
                movable.onDeliveryComplete += OnCorpseDelivered;
            }

            if (!ActiveInstances.Contains(this))
            {
                ActiveInstances.Add(this);
            }

            if (IsDeconstructableCorpse())
            {
                EnsureFaller();
            }

            if (isMarkedForDeconstruction)
            {
                if (IsDeconstructableCorpse())
                {
                    QueueDeconstruction(userTriggered: false);
                }
                else
                {
                    isMarkedForDeconstruction = false;
                }
            }
        }

        protected override void OnCleanUp()
        {
            Movable movable = GetComponent<Movable>();
            if (movable != null)
            {
                movable.onDeliveryComplete -= OnCorpseDelivered;
            }
            RemoveFaller();
            ActiveInstances.Remove(this);
            CancelDeconstruction();
            base.OnCleanUp();
        }

        private void OnStore()
        {
            if (prefabID != null && prefabID.HasTag(GameTags.Stored))
            {
                RemoveFaller();
                CancelDeconstruction();
            }
        }

        private void OnCorpseDelivered(GameObject delivered)
        {
            if (delivered == null || !IsDeconstructableCorpse())
            {
                return;
            }

            Movable movable = GetComponent<Movable>();
            int cell = (movable != null && movable.StorageProxy != null)
                ? Grid.PosToCell(movable.StorageProxy.transform.GetPosition())
                : Grid.PosToCell(delivered.transform.GetPosition());

            if (Grid.IsValidCell(cell))
            {
                Vector3 pos = Grid.CellToPosCBC(cell, Grid.SceneLayer.Move);
                KCollider2D col = delivered.GetComponent<KCollider2D>();
                if (col != null)
                {
                    pos.y += GravityComponent.GetGroundOffset(col);
                }
                delivered.transform.SetPosition(pos);
            }

            KBatchedAnimController anim = delivered.GetComponent<KBatchedAnimController>();
            if (anim != null)
            {
                anim.SetSceneLayer(Grid.SceneLayer.Move);
            }

            RemoveFaller();
            EnsureFaller();
        }

        private void EnsureFaller()
        {
            if (gameObject == null || GameComps.Fallers == null || GameComps.Fallers.Has(gameObject))
            {
                return;
            }

            // Duplicants have Health, so Pickupable sets handleFallerComponents = false and never drops corpses by gravity.
            GameComps.Fallers.Add(gameObject, Vector2.zero);
        }

        private void RemoveFaller()
        {
            if (gameObject != null && GameComps.Fallers != null && GameComps.Fallers.Has(gameObject))
            {
                GameComps.Fallers.Remove(gameObject);
            }
        }

        public void QueueDeconstruction(bool userTriggered)
        {
            if (!IsDeconstructableCorpse())
            {
                return;
            }

            if (userTriggered && DebugHandler.InstantBuildMode)
            {
                OnCompleteWork(null);
                return;
            }

            if (chore != null)
            {
                return;
            }

            if (!prioritizableRefAdded)
            {
                Prioritizable.AddRef(gameObject);
                prioritizableRefAdded = true;
            }

            chore = new WorkChore<CorpseDeconstructable>(
                Db.Get().ChoreTypes.Deconstruct,
                this,
                null,
                run_until_complete: true,
                null,
                null,
                null,
                allow_in_red_alert: true,
                null,
                ignore_schedule_block: false,
                only_when_operational: false,
                null,
                is_preemptable: true,
                allow_in_context_menu: true,
                allow_prioritization: true,
                PriorityScreen.PriorityClass.basic,
                5,
                ignore_building_assignment: true);

            if (selectable != null)
            {
                selectable.AddStatusItem(Db.Get().BuildingStatusItems.PendingDeconstruction, this);
            }

            isMarkedForDeconstruction = true;
            Trigger(2108245096, (object)"Deconstruct");
        }

        public void CancelDeconstruction()
        {
            if (chore != null)
            {
                chore.Cancel("Cancelled corpse deconstruction");
                chore = null;
            }

            if (isMarkedForDeconstruction)
            {
                isMarkedForDeconstruction = false;
                if (selectable != null)
                {
                    selectable.RemoveStatusItem(Db.Get().BuildingStatusItems.PendingDeconstruction);
                }
                ShowProgressBar(show: false);
            }

            if (prioritizableRefAdded)
            {
                prioritizableRefAdded = false;
                Prioritizable.RemoveRef(gameObject);
            }
        }

        protected override void OnStartWork(WorkerBase worker)
        {
            if (progressBar != null)
            {
                progressBar.barColor = ProgressBarsConfig.Instance.GetBarColor("DeconstructBar");
            }

            if (selectable != null)
            {
                selectable.RemoveStatusItem(Db.Get().BuildingStatusItems.PendingDeconstruction);
            }

            Trigger(1830962028, (object)this);
        }

        protected override void OnCompleteWork(WorkerBase worker)
        {
            if (destroyed || !IsDeconstructableCorpse())
            {
                CancelDeconstruction();
                return;
            }

            destroyed = true;
            isMarkedForDeconstruction = false;
            chore = null;

            if (prioritizableRefAdded)
            {
                prioritizableRefAdded = false;
                Prioritizable.RemoveRef(gameObject);
            }

            if (DetailsScreen.Instance != null && DetailsScreen.Instance.CompareTargetWith(gameObject))
            {
                DetailsScreen.Instance.Show(show: false);
            }

            float temperature = FallbackTemperatureK;
            byte diseaseIdx = byte.MaxValue;
            int diseaseCount = 0;

            if (primaryElement != null)
            {
                temperature = primaryElement.Temperature;
                diseaseIdx = primaryElement.DiseaseIdx;
                diseaseCount = primaryElement.DiseaseCount;
                if (temperature <= 0f)
                {
                    temperature = primaryElement.InternalTemperature > 0f
                        ? primaryElement.InternalTemperature
                        : FallbackTemperatureK;
                }
            }

            Vector3 spawnPos = transform.GetPosition();
            int cell = Grid.PosToCell(spawnPos);
            Vector3 worldPos = Grid.IsValidCell(cell)
                ? Grid.CellToPosCBC(cell, Grid.SceneLayer.Ore)
                : spawnPos;

            GameObject yieldItem = IsBionic()
                ? SpawnSteel(worldPos, temperature, diseaseIdx, diseaseCount, worker)
                : SpawnMeat(worldPos, temperature, diseaseIdx, diseaseCount, worker);

            if (yieldItem != null)
            {
                int itemCell = Grid.PosToCell(yieldItem.transform.GetPosition());
                int aboveCell = Grid.CellAbove(itemCell);
                Vector2 velocity = ((!Grid.IsValidCell(itemCell) || !Grid.Solid[itemCell]) && (!Grid.IsValidCell(aboveCell) || !Grid.Solid[aboveCell]))
                    ? new Vector2(UnityEngine.Random.Range(-1f, 1f) * InitialVelocityRange.x, InitialVelocityRange.y)
                    : Vector2.zero;

                if (GameComps.Fallers.Has(yieldItem))
                {
                    GameComps.Fallers.Remove(yieldItem);
                }
                GameComps.Fallers.Add(yieldItem, velocity);

                if (PopFXManager.Instance != null)
                {
                    PrimaryElement itemPe = yieldItem.GetComponent<PrimaryElement>();
                    float mass = itemPe != null ? itemPe.Mass : YieldMassKg;
                    PopFXManager.Instance.SpawnFX(
                        Def.GetUISprite(yieldItem).first,
                        PopFXManager.Instance.sprite_Plus,
                        yieldItem.GetProperName() + " " + GameUtil.GetFormattedMass(mass),
                        yieldItem.transform,
                        Vector3.zero);
                }
            }

            string sound = GlobalAssets.GetSound("Finish_Deconstruction_Small");
            if (sound != null)
            {
                KMonoBehaviour.PlaySound3DAtLocation(sound, spawnPos);
            }

            ActiveInstances.Remove(this);
            gameObject.DeleteObject();
        }

        private static GameObject SpawnMeat(Vector3 pos, float temperature, byte diseaseIdx, int diseaseCount, WorkerBase worker)
        {
            GameObject prefab = Assets.GetPrefab(MeatConfig.ID);
            if (prefab == null)
            {
                Debug.LogWarning("[Oni-Utils] Meat prefab not found when deconstructing corpse.");
                return null;
            }

            GameObject meat = GameUtil.KInstantiate(prefab, pos, Grid.SceneLayer.Ore);
            PrimaryElement pe = meat.GetComponent<PrimaryElement>();
            if (pe != null)
            {
                pe.Mass = YieldMassKg;
                pe.Temperature = temperature;
                if (diseaseIdx != byte.MaxValue && diseaseCount > 0)
                {
                    pe.AddDisease(diseaseIdx, diseaseCount, "CorpseDeconstruct");
                }
            }

            meat.SetActive(true);
            meat.Trigger(580035959, (object)worker);
            return meat;
        }

        private static GameObject SpawnSteel(Vector3 pos, float temperature, byte diseaseIdx, int diseaseCount, WorkerBase worker)
        {
            Element steel = ElementLoader.FindElementByHash(SimHashes.Steel);
            if (steel == null || steel.substance == null)
            {
                Debug.LogWarning("[Oni-Utils] Steel element not found when deconstructing bionic corpse.");
                return null;
            }

            GameObject metal = steel.substance.SpawnResource(pos, YieldMassKg, temperature, diseaseIdx, diseaseCount);
            if (metal != null)
            {
                metal.Trigger(580035959, (object)worker);
            }
            return metal;
        }

        private void OnRefreshUserMenu()
        {
            if (!IsDeconstructableCorpse() || Game.Instance == null || Game.Instance.userMenu == null)
            {
                return;
            }

            string tooltip = chore == null
                ? (IsBionic() ? "拆除该仿生人尸体，获得 30 千克钢。" : "拆除该复制人尸体，获得 30 千克肉。")
                : UI.USERMENUACTIONS.DECONSTRUCT.TOOLTIP_OFF;

            KIconButtonMenu.ButtonInfo button = chore == null
                ? new KIconButtonMenu.ButtonInfo("action_deconstruct", UI.USERMENUACTIONS.DECONSTRUCT.NAME, ToggleDeconstruct, Action.NumActions, null, null, null, tooltip)
                : new KIconButtonMenu.ButtonInfo("action_deconstruct", UI.USERMENUACTIONS.DECONSTRUCT.NAME_OFF, ToggleDeconstruct, Action.NumActions, null, null, null, tooltip);

            Game.Instance.userMenu.AddButton(gameObject, button, 0f);
        }

        private void ToggleDeconstruct()
        {
            if (chore == null)
            {
                QueueDeconstruction(userTriggered: true);
            }
            else
            {
                CancelDeconstruction();
            }
        }
    }

    [HarmonyPatch(typeof(BaseMinionConfig), nameof(BaseMinionConfig.BaseMinion))]
    public static class BaseMinionConfig_BaseMinion_CorpseDeconstruct_Patch
    {
        public static void Postfix(GameObject __result)
        {
            if (__result != null)
            {
                __result.AddOrGet<CorpseDeconstructable>();
                Movable movable = __result.AddOrGet<Movable>();
                movable.tagRequiredForMove = GameTags.Corpse;
            }
        }
    }

    [HarmonyPatch(typeof(DeconstructTool), nameof(DeconstructTool.DeconstructCell))]
    public static class DeconstructTool_DeconstructCell_CorpseDeconstruct_Patch
    {
        public static void Postfix(DeconstructTool __instance, int cell)
        {
            if (__instance == null || !__instance.IsActiveLayer("Buildings"))
            {
                return;
            }

            PrioritySetting priority = ToolMenu.Instance != null && ToolMenu.Instance.PriorityScreen != null
                ? ToolMenu.Instance.PriorityScreen.GetLastSelectedPriority()
                : DefaultPriorityConfig.DefaultUserPriority;

            CorpseDeconstructable.MarkCorpseAtCell(cell, priority);
        }
    }

    [HarmonyPatch(typeof(CancelTool), "OnDragTool")]
    public static class CancelTool_OnDragTool_CorpseDeconstruct_Patch
    {
        public static void Postfix(CancelTool __instance, int cell)
        {
            if (__instance == null || !__instance.IsActiveLayer("Buildings"))
            {
                return;
            }

            CorpseDeconstructable.CancelCorpseAtCell(cell);
        }
    }
}
