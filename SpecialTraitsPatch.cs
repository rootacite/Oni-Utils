using System;
using System.Collections.Generic;
using HarmonyLib;
using KSerialization;
using Klei.AI;
using STRINGS;
using TUNING;
using UnityEngine;

namespace OniUtils
{
    public static class SpecialTraits
    {
        public const string TraitPrefix = "OniUtils_Special_";

        public const string PhotosynthesisId = "OniUtils_Special_Photosynthesis";
        public const string ChernobylGlowId = "OniUtils_Special_ChernobylGlow";
        public const string NaturalBeautyId = "OniUtils_Special_NaturalBeauty";
        public const string VegetarianId = "OniUtils_Special_Vegetarian";
        public const string CarnivoreId = "OniUtils_Special_Carnivore";
        public const string SpiceLoverId = "OniUtils_Special_SpiceLover";
        public const string FoodWasterId = "OniUtils_Special_FoodWaster";
        public const string OCDId = "OniUtils_Special_OCD";
        public const string PaidPoopId = "OniUtils_Special_PaidPoop";
        public const string PicaId = "OniUtils_Special_Pica";
        public const string StageFrightId = "OniUtils_Special_StageFright";

        public const string EffectNaturalBeautyRoommateId = "OniUtils_NaturalBeautyRoommate";
        public const string EffectVegetarianMoraleId = "OniUtils_VegetarianMorale";
        public const string EffectCarnivoreMoraleId = "OniUtils_CarnivoreMorale";
        public const string EffectSpiceLoverId = "OniUtils_SpiceLoverBuff";
        public const string EffectOCDMoraleId = "OniUtils_OCDMorale";
        public const string EffectPaidSlackingId = "OniUtils_PaidSlacking";
        public const string EffectStageFrightWatchedId = "OniUtils_StageFright_Watched";
        public const string EffectStageFrightHiddenId = "OniUtils_StageFright_Hidden";

        public const float NaturalBeautyDecor = 70f;
        public const int NaturalBeautyFallbackRadius = 5;
        public const float NaturalBeautyRoommateMorale = 3f;
        public const float ChernobylRadStrength = 480f; // Same as Wheezewort (ColdBreather)
        public const int ChernobylRadRadius = 6;
        public const int OCDCheckRadius = 4;
        public const float OCDStressPerCycle = 20f;
        public const float PaidPoopTimeMultiplier = 3f;
        public const float PaidPoopStressReliefPerCycle = -60f;
        public const float PicaTriggerChance = 0.35f;
        public const float PicaKcalPer10Kg = 200f;
        public const float PicaCaloriesPerKg = PicaKcalPer10Kg / 10f * 1000f; // 20 kcal/kg = 20,000 cal/kg
        public const float StageFrightWatchedEffMult = 1.45f;
        public const float StageFrightHiddenEffMult = 0.55f;
        public const float StageFrightStressPerCycle = 30f;
        public const float SecondsPerCycle = 600f;

        public sealed class SpecialTraitDef
        {
            public readonly string Id;
            public readonly string Name;
            public readonly string Description;

            public SpecialTraitDef(string id, string name, string description)
            {
                Id = id;
                Name = name;
                Description = description;
            }
        }

        public static readonly SpecialTraitDef[] AllDefs = new[]
        {
            new SpecialTraitDef(
                PhotosynthesisId,
                "光合作用",
                "必须有光照才能呼吸；改吸二氧化碳并等质量呼出氧气。"),
            new SpecialTraitDef(
                ChernobylGlowId,
                "切尔诺贝利之光",
                "卡路里消耗提升至 1.5 倍（不与无底洞之胃叠加），持续向周围散发相当于冰霜萝卜强度的辐射，且排出的液体变成液态核废料。"),
            new SpecialTraitDef(
                NaturalBeautyId,
                "天生丽质",
                "为周围区域额外提供 +70 装饰度（在封闭房间内则覆盖整个房间的空间格）；在双人卧室与室友共眠后，额外为室友提供 +3 士气。"),
            new SpecialTraitDef(
                VegetarianId,
                "素食主义者",
                "拒绝食用所有肉类、鱼贝、米虱及兽脂料理；食用素食料理时额外获得 +3 士气。"),
            new SpecialTraitDef(
                CarnivoreId,
                "肉食主义者",
                "食用素食料理时料理等级固定下调 1 档；食用肉类、鱼贝、米虱（毕竟是虫子）及兽脂料理时额外获得 +3 士气。"),
            new SpecialTraitDef(
                SpiceLoverId,
                "嗜辣如命者",
                "食用含火椒粒的料理时，获得 +2 士气与全属性 +2，持续 1 周期。"),
            new SpecialTraitDef(
                FoodWasterId,
                "浪费粮食者",
                "取餐时会拿取所需卡路里 2 倍的食物，开吃时把剩下的一半原地扔在吃饭的地方。"),
            new SpecialTraitDef(
                OCDId,
                "强迫症患者",
                "周围 4 格视野内存在地面物品碎片时持续积攒压力（+20%/周期）；整洁无碎片时固定 +3 士气。"),
            new SpecialTraitDef(
                PaidPoopId,
                "带薪拉屎",
                "如厕时间延长至 3 倍，期间大幅降低压力（-60%/周期），离开厕所后获得“带薪摸鱼”（+2 士气）状态。"),
            new SpecialTraitDef(
                PicaId,
                "异食癖",
                "家里有泥土、沙子或煤炭时，准备就餐有概率不吃正经饭菜而改啃这些东西（每 10 千克获得 200 千卡）。"),
            new SpecialTraitDef(
                StageFrightId,
                "视线焦虑",
                "位于屏幕镜头视野内时进入紧绷状态（工作效率 +45%，压力 +30%/周期）；移出视野后放松摸鱼（工作效率 -45%，压力 -30%/周期，士气 +2）。")
        };

        private static readonly HashSet<string> AllTraitIds = new HashSet<string>();
        private static readonly Dictionary<string, SpecialTraitDef> DefById = new Dictionary<string, SpecialTraitDef>();

        // Meat/fish/shellfish/lice(bug)/tallow-fried foods (eggs excluded as lacto-ovo vegetarian)
        public static readonly HashSet<string> MeatFoodIds = new HashSet<string>(StringComparer.Ordinal)
        {
            // Lice (bug!)
            "BasicPlantFood",
            "PickledMeal",
            "BasicPlantBar",
            // Meat & tallow-fried
            "Meat",
            "CookedMeat",
            "DeepFriedMeat",
            "DinosaurMeat",
            "SmokedDinosaurMeat",
            "Pemmican",
            "Burger",
            "SurfAndTurf",
            "FriesCarrot",
            "DeepFriedNosh",
            // Fish & shellfish
            "FishMeat",
            "ShellfishMeat",
            "PrehistoricPacuFillet",
            "CookedFish",
            "SmokedFish",
            "DeepFriedFish",
            "DeepFriedShellfish",
            "SquidMeat",
            "UrchinMeat",
            "MusselTongue",
            "Caviar",
            "Maki",
            "Nigiri"
        };

        // Cached Tag list for FetchManager exclusion
        private static readonly HashSet<Tag> MeatFoodTags = new HashSet<Tag>();

        // Dishes made with SpiceNut (火椒粒)
        public static readonly HashSet<string> SpicyFoodIds = new HashSet<string>(StringComparer.Ordinal)
        {
            "Salsa",
            "SpiceBread",
            "SpicyTofu"
        };

        // Elements edible by Pica (异食癖)
        public static readonly SimHashes[] PicaElements = new[]
        {
            SimHashes.Dirt,
            SimHashes.Sand,
            SimHashes.Carbon
        };

        private static Tag[] cachedPicaTags;

        public static Tag[] GetPicaTags()
        {
            if (cachedPicaTags == null)
            {
                cachedPicaTags = new[]
                {
                    SimHashes.Dirt.CreateTag(),
                    SimHashes.Sand.CreateTag(),
                    SimHashes.Carbon.CreateTag()
                };
            }
            return cachedPicaTags;
        }

        private static readonly string[] AllCoreAttributeIds = new[]
        {
            "Athletics",
            "Construction",
            "Digging",
            "Machinery",
            "Learning",
            "Cooking",
            "Caring",
            "Strength",
            "Art",
            "Botanist",
            "Ranching",
            "SpaceNavigation"
        };

        static SpecialTraits()
        {
            for (int i = 0; i < AllDefs.Length; i++)
            {
                SpecialTraitDef def = AllDefs[i];
                AllTraitIds.Add(def.Id);
                DefById[def.Id] = def;
            }

            foreach (string id in MeatFoodIds)
            {
                MeatFoodTags.Add(new Tag(id));
            }
        }

        public static void RegisterStrings()
        {
            for (int i = 0; i < AllDefs.Length; i++)
            {
                SpecialTraitDef def = AllDefs[i];
                string upper = def.Id.ToUpperInvariant();
                Strings.Add($"STRINGS.DUPLICANTS.TRAITS.{upper}.NAME", def.Name);
                Strings.Add($"STRINGS.DUPLICANTS.TRAITS.{upper}.DESC", def.Description);
            }
        }

