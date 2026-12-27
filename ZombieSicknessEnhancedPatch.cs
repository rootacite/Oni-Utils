using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using HarmonyLib;
using KSerialization;
using Klei.AI;
using STRINGS;
using UnityEngine;

namespace OniUtils
{
    public static class ZombieSicknessEnhanced
    {
        public const float TransformDurationCycles = 3f;
        public const float TransformDurationSeconds = 1800f;
        public const float SightRange = 32f;
        public const float SightRangeSq = SightRange * SightRange;

        public const string ZombiePrefabId = "OniUtils_ZombieDuplicant";
        public const string ZombieBaseTraitId = "OniUtils_ZombieDuplicantBaseTrait";
        public const string ZombieNameKey = "STRINGS.CREATURES.SPECIES.ONIUTILS_ZOMBIEDUPLICANT.NAME";
        public const string ZombieDescKey = "STRINGS.CREATURES.SPECIES.ONIUTILS_ZOMBIEDUPLICANT.DESC";

        public const float SporeSprayPerSecWander = 10000f;
        public const float SporeSprayPerSecChase = 20000f;
        public const int SporeSplashOnHit = 50000;
        public const int SporeOnVictimSurface = 10000;
        public const int SporeBurstOnDeath = 300000;
        public const int MaxCellGermsCap = 200000000;

        public static readonly string[] TrackedAttributeIds = new[]
        {
            "Athletics",
            "Strength",
            "Digging",
            "Construction",
            "Art",
            "Caring",
            "Learning",
            "Machinery",
            "Cooking",
            "Botanist",
            "Ranching"
        };

        internal static readonly FieldInfo SicknessComponentsField =
            AccessTools.Field(typeof(Sickness), "components");

        internal static readonly MethodInfo AddSicknessComponentMethod =
            AccessTools.Method(typeof(Sickness), "AddSicknessComponent");

        internal static readonly FieldInfo SicknessInstanceSmiField =
            AccessTools.Field(typeof(SicknessInstance), "smi");

        internal static readonly FieldInfo SicknessInstanceComponentDataField =
            AccessTools.Field(typeof(SicknessInstance.StatesInstance), "componentData");

        public static void RegisterStrings()
        {
            Strings.Add(ZombieNameKey, "尸变复制人");
            Strings.Add(ZombieDescKey, "被僵尸孢子彻底寄生的前殖民地成员。已丧失理智且无法救治，会在基地中游荡并持续释放大量僵尸孢子，一旦发现健康复制人便会发起攻击。");
        }

        public static float GetElapsedSeconds(GameObject go)
        {
            if (go == null || !go.TryGetComponent(out ZombieSicknessTracker tracker) || tracker == null)
            {
                return 0f;
            }

            return Mathf.Max(0f, tracker.elapsedSeconds);
        }

        public static float GetRemainingTransformSeconds(GameObject go)
        {
            return Mathf.Max(0f, TransformDurationSeconds - GetElapsedSeconds(go));
        }

        public static bool HasTransformed(GameObject go)
        {
            return go != null && go.TryGetComponent(out ZombieSicknessTracker tracker) && tracker != null && tracker.hasTransformed;
        }

        public static void AdvanceElapsedSeconds(GameObject go, float deltaSeconds)
        {
            if (go == null || !go.TryGetComponent(out ZombieSicknessTracker tracker) || tracker == null || tracker.hasTransformed)
            {
                return;
            }

            tracker.isInfected = true;
            tracker.elapsedSeconds = Mathf.Max(0f, tracker.elapsedSeconds + deltaSeconds);

            SicknessInstance inst = go.GetSicknesses()?.Get(ZombieSickness.ID);
            ZombieSicknessProgressiveComponent.StatesInstance progSmi = FindProgressiveStatesInstance(inst);
            if (progSmi != null)
            {
                progSmi.RefreshEffects(0f);
            }
            else if (tracker.elapsedSeconds >= TransformDurationSeconds && ZombieDuplicantTransformer.CanTransformNow(go))
            {
                ZombieDuplicantTransformer.Transform(go, null);
            }
        }

        internal static ZombieSicknessProgressiveComponent.StatesInstance FindProgressiveStatesInstance(SicknessInstance inst)
        {
            if (inst == null || SicknessInstanceSmiField == null || SicknessInstanceComponentDataField == null)
            {
                return null;
            }

            if (!(SicknessInstanceSmiField.GetValue(inst) is SicknessInstance.StatesInstance smi))
            {
                return null;
            }

            if (!(SicknessInstanceComponentDataField.GetValue(smi) is object[] componentData))
            {
                return null;
            }

            for (int i = 0; i < componentData.Length; i++)
            {
                if (componentData[i] is ZombieSicknessProgressiveComponent.StatesInstance zombieSmi)
                {
                    return zombieSmi;
                }
            }

            return null;
        }

        internal static void SafeEmitDiseaseOnCell(int cell, byte diseaseIdx, int amount)
        {
            if (amount <= 0 || diseaseIdx == byte.MaxValue || !Grid.IsValidCell(cell))
            {
                return;
            }

            if (Grid.IsSolidCell(cell))
            {
                return;
            }

            int current = Grid.DiseaseCount[cell];
            if (current >= MaxCellGermsCap)
            {
                return;
            }

            int clamped = Mathf.Min(amount, MaxCellGermsCap - current);
            if (clamped > 0)
            {
                SimMessages.ModifyDiseaseOnCell(cell, diseaseIdx, clamped);
            }
        }
    }

    [SerializationConfig(KSerialization.MemberSerialization.OptIn)]
    public sealed class ZombieSicknessTracker : KMonoBehaviour, ISaveLoadable
    {
        [KSerialization.Serialize]
        public float elapsedSeconds;

        [KSerialization.Serialize]
        public bool isInfected;

        [KSerialization.Serialize]
        public bool hasTransformed;
    }

    public sealed class ZombieSicknessProgressiveComponent : Sickness.SicknessComponent
    {
        public sealed class StatesInstance : GameStateMachine<States, StatesInstance, SicknessInstance, object>.GameInstance
        {
            private AttributeModifier[] modifiers;
            private AttributeInstance[] attributeInstances;
            private ZombieSicknessTracker tracker;
            private bool effectsApplied;
            private bool modifiersAttached;

            public StatesInstance(SicknessInstance master)
                : base(master)
            {
            }

            public void ApplyInitial()
            {
                if (gameObject == null || effectsApplied)
                {
                    return;
                }

                Attributes attributes = gameObject.GetAttributes();
                if (attributes == null)
                {
                    return;
                }

                tracker = gameObject.AddOrGet<ZombieSicknessTracker>();
                if (!tracker.isInfected)
                {
                    tracker.isInfected = true;
                    tracker.elapsedSeconds = 0f;
                    tracker.hasTransformed = false;
                }

                string[] attrIds = ZombieSicknessEnhanced.TrackedAttributeIds;
                modifiers = new AttributeModifier[attrIds.Length];
                attributeInstances = new AttributeInstance[attrIds.Length];

                for (int i = 0; i < attrIds.Length; i++)
                {
                    string id = attrIds[i];
                    AttributeInstance inst = attributes.Get(id);
                    attributeInstances[i] = inst;
                    if (inst == null)
                    {
                        continue;
                    }

                    AttributeModifier mod = new AttributeModifier(
                        id,
                        0f,
                        DUPLICANTS.DISEASES.ZOMBIESICKNESS.NAME,
                        is_multiplier: true,
                        uiOnly: false,
                        is_readonly: false);
                    modifiers[i] = mod;
                    attributes.Add(mod);
                }

                effectsApplied = true;
                modifiersAttached = true;
                RefreshEffects(0f);
            }

