using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Klei.CustomSettings;
using KSerialization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace OniUtils
{
    public enum PrintingPodBias
    {
        None = 0,
        Duplicant = 1,
        Critter = 2,
        MetalAndManufactured = 3,
        NonMetallicMineral = 4,
        Organic = 5
    }

    [SerializationConfig(KSerialization.MemberSerialization.OptIn)]
    public class PrintingPodBiasSaveComponent : KMonoBehaviour, ISaveLoadable
    {
        [Serialize]
        public int savedBias;

        [Serialize]
        public string savedDuplicantArchetype = string.Empty;

        public static PrintingPodBiasSaveComponent Instance { get; private set; }

        protected override void OnSpawn()
        {
            base.OnSpawn();
            Instance = this;
            PrintingPodBiasHelper.SyncFromSave();
        }

        protected override void OnCleanUp()
        {
            if (Instance == this)
            {
                Instance = null;
            }
            base.OnCleanUp();
        }
    }

    internal static class PrintingPodBiasHelper
    {
        public const int MaxRareCycle = 1000;
        public const float BaseRareChance = 0.10f;
        public const float MaxRareChance = 0.75f;
        private const int TotalBiasedSlots = 4;

        internal struct BiasOptionDef
        {
            public PrintingPodBias Bias;
            public string ShortLabel;
            public string FullName;
        }

        internal struct DuplicantArchetypeOptionDef
        {
            public string SkillGroupId;
            public string ShortLabel;
            public string FullName;
        }

        public static readonly DuplicantArchetypeOptionDef[] AllArchetypeOptions =
        {
            new DuplicantArchetypeOptionDef { SkillGroupId = "", ShortLabel = "不限", FullName = "不限职业" },
            new DuplicantArchetypeOptionDef { SkillGroupId = "Hauling", ShortLabel = "供应者", FullName = "供应者（供应）" },
            new DuplicantArchetypeOptionDef { SkillGroupId = "Building", ShortLabel = "建造者", FullName = "建造者（建造）" },
            new DuplicantArchetypeOptionDef { SkillGroupId = "Mining", ShortLabel = "挖掘者", FullName = "挖掘者（挖掘）" },
            new DuplicantArchetypeOptionDef { SkillGroupId = "Research", ShortLabel = "研究者", FullName = "研究者（研究）" },
            new DuplicantArchetypeOptionDef { SkillGroupId = "Technicals", ShortLabel = "操作员", FullName = "操作员（操作）" },
            new DuplicantArchetypeOptionDef { SkillGroupId = "Cooking", ShortLabel = "厨师", FullName = "厨师（烹饪）" },
            new DuplicantArchetypeOptionDef { SkillGroupId = "Farming", ShortLabel = "农夫", FullName = "农夫（耕种）" },
            new DuplicantArchetypeOptionDef { SkillGroupId = "Ranching", ShortLabel = "牧民", FullName = "牧民（养殖）" },
            new DuplicantArchetypeOptionDef { SkillGroupId = "Basekeeping", ShortLabel = "整理员", FullName = "整理员（整理）" },
            new DuplicantArchetypeOptionDef { SkillGroupId = "Suits", ShortLabel = "太空服", FullName = "太空服（运动）" },
            new DuplicantArchetypeOptionDef { SkillGroupId = "Art", ShortLabel = "艺术家", FullName = "艺术家（装饰）" },
            new DuplicantArchetypeOptionDef { SkillGroupId = "MedicalAid", ShortLabel = "医生", FullName = "医生（医疗）" },
            new DuplicantArchetypeOptionDef { SkillGroupId = "Rocketry", ShortLabel = "宇航员", FullName = "宇航员（火箭）" },
        };

        private struct ElementPackageDef
        {
            public SimHashes Element;
            public float QuantityKg;

            public ElementPackageDef(SimHashes element, float quantityKg)
            {
                Element = element;
                QuantityKg = quantityKg;
            }
        }

        private struct PrefabPackageDef
        {
            public string PrefabId;
            public float Quantity;

            public PrefabPackageDef(string prefabId, float quantity)
            {
                PrefabId = prefabId;
                Quantity = quantity;
            }
        }

        public static readonly BiasOptionDef[] BiasOptions =
        {
            new BiasOptionDef { Bias = PrintingPodBias.None, ShortLabel = "无倾向", FullName = "无倾向" },
            new BiasOptionDef { Bias = PrintingPodBias.Duplicant, ShortLabel = "复制人", FullName = "复制人" },
            new BiasOptionDef { Bias = PrintingPodBias.Critter, ShortLabel = "动物", FullName = "动物" },
            new BiasOptionDef { Bias = PrintingPodBias.MetalAndManufactured, ShortLabel = "金属与人造", FullName = "金属与人造材料" },
            new BiasOptionDef { Bias = PrintingPodBias.NonMetallicMineral, ShortLabel = "非金属矿物", FullName = "非金属矿物" },
            new BiasOptionDef { Bias = PrintingPodBias.Organic, ShortLabel = "有机物", FullName = "有机物" },
        };

        // Metals & Manufactured Materials
        private static readonly ElementPackageDef[] MetalCommonElements =
        {
            new ElementPackageDef(SimHashes.Cuprite, 2000f),
            new ElementPackageDef(SimHashes.GoldAmalgam, 2000f),
            new ElementPackageDef(SimHashes.IronOre, 2000f),
            new ElementPackageDef(SimHashes.AluminumOre, 1500f),
            new ElementPackageDef(SimHashes.Wolframite, 1000f),
            new ElementPackageDef(SimHashes.Cobaltite, 1500f),
            new ElementPackageDef(SimHashes.Cinnabar, 2000f),
            new ElementPackageDef(SimHashes.NickelOre, 2000f),
            new ElementPackageDef(SimHashes.Rust, 1500f),
            new ElementPackageDef(SimHashes.Lead, 1200f),
        };

        private static readonly ElementPackageDef[] MetalRareElements =
        {
            new ElementPackageDef(SimHashes.Steel, 400f),
            new ElementPackageDef(SimHashes.Polypropylene, 500f),
            new ElementPackageDef(SimHashes.Glass, 200f),
            new ElementPackageDef(SimHashes.Ceramic, 400f),
            new ElementPackageDef(SimHashes.Copper, 400f),
            new ElementPackageDef(SimHashes.Iron, 400f),
            new ElementPackageDef(SimHashes.Gold, 400f),
            new ElementPackageDef(SimHashes.Aluminum, 400f),
            new ElementPackageDef(SimHashes.Cobalt, 400f),
            new ElementPackageDef(SimHashes.Tungsten, 300f),
            new ElementPackageDef(SimHashes.TempConductorSolid, 100f),
            new ElementPackageDef(SimHashes.SuperInsulator, 100f),
            new ElementPackageDef(SimHashes.Niobium, 100f),
            new ElementPackageDef(SimHashes.Isoresin, 100f),
        };

        // Non-metallic Minerals
        private static readonly ElementPackageDef[] MineralCommonElements =
        {
            new ElementPackageDef(SimHashes.SandStone, 2000f),
            new ElementPackageDef(SimHashes.SedimentaryRock, 2000f),
            new ElementPackageDef(SimHashes.Granite, 2000f),
            new ElementPackageDef(SimHashes.IgneousRock, 2000f),
            new ElementPackageDef(SimHashes.MaficRock, 2000f),
            new ElementPackageDef(SimHashes.Sand, 3000f),
            new ElementPackageDef(SimHashes.Carbon, 3000f),
            new ElementPackageDef(SimHashes.Regolith, 3000f),
            new ElementPackageDef(SimHashes.Salt, 2000f),
            new ElementPackageDef(SimHashes.BleachStone, 500f),
            new ElementPackageDef(SimHashes.Sulfur, 1000f),
            new ElementPackageDef(SimHashes.Fossil, 1000f),
        };

        private static readonly ElementPackageDef[] MineralRareElements =
        {
            new ElementPackageDef(SimHashes.Obsidian, 1500f),
            new ElementPackageDef(SimHashes.Diamond, 200f),
            new ElementPackageDef(SimHashes.RefinedCarbon, 500f),
            new ElementPackageDef(SimHashes.Ceramic, 400f),
            new ElementPackageDef(SimHashes.Lime, 250f),
            new ElementPackageDef(SimHashes.Graphite, 200f),
            new ElementPackageDef(SimHashes.Fullerene, 100f),
        };

        // Organics
        private static readonly ElementPackageDef[] OrganicCommonElements =
        {
            new ElementPackageDef(SimHashes.Dirt, 1000f),
            new ElementPackageDef(SimHashes.Algae, 1000f),
            new ElementPackageDef(SimHashes.SlimeMold, 1000f),
            new ElementPackageDef(SimHashes.Fertilizer, 2000f),
            new ElementPackageDef(SimHashes.Phosphorite, 1000f),
            new ElementPackageDef(SimHashes.OxyRock, 200f),
            new ElementPackageDef(SimHashes.WoodLog, 400f),
            new ElementPackageDef(SimHashes.Peat, 2000f),
        };

        private static readonly ElementPackageDef[] OrganicRareElements =
        {
            new ElementPackageDef(SimHashes.WoodLog, 800f),
            new ElementPackageDef(SimHashes.Ethanol, 200f),
            new ElementPackageDef(SimHashes.CrudeOil, 400f),
            new ElementPackageDef(SimHashes.Petroleum, 400f),
            new ElementPackageDef(SimHashes.SuperCoolant, 100f),
            new ElementPackageDef(SimHashes.Lime, 200f),
            new ElementPackageDef(SimHashes.Amber, 400f),
            new ElementPackageDef(SimHashes.Isoresin, 100f),
        };

        private static readonly PrefabPackageDef[] OrganicCommonPrefabs =
        {
            new PrefabPackageDef("BasicForagePlant", 6f),
            new PrefabPackageDef("MushroomSeed", 1f),
            new PrefabPackageDef("PrickleFlowerSeed", 2f),
            new PrefabPackageDef("BasicSingleHarvestPlantSeed", 1f),
            new PrefabPackageDef("PrickleGrassSeed", 3f),
        };

        private static readonly PrefabPackageDef[] OrganicRarePrefabs =
        {
            new PrefabPackageDef(BasicFabricConfig.ID, 4f),
            new PrefabPackageDef(BasicFabricMaterialPlantConfig.SEED_ID, 3f),
            new PrefabPackageDef("ColdBreatherSeed", 1f),
            new PrefabPackageDef("SpiceVineSeed", 1f),
            new PrefabPackageDef("SwampLilySeed", 1f),
            new PrefabPackageDef("ForestTreeSeed", 1f),
            new PrefabPackageDef("SpaceTreeSeed", 1f),
            new PrefabPackageDef("SpicyTofu", 3f),
            new PrefabPackageDef("CookedMeat", 3f),
        };

        // Critter rarity classification (anything else discovered in Immigration carePackages is treated as common)
        private static readonly HashSet<string> RareCritterIds = new HashSet<string>(StringComparer.Ordinal)
        {
            "DreckoBaby", "DreckoEgg",
            "Pacu", "PacuEgg",
            "MoleBaby", "MoleEgg",
            "OilfloaterBaby", "OilfloaterEgg",
            "DivergentBeetleBaby", "DivergentBeetleEgg",
            "StaterpillarBaby", "StaterpillarEgg",
            "WoodDeerBaby", "WoodDeerEgg",
            "SealBaby", "SealEgg",
            "IceBellyEgg", "IceBellyBaby",
            "ChameleonEgg", "ChameleonBaby",
            "MosquitoEgg", "MosquitoBaby",
            "PrehistoricPacuEgg", "PrehistoricPacu",
            "RaptorEgg", "RaptorBaby",
            "ParrotFish", "PufferFish",
            "SeaTurtleBaby", "Snail",
            "SquidEgg", "SeaHorseEgg",
        };

        private static readonly FieldInfo CarePackagesField =
            AccessTools.Field(typeof(Immigration), "carePackages");

        private static readonly FieldInfo ContainersField =
            AccessTools.Field(typeof(CharacterSelectionController), "containers");

        private static readonly FieldInfo ContainerPrefabField =
            AccessTools.Field(typeof(CharacterSelectionController), "containerPrefab");

        private static readonly FieldInfo CarePackagePrefabField =
            AccessTools.Field(typeof(CharacterSelectionController), "carePackageContainerPrefab");

        private static readonly FieldInfo ContainerParentField =
            AccessTools.Field(typeof(CharacterSelectionController), "containerParent");

        private static readonly FieldInfo NumDupesField =
            AccessTools.Field(typeof(CharacterSelectionController), "numberOfDuplicantOptions");

        private static readonly FieldInfo NumCarePackagesField =
            AccessTools.Field(typeof(CharacterSelectionController), "numberOfCarePackageOptions");

        private static readonly FieldInfo SelectedDeliverablesField =
            AccessTools.Field(typeof(CharacterSelectionController), "selectedDeliverables");

        private static readonly MethodInfo DisableProceedButtonMethod =
            AccessTools.Method(typeof(CharacterSelectionController), "DisableProceedButton");

        private static PrintingPodBias currentBias = PrintingPodBias.None;
        private static string currentDuplicantArchetype = string.Empty;

        public static PrintingPodBias CurrentBias => currentBias;
        public static string CurrentDuplicantArchetype => currentDuplicantArchetype;

        public static void Reset()
        {
            currentBias = PrintingPodBias.None;
            currentDuplicantArchetype = string.Empty;
            PrintingPodBiasSideScreenUI.Destroy();
            ImmigrantScreenBiasBadgeUI.Destroy();
        }

        public static bool IsArchetypeValidForCurrentGame(string skillGroupId)
        {
            if (string.IsNullOrEmpty(skillGroupId))
            {
                return false;
            }

            Database.SkillGroup sg = Db.Get()?.SkillGroups?.TryGet(skillGroupId);
            if (sg == null || !sg.allowAsAptitude)
            {
                return false;
            }

            return TUNING.DUPLICANTSTATS.ARCHETYPE_BIONIC_TRAIT_COMPATIBILITY != null
                && TUNING.DUPLICANTSTATS.ARCHETYPE_BIONIC_TRAIT_COMPATIBILITY.ContainsKey(skillGroupId);
        }

        public static List<DuplicantArchetypeOptionDef> GetAvailableArchetypeOptions()
        {
            List<DuplicantArchetypeOptionDef> result = new List<DuplicantArchetypeOptionDef>(AllArchetypeOptions.Length);
            for (int i = 0; i < AllArchetypeOptions.Length; i++)
            {
                DuplicantArchetypeOptionDef opt = AllArchetypeOptions[i];
                if (string.IsNullOrEmpty(opt.SkillGroupId) || IsArchetypeValidForCurrentGame(opt.SkillGroupId))
                {
                    result.Add(opt);
                }
            }
            return result;
        }

        public static string GetArchetypeShortLabel(string skillGroupId)
        {
            if (string.IsNullOrEmpty(skillGroupId))
            {
                return "不限";
            }

            for (int i = 0; i < AllArchetypeOptions.Length; i++)
            {
                if (string.Equals(AllArchetypeOptions[i].SkillGroupId, skillGroupId, StringComparison.Ordinal))
                {
                    return AllArchetypeOptions[i].ShortLabel;
                }
            }

            Database.SkillGroup sg = Db.Get()?.SkillGroups?.TryGet(skillGroupId);
            return sg != null ? sg.Name : skillGroupId;
        }

        public static string GetEffectiveDuplicantArchetypeId()
        {
            if (currentBias != PrintingPodBias.Duplicant || string.IsNullOrEmpty(currentDuplicantArchetype))
            {
                return null;
            }

            return IsArchetypeValidForCurrentGame(currentDuplicantArchetype) ? currentDuplicantArchetype : null;
        }

        public static void SyncFromSave()
        {
            if (PrintingPodBiasSaveComponent.Instance != null)
            {
                int val = PrintingPodBiasSaveComponent.Instance.savedBias;
                currentBias = Enum.IsDefined(typeof(PrintingPodBias), val)
                    ? (PrintingPodBias)val
                    : PrintingPodBias.None;

                string savedArch = PrintingPodBiasSaveComponent.Instance.savedDuplicantArchetype;
                currentDuplicantArchetype = (!string.IsNullOrEmpty(savedArch) && IsArchetypeValidForCurrentGame(savedArch))
                    ? savedArch
                    : string.Empty;
            }
            else
            {
                currentBias = PrintingPodBias.None;
                currentDuplicantArchetype = string.Empty;
            }

            PrintingPodBiasSideScreenUI.Refresh(force: true);
            ImmigrantScreenBiasBadgeUI.Refresh();
        }

        public static void SetBias(PrintingPodBias bias)
        {
            currentBias = bias;
            if (PrintingPodBiasSaveComponent.Instance != null)
            {
                PrintingPodBiasSaveComponent.Instance.savedBias = (int)bias;
            }

            PrintingPodBiasSideScreenUI.Refresh();
            ImmigrantScreenBiasBadgeUI.Refresh();
        }

        public static void SetDuplicantArchetype(string skillGroupId)
        {
            string normalized = (!string.IsNullOrEmpty(skillGroupId) && IsArchetypeValidForCurrentGame(skillGroupId))
                ? skillGroupId
                : string.Empty;
            currentDuplicantArchetype = normalized;
            if (PrintingPodBiasSaveComponent.Instance != null)
            {
                PrintingPodBiasSaveComponent.Instance.savedDuplicantArchetype = normalized;
            }

            PrintingPodBiasSideScreenUI.Refresh();
            ImmigrantScreenBiasBadgeUI.Refresh();
        }

        public static string GetBiasFullName(PrintingPodBias bias)
        {
            for (int i = 0; i < BiasOptions.Length; i++)
            {
                if (BiasOptions[i].Bias == bias)
                {
                    return BiasOptions[i].FullName;
                }
            }
            return "无倾向";
        }

        public static int GetCurrentCycle()
        {
            return GameClock.Instance != null ? Mathf.Max(0, GameClock.Instance.GetCycle()) : 0;
        }

        public static float GetRareChance(int cycle)
        {
            float t = Mathf.Clamp01(cycle / (float)MaxRareCycle);
            return Mathf.Lerp(BaseRareChance, MaxRareChance, t);
        }

        public static bool IsStrictlyDiscovered(string id)
        {
            if (string.IsNullOrEmpty(id) || DiscoveredResources.Instance == null)
            {
                return false;
            }

            Tag tag = id.ToTag();
            if (DiscoveredResources.Instance.IsDiscovered(tag))
            {
                return true;
            }

            // For critter baby care packages (e.g. "HatchBaby", "Pacu"), also accept the corresponding egg discovery.
            if (id.EndsWith("Baby", StringComparison.Ordinal))
            {
                string eggId = id.Substring(0, id.Length - 4) + "Egg";
                if (DiscoveredResources.Instance.IsDiscovered(eggId.ToTag()))
                {
                    return true;
                }
            }
            else if (string.Equals(id, "Pacu", StringComparison.Ordinal))
            {
                if (DiscoveredResources.Instance.IsDiscovered("PacuEgg".ToTag()))
                {
                    return true;
                }
            }
            else if (string.Equals(id, "PrehistoricPacu", StringComparison.Ordinal))
            {
                if (DiscoveredResources.Instance.IsDiscovered("PrehistoricPacuEgg".ToTag()))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsPackageValidAndDiscovered(CarePackageInfo info)
        {
            if (info == null || string.IsNullOrEmpty(info.id))
            {
                return false;
            }

            if (Assets.GetPrefab(info.id.ToTag()) == null)
            {
                return false;
            }

            return IsStrictlyDiscovered(info.id);
        }

        private static void AddElementPackages(List<CarePackageInfo> target, ElementPackageDef[] defs)
        {
            if (defs == null)
            {
                return;
            }

            for (int i = 0; i < defs.Length; i++)
            {
                Element elem = ElementLoader.FindElementByHash(defs[i].Element);
                if (elem == null || elem.tag == Tag.Invalid)
                {
                    continue;
                }

                string id = elem.tag.ToString();
                if (!IsStrictlyDiscovered(id))
                {
                    continue;
                }

                if (Assets.GetPrefab(elem.tag) == null)
                {
                    continue;
                }

                target.Add(new CarePackageInfo(id, defs[i].QuantityKg, null));
            }
        }

        private static void AddPrefabPackages(List<CarePackageInfo> target, PrefabPackageDef[] defs)
        {
            if (defs == null)
            {
                return;
            }

            for (int i = 0; i < defs.Length; i++)
            {
                string id = defs[i].PrefabId;
                if (string.IsNullOrEmpty(id) || !IsStrictlyDiscovered(id))
                {
                    continue;
                }

                if (Assets.GetPrefab(id.ToTag()) == null)
                {
                    continue;
                }

                target.Add(new CarePackageInfo(id, defs[i].Quantity, null));
            }
        }

        private static bool IsCritterPackage(CarePackageInfo info)
        {
            if (info == null || string.IsNullOrEmpty(info.id))
            {
                return false;
            }

            if (RareCritterIds.Contains(info.id))
            {
                return true;
            }

            GameObject prefab = Assets.GetPrefab(info.id.ToTag());
            if (prefab == null)
            {
                return false;
            }

            KPrefabID kpid = prefab.GetComponent<KPrefabID>();
            if (kpid != null && (kpid.HasTag(GameTags.Creature) || kpid.HasTag(GameTags.Egg)))
            {
                return true;
            }

            return info.id.EndsWith("Baby", StringComparison.Ordinal)
                || info.id.EndsWith("Egg", StringComparison.Ordinal);
        }

        private static void BuildCategoryPools(
            Immigration immigration,
            PrintingPodBias bias,
            List<CarePackageInfo> commonPool,
            List<CarePackageInfo> rarePool)
        {
            commonPool.Clear();
            rarePool.Clear();

            switch (bias)
            {
                case PrintingPodBias.MetalAndManufactured:
                    AddElementPackages(commonPool, MetalCommonElements);
                    AddElementPackages(rarePool, MetalRareElements);
                    break;

                case PrintingPodBias.NonMetallicMineral:
                    AddElementPackages(commonPool, MineralCommonElements);
                    AddElementPackages(rarePool, MineralRareElements);
                    break;

                case PrintingPodBias.Organic:
                    AddElementPackages(commonPool, OrganicCommonElements);
                    AddPrefabPackages(commonPool, OrganicCommonPrefabs);
                    AddElementPackages(rarePool, OrganicRareElements);
                    AddPrefabPackages(rarePool, OrganicRarePrefabs);
                    break;

                case PrintingPodBias.Critter:
                    if (CarePackagesField?.GetValue(immigration) is List<CarePackageInfo> allPackages)
                    {
                        for (int i = 0; i < allPackages.Count; i++)
                        {
                            CarePackageInfo pkg = allPackages[i];
                            if (!IsCritterPackage(pkg) || !IsPackageValidAndDiscovered(pkg))
                            {
                                continue;
                            }

                            if (RareCritterIds.Contains(pkg.id))
                            {
                                rarePool.Add(pkg);
                            }
                            else
                            {
                                commonPool.Add(pkg);
                            }
                        }
                    }
                    break;
            }
        }

        private static HashSet<string> CollectExistingPackageIds(CarePackageContainer excluding)
        {
            HashSet<string> used = new HashSet<string>(StringComparer.Ordinal);
            if (ImmigrantScreen.instance == null || ContainersField == null)
            {
                return used;
            }

            if (ContainersField.GetValue(ImmigrantScreen.instance) is List<ITelepadDeliverableContainer> list)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i] is CarePackageContainer cpc && cpc != null && cpc != excluding && cpc.Info != null && !string.IsNullOrEmpty(cpc.Info.id))
                    {
                        used.Add(cpc.Info.id);
                    }
                }
            }

            return used;
        }

        private static CarePackageInfo PickUniqueRandom(List<CarePackageInfo> pool, HashSet<string> usedIds)
        {
            if (pool == null || pool.Count == 0)
            {
                return null;
            }

            List<CarePackageInfo> candidates = new List<CarePackageInfo>(pool.Count);
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < pool.Count; i++)
            {
                CarePackageInfo pkg = pool[i];
                if (pkg == null || string.IsNullOrEmpty(pkg.id))
                {
                    continue;
                }

                if (usedIds.Contains(pkg.id) || !seen.Add(pkg.id))
                {
                    continue;
                }

                candidates.Add(pkg);
            }

            if (candidates.Count == 0)
            {
                return null;
            }

            return candidates[UnityEngine.Random.Range(0, candidates.Count)];
        }

        public static bool TryPickBiasedPackage(
            Immigration immigration,
            CarePackageContainer requestingContainer,
            out CarePackageInfo result,
            bool avoidDuplicatesWithScreen = true)
        {
            result = null;
            PrintingPodBias bias = currentBias;
            if (immigration == null || bias == PrintingPodBias.None || bias == PrintingPodBias.Duplicant)
            {
                return false;
            }

            HashSet<string> usedIds = avoidDuplicatesWithScreen
                ? CollectExistingPackageIds(requestingContainer)
                : new HashSet<string>(StringComparer.Ordinal);
            List<CarePackageInfo> commonPool = new List<CarePackageInfo>();
            List<CarePackageInfo> rarePool = new List<CarePackageInfo>();
            BuildCategoryPools(immigration, bias, commonPool, rarePool);

            float rareChance = GetRareChance(GetCurrentCycle());
            bool rollRare = UnityEngine.Random.value < rareChance;

            if (rollRare)
            {
                result = PickUniqueRandom(rarePool, usedIds) ?? PickUniqueRandom(commonPool, usedIds);
            }
            else
            {
                result = PickUniqueRandom(commonPool, usedIds) ?? PickUniqueRandom(rarePool, usedIds);
            }

            if (result != null)
            {
                return true;
            }

            // Fallback: any unique strictly-discovered care package from vanilla Immigration pool
            if (CarePackagesField?.GetValue(immigration) is List<CarePackageInfo> allPackages)
            {
                List<CarePackageInfo> fallbackPool = new List<CarePackageInfo>();
                for (int i = 0; i < allPackages.Count; i++)
                {
                    CarePackageInfo pkg = allPackages[i];
                    if (IsPackageValidAndDiscovered(pkg))
                    {
                        fallbackPool.Add(pkg);
                    }
                }

                result = PickUniqueRandom(fallbackPool, usedIds);
                if (result != null)
                {
                    return true;
                }
            }

            // Absolute last resort (extremely early game with < 4 discovered items total): let vanilla handle
            return false;
        }

        public static ITelepadDeliverable CreateRandomDeliverableForAutomation(out string displayName)
        {
            displayName = null;
            Immigration immigration = Immigration.Instance;
            if (immigration == null)
            {
                return null;
            }

            PrintingPodBias bias = currentBias;
            bool carePackagesEnabled = CustomGameSettings.Instance == null
                || CustomGameSettings.Instance.GetCurrentQualitySetting(CustomGameSettingConfigs.CarePackages).id == "Enabled";

            bool pickCarePackage;
            if (!carePackagesEnabled || bias == PrintingPodBias.Duplicant)
            {
                pickCarePackage = false;
            }
            else if (bias != PrintingPodBias.None)
            {
                pickCarePackage = true;
            }
            else
            {
                // Match vanilla CharacterSelectionController split: 4 slots with 1 (71%) or 2 (29%) care packages
                int numCarePackages = (UnityEngine.Random.Range(0, 101) <= 70) ? 1 : 2;
                pickCarePackage = UnityEngine.Random.Range(0, 4) < numCarePackages;
            }

            if (pickCarePackage)
            {
                CarePackageInfo pkg = null;
                if (bias != PrintingPodBias.None)
                {
                    TryPickBiasedPackage(immigration, null, out pkg, avoidDuplicatesWithScreen: false);
                }

                if (pkg == null)
                {
                    pkg = immigration.RandomCarePackage();
                }

                if (pkg != null)
                {
                    return WrapCarePackageDeliverable(pkg, out displayName);
                }
            }

            return CreateRandomMinionDeliverable(out displayName);
        }

        private static ITelepadDeliverable WrapCarePackageDeliverable(CarePackageInfo info, out string displayName)
        {
            string resolvedFacade = info.facadeID;
            if (string.Equals(info.facadeID, "SELECTRANDOM", StringComparison.Ordinal))
            {
                List<Database.EquippableFacadeResource> matching = Db.GetEquippableFacades().resources.FindAll(
                    match => match != null && match.DefID == info.id);
                resolvedFacade = matching.Count > 0 ? matching.GetRandom().Id : null;
            }

            GameObject prefab = Assets.GetPrefab(info.id.ToTag());
            if (prefab != null)
            {
                displayName = string.IsNullOrEmpty(resolvedFacade)
                    ? prefab.GetProperName()
                    : EquippableFacade.GetNameOverride(info.id, resolvedFacade);
            }
            else
            {
                Element elem = ElementLoader.FindElementByName(info.id);
                displayName = elem != null ? elem.name : info.id;
            }

            return new CarePackageContainer.CarePackageInstanceData
            {
                info = info,
                facadeID = resolvedFacade
            };
        }

        private static ITelepadDeliverable CreateRandomMinionDeliverable(out string displayName)
        {
            List<Tag> permittedModels = new List<Tag> { GameTags.Minions.Models.Standard };
            if (DlcManager.IsContentSubscribed(DlcManager.DLC3_ID))
            {
                permittedModels.Add(GameTags.Minions.Models.Bionic);
            }

            string biasedArchetype = GetEffectiveDuplicantArchetypeId();
            MinionStartingStats stats = null;
            for (int attempt = 0; attempt < 20; attempt++)
            {
                MinionStartingStats candidate = new MinionStartingStats(permittedModels, is_starter_minion: false, guaranteedAptitudeID: biasedArchetype);
                bool dlcOk = Game.Instance == null || Game.IsDlcActiveForCurrentSave(candidate.personality.requiredDlcId);
                if (candidate.IsValid && dlcOk)
                {
                    stats = candidate;
                    break;
                }
                if (stats == null)
                {
                    stats = candidate;
                }
            }

            displayName = stats != null ? stats.Name : null;
            return stats;
        }

        public static bool TryInitializeBiasedContainers(CharacterSelectionController controller)
        {
            if (controller == null || !(controller is ImmigrantScreen) || controller.IsStarterMinion)
            {
                return false;
            }

            PrintingPodBias bias = currentBias;
            if (bias == PrintingPodBias.None)
            {
                return false;
            }

            if (CustomGameSettings.Instance != null
                && CustomGameSettings.Instance.GetCurrentQualitySetting(CustomGameSettingConfigs.CarePackages).id != "Enabled"
                && bias != PrintingPodBias.Duplicant)
            {
                return false;
            }

            DisableProceedButtonMethod?.Invoke(controller, null);

            List<ITelepadDeliverableContainer> containers = ContainersField?.GetValue(controller) as List<ITelepadDeliverableContainer>;
            if (containers != null && containers.Count > 0)
            {
                return true;
            }

            controller.OnReplacedEvent = null;
            containers = new List<ITelepadDeliverableContainer>();
            ContainersField?.SetValue(controller, containers);

            int numDupes = bias == PrintingPodBias.Duplicant ? TotalBiasedSlots : 0;
            int numPackages = bias == PrintingPodBias.Duplicant ? 0 : TotalBiasedSlots;

            NumDupesField?.SetValue(controller, numDupes);
            NumCarePackagesField?.SetValue(controller, numPackages);

            CharacterContainer dupePrefab = ContainerPrefabField?.GetValue(controller) as CharacterContainer;
            CarePackageContainer pkgPrefab = CarePackagePrefabField?.GetValue(controller) as CarePackageContainer;
            GameObject parent = ContainerParentField?.GetValue(controller) as GameObject;

            if (parent == null || (numDupes > 0 && dupePrefab == null) || (numPackages > 0 && pkgPrefab == null))
            {
                return false;
            }

            for (int i = 0; i < numDupes; i++)
            {
                CharacterContainer cc = Util.KInstantiateUI<CharacterContainer>(dupePrefab.gameObject, parent);
                cc.SetController(controller);
                cc.SetReshufflingState(enable: false);
                containers.Add(cc);
            }

            for (int j = 0; j < numPackages; j++)
            {
                CarePackageContainer cpc = Util.KInstantiateUI<CarePackageContainer>(pkgPrefab.gameObject, parent);
                cpc.SetController(controller);
                containers.Add(cpc);
            }

            SelectedDeliverablesField?.SetValue(controller, new List<ITelepadDeliverable>());
            return true;
        }
    }

    internal static class PrintingPodBiasSideScreenUI
    {
        // Vanilla TelepadSideScreen palette (sampled from in-game UI; overridden dynamically from sibling headers when found)
        private static readonly Color DefaultHeaderBgColor = new Color(0.525f, 0.271f, 0.396f, 1f);     // #864565
        private static readonly Color DefaultHeaderTextColor = Color.white;
        private static readonly Color DefaultHeaderSubTextColor = new Color(1f, 0.94f, 0.97f, 0.92f);
        private static readonly Color SectionBgColor = Color.white;                                      // #FFFFFF
        private static readonly Color SectionDividerColor = new Color(0.84f, 0.84f, 0.86f, 1f);
        private static readonly Color BtnDefaultBg = new Color(0.95f, 0.95f, 0.96f, 1f);                 // #F2F2F5
        private static readonly Color BtnDefaultBorder = new Color(0.24f, 0.25f, 0.30f, 1f);             // #3D404D
        private static readonly Color BtnDefaultText = new Color(0.14f, 0.15f, 0.18f, 1f);               // #24262E
        private static readonly Color BtnActiveBorder = new Color(0.08f, 0.05f, 0.07f, 1f);              // #140D12
        private static readonly Color BtnActiveText = Color.white;

        private const float DefaultHeaderHeight = 26f;
        private const float BaseBodyHeight = 68f;
        private const float BodyPaddingV = 8f;
        private const float BodySpacing = 6f;
        private const float PrimaryGridHeight = 52f;
        private const float ArchetypeCellHeight = 22f;
        private const float ArchetypeGridSpacingY = 4f;
        private const float ArchetypeHeaderHeight = 16f;
        private const float ArchetypeSectionSpacing = 4f;

        private sealed class BiasBtnRef
        {
            public PrintingPodBias Bias;
            public Image Bg;
            public Image Border;
            public TextMeshProUGUI Label;
        }

        private sealed class ArchetypeBtnRef
        {
            public string SkillGroupId;
            public Image Bg;
            public Image Border;
            public TextMeshProUGUI Label;
        }

        private sealed class HeaderStyleInfo
        {
            public Color BgColor = DefaultHeaderBgColor;
            public Color TextColor = DefaultHeaderTextColor;
            public Sprite BgSprite;
            public Image.Type BgImageType = Image.Type.Simple;
            public TMP_FontAsset Font;
            public float FontSize = 13f;
            public FontStyles FontStyle = FontStyles.Normal;
            public float Height = DefaultHeaderHeight;
            public float LeftPadding = 8f;
        }

        private static GameObject panelRoot;
        private static LayoutElement rootLayoutElement;
        private static LayoutElement bodyLayoutElement;
        private static float headerHeightCached = DefaultHeaderHeight;
        private static float archetypeSectionHeightCached;
        private static TextMeshProUGUI subtitleText;
        private static GridLayoutGroup gridLayout;
        private static RectTransform gridRectTransform;
        private static GameObject archetypeSection;
        private static GridLayoutGroup archetypeGridLayout;
        private static RectTransform archetypeGridRectTransform;
        private static float lastGridWidth = -1f;
        private static Color activeBtnBgColor = DefaultHeaderBgColor;
        private static readonly List<BiasBtnRef> buttons = new List<BiasBtnRef>();
        private static readonly List<ArchetypeBtnRef> archetypeButtons = new List<ArchetypeBtnRef>();
        private static int lastDisplayedCycle = -1;
        private static PrintingPodBias lastDisplayedBias = PrintingPodBias.None;
        private static string lastDisplayedArchetype;

        public static void Attach(TelepadSideScreen sideScreen)
        {
            if (sideScreen == null)
            {
                return;
            }

            if (panelRoot != null && panelRoot.transform.IsChildOf(sideScreen.transform))
            {
                Refresh(force: true);
                return;
            }

            Destroy();

            TMP_FontAsset font = ResolveFont(sideScreen);
            HeaderStyleInfo headerStyle = SampleNativeHeaderStyle(sideScreen, font);
            activeBtnBgColor = headerStyle.BgColor;

            // Find the nearest VerticalLayoutGroup container hosting viewImmigrantsBtn so the panel stacks cleanly.
            Transform parent = sideScreen.transform;
            FieldInfo btnField = AccessTools.Field(typeof(TelepadSideScreen), "viewImmigrantsBtn");
            KButton viewBtn = btnField?.GetValue(sideScreen) as KButton;
            Transform insertAfter = null;
            if (viewBtn != null)
            {
                Transform cursor = viewBtn.transform.parent;
                Transform prev = viewBtn.transform;
                while (cursor != null)
                {
                    if (cursor.GetComponent<VerticalLayoutGroup>() != null)
                    {
                        parent = cursor;
                        insertAfter = prev;
                        break;
                    }
                    if (cursor == sideScreen.transform)
                    {
                        parent = cursor;
                        insertAfter = prev;
                        break;
                    }
                    prev = cursor;
                    cursor = cursor.parent;
                }
            }

            headerHeightCached = headerStyle.Height;
            float totalHeight = headerStyle.Height + BaseBodyHeight;
            GameObject rootGo = new GameObject("OniUtils_PrintingPodBias", typeof(RectTransform), typeof(LayoutElement), typeof(VerticalLayoutGroup));
            rootGo.transform.SetParent(parent, false);

            LayoutElement rootLe = rootGo.GetComponent<LayoutElement>();
            rootLe.minHeight = totalHeight;
            rootLe.preferredHeight = totalHeight;
            rootLe.flexibleWidth = 1f;
            rootLayoutElement = rootLe;

            VerticalLayoutGroup rootVlg = rootGo.GetComponent<VerticalLayoutGroup>();
            rootVlg.childControlWidth = true;
            rootVlg.childControlHeight = true;
            rootVlg.childForceExpandWidth = true;
            rootVlg.childForceExpandHeight = false;
            rootVlg.spacing = 0f;
            rootVlg.padding = new RectOffset(0, 0, 0, 0);

            // Place right after the viewImmigrantsBtn section so it sits between 打印物 and 背景故事解锁.
            if (insertAfter != null && insertAfter.parent == parent)
            {
                rootGo.transform.SetSiblingIndex(insertAfter.GetSiblingIndex() + 1);
            }

            // 1. Native-style plum section header bar (matches 固有使命 / 管理 / 打印物 / 背景故事解锁)
            GameObject headerGo = new GameObject("Header", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            headerGo.transform.SetParent(rootGo.transform, false);
            Image headerImg = headerGo.GetComponent<Image>();
            headerImg.color = headerStyle.BgColor;
            if (headerStyle.BgSprite != null)
            {
                headerImg.sprite = headerStyle.BgSprite;
                headerImg.type = headerStyle.BgImageType;
            }
            headerImg.raycastTarget = false;

            LayoutElement headerLe = headerGo.GetComponent<LayoutElement>();
            headerLe.minHeight = headerStyle.Height;
            headerLe.preferredHeight = headerStyle.Height;
            headerLe.flexibleWidth = 1f;

            TextMeshProUGUI title = CreateLabel(
                headerGo.transform,
                "Title",
                "打印倾向",
                headerStyle.FontSize,
                headerStyle.TextColor,
                TextAlignmentOptions.MidlineLeft,
                headerStyle.Font);
            title.fontStyle = headerStyle.FontStyle;
            RectTransform titleRt = title.rectTransform;
            titleRt.anchorMin = new Vector2(0f, 0f);
            titleRt.anchorMax = new Vector2(0.45f, 1f);
            titleRt.offsetMin = new Vector2(headerStyle.LeftPadding, 0f);
            titleRt.offsetMax = Vector2.zero;

            float subFontSize = Mathf.Clamp(headerStyle.FontSize - 1.5f, 10.5f, 12.5f);
            subtitleText = CreateLabel(
                headerGo.transform,
                "Subtitle",
                "原版随机",
                subFontSize,
                DefaultHeaderSubTextColor,
                TextAlignmentOptions.MidlineRight,
                headerStyle.Font);
            RectTransform subRt = subtitleText.rectTransform;
            subRt.anchorMin = new Vector2(0.35f, 0f);
            subRt.anchorMax = new Vector2(1f, 1f);
            subRt.offsetMin = Vector2.zero;
            subRt.offsetMax = new Vector2(-8f, 0f);

            // 2. Crisp white body area matching the rest of TelepadSideScreen
            GameObject bodyGo = new GameObject("Body", typeof(RectTransform), typeof(Image), typeof(LayoutElement), typeof(VerticalLayoutGroup));
            bodyGo.transform.SetParent(rootGo.transform, false);
            Image bodyImg = bodyGo.GetComponent<Image>();
            bodyImg.color = SectionBgColor;
            bodyImg.raycastTarget = false;

            LayoutElement bodyLe = bodyGo.GetComponent<LayoutElement>();
            bodyLe.minHeight = BaseBodyHeight;
            bodyLe.preferredHeight = BaseBodyHeight;
            bodyLe.flexibleWidth = 1f;
            bodyLayoutElement = bodyLe;

            VerticalLayoutGroup bodyVlg = bodyGo.GetComponent<VerticalLayoutGroup>();
            bodyVlg.padding = new RectOffset(8, 8, (int)BodyPaddingV, (int)BodyPaddingV);
            bodyVlg.spacing = BodySpacing;
            bodyVlg.childControlWidth = true;
            bodyVlg.childControlHeight = true;
            bodyVlg.childForceExpandWidth = true;
            bodyVlg.childForceExpandHeight = false;

            // Subtle bottom hairline divider separating this section cleanly from the next header bar
            GameObject dividerGo = new GameObject("Divider", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            dividerGo.transform.SetParent(bodyGo.transform, false);
            dividerGo.GetComponent<LayoutElement>().ignoreLayout = true;
            RectTransform divRt = dividerGo.GetComponent<RectTransform>();
            divRt.anchorMin = new Vector2(0f, 0f);
            divRt.anchorMax = new Vector2(1f, 0f);
            divRt.pivot = new Vector2(0.5f, 0f);
            divRt.anchoredPosition = Vector2.zero;
            divRt.sizeDelta = new Vector2(0f, 1f);
            Image divImg = dividerGo.GetComponent<Image>();
            divImg.color = SectionDividerColor;
            divImg.raycastTarget = false;

            // 2x3 Button grid
            GameObject gridGo = new GameObject("Grid", typeof(RectTransform), typeof(GridLayoutGroup), typeof(LayoutElement));
            gridGo.transform.SetParent(bodyGo.transform, false);
            RectTransform gridRt = gridGo.GetComponent<RectTransform>();
            LayoutElement gridLe = gridGo.GetComponent<LayoutElement>();
            gridLe.minHeight = PrimaryGridHeight;
            gridLe.preferredHeight = PrimaryGridHeight;
            gridLe.flexibleWidth = 1f;

            GridLayoutGroup grid = gridGo.GetComponent<GridLayoutGroup>();
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 3;
            grid.spacing = new Vector2(5f, 4f);
            grid.cellSize = new Vector2(76f, 24f);

            buttons.Clear();
            for (int i = 0; i < PrintingPodBiasHelper.BiasOptions.Length; i++)
            {
                var opt = PrintingPodBiasHelper.BiasOptions[i];
                PrintingPodBias captured = opt.Bias;
                CreateOptionButton(
                    gridGo.transform,
                    "Bias_" + opt.Bias,
                    opt.ShortLabel,
                    11.5f,
                    font,
                    () =>
                    {
                        PrintingPodBiasHelper.SetBias(captured);
                        KMonoBehaviour.PlaySound(GlobalAssets.GetSound("HUD_Click"));
                    },
                    out Image bgImg,
                    out Image borderImg,
                    out TextMeshProUGUI lbl);

                buttons.Add(new BiasBtnRef
                {
                    Bias = opt.Bias,
                    Bg = bgImg,
                    Border = borderImg,
                    Label = lbl
                });
            }

            // Collapsible Duplicant profession/archetype sub-section
            List<PrintingPodBiasHelper.DuplicantArchetypeOptionDef> archOptions = PrintingPodBiasHelper.GetAvailableArchetypeOptions();
            int archRows = Mathf.CeilToInt(archOptions.Count / 3f);
            float archGridHeight = archRows * ArchetypeCellHeight + Mathf.Max(0, archRows - 1) * ArchetypeGridSpacingY;
            archetypeSectionHeightCached = 1f + ArchetypeSectionSpacing + ArchetypeHeaderHeight + ArchetypeSectionSpacing + archGridHeight;

            GameObject archSectionGo = new GameObject("ArchetypeSection", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
            archSectionGo.transform.SetParent(bodyGo.transform, false);
            LayoutElement archSectionLe = archSectionGo.GetComponent<LayoutElement>();
            archSectionLe.minHeight = archetypeSectionHeightCached;
            archSectionLe.preferredHeight = archetypeSectionHeightCached;
            archSectionLe.flexibleWidth = 1f;

            VerticalLayoutGroup archVlg = archSectionGo.GetComponent<VerticalLayoutGroup>();
            archVlg.spacing = ArchetypeSectionSpacing;
            archVlg.childControlWidth = true;
            archVlg.childControlHeight = true;
            archVlg.childForceExpandWidth = true;
            archVlg.childForceExpandHeight = false;

            GameObject archDivGo = new GameObject("ArchetypeDivider", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            archDivGo.transform.SetParent(archSectionGo.transform, false);
            LayoutElement archDivLe = archDivGo.GetComponent<LayoutElement>();
            archDivLe.minHeight = 1f;
            archDivLe.preferredHeight = 1f;
            Image archDivImg = archDivGo.GetComponent<Image>();
            archDivImg.color = SectionDividerColor;
            archDivImg.raycastTarget = false;

            GameObject archHdrGo = new GameObject("ArchetypeHeader", typeof(RectTransform), typeof(LayoutElement));
            archHdrGo.transform.SetParent(archSectionGo.transform, false);
            LayoutElement archHdrLe = archHdrGo.GetComponent<LayoutElement>();
            archHdrLe.minHeight = ArchetypeHeaderHeight;
            archHdrLe.preferredHeight = ArchetypeHeaderHeight;

            TextMeshProUGUI archTitle = CreateLabel(archHdrGo.transform, "Title", "职业倾向", 11.5f, new Color(0.24f, 0.25f, 0.30f, 1f), TextAlignmentOptions.MidlineLeft, font);
            RectTransform archTitleRt = archTitle.rectTransform;
            archTitleRt.anchorMin = new Vector2(0f, 0f);
            archTitleRt.anchorMax = new Vector2(0.45f, 1f);
            archTitleRt.offsetMin = Vector2.zero;
            archTitleRt.offsetMax = Vector2.zero;

            TextMeshProUGUI archHint = CreateLabel(archHdrGo.transform, "Hint", "必带该职业兴趣", 10.5f, new Color(0.40f, 0.41f, 0.45f, 1f), TextAlignmentOptions.MidlineRight, font);
            RectTransform archHintRt = archHint.rectTransform;
            archHintRt.anchorMin = new Vector2(0.45f, 0f);
            archHintRt.anchorMax = new Vector2(1f, 1f);
            archHintRt.offsetMin = Vector2.zero;
            archHintRt.offsetMax = Vector2.zero;

            GameObject archGridGo = new GameObject("ArchetypeGrid", typeof(RectTransform), typeof(GridLayoutGroup), typeof(LayoutElement));
            archGridGo.transform.SetParent(archSectionGo.transform, false);
            RectTransform archGridRt = archGridGo.GetComponent<RectTransform>();
            LayoutElement archGridLe = archGridGo.GetComponent<LayoutElement>();
            archGridLe.minHeight = archGridHeight;
            archGridLe.preferredHeight = archGridHeight;
            archGridLe.flexibleWidth = 1f;

            GridLayoutGroup archGrid = archGridGo.GetComponent<GridLayoutGroup>();
            archGrid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            archGrid.constraintCount = 3;
            archGrid.spacing = new Vector2(5f, ArchetypeGridSpacingY);
            archGrid.cellSize = new Vector2(76f, ArchetypeCellHeight);

            archetypeButtons.Clear();
            for (int i = 0; i < archOptions.Count; i++)
            {
                var opt = archOptions[i];
                string capturedId = opt.SkillGroupId;
                CreateOptionButton(
                    archGridGo.transform,
                    "Arch_" + (string.IsNullOrEmpty(opt.SkillGroupId) ? "Any" : opt.SkillGroupId),
                    opt.ShortLabel,
                    11f,
                    font,
                    () =>
                    {
                        PrintingPodBiasHelper.SetDuplicantArchetype(capturedId);
                        KMonoBehaviour.PlaySound(GlobalAssets.GetSound("HUD_Click"));
                    },
                    out Image bgImg,
                    out Image borderImg,
                    out TextMeshProUGUI lbl);

                archetypeButtons.Add(new ArchetypeBtnRef
                {
                    SkillGroupId = opt.SkillGroupId,
                    Bg = bgImg,
                    Border = borderImg,
                    Label = lbl
                });
            }

            dividerGo.transform.SetAsLastSibling();

            // Resize cell width neatly based on actual parent width if available
            panelRoot = rootGo;
            gridLayout = grid;
            gridRectTransform = gridRt;
            archetypeSection = archSectionGo;
            archetypeGridLayout = archGrid;
            archetypeGridRectTransform = archGridRt;
            lastGridWidth = -1f;
            AdjustGridWidth();
            Refresh(force: true);
        }

        private static void CreateOptionButton(
            Transform parent,
            string name,
            string labelText,
            float fontSize,
            TMP_FontAsset font,
            System.Action onClick,
            out Image bgImg,
            out Image borderImg,
            out TextMeshProUGUI lbl)
        {
            GameObject btnBorderGo = new GameObject(name, typeof(RectTransform), typeof(Image));
            btnBorderGo.transform.SetParent(parent, false);
            borderImg = btnBorderGo.GetComponent<Image>();
            borderImg.color = BtnDefaultBorder;
            borderImg.raycastTarget = false;

            GameObject btnInnerGo = new GameObject("Inner", typeof(RectTransform), typeof(Image), typeof(Button));
            btnInnerGo.transform.SetParent(btnBorderGo.transform, false);
            RectTransform innerRt = btnInnerGo.GetComponent<RectTransform>();
            innerRt.anchorMin = Vector2.zero;
            innerRt.anchorMax = Vector2.one;
            innerRt.offsetMin = new Vector2(1f, 1f);
            innerRt.offsetMax = new Vector2(-1f, -1f);

            bgImg = btnInnerGo.GetComponent<Image>();
            bgImg.color = BtnDefaultBg;

            Button btn = btnInnerGo.GetComponent<Button>();
            btn.targetGraphic = bgImg;
            ColorBlock cb = btn.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(0.88f, 0.83f, 0.86f, 1f);
            cb.pressedColor = new Color(0.76f, 0.70f, 0.74f, 1f);
            cb.selectedColor = Color.white;
            btn.colors = cb;
            btn.onClick.AddListener(() => onClick?.Invoke());

            lbl = CreateLabel(btnInnerGo.transform, "Label", labelText, fontSize, BtnDefaultText, TextAlignmentOptions.Center, font);
            RectTransform lblRt = lbl.rectTransform;
            lblRt.anchorMin = Vector2.zero;
            lblRt.anchorMax = Vector2.one;
            lblRt.offsetMin = new Vector2(2f, 0f);
            lblRt.offsetMax = new Vector2(-2f, 0f);
        }

        private static HeaderStyleInfo SampleNativeHeaderStyle(TelepadSideScreen sideScreen, TMP_FontAsset fallbackFont)
        {
            HeaderStyleInfo info = new HeaderStyleInfo
            {
                Font = fallbackFont
            };

            if (sideScreen == null)
            {
                return info;
            }

            // Look for an existing plum section header bar (e.g. 固有使命 / 管理 / 打印物) in TelepadSideScreen
            Image[] images = sideScreen.GetComponentsInChildren<Image>(true);
            for (int i = 0; i < images.Length; i++)
            {
                Image img = images[i];
                if (img == null || (panelRoot != null && img.transform.IsChildOf(panelRoot.transform)))
                {
                    continue;
                }

                Color c = img.color;
                bool isPlumHeader = c.a > 0.85f && c.r > 0.35f && c.r < 0.78f && c.r > c.g * 1.35f && c.b > c.g * 1.15f;
                if (!isPlumHeader)
                {
                    continue;
                }

                LocText loc = img.GetComponentInChildren<LocText>(true);
                if (loc == null)
                {
                    continue;
                }

                RectTransform rt = img.rectTransform;
                float h = rt != null ? rt.rect.height : 0f;
                if (h <= 0f)
                {
                    LayoutElement le = img.GetComponent<LayoutElement>();
                    if (le != null)
                    {
                        h = le.preferredHeight > 0f ? le.preferredHeight : le.minHeight;
                    }
                }

                if (h > 40f)
                {
                    continue;
                }

                info.BgColor = c;
                info.BgSprite = img.sprite;
                info.BgImageType = img.type;
                if (loc.font != null)
                {
                    info.Font = loc.font;
                }
                if (loc.fontSize >= 10f && loc.fontSize <= 18f)
                {
                    info.FontSize = Mathf.Clamp(loc.fontSize, 11.5f, 14.5f);
                }
                info.FontStyle = loc.fontStyle;
                info.TextColor = loc.color.a > 0.5f ? loc.color : DefaultHeaderTextColor;
                if (h >= 20f && h <= 34f)
                {
                    info.Height = h;
                }
                float leftOffset = loc.rectTransform != null ? loc.rectTransform.offsetMin.x : 0f;
                if (leftOffset >= 4f && leftOffset <= 18f)
                {
                    info.LeftPadding = leftOffset;
                }
                break;
            }

            return info;
        }

        private static void AdjustGridWidth()
        {
            if (gridLayout == null || gridRectTransform == null)
            {
                return;
            }

            float width = gridRectTransform.rect.width;
            if (width <= 120f && archetypeGridRectTransform != null)
            {
                width = archetypeGridRectTransform.rect.width;
            }

            if (width > 120f && Mathf.Abs(width - lastGridWidth) > 1f)
            {
                lastGridWidth = width;
                float cellW = Mathf.Max(56f, Mathf.Floor((width - 10f) / 3f));
                gridLayout.cellSize = new Vector2(cellW, 24f);
                if (archetypeGridLayout != null)
                {
                    archetypeGridLayout.cellSize = new Vector2(cellW, ArchetypeCellHeight);
                }
            }
        }

        public static void Refresh(bool force = false)
        {
            if (panelRoot == null)
            {
                return;
            }

            AdjustGridWidth();

            PrintingPodBias bias = PrintingPodBiasHelper.CurrentBias;
            string archetype = PrintingPodBiasHelper.CurrentDuplicantArchetype ?? string.Empty;
            int cycle = PrintingPodBiasHelper.GetCurrentCycle();
            if (!force && bias == lastDisplayedBias && cycle == lastDisplayedCycle && string.Equals(archetype, lastDisplayedArchetype, StringComparison.Ordinal))
            {
                return;
            }

            lastDisplayedBias = bias;
            lastDisplayedCycle = cycle;
            lastDisplayedArchetype = archetype;

            bool showArchetype = bias == PrintingPodBias.Duplicant;
            if (archetypeSection != null)
            {
                archetypeSection.SetActive(showArchetype);
            }

            float targetBodyHeight = showArchetype
                ? (BaseBodyHeight + BodySpacing + archetypeSectionHeightCached)
                : BaseBodyHeight;
            if (bodyLayoutElement != null)
            {
                bodyLayoutElement.minHeight = targetBodyHeight;
                bodyLayoutElement.preferredHeight = targetBodyHeight;
            }
            if (rootLayoutElement != null)
            {
                rootLayoutElement.minHeight = headerHeightCached + targetBodyHeight;
                rootLayoutElement.preferredHeight = headerHeightCached + targetBodyHeight;
            }

            if (panelRoot.transform.parent is RectTransform parentRt)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(parentRt);
            }

            if (subtitleText != null)
            {
                if (bias == PrintingPodBias.None)
                {
                    subtitleText.text = "原版随机";
                }
                else if (bias == PrintingPodBias.Duplicant)
                {
                    subtitleText.text = string.IsNullOrEmpty(archetype)
                        ? "全部 4 格复制人"
                        : $"4 格复制人 · {PrintingPodBiasHelper.GetArchetypeShortLabel(archetype)}";
                }
                else
                {
                    float pct = PrintingPodBiasHelper.GetRareChance(cycle) * 100f;
                    subtitleText.text = $"稀有 {pct:F0}% ({Mathf.Min(cycle, PrintingPodBiasHelper.MaxRareCycle)}/{PrintingPodBiasHelper.MaxRareCycle})";
                }
            }

            for (int i = 0; i < buttons.Count; i++)
            {
                BiasBtnRef b = buttons[i];
                bool active = b.Bias == bias;
                if (b.Bg != null)
                {
                    b.Bg.color = active ? activeBtnBgColor : BtnDefaultBg;
                }
                if (b.Border != null)
                {
                    b.Border.color = active ? BtnActiveBorder : BtnDefaultBorder;
                }
                if (b.Label != null)
                {
                    b.Label.color = active ? BtnActiveText : BtnDefaultText;
                }
            }

            for (int i = 0; i < archetypeButtons.Count; i++)
            {
                ArchetypeBtnRef ab = archetypeButtons[i];
                bool active = string.Equals(ab.SkillGroupId, archetype, StringComparison.Ordinal);
                if (ab.Bg != null)
                {
                    ab.Bg.color = active ? activeBtnBgColor : BtnDefaultBg;
                }
                if (ab.Border != null)
                {
                    ab.Border.color = active ? BtnActiveBorder : BtnDefaultBorder;
                }
                if (ab.Label != null)
                {
                    ab.Label.color = active ? BtnActiveText : BtnDefaultText;
                }
            }
        }

        public static void Destroy()
        {
            if (panelRoot != null)
            {
                UnityEngine.Object.Destroy(panelRoot);
                panelRoot = null;
            }
            rootLayoutElement = null;
            bodyLayoutElement = null;
            headerHeightCached = DefaultHeaderHeight;
            archetypeSectionHeightCached = 0f;
            subtitleText = null;
            gridLayout = null;
            gridRectTransform = null;
            archetypeSection = null;
            archetypeGridLayout = null;
            archetypeGridRectTransform = null;
            lastGridWidth = -1f;
            activeBtnBgColor = DefaultHeaderBgColor;
            buttons.Clear();
            archetypeButtons.Clear();
            lastDisplayedCycle = -1;
            lastDisplayedArchetype = null;
        }

        private static TMP_FontAsset ResolveFont(TelepadSideScreen sideScreen)
        {
            LocText loc = sideScreen.GetComponentInChildren<LocText>(true);
            return loc != null && loc.font != null ? loc.font : TMP_Settings.defaultFontAsset;
        }

        private static TextMeshProUGUI CreateLabel(
            Transform parent,
            string name,
            string text,
            float fontSize,
            Color color,
            TextAlignmentOptions alignment,
            TMP_FontAsset font)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            TextMeshProUGUI tmp = go.GetComponent<TextMeshProUGUI>();
            if (font != null)
            {
                tmp.font = font;
            }
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.color = color;
            tmp.alignment = alignment;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.overflowMode = TextOverflowModes.Ellipsis;
            tmp.raycastTarget = false;
            return tmp;
        }
    }

    internal static class ImmigrantScreenBiasBadgeUI
    {
        private static readonly Color BadgeBg = new Color(0.525f, 0.271f, 0.396f, 0.96f);       // #864565
        private static readonly Color BadgeBorder = new Color(0.08f, 0.05f, 0.07f, 0.98f);
        private static GameObject badgeRoot;
        private static TextMeshProUGUI badgeText;

        public static void Attach(ImmigrantScreen screen)
        {
            if (screen == null)
            {
                return;
            }

            if (badgeRoot != null && badgeRoot.transform.IsChildOf(screen.transform))
            {
                Refresh();
                return;
            }

            Destroy();

            LocText loc = screen.GetComponentInChildren<LocText>(true);
            TMP_FontAsset font = loc != null && loc.font != null ? loc.font : TMP_Settings.defaultFontAsset;

            GameObject borderGo = new GameObject("OniUtils_BiasBadge", typeof(RectTransform), typeof(Image));
            borderGo.transform.SetParent(screen.transform, false);
            borderGo.GetComponent<Image>().color = BadgeBorder;
            borderGo.GetComponent<Image>().raycastTarget = false;

            RectTransform rt = borderGo.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 1f);
            rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(0f, -14f);
            rt.sizeDelta = new Vector2(420f, 26f);

            GameObject innerGo = new GameObject("Inner", typeof(RectTransform), typeof(Image));
            innerGo.transform.SetParent(borderGo.transform, false);
            RectTransform innerRt = innerGo.GetComponent<RectTransform>();
            innerRt.anchorMin = Vector2.zero;
            innerRt.anchorMax = Vector2.one;
            innerRt.offsetMin = new Vector2(1f, 1f);
            innerRt.offsetMax = new Vector2(-1f, -1f);
            innerGo.GetComponent<Image>().color = BadgeBg;
            innerGo.GetComponent<Image>().raycastTarget = false;

            GameObject txtGo = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            txtGo.transform.SetParent(innerGo.transform, false);
            RectTransform txtRt = txtGo.GetComponent<RectTransform>();
            txtRt.anchorMin = Vector2.zero;
            txtRt.anchorMax = Vector2.one;
            txtRt.offsetMin = Vector2.zero;
            txtRt.offsetMax = Vector2.zero;

            badgeText = txtGo.GetComponent<TextMeshProUGUI>();
            if (font != null)
            {
                badgeText.font = font;
            }
            badgeText.fontSize = 12.5f;
            badgeText.color = Color.white;
            badgeText.alignment = TextAlignmentOptions.Center;
            badgeText.raycastTarget = false;

            badgeRoot = borderGo;
            Refresh();
        }

        public static void Refresh()
        {
            if (badgeRoot == null || badgeText == null)
            {
                return;
            }

            PrintingPodBias bias = PrintingPodBiasHelper.CurrentBias;
            if (bias == PrintingPodBias.None)
            {
                badgeRoot.SetActive(false);
                return;
            }

            badgeRoot.SetActive(true);
            string name = PrintingPodBiasHelper.GetBiasFullName(bias);
            if (bias == PrintingPodBias.Duplicant)
            {
                string archetypeId = PrintingPodBiasHelper.GetEffectiveDuplicantArchetypeId();
                badgeText.text = string.IsNullOrEmpty(archetypeId)
                    ? $"打印倾向：{name}（全部 4 格）"
                    : $"打印倾向：{name} · 职业倾向：{PrintingPodBiasHelper.GetArchetypeShortLabel(archetypeId)}（全部 4 格）";
            }
            else
            {
                int cycle = PrintingPodBiasHelper.GetCurrentCycle();
                float pct = PrintingPodBiasHelper.GetRareChance(cycle) * 100f;
                badgeText.text = $"打印倾向：{name} · 稀有概率 {pct:F0}%（周期 {Mathf.Min(cycle, PrintingPodBiasHelper.MaxRareCycle)}/{PrintingPodBiasHelper.MaxRareCycle}）";
            }
        }

        public static void Destroy()
        {
            if (badgeRoot != null)
            {
                UnityEngine.Object.Destroy(badgeRoot);
                badgeRoot = null;
            }
            badgeText = null;
        }
    }

    internal static class CarePackageGenerationContext
    {
        public static CarePackageContainer CurrentContainer;
    }

    [HarmonyPatch(typeof(SaveGame), "OnPrefabInit")]
    public static class SaveGame_OnPrefabInit_PrintingPodBiasPatch
    {
        public static void Postfix(SaveGame __instance)
        {
            if (__instance != null)
            {
                __instance.gameObject.AddOrGet<PrintingPodBiasSaveComponent>();
            }
        }
    }

    [HarmonyPatch(typeof(CharacterContainer), "GenerateCharacter", new[] { typeof(bool), typeof(string) })]
    public static class CharacterContainer_GenerateCharacter_BiasPatch
    {
        public static void Prefix(bool is_starter, ref string guaranteedAptitudeID)
        {
            if (is_starter || !string.IsNullOrEmpty(guaranteedAptitudeID))
            {
                return;
            }

            string archetypeId = PrintingPodBiasHelper.GetEffectiveDuplicantArchetypeId();
            if (!string.IsNullOrEmpty(archetypeId))
            {
                guaranteedAptitudeID = archetypeId;
            }
        }
    }

    [HarmonyPatch(typeof(CharacterSelectionController), "InitializeContainers")]
    public static class CharacterSelectionController_InitializeContainers_BiasPatch
    {
        public static bool Prefix(CharacterSelectionController __instance)
        {
            return !PrintingPodBiasHelper.TryInitializeBiasedContainers(__instance);
        }
    }

    [HarmonyPatch(typeof(CarePackageContainer), "GenerateCharacter")]
    public static class CarePackageContainer_GenerateCharacter_BiasPatch
    {
        public static void Prefix(CarePackageContainer __instance)
        {
            CarePackageGenerationContext.CurrentContainer = __instance;
        }

        public static void Finalizer()
        {
            CarePackageGenerationContext.CurrentContainer = null;
        }
    }

    [HarmonyPatch(typeof(Immigration), nameof(Immigration.RandomCarePackage))]
    public static class Immigration_RandomCarePackage_BiasPatch
    {
        public static bool Prefix(Immigration __instance, ref CarePackageInfo __result)
        {
            CarePackageContainer requesting = CarePackageGenerationContext.CurrentContainer;
            if (requesting == null)
            {
                return true;
            }

            if (PrintingPodBiasHelper.TryPickBiasedPackage(__instance, requesting, out CarePackageInfo biased))
            {
                __result = biased;
                return false;
            }

            return true;
        }
    }

    [HarmonyPatch(typeof(CarePackageContainer), "IsCharacterRedundant")]
    public static class CarePackageContainer_IsCharacterRedundant_BiasPatch
    {
        private static readonly FieldInfo StaticContainersField =
            AccessTools.Field(typeof(CarePackageContainer), "containers");

        public static void Postfix(CarePackageContainer __instance, ref bool __result)
        {
            if (__result || __instance == null || __instance.Info == null || string.IsNullOrEmpty(__instance.Info.id))
            {
                return;
            }

            if (!(StaticContainersField?.GetValue(null) is IList list))
            {
                return;
            }

            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] is CarePackageContainer other && other != null && other != __instance && other.Info != null)
                {
                    if (string.Equals(other.Info.id, __instance.Info.id, StringComparison.Ordinal))
                    {
                        __result = true;
                        return;
                    }
                }
            }
        }
    }

    [HarmonyPatch(typeof(TelepadSideScreen), "OnSpawn")]
    public static class TelepadSideScreen_OnSpawn_BiasPatch
    {
        public static void Postfix(TelepadSideScreen __instance)
        {
            PrintingPodBiasSideScreenUI.Attach(__instance);
        }
    }

    [HarmonyPatch(typeof(TelepadSideScreen), "Update")]
    public static class TelepadSideScreen_Update_BiasPatch
    {
        public static void Postfix()
        {
            PrintingPodBiasSideScreenUI.Refresh();
        }
    }

    [HarmonyPatch(typeof(ImmigrantScreen), "OnShow")]
    public static class ImmigrantScreen_OnShow_BiasPatch
    {
        public static void Postfix(ImmigrantScreen __instance, bool show)
        {
            if (show)
            {
                ImmigrantScreenBiasBadgeUI.Attach(__instance);
            }
            else
            {
                ImmigrantScreenBiasBadgeUI.Refresh();
            }
        }
    }
}