        public static void RegisterTraitsAndEffects(Db db)
        {
            if (db == null || db.traits == null || db.effects == null)
            {
                return;
            }

            // Register traits in Db.traits ONLY (never added to DUPLICANTSTATS pools)
            for (int i = 0; i < AllDefs.Length; i++)
            {
                SpecialTraitDef def = AllDefs[i];
                if (db.traits.Exists(def.Id))
                {
                    continue;
                }

                // Do not occupy starting/normal trait pools; should_save = true so Traits serializes it natively
                Trait trait = db.CreateTrait(
                    def.Id,
                    def.Name,
                    def.Description,
                    null,
                    should_save: true,
                    disabled_chore_groups: null,
                    positive_trait: true,
                    is_valid_starter_trait: false);

                string capturedId = def.Id;
                trait.OnAddTrait = (GameObject go) =>
                {
                    if (go != null && go.TryGetComponent(out SpecialTraitBehaviour beh) && beh != null)
                    {
                        beh.OnSpecialTraitActivated(capturedId);
                    }
                };
            }

            RegisterEffects(db);
        }

        private static void RegisterEffects(Db db)
        {
            string moraleId = db.Attributes.QualityOfLife.Id;
            string stressDeltaId = db.Amounts.Stress.deltaAttribute.Id;

            if (!db.effects.Exists(EffectNaturalBeautyRoommateId))
            {
                Effect e = new Effect(
                    EffectNaturalBeautyRoommateId,
                    "赏心悦目",
                    "与天生丽质的室友共眠醒来，心情大好。",
                    DoubleBedroom.CompanionEffectDurationSeconds,
                    show_in_ui: true,
                    trigger_floating_text: true,
                    is_bad: false);
                e.Add(new AttributeModifier(moraleId, NaturalBeautyRoommateMorale, "赏心悦目"));
                db.effects.Add(e);
            }

            if (!db.effects.Exists(EffectVegetarianMoraleId))
            {
                Effect e = new Effect(
                    EffectVegetarianMoraleId,
                    "清淡满足",
                    "刚吃了一顿合口味的素食料理。",
                    SecondsPerCycle,
                    show_in_ui: true,
                    trigger_floating_text: false,
                    is_bad: false);
                e.Add(new AttributeModifier(moraleId, 3f, "清淡满足"));
                db.effects.Add(e);
            }

            if (!db.effects.Exists(EffectCarnivoreMoraleId))
            {
                Effect e = new Effect(
                    EffectCarnivoreMoraleId,
                    "大口吃肉",
                    "肉食（以及勉强算肉的虫子）让人心满意足。",
                    SecondsPerCycle,
                    show_in_ui: true,
                    trigger_floating_text: false,
                    is_bad: false);
                e.Add(new AttributeModifier(moraleId, 3f, "大口吃肉"));
                db.effects.Add(e);
            }

            if (!db.effects.Exists(EffectSpiceLoverId))
            {
                Effect e = new Effect(
                    EffectSpiceLoverId,
                    "火辣上头",
                    "火椒粒带来的灵魂灼烧感让整个人都亢奋起来！",
                    SecondsPerCycle,
                    show_in_ui: true,
                    trigger_floating_text: true,
                    is_bad: false);
                e.Add(new AttributeModifier(moraleId, 2f, "火辣上头"));
                for (int i = 0; i < AllCoreAttributeIds.Length; i++)
                {
                    string attrId = AllCoreAttributeIds[i];
                    if (db.Attributes.Exists(attrId))
                    {
                        e.Add(new AttributeModifier(attrId, 2f, "火辣上头"));
                    }
                }
                db.effects.Add(e);
            }

            if (!db.effects.Exists(EffectOCDMoraleId))
            {
                Effect e = new Effect(
                    EffectOCDMoraleId,
                    "井井有条",
                    "周围一尘不染，强迫症得到了极大治愈。",
                    0f,
                    show_in_ui: true,
                    trigger_floating_text: false,
                    is_bad: false);
                e.Add(new AttributeModifier(moraleId, 3f, "井井有条"));
                db.effects.Add(e);
            }

            if (!db.effects.Exists(EffectPaidSlackingId))
            {
                Effect e = new Effect(
                    EffectPaidSlackingId,
                    "带薪摸鱼",
                    "刚才那一趟厕所蹲得神清气爽，还算工时。",
                    SecondsPerCycle,
                    show_in_ui: true,
                    trigger_floating_text: true,
                    is_bad: false);
                e.Add(new AttributeModifier(moraleId, 2f, "带薪摸鱼"));
                db.effects.Add(e);
            }

            if (!db.effects.Exists(EffectStageFrightWatchedId))
            {
                Effect e = new Effect(
                    EffectStageFrightWatchedId,
                    "老板在背后盯着",
                    "镜头的注视让这个复制人脊背发凉、拼命干活。工作效率 +45%。",
                    0f,
                    show_in_ui: true,
                    trigger_floating_text: false,
                    is_bad: true);
                e.Add(new AttributeModifier(stressDeltaId, StageFrightStressPerCycle / SecondsPerCycle, "老板在背后盯着"));
                db.effects.Add(e);
            }

            if (!db.effects.Exists(EffectStageFrightHiddenId))
            {
                Effect e = new Effect(
                    EffectStageFrightHiddenId,
                    "无人注视",
                    "离开镜头视野后瞬间卸下伪装开始摸鱼。工作效率 -45%。",
                    0f,
                    show_in_ui: true,
                    trigger_floating_text: false,
                    is_bad: false);
                e.Add(new AttributeModifier(stressDeltaId, -StageFrightStressPerCycle / SecondsPerCycle, "无人注视"));
                e.Add(new AttributeModifier(moraleId, 2f, "无人注视"));
                db.effects.Add(e);
            }
        }

        public static bool IsSpecialTraitId(string traitId)
        {
            return !string.IsNullOrEmpty(traitId) && AllTraitIds.Contains(traitId);
        }

        public static SpecialTraitDef GetDef(string traitId)
        {
            if (string.IsNullOrEmpty(traitId))
            {
                return null;
            }
            return DefById.TryGetValue(traitId, out SpecialTraitDef def) ? def : null;
        }

        public static string GetCurrentSpecialTraitId(GameObject go)
        {
            if (go == null || !go.TryGetComponent(out Traits traits) || traits == null || traits.TraitList == null)
            {
                return null;
            }

            for (int i = 0; i < traits.TraitList.Count; i++)
            {
                Trait t = traits.TraitList[i];
                if (t != null && AllTraitIds.Contains(t.Id))
                {
                    return t.Id;
                }
            }

            return null;
        }

        public static bool HasSpecialTrait(GameObject go, string traitId)
        {
            if (go == null || string.IsNullOrEmpty(traitId))
            {
                return false;
            }
            return go.TryGetComponent(out Traits traits) && traits != null && traits.HasTrait(traitId);
        }

        public static bool IsMeatFood(string foodId)
        {
            return !string.IsNullOrEmpty(foodId) && MeatFoodIds.Contains(foodId);
        }

        public static bool IsSpicyFood(string foodId)
        {
            return !string.IsNullOrEmpty(foodId) && SpicyFoodIds.Contains(foodId);
        }

        public static HashSet<Tag> GetMeatFoodTags()
        {
            return MeatFoodTags;
        }

        public static void RemoveAllSpecialTraits(GameObject go)
        {
            if (go == null)
            {
                return;
            }

            if (go.TryGetComponent(out SpecialTraitBehaviour beh) && beh != null)
            {
                beh.ClearAllTraitEffects();
            }

            if (go.TryGetComponent(out Traits traits) && traits != null && traits.TraitList != null)
            {
                for (int i = traits.TraitList.Count - 1; i >= 0; i--)
                {
                    Trait t = traits.TraitList[i];
                    if (t != null && AllTraitIds.Contains(t.Id))
                    {
                        traits.Remove(t);
                    }
                }
            }
        }

        public static SpecialTraitDef AssignSpecialTrait(GameObject go, string traitId)
        {
            if (go == null || string.IsNullOrEmpty(traitId) || !DefById.TryGetValue(traitId, out SpecialTraitDef def))
            {
                return null;
            }

            RemoveAllSpecialTraits(go);

            Traits traits = go.GetComponent<Traits>();
            Db db = Db.Get();
            if (traits != null && db != null && db.traits != null && db.traits.Exists(traitId))
            {
                Trait trait = db.traits.Get(traitId);
                traits.Add(trait);
                return def;
            }

            return null;
        }