            public void RefreshEffects(float dt)
            {
                if (!effectsApplied || gameObject == null || master == null)
                {
                    return;
                }

                if (tracker == null)
                {
                    tracker = gameObject.AddOrGet<ZombieSicknessTracker>();
                }

                if (tracker.hasTransformed)
                {
                    return;
                }

                if (gameObject.TryGetComponent(out KPrefabID kpid) && kpid != null && (kpid.HasTag(GameTags.Dead) || kpid.HasTag(GameTags.Dying)))
                {
                    return;
                }

                if (dt > 0f)
                {
                    tracker.elapsedSeconds = Mathf.Max(0f, tracker.elapsedSeconds + dt);
                }

                float fraction = Mathf.Clamp01(tracker.elapsedSeconds / ZombieSicknessEnhanced.TransformDurationSeconds);
                if (modifiersAttached && modifiers != null)
                {
                    for (int i = 0; i < modifiers.Length; i++)
                    {
                        AttributeModifier mod = modifiers[i];
                        if (mod == null)
                        {
                            continue;
                        }

                        mod.SetValue(-fraction);
                        attributeInstances[i]?.OnDirty?.Invoke();
                    }
                }

                if (tracker.elapsedSeconds >= ZombieSicknessEnhanced.TransformDurationSeconds && ZombieDuplicantTransformer.CanTransformNow(gameObject))
                {
                    ZombieDuplicantTransformer.Transform(gameObject, this);
                }
            }

            public void TemporarilyRemoveModifiers()
            {
                if (!modifiersAttached || gameObject == null || modifiers == null)
                {
                    return;
                }

                Attributes attributes = gameObject.GetAttributes();
                for (int i = 0; i < modifiers.Length; i++)
                {
                    if (modifiers[i] != null)
                    {
                        attributes?.Remove(modifiers[i]);
                        attributeInstances[i]?.OnDirty?.Invoke();
                    }
                }

                modifiersAttached = false;
            }

            public void CleanupEffects(bool cured)
            {
                if (!effectsApplied)
                {
                    return;
                }

                effectsApplied = false;
                TemporarilyRemoveModifiers();

                if (cured && tracker != null && !tracker.hasTransformed)
                {
                    tracker.isInfected = false;
                    tracker.elapsedSeconds = 0f;
                }

                modifiers = null;
                attributeInstances = null;
                tracker = null;
            }
        }

        public sealed class States : GameStateMachine<States, StatesInstance, SicknessInstance>
        {
            public State active;

            public override void InitializeStates(out BaseState default_state)
            {
                default_state = active;
                active
                    .Enter("ApplyInitial", smi => smi.ApplyInitial())
                    .Update("RefreshZombieProgress", (smi, dt) => smi.RefreshEffects(dt), UpdateRate.SIM_1000ms)
                    .Exit("CleanupEffects", smi => smi.CleanupEffects(cured: false));
            }
        }

        public override object OnInfect(GameObject go, SicknessInstance diseaseInstance)
        {
            if (go == null || go.GetComponent<MinionIdentity>() == null)
            {
                return null;
            }

            StatesInstance smi = new StatesInstance(diseaseInstance);
            smi.StartSM();
            return smi;
        }

        public override void OnCure(GameObject go, object instance_data)
        {
            if (instance_data is StatesInstance smi)
            {
                smi.CleanupEffects(cured: true);
                smi.StopSM("Cured");
            }
        }

        public override List<Descriptor> GetSymptoms()
        {
            return new List<Descriptor>
            {
                new Descriptor(
                    "全属性: 3周期内降至 -100%",
                    "感染期间全部属性按百分比持续恶化，可在彻底尸变前使用血清药剂治愈。",
                    Descriptor.DescriptorType.Symptom),
                new Descriptor(
                    "彻底尸变: 3.0周期后",
                    "第 4 周期开始将彻底尸变并失去控制，转为攻击健康复制人的敌对感染体。",
                    Descriptor.DescriptorType.Symptom)
            };
        }

        public override List<Descriptor> GetSymptoms(GameObject victim)
        {
            if (victim == null)
            {
                return GetSymptoms();
            }

            if (victim.GetComponent<MinionIdentity>() == null)
            {
                return null;
            }

            float elapsed = ZombieSicknessEnhanced.GetElapsedSeconds(victim);
            float pct = Mathf.Clamp01(elapsed / ZombieSicknessEnhanced.TransformDurationSeconds) * 100f;
            int pctInt = Mathf.RoundToInt(pct);
            float remCycles = Mathf.Max(0f, ZombieSicknessEnhanced.TransformDurationSeconds - elapsed) / 600f;
            string attrLine = pctInt <= 0
                ? "全属性: 0% (3周期内降至 -100%)"
                : string.Format("全属性: -{0}% (3周期内降至 -100%)", pctInt);
            string countdownLine = string.Format("彻底尸变: 剩余 {0:0.0}周期", remCycles);

            return new List<Descriptor>
            {
                new Descriptor(
                    attrLine,
                    "感染期间全部属性按百分比持续恶化，可在彻底尸变前使用血清药剂治愈。",
                    Descriptor.DescriptorType.Symptom),
                new Descriptor(
                    countdownLine,
                    "倒计时归零后复制人将彻底尸变并化为敌对感染体，无法再救治。",
                    Descriptor.DescriptorType.Symptom)
            };
        }
    }

    internal static class ZombieDuplicantTransformer
    {
        private static readonly MethodInfo PlayUISoundMethod =
            AccessTools.Method(typeof(KFMOD), "PlayUISound", new[] { typeof(string) });

        public static bool CanTransformNow(GameObject dupeGo, bool allowDying = false)
        {
            if (dupeGo == null)
            {
                return false;
            }

            if (dupeGo.TryGetComponent(out KPrefabID kpid) && kpid != null)
            {
                if (kpid.HasTag(GameTags.Dead)
                    || (!allowDying && kpid.HasTag(GameTags.Dying))
                    || kpid.HasTag(GameTags.InTransitTube)
                    || kpid.HasTag(GameTags.Stored))
                {
                    return false;
                }
            }

            if (Assets.TryGetPrefab(ZombieSicknessEnhanced.ZombiePrefabId) == null)
            {
                return false;
            }

            return true;
        }

        public static void Transform(GameObject dupeGo, ZombieSicknessProgressiveComponent.StatesInstance progSmi, bool killedByZombie = false)
        {
            if (dupeGo == null || !CanTransformNow(dupeGo, allowDying: killedByZombie))
            {
                return;
            }

            ZombieSicknessTracker tracker = dupeGo.AddOrGet<ZombieSicknessTracker>();
            if (tracker.hasTransformed)
            {
                return;
            }

            tracker.hasTransformed = true;

            // Remove percentage debuff first so 50% recovery reflects pre-infection living stats.
            progSmi?.TemporarilyRemoveModifiers();

            MinionIdentity identity = dupeGo.GetComponent<MinionIdentity>();
            if (identity == null)
            {
                return;
            }

            string dupeName = identity.GetProperName();
            HashedString personalityId = identity.personalityResourceId;
            string nameStringKey = identity.nameStringKey;
            bool facingLeft = dupeGo.TryGetComponent(out Facing facing) && facing != null && facing.GetFacing();
            Vector3 spawnPos = dupeGo.transform.GetPosition();
            float temperature = dupeGo.TryGetComponent(out PrimaryElement pe) && pe != null ? pe.Temperature : 310.15f;

            NavType navType = NavType.Floor;
            if (dupeGo.TryGetComponent(out Navigator origNav) && origNav != null)
            {
                NavType cur = origNav.CurrentNavType;
                if (cur == NavType.Floor || cur == NavType.Ladder || cur == NavType.Pole)
                {
                    navType = cur;
                }
            }

            string[] attrIds = ZombieSicknessEnhanced.TrackedAttributeIds;
            float[] attrValues = new float[attrIds.Length];
            Attributes attrs = dupeGo.GetAttributes();
            if (attrs != null)
            {
                for (int i = 0; i < attrIds.Length; i++)
                {
                    AttributeInstance attrInst = attrs.Get(attrIds[i]);
                    attrValues[i] = attrInst != null ? Mathf.Max(0f, attrInst.GetTotalValue()) * 0.5f : 0f;
                }
            }

            // Drop carried items, unassign beds/stations, unequip worn gear, and clear assignment groups.
            if (dupeGo.TryGetComponent(out Storage storage) && storage != null)
            {
                storage.DropAll();
            }

            if (identity.assignableProxy != null)
            {
                MinionAssignablesProxy proxy = identity.assignableProxy.Get();
                if (proxy != null)
                {
                    Ownables ownables = proxy.GetComponent<Ownables>();
                    if (ownables != null)
                    {
                        ownables.UnassignAll();
                    }

                    Equipment equipment = proxy.GetComponent<Equipment>();
                    if (equipment != null)
                    {
                        equipment.UnequipAll();
                    }

                    if (Game.Instance != null && Game.Instance.assignmentManager != null)
                    {
                        Game.Instance.assignmentManager.RemoveFromAllGroups(proxy);
                    }
                }
            }

            bool suppressMourning = MinionHostileMarker.ShouldSuppressMourning(dupeGo);
            if (!suppressMourning && Components.LiveMinionIdentities != null)
            {
                List<MinionIdentity> liveMinions = Components.LiveMinionIdentities.Items;
                for (int i = 0; i < liveMinions.Count; i++)
                {
                    MinionIdentity other = liveMinions[i];
                    if (other == null || other.gameObject == dupeGo)
                    {
                        continue;
                    }

                    if (other.TryGetComponent(out Effects effects) && effects != null)
                    {
                        effects.Add("Mourning", should_save: true);
                    }
                }
            }

            string deathLocalized = GlobalAssets.GetSound("Death_Notification_localized");
            if (!string.IsNullOrEmpty(deathLocalized))
            {
                KFMOD.PlayOneShot(deathLocalized, spawnPos);
            }

            string deathSt = GlobalAssets.GetSound("Death_Notification_ST");
            if (!string.IsNullOrEmpty(deathSt))
            {
                PlayUISoundMethod?.Invoke(null, new object[] { deathSt });
            }

            // Spawn the hostile zombie creature before destroying the original dupe.
            GameObject prefab = Assets.GetPrefab(ZombieSicknessEnhanced.ZombiePrefabId);
            GameObject zombieGo = Util.KInstantiate(prefab, spawnPos);
            ZombieDuplicantController ctrl = zombieGo.GetComponent<ZombieDuplicantController>();
            if (ctrl != null)
            {
                ctrl.ConfigureFromDuplicant(dupeName, personalityId, nameStringKey, facingLeft, attrIds, attrValues, temperature, navType);
            }

            zombieGo.SetActive(true);

            if (Messenger.Instance != null)
            {
                string body = killedByZombie
                    ? string.Format("{0} 被尸变体杀死并当场转化，已成为新的敌对感染体！", dupeName)
                    : string.Format("{0} 因僵尸孢子恶化彻底尸变，已失去理智并化为敌对感染体！", dupeName);
                Messenger.Instance.QueueMessage(new GenericMessage("复制人尸变", body, body, ctrl));
            }

            if (PopFXManager.Instance != null)
            {
                string popText = killedByZombie ? "被杀尸变" : "彻底尸变";
                PopFXManager.Instance.SpawnFX(PopFXManager.Instance.sprite_Negative, popText, zombieGo.transform, 2.5f, track_target: true);
            }

            bool wasSelected = SelectTool.Instance != null
                && SelectTool.Instance.selected != null
                && SelectTool.Instance.selected.gameObject == dupeGo;

            if (wasSelected)
            {
                DebugDupeSicknessPanel.Hide();
            }

            Util.KDestroyGameObject(dupeGo);

            if (wasSelected && SelectTool.Instance != null && zombieGo.TryGetComponent(out KSelectable zombieSelectable))
            {
                SelectTool.Instance.Select(zombieSelectable);
            }
        }
    }

    public sealed class ZombiePathFinderAbilities : PathFinderAbilities
    {
        private int defaultAccessTag;

        public ZombiePathFinderAbilities(Navigator navigator)
            : base(navigator)
        {
        }

        protected override void Refresh(Navigator navigator)
        {
            if (GridRestrictionSerializer.Instance != null)
            {
                defaultAccessTag = GridRestrictionSerializer.Instance.GetTagId(MinionConfig.ID);
            }
            else
            {
                defaultAccessTag = 0;
            }
        }

        public override bool TraversePath(ref PathFinder.PotentialPath path, int from_cell, NavType from_nav_type, int cost, int transition_id, bool submerged)
        {
            if (path.navType == NavType.Tube || path.navType == NavType.Hover || path.navType == NavType.Swim
                || from_nav_type == NavType.Tube || from_nav_type == NavType.Hover || from_nav_type == NavType.Swim)
            {
                return false;
            }

            if (!Grid.HasPermission(path.cell, prefabInstanceID, defaultAccessTag, from_cell, from_nav_type))
            {
                return false;
            }

            if (navigator != null && navigator.NavGrid != null && navigator.NavGrid.transitions != null
                && transition_id >= 0 && transition_id < navigator.NavGrid.transitions.Length)
            {
                CellOffset[] voidOffsets = navigator.NavGrid.transitions[transition_id].voidOffsets;
                if (voidOffsets != null)
                {
                    for (int i = 0; i < voidOffsets.Length; i++)
                    {
                        int cell = Grid.OffsetCell(from_cell, voidOffsets[i]);
                        if (!Grid.HasPermission(cell, prefabInstanceID, defaultAccessTag, from_cell, from_nav_type))
                        {
                            return false;
                        }
                    }
                }
            }

            return true;
        }

        public override PathFinderAbilities Clone()
        {
            return new ZombiePathFinderAbilities(navigator)
            {
                prefabInstanceID = prefabInstanceID,
                defaultAccessTag = defaultAccessTag
            };
        }

        public override void RecycleClone()
        {
        }
    }