        public static SpecialTraitDef AssignRandomSpecialTrait(GameObject go)
        {
            if (go == null || AllDefs.Length == 0)
            {
                return null;
            }

            string currentId = GetCurrentSpecialTraitId(go);
            List<SpecialTraitDef> candidates = new List<SpecialTraitDef>(AllDefs.Length);
            for (int i = 0; i < AllDefs.Length; i++)
            {
                if (AllDefs[i].Id != currentId)
                {
                    candidates.Add(AllDefs[i]);
                }
            }

            if (candidates.Count == 0)
            {
                return AssignSpecialTrait(go, AllDefs[0].Id);
            }

            SpecialTraitDef picked = candidates[UnityEngine.Random.Range(0, candidates.Count)];
            return AssignSpecialTrait(go, picked.Id);
        }

        public static bool HasLightAtCell(int cell)
        {
            if (!Grid.IsValidCell(cell))
            {
                return false;
            }

            if (Grid.LightIntensity[cell] > DUPLICANTSTATS.STANDARD.Light.NO_LIGHT)
            {
                return true;
            }

            int cellAbove = Grid.CellAbove(cell);
            return Grid.IsValidCell(cellAbove) && Grid.LightIntensity[cellAbove] > DUPLICANTSTATS.STANDARD.Light.NO_LIGHT;
        }

        public static bool HasLightAtMinion(GameObject go)
        {
            if (go == null)
            {
                return false;
            }

            return HasLightAtCell(Grid.PosToCell(go));
        }

        public static bool IsMinionWatchedByCamera(GameObject go)
        {
            if (go == null || CameraController.Instance == null || ClusterManager.Instance == null)
            {
                return false;
            }

            int myWorldId = go.GetMyWorldId();
            if (myWorldId == ClusterManager.INVALID_WORLD_IDX || myWorldId != ClusterManager.Instance.activeWorldId)
            {
                return false;
            }

            Vector3 pos = go.transform.GetPosition();
            return CameraController.Instance.VisibleArea.CurrentArea.Contains(pos);
        }

        private static Harmony harmonyInstance;
        private static bool deferredPatchesApplied;

        public static void SetHarmony(Harmony harmony)
        {
            harmonyInstance = harmony;
        }

        public static void EnsureDeferredPatches()
        {
            if (deferredPatchesApplied || harmonyInstance == null)
            {
                return;
            }
            deferredPatchesApplied = true;

            try
            {
                var edibleMethod = AccessTools.Method(typeof(Edible), "AddOnConsumeEffects");
                if (edibleMethod != null)
                {
                    var prefix = new HarmonyMethod(AccessTools.Method(typeof(Edible_AddOnConsumeEffects_SpecialTraits_Patch), nameof(Edible_AddOnConsumeEffects_SpecialTraits_Patch.Prefix)));
                    var postfix = new HarmonyMethod(AccessTools.Method(typeof(Edible_AddOnConsumeEffects_SpecialTraits_Patch), nameof(Edible_AddOnConsumeEffects_SpecialTraits_Patch.Postfix)));
                    var finalizer = new HarmonyMethod(AccessTools.Method(typeof(Edible_AddOnConsumeEffects_SpecialTraits_Patch), nameof(Edible_AddOnConsumeEffects_SpecialTraits_Patch.Finalizer)));
                    harmonyInstance.Patch(edibleMethod, prefix: prefix, postfix: postfix, finalizer: finalizer);
                }

                var hasContaminatedMethod = AccessTools.Method(typeof(FlushToilet.SMInstance), nameof(FlushToilet.SMInstance.HasContaminatedMass));
                if (hasContaminatedMethod != null)
                {
                    var postfix = new HarmonyMethod(AccessTools.Method(typeof(FlushToilet_HasContaminatedMass_Chernobyl_Patch), nameof(FlushToilet_HasContaminatedMass_Chernobyl_Patch.Postfix)));
                    harmonyInstance.Patch(hasContaminatedMethod, postfix: postfix);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Oni-Utils] Failed to apply deferred special trait patches: " + ex.Message);
            }
        }

        public static void Reset()
        {
            // Reserved for future static caches
        }
    }

    /// <summary>
    /// Handles active runtime behavior for special traits attached to standard duplicants.
    /// </summary>
    [SerializationConfig(KSerialization.MemberSerialization.OptIn)]
    public sealed class SpecialTraitBehaviour : KMonoBehaviour, ISaveLoadable, ISim200ms, ISim1000ms
    {
        private MinionIdentity minionIdentity;
        private KPrefabID kpid;
        private Effects effects;
        private Attributes attributes;
        private OxygenBreather oxygenBreather;
        private RadiationEmitter radEmitter;

        private string activeTraitId;

        // Photosynthesis state
        internal float accumulatedO2;

        // Chernobyl glow state
        private AttributeModifier chernobylCalorieMod;

        // Natural beauty decor state
        private readonly List<int> appliedDecorCells = new List<int>();
        private int lastDecorAnchorCell = Grid.InvalidCell;
        private Room lastDecorRoom;
        private int lastDecorRoomCellCount = -1;
        private int cellChangedHandlerId = -1;

        // OCD state
        private AttributeModifier ocdStressMod;

        // PaidPoop active toilet session state
        private AttributeModifier paidPoopStressMod;

        // StageFright state
        private bool stageFrightInitialized;
        private bool lastWatchedState;

        // FoodWaster marker for EatChore doubling
        internal EatChore lastDoubledEatChore;

        // Pica pending trigger
        internal bool isStartingPicaChore;
        internal float picaHungerCooldown;

        private static readonly Action<object, object> OnCellChangedDelegate = (object context, object _) =>
        {
            ((SpecialTraitBehaviour)context).OnCellChanged();
        };

        protected override void OnSpawn()
        {
            base.OnSpawn();
            CacheRefs();
            cellChangedHandlerId = Subscribe(1088554450, OnCellChangedDelegate, this);

            string currentId = SpecialTraits.GetCurrentSpecialTraitId(gameObject);
            if (!string.IsNullOrEmpty(currentId))
            {
                OnSpecialTraitActivated(currentId);
            }
        }

        protected override void OnCleanUp()
        {
            ClearAllTraitEffects();
            Unsubscribe(ref cellChangedHandlerId);
            base.OnCleanUp();
        }

        private void CacheRefs()
        {
            if (minionIdentity == null) minionIdentity = GetComponent<MinionIdentity>();
            if (kpid == null) kpid = GetComponent<KPrefabID>();
            if (effects == null) effects = GetComponent<Effects>();
            if (attributes == null) attributes = this.GetAttributes();
            if (oxygenBreather == null) oxygenBreather = GetComponent<OxygenBreather>();
            if (radEmitter == null) radEmitter = GetComponent<RadiationEmitter>();
        }

        private bool IsAliveAndActive()
        {
            CacheRefs();
            if (kpid == null) return false;
            return !kpid.HasTag(GameTags.Dead) && !kpid.HasTag(GameTags.Dying);
        }

        public void OnSpecialTraitActivated(string traitId)
        {
            CacheRefs();
            if (activeTraitId != traitId)
            {
                ClearAllTraitEffects();
                activeTraitId = traitId;
            }

            if (!IsAliveAndActive())
            {
                return;
            }

            switch (traitId)
            {
                case SpecialTraits.ChernobylGlowId:
                    SyncChernobylGlow();
                    break;
                case SpecialTraits.NaturalBeautyId:
                    RefreshNaturalBeautyDecor(force: true);
                    break;
                case SpecialTraits.OCDId:
                    UpdateOCDState();
                    break;
                case SpecialTraits.StageFrightId:
                    stageFrightInitialized = false;
                    UpdateStageFrightState();
                    break;
            }
        }

        public void ClearAllTraitEffects()
        {
            CacheRefs();

            // Chernobyl calorie modifier & radiation
            if (chernobylCalorieMod != null)
            {
                attributes?.Remove(chernobylCalorieMod);
                chernobylCalorieMod = null;
            }
            if (radEmitter != null)
            {
                radEmitter.emitRads = 0f;
                radEmitter.SetEmitting(false);
                radEmitter.Refresh();
            }

            // Natural beauty decor
            RemoveAppliedDecor();
            lastDecorAnchorCell = Grid.InvalidCell;
            lastDecorRoom = null;
            lastDecorRoomCellCount = -1;

            // OCD
            if (ocdStressMod != null)
            {
                attributes?.Remove(ocdStressMod);
                ocdStressMod = null;
            }
            if (effects != null && effects.HasEffect(SpecialTraits.EffectOCDMoraleId))
            {
                effects.Remove(SpecialTraits.EffectOCDMoraleId);
            }

            // PaidPoop active stress mod
            EndPaidPoopSession(completed: false);

            // StageFright
            if (effects != null)
            {
                if (effects.HasEffect(SpecialTraits.EffectStageFrightWatchedId))
                {
                    effects.Remove(SpecialTraits.EffectStageFrightWatchedId);
                }
                if (effects.HasEffect(SpecialTraits.EffectStageFrightHiddenId))
                {
                    effects.Remove(SpecialTraits.EffectStageFrightHiddenId);
                }
            }
            stageFrightInitialized = false;

            // Photosynthesis
            accumulatedO2 = 0f;
            activeTraitId = null;
        }

        private void OnCellChanged()
        {
            if (activeTraitId == SpecialTraits.NaturalBeautyId && IsAliveAndActive())
            {
                RefreshNaturalBeautyDecor(force: false);
            }
        }

        public void Sim200ms(float dt)
        {
            if (!IsAliveAndActive())
            {
                if (activeTraitId != null)
                {
                    ClearAllTraitEffects();
                }
                return;
            }

            // Lazy sync in case trait was added/loaded before OnSpawn finished
            if (string.IsNullOrEmpty(activeTraitId))
            {
                string currentId = SpecialTraits.GetCurrentSpecialTraitId(gameObject);
                if (!string.IsNullOrEmpty(currentId))
                {
                    OnSpecialTraitActivated(currentId);
                }
                else
                {
                    return;
                }
            }

            if (activeTraitId == SpecialTraits.StageFrightId)
            {
                UpdateStageFrightState();
            }
        }

        public void Sim1000ms(float dt)
        {
            if (!IsAliveAndActive())
            {
                if (activeTraitId != null)
                {
                    ClearAllTraitEffects();
                }
                return;
            }

            if (picaHungerCooldown > 0f)
            {
                picaHungerCooldown = Mathf.Max(0f, picaHungerCooldown - dt);
            }

            string currentId = SpecialTraits.GetCurrentSpecialTraitId(gameObject);
            if (currentId != activeTraitId)
            {
                if (string.IsNullOrEmpty(currentId))
                {
                    ClearAllTraitEffects();
                    return;
                }
                OnSpecialTraitActivated(currentId);
            }

            switch (activeTraitId)
            {
                case SpecialTraits.ChernobylGlowId:
                    SyncChernobylGlow();
                    break;
                case SpecialTraits.NaturalBeautyId:
                    RefreshNaturalBeautyDecor(force: false);
                    break;
                case SpecialTraits.OCDId:
                    UpdateOCDState();
                    break;
                case SpecialTraits.PicaId:
                    TryStarvingPicaFallback();
                    break;
            }
        }

        // ---- Chernobyl Glow ----
        private void SyncChernobylGlow()
        {
            CacheRefs();
            if (attributes != null)
            {
                bool hasBottomlessStomach = TryGetComponent(out Traits traits) && traits != null && traits.HasTrait("CalorieBurner");
                if (hasBottomlessStomach)
                {
                    if (chernobylCalorieMod != null)
                    {
                        attributes.Remove(chernobylCalorieMod);
                        chernobylCalorieMod = null;
                    }
                }
                else if (chernobylCalorieMod == null)
                {
                    // Same extra burn as Bottomless Stomach (+50% base => 1.5x total)
                    float extraBurn = DUPLICANTSTATS.STANDARD.BaseStats.CALORIES_BURNED_PER_SECOND * 0.5f;
                    chernobylCalorieMod = new AttributeModifier(Db.Get().Amounts.Calories.deltaAttribute.Id, extraBurn, "切尔诺贝利之光");
                    attributes.Add(chernobylCalorieMod);
                }
            }

            if (DlcManager.FeatureRadiationEnabled())
            {
                if (radEmitter == null)
                {
                    radEmitter = gameObject.AddOrGet<RadiationEmitter>();
                }
                if (radEmitter != null)
                {
                    bool changed = radEmitter.emitRads != SpecialTraits.ChernobylRadStrength
                        || radEmitter.emitRadiusX != SpecialTraits.ChernobylRadRadius
                        || radEmitter.emitRadiusY != SpecialTraits.ChernobylRadRadius
                        || radEmitter.emitType != RadiationEmitter.RadiationEmitterType.Constant;

                    radEmitter.emitType = RadiationEmitter.RadiationEmitterType.Constant;
                    radEmitter.radiusProportionalToRads = false;
                    radEmitter.emitRadiusX = SpecialTraits.ChernobylRadRadius;
                    radEmitter.emitRadiusY = SpecialTraits.ChernobylRadRadius;
                    radEmitter.emitRads = SpecialTraits.ChernobylRadStrength;
                    radEmitter.emissionOffset = Vector3.zero;
                    radEmitter.SetEmitting(true);
                    if (changed)
                    {
                        radEmitter.Refresh();
                    }
                }
            }
        }

        // ---- Natural Beauty Decor ----
        private void RemoveAppliedDecor()
        {
            for (int i = 0; i < appliedDecorCells.Count; i++)
            {
                int cell = appliedDecorCells[i];
                if (Grid.IsValidCell(cell))
                {
                    Grid.Decor[cell] -= SpecialTraits.NaturalBeautyDecor;
                }
            }
            appliedDecorCells.Clear();
        }

        private void RefreshNaturalBeautyDecor(bool force)
        {
            if (kpid == null || kpid.HasTag(GameTags.Stored) || kpid.HasTag(GameTags.Dead))
            {
                RemoveAppliedDecor();
                lastDecorAnchorCell = Grid.InvalidCell;
                lastDecorRoom = null;
                lastDecorRoomCellCount = -1;
                return;
            }

            int cell = Grid.PosToCell(gameObject);
            if (!Grid.IsValidCell(cell))
            {
                return;
            }

            Room room = Game.Instance != null && Game.Instance.roomProber != null
                ? Game.Instance.roomProber.GetRoomOfGameObject(gameObject)
                : null;
            int roomCellCount = room != null && room.cavity != null && room.cavity.cells != null
                ? room.cavity.cells.Count
                : -1;

            if (!force && cell == lastDecorAnchorCell && room == lastDecorRoom && roomCellCount == lastDecorRoomCellCount)
            {
                return;
            }

            RemoveAppliedDecor();
            lastDecorAnchorCell = cell;
            lastDecorRoom = room;
            lastDecorRoomCellCount = roomCellCount;

            if (room != null && room.cavity != null && room.cavity.cells != null && room.cavity.cells.Count > 0)
            {
                List<int> cavityCells = room.cavity.cells;
                for (int i = 0; i < cavityCells.Count; i++)
                {
                    int c = cavityCells[i];
                    if (Grid.IsValidCell(c))
                    {
                        Grid.Decor[c] += SpecialTraits.NaturalBeautyDecor;
                        appliedDecorCells.Add(c);
                    }
                }
            }
            else
            {
                int r = SpecialTraits.NaturalBeautyFallbackRadius;
                int rSq = r * r;
                Grid.CellToXY(cell, out int cx, out int cy);
                for (int dx = -r; dx <= r; dx++)
                {
                    for (int dy = -r; dy <= r; dy++)
                    {
                        if (dx * dx + dy * dy > rSq)
                        {
                            continue;
                        }
                        int nx = cx + dx;
                        int ny = cy + dy;
                        if (nx < 0 || ny < 0 || nx >= Grid.WidthInCells || ny >= Grid.HeightInCells)
                        {
                            continue;
                        }
                        if (!Grid.VisibilityTest(cx, cy, nx, ny))
                        {
                            continue;
                        }
                        int nc = Grid.XYToCell(nx, ny);
                        if (Grid.IsValidCell(nc))
                        {
                            Grid.Decor[nc] += SpecialTraits.NaturalBeautyDecor;
                            appliedDecorCells.Add(nc);
                        }
                    }
                }
            }
        }

        // ---- OCD ----
        private void UpdateOCDState()
        {
            CacheRefs();
            if (attributes == null || effects == null || GameScenePartitioner.Instance == null)
            {
                return;
            }

            bool hasDebrisNearby = CheckNearbyDebris();
            if (hasDebrisNearby)
            {
                if (effects.HasEffect(SpecialTraits.EffectOCDMoraleId))
                {
                    effects.Remove(SpecialTraits.EffectOCDMoraleId);
                }
                if (ocdStressMod == null)
                {
                    ocdStressMod = new AttributeModifier(
                        Db.Get().Amounts.Stress.deltaAttribute.Id,
                        SpecialTraits.OCDStressPerCycle / SpecialTraits.SecondsPerCycle,
                        "强迫症：周围杂乱");
                    attributes.Add(ocdStressMod);
                }
            }
            else
            {
                if (ocdStressMod != null)
                {
                    attributes.Remove(ocdStressMod);
                    ocdStressMod = null;
                }
                if (!effects.HasEffect(SpecialTraits.EffectOCDMoraleId))
                {
                    effects.Add(SpecialTraits.EffectOCDMoraleId, should_save: false);
                }
            }
        }