    public sealed class ZombieDuplicantConfig : IEntityConfig
    {
        public GameObject CreatePrefab()
        {
            string name = Strings.Get(ZombieSicknessEnhanced.ZombieNameKey).String;
            string desc = Strings.Get(ZombieSicknessEnhanced.ZombieDescKey).String;

            GameObject go = EntityTemplates.CreateEntity(ZombieSicknessEnhanced.ZombiePrefabId, name, is_selectable: true);
            go.AddOrGet<InfoDescription>().description = desc;
            go.AddOrGet<SaveLoadRoot>().associatedTag = new Tag(ZombieSicknessEnhanced.ZombiePrefabId);
            go.AddOrGet<StateMachineController>();

            KPrefabID kpid = go.AddOrGet<KPrefabID>();
            kpid.AddTag(GameTags.CorrosionProof);

            Modifiers modifiers = go.AddOrGet<Modifiers>();
            go.AddOrGet<Traits>();
            go.AddOrGet<Effects>();
            go.AddOrGet<AttributeConverters>();

            Trait baseTrait = Db.Get().traits.TryGet(ZombieSicknessEnhanced.ZombieBaseTraitId);
            if (baseTrait == null)
            {
                baseTrait = Db.Get().CreateTrait(
                    ZombieSicknessEnhanced.ZombieBaseTraitId,
                    name,
                    desc,
                    group_name: null,
                    should_save: false,
                    disabled_chore_groups: null,
                    positive_trait: false,
                    is_valid_starter_trait: false);
                baseTrait.Add(new AttributeModifier(Db.Get().Amounts.HitPoints.maxAttribute.Id, 100f, name));
            }

            modifiers.initialTraits.Add(ZombieSicknessEnhanced.ZombieBaseTraitId);
            modifiers.initialAmounts.Add(Db.Get().Amounts.HitPoints.Id);
            modifiers.initialAttributes.Add(Db.Get().Attributes.MaxUnderwaterTravelCost.Id);
            for (int i = 0; i < ZombieSicknessEnhanced.TrackedAttributeIds.Length; i++)
            {
                modifiers.initialAttributes.Add(ZombieSicknessEnhanced.TrackedAttributeIds[i]);
            }

            Health health = go.AddOrGet<Health>();
            health.canBeIncapacitated = false;
            health.isCritter = true;

            FactionAlignment alignment = go.AddOrGet<FactionAlignment>();
            alignment.Alignment = FactionManager.FactionID.Hostile;
            alignment.canBePlayerTargeted = true;

            Weapon weapon = go.AddOrGet<Weapon>();
            weapon.Configure(3f, 4f);
            go.AddOrGet<RangedAttackable>();
            go.AddOrGet<Prioritizable>();

            PrimaryElement pe = go.AddOrGet<PrimaryElement>();
            pe.ElementID = SimHashes.Creature;
            pe.MassPerUnit = 30f;
            pe.InternalTemperature = 310.15f;

            KBoxCollider2D collider = go.AddOrGet<KBoxCollider2D>();
            collider.offset = new Vector2(0f, 0.75f);
            collider.size = new Vector2(1f, 1.5f);

            OccupyArea occupyArea = go.AddOrGet<OccupyArea>();
            occupyArea.ApplyToCells = false;
            occupyArea.objectLayers = new[] { ObjectLayer.Mover };
            occupyArea.SetCellOffsets(new[] { new CellOffset(0, 0), new CellOffset(0, 1) });

            MoverLayerOccupier moverOccupier = go.AddOrGet<MoverLayerOccupier>();
            moverOccupier.objectLayers = new[] { ObjectLayer.Mover };
            moverOccupier.cellOffsets = new[] { new CellOffset(0, 0), new CellOffset(0, 1) };

            KBatchedAnimController kbac = go.AddOrGet<KBatchedAnimController>();
            kbac.isMovable = true;
            kbac.sceneLayer = Grid.SceneLayer.Move;
            kbac.AnimFiles = new[]
            {
                Assets.GetAnim("body_comp_default_kanim"),
                Assets.GetAnim("anim_idles_default_kanim"),
                Assets.GetAnim("anim_loco_new_kanim"),
                Assets.GetAnim("anim_loco_firepole_kanim"),
                Assets.GetAnim("anim_emotes_default_kanim"),
                Assets.GetAnim("anim_construction_default_kanim")
            };

            SymbolOverrideControllerUtil.AddToPrefab(go).applySymbolOverridesEveryFrame = true;
            BaseMinionConfig.ConfigureSymbols(go);

            go.AddOrGet<Accessorizer>();
            go.AddOrGet<Facing>();

            Navigator navigator = go.AddOrGet<Navigator>();
            navigator.NavGridName = "MinionNavGrid";
            navigator.CurrentNavType = NavType.Floor;
            navigator.executePathProbeTaskAsync = true;
            navigator.defaultSpeed = 1f;

            go.AddOrGet<CharacterOverlay>().shouldShowName = true;
            go.AddOrGet<LoopingSounds>().updatePosition = true;
            go.AddOrGet<DiseaseSourceVisualizer>().alwaysShowDisease = Db.Get().Diseases.ZombieSpores.Id;
            go.AddOrGet<ZombieDuplicantController>();

            return go;
        }

        public void OnPrefabInit(GameObject inst)
        {
            if (inst != null && inst.TryGetComponent(out Navigator nav) && nav != null)
            {
                nav.SetAbilities(new ZombiePathFinderAbilities(nav));
            }
        }

        public void OnSpawn(GameObject inst)
        {
        }

        public string[] GetDlcIds()
        {
            return null;
        }
    }

    [SerializationConfig(KSerialization.MemberSerialization.OptIn)]
    public sealed class ZombieDuplicantController : KMonoBehaviour, ISaveLoadable, ISim200ms
    {
        private static readonly CellOffset[] MeleeStrikeOffsets = new[]
        {
            new CellOffset(0, 0),
            new CellOffset(1, 0),
            new CellOffset(-1, 0),
            new CellOffset(0, 1),
            new CellOffset(0, -1),
            new CellOffset(1, 1),
            new CellOffset(-1, 1),
            new CellOffset(1, -1),
            new CellOffset(-1, -1)
        };

        [KSerialization.Serialize]
        private string originalDupeName;

        [KSerialization.Serialize]
        private HashedString personalityId = HashedString.Invalid;

        [KSerialization.Serialize]
        private string nameStringKey;

        [KSerialization.Serialize]
        private bool initialFacingLeft;

        [KSerialization.Serialize]
        private string[] savedAttrIds;

        [KSerialization.Serialize]
        private float[] savedAttrValues;

        [KSerialization.Serialize]
        private float initialTemperature = 310.15f;

        [KSerialization.Serialize]
        private byte initialNavTypeByte = (byte)NavType.Floor;

        private Navigator navigator;
        private KBatchedAnimController kbac;
        private Facing facing;
        private Health health;
        private Weapon weapon;
        private KSelectable selectable;
        private Accessorizer accessorizer;
        private GameObject sporeFx;
        private GameObject activeHitFx;
        private KAnimFile punchLowAnim;
        private KAnimFile punchHighAnim;
        private KAnimFile breakAnim;
        private KAnimFile activePunchAnim;

        private GameObject currentTarget;
        private int lastTargetCell = Grid.InvalidCell;
        private float attackCooldown;
        private float attackAnimTimer;
        private float hitFxTimer;
        private float wanderPauseTimer;
        private float wanderTimeoutTimer;
        private int stuckCheckCell = Grid.InvalidCell;
        private float stuckTimer;
        private float stuckLogCooldown;
        private bool isDead;
        private byte zombieSporeIdx = byte.MaxValue;

        public void ConfigureFromDuplicant(
            string dupeName,
            HashedString personalityResourceId,
            string dupeNameStringKey,
            bool facingLeft,
            string[] attrIds,
            float[] attrValues,
            float temperature,
            NavType navType)
        {
            originalDupeName = dupeName;
            personalityId = personalityResourceId;
            nameStringKey = dupeNameStringKey;
            initialFacingLeft = facingLeft;
            savedAttrIds = attrIds;
            savedAttrValues = attrValues;
            initialTemperature = temperature;
            initialNavTypeByte = (byte)navType;
        }

        protected override void OnSpawn()
        {
            base.OnSpawn();

            navigator = GetComponent<Navigator>();
            kbac = GetComponent<KBatchedAnimController>();
            facing = GetComponent<Facing>();
            health = GetComponent<Health>();
            weapon = GetComponent<Weapon>();
            selectable = GetComponent<KSelectable>();
            accessorizer = GetComponent<Accessorizer>();
            zombieSporeIdx = Db.Get().Diseases.GetIndex(Db.Get().Diseases.ZombieSpores.Id);
            punchLowAnim = Assets.GetAnim("anim_out_of_reach_destructive_low_kanim");
            punchHighAnim = Assets.GetAnim("anim_out_of_reach_destructive_high_kanim");
            breakAnim = Assets.GetAnim("anim_break_kanim");

            string displayName = string.IsNullOrEmpty(originalDupeName)
                ? "尸变复制人"
                : $"尸变 · {originalDupeName}";
            if (selectable != null)
            {
                selectable.SetName(displayName);
            }
            gameObject.name = displayName;
            if (NameDisplayScreen.Instance != null)
            {
                NameDisplayScreen.Instance.UpdateName(gameObject);
            }

            if (TryGetComponent(out PrimaryElement pe) && pe != null)
            {
                pe.Temperature = initialTemperature;
            }

            if (facing != null)
            {
                facing.SetFacing(initialFacingLeft);
            }

            ApplyAppearanceAndFx();
            ApplyHalfLivingAttributes();
            ConfigureWeaponDamage();

            if (navigator != null)
            {
                NavType spawnNavType = (NavType)initialNavTypeByte;
                if (spawnNavType != NavType.Floor && spawnNavType != NavType.Ladder && spawnNavType != NavType.Pole)
                {
                    spawnNavType = NavType.Floor;
                }
                navigator.CurrentNavType = spawnNavType;
                navigator.SetCurrentNavType(spawnNavType);
                navigator.SetAbilities(new ZombiePathFinderAbilities(navigator));
                navigator.transitionDriver.overrideLayers.Add(new BipedTransitionLayer(navigator, 3.325f, 2.5f));
                navigator.transitionDriver.overrideLayers.Add(new DoorTransitionLayer(navigator));
                navigator.transitionDriver.overrideLayers.Add(new SplashTransitionLayer(navigator));
            }

            Subscribe(-1664904872, OnHealthChangedHandler);

            if (kbac != null)
            {
                kbac.Play("idle_default", KAnim.PlayMode.Loop);
            }
        }

        protected override void OnCleanUp()
        {
            RemoveFallerAndGravity();
            EndAttackAnimation();
            ClearHitFx();
            if (sporeFx != null)
            {
                sporeFx.DeleteObject();
                sporeFx = null;
            }
            base.OnCleanUp();
        }

        private void ApplyAppearanceAndFx()
        {
            Personality personality = null;
            if (personalityId != HashedString.Invalid && personalityId.IsValid)
            {
                personality = Db.Get().Personalities.TryGet(personalityId);
            }

            if (personality == null && !string.IsNullOrEmpty(nameStringKey))
            {
                personality = Db.Get().Personalities.GetPersonalityFromNameStringKey(nameStringKey);
            }

            if (personality != null && accessorizer != null)
            {
                accessorizer.ApplyMinionPersonality(personality);

                SymbolOverrideController soc = GetComponent<SymbolOverrideController>();
                if (soc != null)
                {
                    Accessory mouthAcc = accessorizer.GetAccessory(Db.Get().AccessorySlots.Mouth);
                    if (mouthAcc != null)
                    {
                        string cheekName = HashCache.Get().Get(mouthAcc.symbol.hash).Replace("mouth", "cheek");
                        KAnimFile headSwap = Assets.GetAnim("head_swap_kanim");
                        KAnim.Build.Symbol cheekSym = headSwap?.GetData()?.build?.GetSymbol(cheekName);
                        if (cheekSym != null)
                        {
                            soc.AddSymbolOverride("snapto_cheek", cheekSym, 1);
                        }
                    }

                    Accessory hairAcc = accessorizer.GetAccessory(Db.Get().AccessorySlots.Hair);
                    if (hairAcc != null)
                    {
                        soc.AddSymbolOverride("snapto_hair_always", hairAcc.symbol, 1);
                        Accessory hatHairAcc = Db.Get().AccessorySlots.HatHair.Lookup("hat_" + HashCache.Get().Get(hairAcc.symbol.hash));
                        if (hatHairAcc != null)
                        {
                            soc.AddSymbolOverride(Db.Get().AccessorySlots.HatHair.targetSymbolId, hatHairAcc.symbol, 1);
                        }
                    }
                }
            }

            if (kbac != null)
            {
                KAnimFile idleSpores = Assets.GetAnim("anim_idle_spores_kanim");
                if (idleSpores != null)
                {
                    kbac.AddAnimOverrides(idleSpores, 1f);
                }

                KAnimFile locoSpores = Assets.GetAnim("anim_loco_spore_kanim");
                if (locoSpores != null)
                {
                    kbac.AddAnimOverrides(locoSpores, 1f);
                }

                kbac.TintColour = new Color32(150, 215, 160, 255);
            }

            if (sporeFx == null && Assets.GetAnim("spore_fx_kanim") != null)
            {
                KBatchedAnimController fxAnim = FXHelpers.CreateEffect(
                    "spore_fx_kanim",
                    transform.GetPosition() + new Vector3(0f, 0f, -0.1f),
                    transform,
                    update_looping_sounds_position: true);
                if (fxAnim != null)
                {
                    fxAnim.Play("working_loop", KAnim.PlayMode.Loop);
                    sporeFx = fxAnim.gameObject;
                }
            }
        }

        private void ApplyHalfLivingAttributes()
        {
            if (savedAttrIds == null || savedAttrValues == null)
            {
                return;
            }

            Attributes attrs = gameObject.GetAttributes();
            if (attrs == null)
            {
                return;
            }

            int len = Mathf.Min(savedAttrIds.Length, savedAttrValues.Length);
            for (int i = 0; i < len; i++)
            {
                string id = savedAttrIds[i];
                float val = savedAttrValues[i];
                if (string.IsNullOrEmpty(id) || val <= 0f)
                {
                    continue;
                }

                AttributeInstance inst = attrs.Get(id);
                if (inst == null)
                {
                    continue;
                }

                attrs.Add(new AttributeModifier(id, val, "尸变残留（生前 50%）", is_multiplier: false, uiOnly: false, is_readonly: true));
            }
        }

        private void ConfigureWeaponDamage()
        {
            if (weapon == null)
            {
                return;
            }

            Attributes attrs = gameObject.GetAttributes();
            float strength50 = attrs?.Get(Db.Get().Attributes.Strength.Id)?.GetTotalValue() ?? 0f;
            float digging50 = attrs?.Get(Db.Get().Attributes.Digging.Id)?.GetTotalValue() ?? 0f;

            // Hit.DeliverHit applies a 2x multiplier when AttackableBase.worker is null.
            float effectiveDmg = Mathf.Clamp(6f + 0.3f * strength50 + 0.3f * digging50, 6f, 24f);
            weapon.Configure(
                effectiveDmg * 0.45f,
                effectiveDmg * 0.55f,
                AttackProperties.DamageType.Standard,
                AttackProperties.TargetType.Single,
                maxHits: 1,
                aoeRadius: 0f);
            weapon.AddEffect("WasAttacked", 1f);
        }

        private void OnHealthChangedHandler(object data)
        {
            if (!isDead && (health == null || health.IsDefeated()))
            {
                HandleDeath();
            }
        }