        private bool CheckNearbyDebris()
        {
            int centerCell = Grid.PosToCell(gameObject);
            if (!Grid.IsValidCell(centerCell))
            {
                return false;
            }

            int r = SpecialTraits.OCDCheckRadius;
            Grid.CellToXY(centerCell, out int cx, out int cy);
            int minX = Mathf.Max(0, cx - r);
            int minY = Mathf.Max(0, cy - r);
            int maxX = Mathf.Min(Grid.WidthInCells - 1, cx + r);
            int maxY = Mathf.Min(Grid.HeightInCells - 1, cy + r);

            ListPool<ScenePartitionerEntry, SpecialTraitBehaviour>.PooledList entries =
                ListPool<ScenePartitionerEntry, SpecialTraitBehaviour>.Allocate();
            bool found = false;
            try
            {
                GameScenePartitioner.Instance.GatherEntries(
                    minX,
                    minY,
                    maxX - minX + 1,
                    maxY - minY + 1,
                    GameScenePartitioner.Instance.pickupablesLayer,
                    entries);

                int rSq = r * r;
                for (int i = 0; i < entries.Count; i++)
                {
                    Pickupable p = entries[i].obj as Pickupable;
                    if (p == null || p.storage != null)
                    {
                        continue;
                    }

                    KPrefabID pk = p.KPrefabID;
                    if (pk == null || pk.HasTag(GameTags.Stored) || pk.HasTag(GameTags.DupeBrain) || pk.HasTag(GameTags.Creature))
                    {
                        continue;
                    }

                    // Skip living critters/dupes/corpses; floor items/food/bottles count as debris
                    if (p.GetComponent<MinionIdentity>() != null || p.GetComponent<CreatureBrain>() != null || pk.HasTag(GameTags.Dead))
                    {
                        continue;
                    }

                    int pCell = Grid.PosToCell(p);
                    if (!Grid.IsValidCell(pCell))
                    {
                        continue;
                    }

                    Grid.CellToXY(pCell, out int px, out int py);
                    int dx = px - cx;
                    int dy = py - cy;
                    if (dx * dx + dy * dy > rSq)
                    {
                        continue;
                    }

                    if (Grid.VisibilityTest(cx, cy, px, py))
                    {
                        found = true;
                        break;
                    }
                }
            }
            finally
            {
                entries.Recycle();
            }

            return found;
        }

        // ---- Paid Poop ----
        public void BeginPaidPoopSession()
        {
            CacheRefs();
            if (attributes == null || activeTraitId != SpecialTraits.PaidPoopId)
            {
                return;
            }

            if (paidPoopStressMod == null)
            {
                paidPoopStressMod = new AttributeModifier(
                    Db.Get().Amounts.Stress.deltaAttribute.Id,
                    SpecialTraits.PaidPoopStressReliefPerCycle / SpecialTraits.SecondsPerCycle,
                    "带薪拉屎");
                attributes.Add(paidPoopStressMod);
            }
        }

        public void EndPaidPoopSession(bool completed)
        {
            CacheRefs();
            if (paidPoopStressMod != null)
            {
                attributes?.Remove(paidPoopStressMod);
                paidPoopStressMod = null;
            }

            if (completed && effects != null && activeTraitId == SpecialTraits.PaidPoopId && IsAliveAndActive())
            {
                effects.Add(SpecialTraits.EffectPaidSlackingId, should_save: true);
            }
        }

        // ---- Stage Fright ----
        private void UpdateStageFrightState()
        {
            CacheRefs();
            if (effects == null)
            {
                return;
            }

            bool watched = SpecialTraits.IsMinionWatchedByCamera(gameObject);
            if (stageFrightInitialized && watched == lastWatchedState)
            {
                return;
            }

            stageFrightInitialized = true;
            lastWatchedState = watched;

            if (watched)
            {
                if (effects.HasEffect(SpecialTraits.EffectStageFrightHiddenId))
                {
                    effects.Remove(SpecialTraits.EffectStageFrightHiddenId);
                }
                if (!effects.HasEffect(SpecialTraits.EffectStageFrightWatchedId))
                {
                    effects.Add(SpecialTraits.EffectStageFrightWatchedId, should_save: false);
                }
            }
            else
            {
                if (effects.HasEffect(SpecialTraits.EffectStageFrightWatchedId))
                {
                    effects.Remove(SpecialTraits.EffectStageFrightWatchedId);
                }
                if (!effects.HasEffect(SpecialTraits.EffectStageFrightHiddenId))
                {
                    effects.Add(SpecialTraits.EffectStageFrightHiddenId, should_save: false);
                }
            }
        }

        public float GetStageFrightEfficiencyMultiplier()
        {
            if (activeTraitId != SpecialTraits.StageFrightId)
            {
                return 1f;
            }

            return lastWatchedState
                ? SpecialTraits.StageFrightWatchedEffMult
                : SpecialTraits.StageFrightHiddenEffMult;
        }

        // ---- Pica (异食癖) ----
        public bool TryTriggerPicaEat(bool bypassChance = false)
        {
            if (isStartingPicaChore || picaHungerCooldown > 0f || !IsAliveAndActive())
            {
                return false;
            }

            if (activeTraitId != SpecialTraits.PicaId)
            {
                return false;
            }

            if (!bypassChance && UnityEngine.Random.value >= SpecialTraits.PicaTriggerChance)
            {
                return false;
            }

            AmountInstance calories = Db.Get().Amounts.Calories.Lookup(gameObject);
            if (calories == null)
            {
                return false;
            }

            float missingCal = calories.GetMax() - calories.value;
            if (missingCal < 200000f)
            {
                return false;
            }

            Pickupable target = FindReachablePicaSource();
            if (target == null)
            {
                return false;
            }

            float maxNeededKg = Mathf.Clamp(missingCal / SpecialTraits.PicaCaloriesPerKg, 5f, 50f);
            float takeKg = Mathf.Min(maxNeededKg, target.UnreservedFetchAmount);
            if (takeKg < 1f)
            {
                return false;
            }

            ChoreDriver driver = GetComponent<ChoreDriver>();
            if (driver == null)
            {
                return false;
            }

            isStartingPicaChore = true;
            picaHungerCooldown = 12f;
            try
            {
                PicaEatChore picaChore = new PicaEatChore(kpid, target, takeKg);
                Chore.Precondition.Context ctx = default;
                ctx.chore = picaChore;
                ctx.consumerState = new ChoreConsumerState(GetComponent<ChoreConsumer>());
                driver.SetChore(ctx);
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Oni-Utils] Failed to start PicaEatChore: " + ex.Message);
                return false;
            }
            finally
            {
                isStartingPicaChore = false;
            }
        }

        private void TryStarvingPicaFallback()
        {
            AmountInstance calories = Db.Get().Amounts.Calories.Lookup(gameObject);
            if (calories == null || calories.value > calories.GetMax() * 0.5f)
            {
                return;
            }

            ChoreDriver driver = GetComponent<ChoreDriver>();
            if (driver == null)
            {
                return;
            }

            Chore current = driver.GetCurrentChore();
            if (current != null && (current is PicaEatChore || current is EatChore || current.choreType.urge == Db.Get().Urges.Eat))
            {
                return;
            }

            // If no normal edible exists, try eating dirt/sand/coal
            RationMonitor.Instance rationSmi = gameObject.GetSMI<RationMonitor.Instance>();
            if (rationSmi != null && rationSmi.GetEdible() == null)
            {
                TryTriggerPicaEat(bypassChance: true);
            }
        }