        public void Sim200ms(float dt)
        {
            if (isDead)
            {
                return;
            }

            if (health == null || health.IsDefeated())
            {
                HandleDeath();
                return;
            }

            int myCell = Grid.PosToCell(transform.GetPosition());
            if (!Grid.IsValidCell(myCell))
            {
                return;
            }

            UpdateGravity(myCell);

            if (attackCooldown > 0f) attackCooldown -= dt;
            if (attackAnimTimer > 0f)
            {
                attackAnimTimer -= dt;
                if (attackAnimTimer <= 0f)
                {
                    EndAttackAnimation();
                }
            }
            if (hitFxTimer > 0f)
            {
                hitFxTimer -= dt;
                if (hitFxTimer <= 0f)
                {
                    ClearHitFx();
                }
            }
            if (stuckLogCooldown > 0f)
            {
                stuckLogCooldown -= dt;
            }

            if (TryUnstickNavigator(myCell, dt))
            {
                myCell = Grid.PosToCell(transform.GetPosition());
            }

            currentTarget = FindBestTarget(myCell);
            bool hasTarget = currentTarget != null;

            SpraySpores(myCell, dt, hasTarget);

            if (hasTarget)
            {
                int targetCell = Grid.PosToCell(currentTarget.transform.GetPosition());
                bool inRange = Weapon.IsTargetInStrikeRange(myCell, currentTarget, MeleeStrikeOffsets);

                if (inRange)
                {
                    // Let active vertical transitions (e.g. climbing a ladder/jumping a ledge) finish so the zombie never stalls mid-climb.
                    Navigator.ActiveTransition activeTrans = navigator != null ? navigator.transitionDriver?.GetTransition : null;
                    bool inVerticalTransition = navigator != null && navigator.IsMoving() && activeTrans != null && activeTrans.y != 0;
                    if (!inVerticalTransition)
                    {
                        if (navigator != null && navigator.IsMoving())
                        {
                            navigator.Stop(arrived_at_destination: true, play_idle: false);
                        }

                        if (facing != null)
                        {
                            facing.Face(currentTarget.transform.GetPosition());
                        }

                        if (attackCooldown <= 0f)
                        {
                            PerformAttack(myCell, currentTarget, targetCell);
                            attackCooldown = 1.25f;
                        }
                    }
                }
                else if (navigator != null && attackAnimTimer <= 0f)
                {
                    if (!navigator.IsMoving())
                    {
                        RemoveFallerAndGravity();
                        navigator.GoTo(targetCell, MeleeStrikeOffsets, NavigationTactics.ReduceTravelDistance);
                        lastTargetCell = targetCell;
                    }
                    else if (targetCell != lastTargetCell)
                    {
                        // Update target without calling GoTo(), which would abort the active climb/walk transition mid-step.
                        navigator.UpdateTarget(targetCell);
                        lastTargetCell = targetCell;
                    }
                }
            }
            else if (attackAnimTimer <= 0f)
            {
                lastTargetCell = Grid.InvalidCell;
                UpdateWander(myCell, dt);
            }
        }

        private bool TryUnstickNavigator(int myCell, float dt)
        {
            if (navigator == null || !navigator.IsMoving())
            {
                stuckCheckCell = myCell;
                stuckTimer = 0f;
                return false;
            }

            if (myCell != stuckCheckCell)
            {
                stuckCheckCell = myCell;
                stuckTimer = 0f;
                return false;
            }

            Navigator.ActiveTransition activeTrans = navigator.transitionDriver?.GetTransition;
            int nextCell = activeTrans != null ? Grid.OffsetCell(myCell, activeTrans.x, activeTrans.y) : Grid.InvalidCell;

            // Do not force-complete while legitimately waiting for an unlocked door to open.
            if (HasDoorNearby(myCell) || (Grid.IsValidCell(nextCell) && HasDoorNearby(nextCell)))
            {
                stuckTimer = 0f;
                return false;
            }

            stuckTimer += dt;
            if (stuckTimer < 2.5f)
            {
                return false;
            }

            string animName = kbac != null && kbac.CurrentAnim != null ? kbac.CurrentAnim.name : "none";
            if (stuckLogCooldown <= 0f)
            {
                if (activeTrans != null)
                {
                    Debug.LogWarning($"[Oni-Utils][ZombieNav] Unstuck {name} cell={myCell} nav={navigator.CurrentNavType} trans={activeTrans.start}->{activeTrans.end}({activeTrans.x},{activeTrans.y}) loop={activeTrans.isLooping} anim={animName} speed={activeTrans.speed:0.00} animSpeed={activeTrans.animSpeed:0.00} target={lastTargetCell}");
                }
                else
                {
                    Debug.LogWarning($"[Oni-Utils][ZombieNav] Unstuck {name} cell={myCell} nav={navigator.CurrentNavType} trans=null anim={animName} target={lastTargetCell}");
                }
                stuckLogCooldown = 10f;
            }

            bool snapped = false;
            if (activeTrans != null && Grid.IsValidCell(nextCell) && !Grid.IsSolidCell(nextCell))
            {
                int accessTag = GridRestrictionSerializer.Instance != null
                    ? GridRestrictionSerializer.Instance.GetTagId(MinionConfig.ID)
                    : 0;
                int instanceId = TryGetComponent(out KPrefabID kpid) && kpid != null ? kpid.InstanceID : -1;
                if (Grid.HasPermission(nextCell, instanceId, accessTag, myCell, navigator.CurrentNavType))
                {
                    NavType destNav = activeTrans.end;
                    if (destNav != NavType.Floor && destNav != NavType.Ladder && destNav != NavType.Pole)
                    {
                        destNav = NavType.Floor;
                    }
                    RemoveFallerAndGravity();
                    navigator.Stop(arrived_at_destination: false, play_idle: false);
                    navigator.SetCurrentNavType(destNav);
                    transform.SetPosition(Grid.CellToPosCBC(nextCell, Grid.SceneLayer.Move));
                    snapped = true;
                }
            }

            if (!snapped)
            {
                navigator.Stop(arrived_at_destination: false, play_idle: true);
            }

            stuckTimer = 0f;
            stuckCheckCell = Grid.PosToCell(transform.GetPosition());
            lastTargetCell = Grid.InvalidCell;
            wanderPauseTimer = 0f;
            wanderTimeoutTimer = 0f;
            return snapped;
        }

        private static bool HasDoorNearby(int cell)
        {
            if (!Grid.IsValidCell(cell))
            {
                return false;
            }

            if (Grid.HasDoor[cell])
            {
                return true;
            }

            int above = Grid.CellAbove(cell);
            return Grid.IsValidCell(above) && Grid.HasDoor[above];
        }

        private void UpdateGravity(int myCell)
        {
            if (GameComps.Fallers == null)
            {
                return;
            }

            int below = Grid.CellBelow(myCell);
            bool supportedOrNavigating =
                (navigator != null && navigator.IsMoving())
                || (navigator != null && (navigator.CurrentNavType == NavType.Ladder || navigator.CurrentNavType == NavType.Pole))
                || !Grid.IsValidCell(below)
                || Grid.Solid[below]
                || Grid.HasLadder[myCell]
                || Grid.HasPole[myCell]
                || Grid.IsSubstantialLiquid(myCell);

            if (supportedOrNavigating)
            {
                RemoveFallerAndGravity();
                return;
            }

            if (!GameComps.Fallers.Has(gameObject))
            {
                GameComps.Fallers.Add(gameObject, Vector2.zero);
            }
        }

        private void RemoveFallerAndGravity()
        {
            if (GameComps.Fallers != null && GameComps.Fallers.Has(gameObject))
            {
                GameComps.Fallers.Remove(gameObject);
            }
            if (GameComps.Gravities != null && GameComps.Gravities.Has(gameObject))
            {
                GameComps.Gravities.Remove(gameObject);
            }
        }

        private GameObject FindBestTarget(int myCell)
        {
            if (Components.LiveMinionIdentities == null || navigator == null)
            {
                return null;
            }

            int myWorldId = gameObject.GetMyWorldId();
            Vector2 myPos = transform.GetPosition();
            int myEyeCell = GetEyeCell(myCell);
            Grid.CellToXY(myEyeCell, out int myEyeX, out int myEyeY);

            GameObject best = null;
            float bestDistSq = float.PositiveInfinity;

            List<MinionIdentity> minions = Components.LiveMinionIdentities.Items;
            for (int i = 0; i < minions.Count; i++)
            {
                MinionIdentity mi = minions[i];
                if (mi == null || mi.gameObject == null || mi.gameObject.GetMyWorldId() != myWorldId)
                {
                    continue;
                }

                GameObject cand = mi.gameObject;
                if (cand.TryGetComponent(out KPrefabID kpid) && kpid != null)
                {
                    if (kpid.HasTag(GameTags.Dead) || kpid.HasTag(GameTags.Dying) || kpid.HasTag(GameTags.InTransitTube) || kpid.HasTag(GameTags.Stored))
                    {
                        continue;
                    }
                }

                if (!cand.TryGetComponent(out Health candHealth) || candHealth == null || candHealth.IsDefeated())
                {
                    continue;
                }

                Sicknesses sicknesses = cand.GetSicknesses();
                if (sicknesses != null && sicknesses.Get(ZombieSickness.ID) != null)
                {
                    continue;
                }

                Vector2 targetPos = cand.transform.GetPosition();
                float distSq = (targetPos - myPos).sqrMagnitude;
                if (distSq >= ZombieSicknessEnhanced.SightRangeSq || distSq >= bestDistSq)
                {
                    continue;
                }

                int targetCell = Grid.PosToCell(targetPos);
                if (!Grid.IsValidCell(targetCell))
                {
                    continue;
                }

                int targetEyeCell = GetEyeCell(targetCell);
                Grid.CellToXY(targetEyeCell, out int targetEyeX, out int targetEyeY);
                if (!Grid.VisibilityTest(myEyeX, myEyeY, targetEyeX, targetEyeY, blocking_tile_visible: false))
                {
                    continue;
                }

                bool reachable = Weapon.IsTargetInStrikeRange(myCell, cand, MeleeStrikeOffsets)
                    || navigator.GetNavigationCost(targetCell, MeleeStrikeOffsets) >= 0;
                if (!reachable)
                {
                    continue;
                }

                bestDistSq = distSq;
                best = cand;
            }

            return best;
        }

        private static int GetEyeCell(int footCell)
        {
            int above = Grid.CellAbove(footCell);
            return Grid.IsValidCell(above) && !Grid.IsSolidCell(above) ? above : footCell;
        }

        private void SpraySpores(int myCell, float dt, bool chasing)
        {
            if (zombieSporeIdx == byte.MaxValue)
            {
                return;
            }

            float rate = chasing ? ZombieSicknessEnhanced.SporeSprayPerSecChase : ZombieSicknessEnhanced.SporeSprayPerSecWander;
            int total = Mathf.RoundToInt(rate * dt);
            if (total <= 0)
            {
                return;
            }

            int above = Grid.CellAbove(myCell);
            if (Grid.IsValidCell(above) && !Grid.IsSolidCell(above))
            {
                int half = total / 2;
                ZombieSicknessEnhanced.SafeEmitDiseaseOnCell(myCell, zombieSporeIdx, half);
                ZombieSicknessEnhanced.SafeEmitDiseaseOnCell(above, zombieSporeIdx, total - half);
            }
            else
            {
                ZombieSicknessEnhanced.SafeEmitDiseaseOnCell(myCell, zombieSporeIdx, total);
            }
        }

        private void PerformAttack(int myCell, GameObject target, int targetCell)
        {
            if (target == null)
            {
                return;
            }

            Vector3 targetPos = target.transform.GetPosition();
            StartAttackAnimation(myCell, targetCell);
            SpawnHitFx(targetPos);

            if (weapon != null)
            {
                weapon.AttackTarget(target);
            }

            ZombieSicknessEnhanced.SafeEmitDiseaseOnCell(targetCell, zombieSporeIdx, ZombieSicknessEnhanced.SporeSplashOnHit);

            // Immediately turn Duplicants killed/incapacitated by a zombie attack into new zombies.
            bool killedByHit = false;
            if (target != null
                && target.TryGetComponent(out MinionIdentity _)
                && !ZombieSicknessEnhanced.HasTransformed(target))
            {
                bool incapacitatedOrDead = target.TryGetComponent(out Health targetHealth)
                    && targetHealth != null
                    && (targetHealth.hitPoints <= 0f || targetHealth.IsDefeated());
                bool dyingTag = target.TryGetComponent(out KPrefabID targetPid)
                    && targetPid != null
                    && targetPid.HasTag(GameTags.Dying);

                if (incapacitatedOrDead || dyingTag)
                {
                    killedByHit = true;
                    ZombieSicknessProgressiveComponent.StatesInstance progSmi =
                        ZombieSicknessEnhanced.FindProgressiveStatesInstance(target.GetSicknesses()?.Get(ZombieSickness.ID));
                    ZombieDuplicantTransformer.Transform(target, progSmi, killedByZombie: true);
                    currentTarget = null;
                    lastTargetCell = Grid.InvalidCell;
                }
            }

            if (!killedByHit && target != null && zombieSporeIdx != byte.MaxValue && target.TryGetComponent(out PrimaryElement targetPe) && targetPe != null)
            {
                targetPe.AddDisease(zombieSporeIdx, ZombieSicknessEnhanced.SporeOnVictimSurface, "ZombieAttack");
            }
        }

        private void StartAttackAnimation(int myCell, int targetCell)
        {
            EndAttackAnimation();

            if (kbac == null)
            {
                return;
            }

            Grid.CellToXY(myCell, out int _, out int myY);
            Grid.CellToXY(targetCell, out int _, out int targetY);

            KAnimFile chosen = targetY > myY
                ? (punchHighAnim ?? punchLowAnim ?? breakAnim)
                : (punchLowAnim ?? breakAnim ?? punchHighAnim);

            if (chosen != null)
            {
                kbac.AddAnimOverrides(chosen, 10f);
                activePunchAnim = chosen;
            }

            if (kbac.HasAnimation("working_loop"))
            {
                kbac.PlaySpeedMultiplier = 1.6f;
                kbac.Play("working_loop", KAnim.PlayMode.Loop);
                attackAnimTimer = 0.65f;
            }
            else if (activePunchAnim != null)
            {
                kbac.RemoveAnimOverrides(activePunchAnim);
                activePunchAnim = null;
                if (breakAnim != null && breakAnim != chosen)
                {
                    kbac.AddAnimOverrides(breakAnim, 10f);
                    activePunchAnim = breakAnim;
                    if (kbac.HasAnimation("working_loop"))
                    {
                        kbac.PlaySpeedMultiplier = 1.6f;
                        kbac.Play("working_loop", KAnim.PlayMode.Loop);
                        attackAnimTimer = 0.65f;
                    }
                    else
                    {
                        kbac.RemoveAnimOverrides(activePunchAnim);
                        activePunchAnim = null;
                    }
                }
            }
        }

        private void EndAttackAnimation()
        {
            attackAnimTimer = 0f;
            if (kbac != null)
            {
                if (activePunchAnim != null)
                {
                    kbac.RemoveAnimOverrides(activePunchAnim);
                    activePunchAnim = null;
                }
                kbac.PlaySpeedMultiplier = 1f;
                if (!isDead && (navigator == null || !navigator.IsMoving()))
                {
                    kbac.Play("idle_default", KAnim.PlayMode.Loop);
                }
            }
            else
            {
                activePunchAnim = null;
            }
        }