        private Pickupable FindReachablePicaSource()
        {
            Navigator nav = GetComponent<Navigator>();
            int myWorldId = gameObject.GetMyWorldId();
            if (nav == null || myWorldId == ClusterManager.INVALID_WORLD_IDX || Game.Instance == null || Game.Instance.fetchManager == null)
            {
                return null;
            }

            Pickupable best = null;
            int bestCost = int.MaxValue;
            Storage myStorage = GetComponent<Storage>();

            Tag[] picaTags = SpecialTraits.GetPicaTags();
            for (int t = 0; t < picaTags.Length; t++)
            {
                Tag tag = picaTags[t];
                if (!Game.Instance.fetchManager.prefabIdToFetchables.TryGetValue(tag, out FetchManager.FetchablesByPrefabId bucket) || bucket == null)
                {
                    continue;
                }

                List<FetchManager.Fetchable> dataList = bucket.fetchables.GetDataList();
                int checkedCount = 0;
                for (int i = 0; i < dataList.Count && checkedCount < 24; i++)
                {
                    Pickupable p = dataList[i].pickupable;
                    if (p == null || p.GetMyWorldId() != myWorldId || p.UnreservedFetchAmount < 1f)
                    {
                        continue;
                    }
                    if (p.KPrefabID == null || p.KPrefabID.HasTag(GameTags.MarkedForMove))
                    {
                        continue;
                    }
                    if (myStorage != null && p.storage == myStorage)
                    {
                        continue;
                    }
                    if (!p.CouldBePickedUpByMinion(kpid.InstanceID))
                    {
                        continue;
                    }

                    checkedCount++;
                    int cost = p.GetNavigationCost(nav, p.cachedCell);
                    if (cost != -1 && cost < bestCost)
                    {
                        bestCost = cost;
                        best = p;
                    }
                }
            }

            return best;
        }
    }

    /// <summary>
    /// Custom chore for Pica (异食癖): walks to dirt/sand/coal, plays floor-eating animation,
    /// consumes up to targetKg, and restores 200 kcal per 10 kg.
    /// </summary>
    public sealed class PicaEatChore : Chore<PicaEatChore.StatesInstance>
    {
        public sealed class StatesInstance : GameStateMachine<States, StatesInstance, PicaEatChore, object>.GameInstance
        {
            public readonly Pickupable source;
            public readonly float requestedKg;
            public float consumedKg;
            public float eatDuration;
            public float elapsed;
            public SimHashes elementHash;
            public string elementName;

            public StatesInstance(PicaEatChore master, Pickupable source, float requestedKg)
                : base(master)
            {
                this.source = source;
                this.requestedKg = requestedKg;
                eatDuration = Mathf.Clamp(requestedKg * 0.15f, 3f, 8f);
                if (source != null)
                {
                    PrimaryElement pe = source.GetComponent<PrimaryElement>();
                    if (pe != null)
                    {
                        elementHash = pe.ElementID;
                        elementName = pe.Element.name;
                    }
                }
                if (string.IsNullOrEmpty(elementName))
                {
                    elementName = "怪东西";
                }
                sm.eater.Set(master.gameObject, this);
                sm.targetObj.Set(source != null ? source.gameObject : null, this);
            }

            public void ConsumeAndReward(float dt)
            {
                if (source == null || eatDuration <= 0f)
                {
                    elapsed = eatDuration;
                    return;
                }

                float remaining = requestedKg - consumedKg;
                if (remaining <= 0.001f)
                {
                    elapsed = eatDuration;
                    return;
                }

                float stepKg = Mathf.Min(remaining, requestedKg * (dt / eatDuration));
                Pickupable taken = source.Take(stepKg);
                float actualKg = 0f;
                if (taken != null)
                {
                    PrimaryElement pe = taken.GetComponent<PrimaryElement>();
                    actualKg = pe != null ? pe.Mass : stepKg;
                    taken.gameObject.DeleteObject();
                }

                if (actualKg > 0f)
                {
                    consumedKg += actualKg;
                    float gainedCal = actualKg * SpecialTraits.PicaCaloriesPerKg;
                    AmountInstance calories = Db.Get().Amounts.Calories.Lookup(master.gameObject);
                    if (calories != null)
                    {
                        calories.ApplyDelta(gainedCal);
                    }
                }

                elapsed += dt;
            }
        }

        public sealed class States : GameStateMachine<States, StatesInstance, PicaEatChore>
        {
            public TargetParameter eater;
            public TargetParameter targetObj;
            public ApproachSubState<Pickupable> moveto;
            public State eat;

            public override void InitializeStates(out BaseState default_state)
            {
                default_state = moveto;
                Target(eater);

                moveto.InitializeStates(eater, targetObj, eat, null, null, NavigationTactics.ReduceTravelDistance)
                    .OnTargetLost(targetObj, null);

                eat
                    .ToggleAnims("anim_eat_floor_kanim")
                    .PlayAnim("working_loop", KAnim.PlayMode.Loop)
                    .ToggleStatusItem(Db.Get().DuplicantStatusItems.Eating)
                    .Enter((StatesInstance smi) =>
                    {
                        if (PopFXManager.Instance != null)
                        {
                            PopFXManager.Instance.SpawnFX(
                                PopFXManager.Instance.sprite_Plus,
                                "开啃" + smi.elementName + "！",
                                smi.master.transform,
                                Vector3.up * 2f);
                        }
                    })
                    .Update((StatesInstance smi, float dt) =>
                    {
                        smi.ConsumeAndReward(dt);
                        if (smi.elapsed >= smi.eatDuration || smi.source == null)
                        {
                            smi.GoTo((BaseState)null);
                        }
                    })
                    .Exit((StatesInstance smi) =>
                    {
                        if (smi.consumedKg > 0.05f && PopFXManager.Instance != null)
                        {
                            float kcal = smi.consumedKg * SpecialTraits.PicaCaloriesPerKg / 1000f;
                            PopFXManager.Instance.SpawnFX(
                                PopFXManager.Instance.sprite_Resource,
                                $"+{kcal:F0} 千卡 ({smi.consumedKg:F1}kg {smi.elementName})",
                                smi.master.transform,
                                Vector3.up * 2f);
                        }
                    });
            }
        }

        public PicaEatChore(IStateMachineTarget master, Pickupable source, float requestedKg)
            : base(
                Db.Get().ChoreTypes.Eat,
                master,
                master.GetComponent<ChoreProvider>(),
                false,
                (Action<Chore>)null,
                (Action<Chore>)null,
                (Action<Chore>)null,
                PriorityScreen.PriorityClass.personalNeeds,
                5,
                false,
                true,
                0,
                false,
                ReportManager.ReportType.PersonalTime)
        {
            smi = new StatesInstance(this, source, requestedKg);
            showAvailabilityInHoverText = false;
            AddPrecondition(ChorePreconditions.instance.IsNotRedAlert);
        }
    }

    // =========================================================================
    // Harmony Patches
    // =========================================================================

    [HarmonyPatch(typeof(Db), nameof(Db.Initialize))]
    public static class Db_Initialize_SpecialTraits_Patch
    {
        public static void Postfix(Db __instance)
        {
            SpecialTraits.RegisterTraitsAndEffects(__instance);
            SpecialTraits.EnsureDeferredPatches();
        }
    }

    [HarmonyPatch(typeof(MinionConfig), nameof(MinionConfig.CreatePrefab))]
    public static class MinionConfig_CreatePrefab_SpecialTraits_Patch
    {
        public static void Postfix(GameObject __result)
        {
            if (__result != null)
            {
                __result.AddOrGet<SpecialTraitBehaviour>();
            }
        }
    }

    // ---- Photosynthesis: Must have light to breathe; inhale CO2, exhale O2 ----
    [HarmonyPatch(typeof(GasBreatherFromWorldProvider), nameof(GasBreatherFromWorldProvider.GetBestBreathableCellAroundSpecificCell),
        new[] { typeof(int), typeof(CellOffset[]), typeof(OxygenBreather), typeof(float) },
        new[] { ArgumentType.Normal, ArgumentType.Normal, ArgumentType.Normal, ArgumentType.Out })]
    public static class GasBreather_GetBestBreathableCell_Photosynthesis_Patch
    {
        public static bool Prefix(
            int theSpecificCell,
            CellOffset[] breathRange,
            OxygenBreather breather,
            out float totalBreathableMassAroundCell,
            ref GasBreatherFromWorldProvider.BreathableCellData __result)
        {
            totalBreathableMassAroundCell = 0f;
            if (breather == null || !SpecialTraits.HasSpecialTrait(breather.gameObject, SpecialTraits.PhotosynthesisId))
            {
                return true;
            }

            if (!SpecialTraits.HasLightAtCell(theSpecificCell))
            {
                __result = new GasBreatherFromWorldProvider.BreathableCellData
                {
                    Cell = theSpecificCell,
                    ElementID = SimHashes.Vacuum,
                    Mass = 0f,
                    IsBreathable = false
                };
                return false;
            }

            CellOffset[] offsets = breathRange ?? GasBreatherFromWorldProvider.DEFAULT_BREATHABLE_OFFSETS;
            float bestMass = 0f;
            int bestCell = theSpecificCell;
            SimHashes bestElement = SimHashes.Vacuum;

            for (int i = 0; i < offsets.Length; i++)
            {
                int cell = Grid.OffsetCell(theSpecificCell, offsets[i]);
                if (!Grid.IsValidCell(cell))
                {
                    continue;
                }
                Element elem = Grid.Element[cell];
                if (elem != null && elem.id == SimHashes.CarbonDioxide)
                {
                    float mass = Grid.Mass[cell];
                    totalBreathableMassAroundCell += mass;
                    if (mass > bestMass && mass > breather.noOxygenThreshold)
                    {
                        bestMass = mass;
                        bestCell = cell;
                        bestElement = SimHashes.CarbonDioxide;
                    }
                }
            }

            __result = new GasBreatherFromWorldProvider.BreathableCellData
            {
                Cell = bestCell,
                ElementID = bestElement,
                Mass = bestMass,
                IsBreathable = bestElement == SimHashes.CarbonDioxide
            };
            return false;
        }
    }

    [HarmonyPatch(typeof(OxygenBreather), nameof(OxygenBreather.Sim200ms))]
    public static class OxygenBreather_Sim200ms_Photosynthesis_Patch
    {
        private static readonly AccessTools.FieldRef<OxygenBreather, bool> HasAirRef =
            AccessTools.FieldRefAccess<OxygenBreather, bool>("hasAir");
        private static readonly AccessTools.FieldRef<OxygenBreather, Timer> HasAirTimerRef =
            AccessTools.FieldRefAccess<OxygenBreather, Timer>("hasAirTimer");
        private static readonly AccessTools.FieldRef<OxygenBreather, Facing> FacingRef =
            AccessTools.FieldRefAccess<OxygenBreather, Facing>("facing");
        private static readonly AccessTools.FieldRef<OxygenBreather, HandleVector<int>.Handle> O2AccumRef =
            AccessTools.FieldRefAccess<OxygenBreather, HandleVector<int>.Handle>("o2Accumulator");
        private static readonly AccessTools.FieldRef<OxygenBreather, HandleVector<int>.Handle> CO2AccumRef =
            AccessTools.FieldRefAccess<OxygenBreather, HandleVector<int>.Handle>("co2Accumulator");

        public static bool Prefix(OxygenBreather __instance, float dt)
        {
            if (__instance == null || !SpecialTraits.HasSpecialTrait(__instance.gameObject, SpecialTraits.PhotosynthesisId))
            {
                return true;
            }

            if (__instance.prefabID == null || __instance.prefabID.HasTag(GameTags.Dead) || __instance.prefabID.HasTag(GameTags.SuffocatingIncapacitated))
            {
                return false;
            }

            // Must have light to breathe (even in an atmosuit!)
            bool hasLight = SpecialTraits.HasLightAtMinion(__instance.gameObject);
            if (!hasLight)
            {
                UpdateHasAir(__instance, false);
                return false;
            }

            // If wearing a suit tank with oxygen, let vanilla consume suit gas while lit
            OxygenBreather.IGasProvider provider = __instance.GetCurrentGasProvider();
            if (provider != null && !(provider is GasBreatherFromWorldProvider))
            {
                return true;
            }

            Navigator nav = __instance.GetComponent<Navigator>();
            if (nav != null && nav.CurrentNavType == NavType.Tube)
            {
                UpdateHasAir(__instance, true);
                return false;
            }

            float massToConsume = __instance.ConsumptionRate * dt;
            float dummy;
            GasBreatherFromWorldProvider.BreathableCellData data =
                GasBreatherFromWorldProvider.GetBestBreathableCellAroundSpecificCell(
                    Grid.PosToCell(__instance),
                    GasBreatherFromWorldProvider.DEFAULT_BREATHABLE_OFFSETS,
                    __instance,
                    out dummy);

            bool breathed = false;
            if (data.IsBreathable && data.ElementID == SimHashes.CarbonDioxide)
            {
                breathed = true;
                SimMessages.ConsumeMass(data.Cell, SimHashes.CarbonDioxide, massToConsume, 3, -1);

                SpecialTraitBehaviour beh = __instance.GetComponent<SpecialTraitBehaviour>();
                if (beh != null)
                {
                    // Exhale equal mass of oxygen
                    beh.accumulatedO2 += massToConsume;
                    float emitThreshold = Mathf.Max(0.1f, __instance.minCO2ToEmit);
                    if (beh.accumulatedO2 >= emitThreshold)
                    {
                        float emitMass = beh.accumulatedO2;
                        beh.accumulatedO2 = 0f;

                        AmountInstance temp = Db.Get().Amounts.Temperature.Lookup(__instance);
                        float emitTemp = temp != null ? temp.value : 293.15f;

                        Vector3 pos = __instance.transform.GetPosition();
                        Facing facing = FacingRef != null ? FacingRef(__instance) : null;
                        bool flip = facing != null && facing.GetFacing();
                        pos.x += flip ? -__instance.mouthOffset.x : __instance.mouthOffset.x;
                        pos.y += __instance.mouthOffset.y;
                        int emitCell = Grid.PosToCell(pos);
                        if (!Grid.IsValidCell(emitCell) || Grid.Solid[emitCell])
                        {
                            emitCell = Grid.PosToCell(__instance);
                        }

                        if (Grid.IsValidCell(emitCell))
                        {
                            SimMessages.AddRemoveSubstance(
                                emitCell,
                                SimHashes.Oxygen,
                                CellEventLogger.Instance.OxygenModifierSimUpdate,
                                emitMass,
                                emitTemp,
                                byte.MaxValue,
                                0);
                            ReportManager.Instance?.ReportValueWithPrefabInstanceContext(
                                ReportManager.ReportType.OxygenCreated,
                                emitMass,
                                __instance.prefabID,
                                __instance.GetProperName());
                        }
                    }
                }
            }

            UpdateHasAir(__instance, breathed);
            return false;
        }

        private static void UpdateHasAir(OxygenBreather breather, bool flag)
        {
            if (HasAirRef == null || HasAirTimerRef == null)
            {
                return;
            }

            ref bool hasAir = ref HasAirRef(breather);
            Timer timer = HasAirTimerRef(breather);
            if (flag != hasAir)
            {
                timer.Start();
                if (timer.TryStop(2f))
                {
                    hasAir = flag;
                    breather.Trigger(-933153513, BoxedBools.Box(hasAir));
                }
            }
            else
            {
                timer.Stop();
            }
        }
    }

    // ---- Vegetarian: Refuse all meat foods in edible fetch ----
    [HarmonyPatch(typeof(FetchManager), nameof(FetchManager.FindEdibleFetchTarget),
        new[] { typeof(Storage), typeof(HashSet<Tag>), typeof(Tag[]) })]
    public static class FetchManager_FindEdibleFetchTarget_Vegetarian_Patch
    {
        public static void Prefix(Storage destination, ref HashSet<Tag> exclude_tags)
        {
            if (destination == null || !SpecialTraits.HasSpecialTrait(destination.gameObject, SpecialTraits.VegetarianId))
            {
                return;
            }

            HashSet<Tag> merged = exclude_tags != null ? new HashSet<Tag>(exclude_tags) : new HashSet<Tag>();
            foreach (Tag tag in SpecialTraits.GetMeatFoodTags())
            {
                merged.Add(tag);
            }
            exclude_tags = merged;
        }
    }

    // ---- Carnivore downgrade, Vegetarian/Carnivore morale, SpiceLover buff ----
    // Deferred until after Db.Initialize so patching does not trigger FoodRehydratorConfig..cctor() early
    public static class Edible_AddOnConsumeEffects_SpecialTraits_Patch
    {
        [ThreadStatic]
        internal static bool CarnivoreDowngradeActive;

        public static void Prefix(Edible __instance, WorkerBase worker)
        {
            CarnivoreDowngradeActive = false;
            if (__instance == null || worker == null)
            {
                return;
            }

            if (SpecialTraits.HasSpecialTrait(worker.gameObject, SpecialTraits.CarnivoreId)
                && !SpecialTraits.IsMeatFood(__instance.FoodID))
            {
                CarnivoreDowngradeActive = true;
            }
        }

        public static void Postfix(Edible __instance, WorkerBase worker)
        {
            if (__instance == null || worker == null)
            {
                return;
            }

            Effects effects = worker.GetComponent<Effects>();
            if (effects == null)
            {
                return;
            }

            bool isMeat = SpecialTraits.IsMeatFood(__instance.FoodID);
            if (SpecialTraits.HasSpecialTrait(worker.gameObject, SpecialTraits.VegetarianId) && !isMeat)
            {
                effects.Add(SpecialTraits.EffectVegetarianMoraleId, should_save: true);
            }
            else if (SpecialTraits.HasSpecialTrait(worker.gameObject, SpecialTraits.CarnivoreId) && isMeat)
            {
                effects.Add(SpecialTraits.EffectCarnivoreMoraleId, should_save: true);
            }

            if (SpecialTraits.HasSpecialTrait(worker.gameObject, SpecialTraits.SpiceLoverId)
                && SpecialTraits.IsSpicyFood(__instance.FoodID))
            {
                effects.Add(SpecialTraits.EffectSpiceLoverId, should_save: true);
            }
        }

        public static Exception Finalizer(Exception __exception)
        {
            CarnivoreDowngradeActive = false;
            return __exception;
        }
    }

    [HarmonyPatch(typeof(Edible), nameof(Edible.GetEffectForFoodQuality))]
    public static class Edible_GetEffectForFoodQuality_Carnivore_Patch
    {
        public static void Prefix(ref int qualityLevel)
        {
            if (Edible_AddOnConsumeEffects_SpecialTraits_Patch.CarnivoreDowngradeActive)
            {
                qualityLevel -= 1;
            }
        }
    }

    // ---- Food Waster & Pica on EatChore.Begin ----
    [HarmonyPatch(typeof(EatChore), nameof(EatChore.Begin))]
    public static class EatChore_Begin_SpecialTraits_Patch
    {
        public static bool Prefix(EatChore __instance, Chore.Precondition.Context context)
        {
            GameObject consumerGo = context.consumerState.gameObject;
            if (consumerGo == null)
            {
                return true;
            }

            SpecialTraitBehaviour beh = consumerGo.GetComponent<SpecialTraitBehaviour>();
            if (beh != null && beh.TryTriggerPicaEat())
            {
                // Cancel this normal eat chore cleanly; PicaEatChore is now active
                return false;
            }

            return true;
        }

        public static void Postfix(EatChore __instance, Chore.Precondition.Context context)
        {
            GameObject consumerGo = context.consumerState.gameObject;
            if (consumerGo == null || __instance == null || __instance.smi == null)
            {
                return;
            }

            if (!SpecialTraits.HasSpecialTrait(consumerGo, SpecialTraits.FoodWasterId))
            {
                return;
            }

            float requested = __instance.smi.sm.requestedfoodunits.Get(__instance.smi);
            if (requested > 0f)
            {
                __instance.smi.sm.requestedfoodunits.Set(requested * 2f, __instance.smi);
                SpecialTraitBehaviour beh = consumerGo.GetComponent<SpecialTraitBehaviour>();
                if (beh != null)
                {
                    beh.lastDoubledEatChore = __instance;
                }
            }
        }
    }

    // Drop half of the doubled food right where the FoodWaster sits down to eat
    [HarmonyPatch(typeof(Edible), "OnStartWork")]
    public static class Edible_OnStartWork_FoodWaster_Patch
    {
        public static void Prefix(Edible __instance, WorkerBase worker)
        {
            if (__instance == null || worker == null)
            {
                return;
            }

            if (!SpecialTraits.HasSpecialTrait(worker.gameObject, SpecialTraits.FoodWasterId))
            {
                return;
            }

            SpecialTraitBehaviour beh = worker.GetComponent<SpecialTraitBehaviour>();
            ChoreDriver driver = worker.GetComponent<ChoreDriver>();
            EatChore currentEat = driver != null ? driver.GetCurrentChore() as EatChore : null;
            if (beh == null || currentEat == null || beh.lastDoubledEatChore != currentEat)
            {
                return;
            }

            beh.lastDoubledEatChore = null;

            Pickupable pickupable = __instance.GetComponent<Pickupable>();
            if (pickupable == null || __instance.Units <= 0.02f)
            {
                return;
            }

            float dropUnits = __instance.Units * 0.5f;
            float dropAmount = dropUnits * __instance.MassPerUnit;
            if (dropAmount <= 0.001f)
            {
                return;
            }

            Pickupable dropped = pickupable.Take(dropAmount);
            if (dropped != null)
            {
                Vector3 dropPos = Grid.CellToPosCBC(Grid.PosToCell(worker), Grid.SceneLayer.Ore);
                dropped.transform.SetPosition(dropPos);
                dropped.gameObject.SetActive(true);
            }
        }
    }

    // ---- Toilet hooks: PaidPoop (3x time, stress relief, buff) & ChernobylGlow (liquid -> NuclearWaste) ----
    [HarmonyPatch(typeof(ToiletWorkableUse), "OnStartWork")]
    public static class ToiletWorkableUse_OnStartWork_SpecialTraits_Patch
    {
        public static void Postfix(WorkerBase worker)
        {
            if (worker != null && worker.TryGetComponent(out SpecialTraitBehaviour beh) && beh != null)
            {
                beh.BeginPaidPoopSession();
            }
        }
    }

    [HarmonyPatch(typeof(ToiletWorkableUse), "OnStopWork")]
    public static class ToiletWorkableUse_OnStopWork_SpecialTraits_Patch
    {
        public static void Postfix(WorkerBase worker)
        {
            if (worker != null && worker.TryGetComponent(out SpecialTraitBehaviour beh) && beh != null)
            {
                beh.EndPaidPoopSession(completed: false);
            }
        }
    }

    [HarmonyPatch(typeof(ToiletWorkableUse), "OnAbortWork")]
    public static class ToiletWorkableUse_OnAbortWork_SpecialTraits_Patch
    {
        public static void Postfix(WorkerBase worker)
        {
            if (worker != null && worker.TryGetComponent(out SpecialTraitBehaviour beh) && beh != null)
            {
                beh.EndPaidPoopSession(completed: false);
            }
        }
    }

    [HarmonyPatch(typeof(ToiletWorkableUse), "OnCompleteWork")]
    public static class ToiletWorkableUse_OnCompleteWork_SpecialTraits_Patch
    {
        public static void Postfix(ToiletWorkableUse __instance, WorkerBase worker)
        {
            if (worker == null)
            {
                return;
            }

            if (worker.TryGetComponent(out SpecialTraitBehaviour beh) && beh != null)
            {
                beh.EndPaidPoopSession(completed: true);
            }

            if (__instance != null
                && __instance.lastElementRemovedFromDupe == SimHashes.DirtyWater
                && SpecialTraits.HasSpecialTrait(worker.gameObject, SpecialTraits.ChernobylGlowId))
            {
                __instance.lastElementRemovedFromDupe = SimHashes.NuclearWaste;
            }
        }
    }

    // Treat stored liquid NuclearWaste as contaminated mass so FlushToilet waits until output clears
    // Deferred until after Db.Initialize
    public static class FlushToilet_HasContaminatedMass_Chernobyl_Patch
    {
        public static void Postfix(FlushToilet.SMInstance __instance, ref bool __result)
        {
            if (__result || __instance == null || __instance.master == null)
            {
                return;
            }

            Storage storage = __instance.GetComponent<Storage>();
            if (storage == null || storage.items == null)
            {
                return;
            }

            List<GameObject> items = storage.items;
            for (int i = 0; i < items.Count; i++)
            {
                GameObject item = items[i];
                if (item != null && item.TryGetComponent(out PrimaryElement pe) && pe != null)
                {
                    if (pe.ElementID == SimHashes.NuclearWaste && pe.Mass > 0f)
                    {
                        __result = true;
                        return;
                    }
                }
            }
        }
    }

    // ---- ChernobylGlow: Floor pee becomes liquid NuclearWaste ----
    [HarmonyPatch(typeof(PeeChore.StatesInstance), nameof(PeeChore.StatesInstance.SpawnDirtyWater))]
    public static class PeeChore_SpawnDirtyWater_Chernobyl_Patch
    {
        public static bool Prefix(PeeChore.StatesInstance __instance, float dt)
        {
            if (__instance == null || __instance.master == null || __instance.bladder == null)
            {
                return true;
            }

            GameObject workerGo = __instance.sm.worker.Get(__instance);
            if (workerGo == null || !SpecialTraits.HasSpecialTrait(workerGo, SpecialTraits.ChernobylGlowId))
            {
                return true;
            }

            float frac = dt * (0f - __instance.bladder.GetDelta()) / __instance.bladder.GetMax();
            if (frac > 0f)
            {
                int gameCell = Grid.PosToCell(workerGo);
                byte diseaseIdx = Db.Get().Diseases.GetIndex(DUPLICANTSTATS.STANDARD.Secretions.PEE_DISEASE);
                float mass = DUPLICANTSTATS.STANDARD.Secretions.PEE_PER_FLOOR_PEE * frac;
                int diseaseCount = Mathf.CeilToInt(DUPLICANTSTATS.STANDARD.Secretions.DISEASE_PER_PEE * frac);
                AmountInstance bodyTemp = Db.Get().Amounts.Temperature.Lookup(workerGo);
                float temp = bodyTemp != null ? bodyTemp.value : 310.15f;

                SuitEquipper suitEquipper = workerGo.GetComponent<SuitEquipper>();
                Equippable equippable = suitEquipper != null ? suitEquipper.IsWearingAirtightSuit() : null;
                if (equippable != null)
                {
                    equippable.GetComponent<Storage>().AddLiquid(SimHashes.NuclearWaste, mass, temp, diseaseIdx, diseaseCount);
                }
                else
                {
                    SimMessages.AddRemoveSubstance(gameCell, SimHashes.NuclearWaste, CellEventLogger.Instance.Vomit, mass, temp, diseaseIdx, diseaseCount);
                }
            }

            return false;
        }
    }

    // ---- Workable efficiency: PaidPoop (3x toilet time) & StageFright (+45% watched / -45% hidden) ----
    [HarmonyPatch(typeof(Workable), nameof(Workable.GetEfficiencyMultiplier))]
    public static class Workable_GetEfficiencyMultiplier_SpecialTraits_Patch
    {
        public static void Postfix(Workable __instance, WorkerBase worker, ref float __result)
        {
            if (__instance == null || worker == null)
            {
                return;
            }

            if (__instance is ToiletWorkableUse)
            {
                if (SpecialTraits.HasSpecialTrait(worker.gameObject, SpecialTraits.PaidPoopId))
                {
                    __result /= SpecialTraits.PaidPoopTimeMultiplier;
                }
                return;
            }

            // Exclude eating and sleeping from StageFright speed modifiers
            if (__instance is Edible || __instance is Sleepable)
            {
                return;
            }

            if (worker.TryGetComponent(out SpecialTraitBehaviour beh) && beh != null)
            {
                float mult = beh.GetStageFrightEfficiencyMultiplier();
                if (mult != 1f)
                {
                    __result = Mathf.Max(0.1f, __result * mult);
                }
            }
        }
    }
}