        private void SpawnHitFx(Vector3 targetPos)
        {
            ClearHitFx();
            GameObject fxPrefab = Assets.GetPrefab(EffectConfigs.AttackSplashId);
            if (fxPrefab == null)
            {
                return;
            }

            Vector3 hitPos = new Vector3(targetPos.x, targetPos.y + 0.75f, targetPos.z - 0.2f);
            activeHitFx = GameUtil.KInstantiate(fxPrefab, hitPos, Grid.SceneLayer.FXFront2);
            if (activeHitFx != null)
            {
                activeHitFx.SetActive(true);
                if (activeHitFx.TryGetComponent(out KBatchedAnimController fxAnim) && fxAnim != null)
                {
                    fxAnim.sceneLayer = Grid.SceneLayer.FXFront2;
                    fxAnim.enabled = false;
                    fxAnim.enabled = true;
                }
                hitFxTimer = 0.35f;
            }
        }

        private void ClearHitFx()
        {
            hitFxTimer = 0f;
            if (activeHitFx != null)
            {
                activeHitFx.DeleteObject();
                activeHitFx = null;
            }
        }

        private void UpdateWander(int myCell, float dt)
        {
            if (navigator == null)
            {
                return;
            }

            if (navigator.IsMoving())
            {
                wanderTimeoutTimer += dt;
                if (wanderTimeoutTimer > 12f)
                {
                    navigator.Stop(arrived_at_destination: false, play_idle: true);
                    wanderTimeoutTimer = 0f;
                    wanderPauseTimer = UnityEngine.Random.Range(0.4f, 1.0f);
                }
                return;
            }

            wanderPauseTimer -= dt;
            if (wanderPauseTimer > 0f)
            {
                return;
            }

            int myWorldId = gameObject.GetMyWorldId();
            Grid.CellToXY(myCell, out int myX, out int myY);
            int fallbackCell = Grid.InvalidCell;

            for (int attempt = 0; attempt < 24; attempt++)
            {
                int dx = UnityEngine.Random.Range(-24, 25);
                int dy = UnityEngine.Random.Range(-12, 13);
                if (Mathf.Abs(dx) + Mathf.Abs(dy) < 2)
                {
                    continue;
                }

                int cx = myX + dx;
                int cy = myY + dy;
                if (!Grid.IsValidCell(Grid.XYToCell(cx, cy)))
                {
                    continue;
                }

                int candCell = Grid.XYToCell(cx, cy);
                if (Grid.WorldIdx[candCell] != myWorldId || Grid.IsSolidCell(candCell))
                {
                    continue;
                }

                int cost = navigator.GetNavigationCost(candCell);
                if (cost <= 0)
                {
                    continue;
                }

                if (dx * dx + dy * dy >= 9)
                {
                    RemoveFallerAndGravity();
                    navigator.GoTo(candCell, OffsetGroups.Use, NavigationTactics.ReduceTravelDistance);
                    wanderPauseTimer = UnityEngine.Random.Range(0.6f, 1.6f);
                    wanderTimeoutTimer = 0f;
                    return;
                }

                if (fallbackCell == Grid.InvalidCell)
                {
                    fallbackCell = candCell;
                }
            }

            if (fallbackCell != Grid.InvalidCell)
            {
                RemoveFallerAndGravity();
                navigator.GoTo(fallbackCell, OffsetGroups.Use, NavigationTactics.ReduceTravelDistance);
                wanderTimeoutTimer = 0f;
            }

            wanderPauseTimer = UnityEngine.Random.Range(0.6f, 1.6f);
        }

        private void HandleDeath()
        {
            if (isDead)
            {
                return;
            }

            isDead = true;
            RemoveFallerAndGravity();
            EndAttackAnimation();
            ClearHitFx();
            if (navigator != null)
            {
                navigator.Stop(arrived_at_destination: false, play_idle: false);
            }

            if (sporeFx != null)
            {
                sporeFx.DeleteObject();
                sporeFx = null;
            }

            Vector3 pos = transform.GetPosition();
            int cell = Grid.PosToCell(pos);
            ZombieSicknessEnhanced.SafeEmitDiseaseOnCell(cell, zombieSporeIdx, ZombieSicknessEnhanced.SporeBurstOnDeath);

            GameObject rotPrefab = Assets.GetPrefab(RotPileConfig.ID);
            if (rotPrefab != null)
            {
                GameObject rotGo = Util.KInstantiate(rotPrefab, pos);
                if (rotGo.TryGetComponent(out PrimaryElement rotPe) && rotPe != null)
                {
                    rotPe.Mass = 4f;
                    rotPe.Temperature = initialTemperature;
                    if (zombieSporeIdx != byte.MaxValue)
                    {
                        rotPe.AddDisease(zombieSporeIdx, 100000, "ZombieDeath");
                    }
                }
                rotGo.SetActive(true);
            }

            if (PopFXManager.Instance != null)
            {
                PopFXManager.Instance.SpawnFX(PopFXManager.Instance.sprite_Plus, "尸变体已清除", transform, 1.8f, track_target: false);
            }

            Util.KDestroyGameObject(gameObject);
        }
    }

    [HarmonyPatch(typeof(EntityConfigManager), nameof(EntityConfigManager.LoadGeneratedEntities))]
    public static class EntityConfigManager_LoadGeneratedEntities_ZombieDupe_Patch
    {
        public static void Postfix(EntityConfigManager __instance)
        {
            if (__instance == null || Assets.TryGetPrefab(ZombieSicknessEnhanced.ZombiePrefabId) != null)
            {
                return;
            }

            __instance.RegisterEntity(new ZombieDuplicantConfig());
        }
    }

    [HarmonyPatch(typeof(BaseMinionConfig), nameof(BaseMinionConfig.BaseMinion))]
    public static class BaseMinionConfig_BaseMinion_ZombieTracker_Patch
    {
        public static void Postfix(GameObject __result)
        {
            if (__result != null)
            {
                __result.AddOrGet<ZombieSicknessTracker>();
            }
        }
    }

    [HarmonyPatch(typeof(ZombieSickness), MethodType.Constructor)]
    public static class ZombieSickness_Ctor_Patch
    {
        public static void Postfix(ZombieSickness __instance)
        {
            if (__instance == null)
            {
                return;
            }

            if (ZombieSicknessEnhanced.SicknessComponentsField != null)
            {
                if (ZombieSicknessEnhanced.SicknessComponentsField.GetValue(__instance) is List<Sickness.SicknessComponent> components)
                {
                    components.RemoveAll(c => c is AttributeModifierSickness);
                }
            }
            else
            {
                Debug.LogWarning("[Oni-Utils] ZombieSickness enhanced patch: missing Sickness.components field.");
            }

            if (ZombieSicknessEnhanced.AddSicknessComponentMethod != null)
            {
                ZombieSicknessEnhanced.AddSicknessComponentMethod.Invoke(__instance, new object[] { new ZombieSicknessProgressiveComponent() });
            }
            else
            {
                Debug.LogWarning("[Oni-Utils] ZombieSickness enhanced patch: missing Sickness.AddSicknessComponent method.");
            }
        }
    }

    [HarmonyPatch(typeof(SicknessInstance), "ResolveString")]
    public static class SicknessInstance_ResolveString_CompactTooltip_Patch
    {
        public static void Postfix(ref string __result)
        {
            if (!string.IsNullOrEmpty(__result))
            {
                __result = Regex.Replace(__result, @"\n{3,}", "\n\n");
            }
        }
    }
}
