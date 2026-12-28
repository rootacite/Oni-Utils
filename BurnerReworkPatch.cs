using System.Collections.Generic;
using HarmonyLib;
using KSerialization;
using UnityEngine;

namespace OniUtils
{
    /// <summary>
    /// Reworks the vanilla Wood Burner ("WoodGasGenerator") into a dual-fuel Burner ("燃烧器"):
    ///   - Power output: 800 W
    ///   - Oxygen input via a dedicated gas conduit port at offset (1, 0)
    ///   - Recipe 1 (木料燃烧, mass-conserved):
    ///       Input : 650 g/s WoodLog + 320 g/s Oxygen
    ///       Output: 470 g/s CO2 + 500 g/s Steam (>= 160 °C)
    ///   - Recipe 2 (硫燃烧, real stoichiometry S + O2 -> SO2):
    ///       Input : 500 g/s Sulfur + 499 g/s Oxygen
    ///       Output: 999 g/s SulfurDioxide (>= 280 °C)
    /// </summary>
    public static class BurnerRework
    {
        public const float WattageRating = 800f;
        public static readonly CellOffset OxygenInputOffset = new CellOffset(1, 0);
        public static readonly CellOffset ExhaustOffset = new CellOffset(0, 1);

        // Wood recipe (mass-conserved: 0.650 + 0.320 = 0.470 + 0.500 = 0.970 kg/s)
        public const float WoodConsumptionRate = 0.650f;
        public const float WoodOxygenRate = 0.320f;
        public const float WoodCO2Rate = 0.470f;
        public const float WoodSteamRate = 0.500f;
        public const float WoodExhaustMinTempK = 433.15f; // 160 °C

        // Sulfur recipe (S + O2 -> SO2, M(S)=32.065, M(O2)=31.999, M(SO2)=64.064)
        public const float SulfurConsumptionRate = 0.500f;
        public const float SulfurOxygenRate = 0.499f;
        public const float SulfurSO2Rate = 0.999f;
        public const float SulfurExhaustMinTempK = 553.15f; // 280 °C

        public const float SolidFuelCapacity = 360f;
        public const float SolidFuelRefill = 180f;
        public const float MaxStoredSolid = 720f;
        public const float MaxStoredOxygen = 10f;

        public static readonly Tag WoodOptionTag = TagManager.Create("OniUtils_Burner_Wood");
        public static readonly Tag SulfurOptionTag = TagManager.Create("OniUtils_Burner_Sulfur");
        public static readonly Tag WoodTag = TagManager.Create("BuildingWood");
        public static readonly Tag SulfurTag = SimHashes.Sulfur.CreateTag();
        public static readonly Tag OxygenTag = SimHashes.Oxygen.CreateTag();

        public static void RegisterStrings()
        {
            string name = STRINGS.UI.FormatAsLink("燃烧器", "WOODGASGENERATOR");
            string desc = "通入氧气后燃烧木料或硫以提供电力，并直接排放高温废气。";
            string effect =
                "可切换燃烧<b>木料</b>或<b>硫</b>并产生 800 瓦电力。\n\n" +
                "• <b>木料</b>：650 克/秒 木料 + 320 克/秒 氧气 → 470 克/秒 二氧化碳 + 500 克/秒 蒸汽（≥ 160 °C）\n" +
                "• <b>硫</b>：500 克/秒 硫 + 499 克/秒 氧气 → 999 克/秒 二氧化硫（≥ 280 °C）";

            Strings.Add("STRINGS.BUILDINGS.PREFABS.WOODGASGENERATOR.NAME", name);
            Strings.Add("STRINGS.BUILDINGS.PREFABS.WOODGASGENERATOR.DESC", desc);
            Strings.Add("STRINGS.BUILDINGS.PREFABS.WOODGASGENERATOR.EFFECT", effect);

            STRINGS.BUILDINGS.PREFABS.WOODGASGENERATOR.NAME = name;
            STRINGS.BUILDINGS.PREFABS.WOODGASGENERATOR.DESC = desc;
            STRINGS.BUILDINGS.PREFABS.WOODGASGENERATOR.EFFECT = effect;
        }

        public static EnergyGenerator.Formula BuildWoodFormula()
        {
            return new EnergyGenerator.Formula
            {
                inputs = new[]
                {
                    new EnergyGenerator.InputItem(WoodTag, WoodConsumptionRate, MaxStoredSolid),
                    new EnergyGenerator.InputItem(OxygenTag, WoodOxygenRate, MaxStoredOxygen)
                },
                outputs = new[]
                {
                    new EnergyGenerator.OutputItem(SimHashes.CarbonDioxide, WoodCO2Rate, store: false, ExhaustOffset, WoodExhaustMinTempK),
                    new EnergyGenerator.OutputItem(SimHashes.Steam, WoodSteamRate, store: false, ExhaustOffset, WoodExhaustMinTempK)
                },
                meterTag = WoodTag
            };
        }

        public static EnergyGenerator.Formula BuildSulfurFormula()
        {
            return new EnergyGenerator.Formula
            {
                inputs = new[]
                {
                    new EnergyGenerator.InputItem(SulfurTag, SulfurConsumptionRate, MaxStoredSolid),
                    new EnergyGenerator.InputItem(OxygenTag, SulfurOxygenRate, MaxStoredOxygen)
                },
                outputs = new[]
                {
                    new EnergyGenerator.OutputItem(SulfurChemistryElements.SulfurDioxideHash, SulfurSO2Rate, store: false, ExhaustOffset, SulfurExhaustMinTempK)
                },
                meterTag = SulfurTag
            };
        }
    }

    [SerializationConfig(KSerialization.MemberSerialization.OptIn)]
    public class BurnerRecipeController : KMonoBehaviour, FewOptionSideScreen.IFewOptionSideScreen, ISaveLoadable
    {
        [KSerialization.Serialize]
        private bool useSulfurRecipe;

        [MyCmpGet]
        private EnergyGenerator energyGenerator = null;

        [MyCmpGet]
        private ManualDeliveryKG manualDelivery = null;

        [MyCmpGet]
        private Storage storage = null;

        private static readonly System.Action<object, object> OnCopySettingsDelegate = (object component, object data) =>
        {
            ((BurnerRecipeController)component).OnCopySettings(data);
        };

        public bool UseSulfurRecipe => useSulfurRecipe;

        protected override void OnPrefabInit()
        {
            base.OnPrefabInit();
            Subscribe(-905833192, OnCopySettingsDelegate, this);
        }

        protected override void OnSpawn()
        {
            base.OnSpawn();
            ApplyRecipe(dropPreviousFuel: false);
        }

        private void OnCopySettings(object data)
        {
            GameObject srcGo = data as GameObject;
            if (srcGo == null) return;
            BurnerRecipeController src = srcGo.GetComponent<BurnerRecipeController>();
            if (src == null || src.useSulfurRecipe == useSulfurRecipe) return;
            useSulfurRecipe = src.useSulfurRecipe;
            ApplyRecipe(dropPreviousFuel: true);
        }

        public FewOptionSideScreen.IFewOptionSideScreen.Option[] GetOptions()
        {
            return new[]
            {
                new FewOptionSideScreen.IFewOptionSideScreen.Option(
                    BurnerRework.WoodOptionTag,
                    "木料燃烧",
                    Def.GetUISprite(SimHashes.WoodLog.CreateTag()),
                    "650 克/秒 木料 + 320 克/秒 氧气\n→ 470 克/秒 二氧化碳 + 500 克/秒 蒸汽（≥ 160 °C）"),
                new FewOptionSideScreen.IFewOptionSideScreen.Option(
                    BurnerRework.SulfurOptionTag,
                    "硫燃烧",
                    Def.GetUISprite(SimHashes.Sulfur.CreateTag()),
                    "500 克/秒 硫 + 499 克/秒 氧气\n→ 999 克/秒 二氧化硫（≥ 280 °C）")
            };
        }

        public void OnOptionSelected(FewOptionSideScreen.IFewOptionSideScreen.Option option)
        {
            bool nextSulfur = option.tag == BurnerRework.SulfurOptionTag;
            if (nextSulfur == useSulfurRecipe)
            {
                return;
            }
            useSulfurRecipe = nextSulfur;
            ApplyRecipe(dropPreviousFuel: true);
        }

        public Tag GetSelectedOption()
        {
            return useSulfurRecipe ? BurnerRework.SulfurOptionTag : BurnerRework.WoodOptionTag;
        }

        private void ApplyRecipe(bool dropPreviousFuel)
        {
            Tag targetFuel = useSulfurRecipe ? BurnerRework.SulfurTag : BurnerRework.WoodTag;
            Tag oldFuel = useSulfurRecipe ? BurnerRework.WoodTag : BurnerRework.SulfurTag;

            if (dropPreviousFuel && storage != null && storage.items != null)
            {
                List<GameObject> toDrop = new List<GameObject>();
                for (int i = 0; i < storage.items.Count; i++)
                {
                    GameObject item = storage.items[i];
                    if (item == null) continue;
                    KPrefabID kpid = item.GetComponent<KPrefabID>();
                    if (kpid != null && (kpid.HasTag(oldFuel) || (!kpid.HasTag(targetFuel) && !kpid.HasTag(BurnerRework.OxygenTag))))
                    {
                        toDrop.Add(item);
                    }
                }
                for (int i = 0; i < toDrop.Count; i++)
                {
                    storage.Drop(toDrop[i]);
                }
            }

            if (energyGenerator != null)
            {
                energyGenerator.formula = useSulfurRecipe
                    ? BurnerRework.BuildSulfurFormula()
                    : BurnerRework.BuildWoodFormula();
            }

            if (manualDelivery != null)
            {
                manualDelivery.RequestedItemTag = targetFuel;
                manualDelivery.capacity = BurnerRework.SolidFuelCapacity;
                manualDelivery.refillMass = BurnerRework.SolidFuelRefill;
                if (storage != null)
                {
                    manualDelivery.SetStorage(storage);
                }
                manualDelivery.AbortDelivery("Burner recipe changed");
            }

            if (SelectTool.Instance != null && SelectTool.Instance.selected != null && SelectTool.Instance.selected.gameObject == gameObject)
            {
                DetailsScreen.Instance?.Refresh(gameObject);
            }
        }
    }

    [HarmonyPatch(typeof(Localization), nameof(Localization.Initialize))]
    public static class Localization_Initialize_BurnerStrings_Patch
    {
        public static void Postfix()
        {
            BurnerRework.RegisterStrings();
        }
    }

    [HarmonyPatch(typeof(Db), nameof(Db.Initialize))]
    public static class Db_Initialize_BurnerStrings_Patch
    {
        public static void Postfix()
        {
            BurnerRework.RegisterStrings();
        }
    }

    [HarmonyPatch(typeof(WoodGasGeneratorConfig), nameof(WoodGasGeneratorConfig.CreateBuildingDef))]
    public static class WoodGasGeneratorConfig_CreateBuildingDef_Burner_Patch
    {
        public static void Postfix(BuildingDef __result)
        {
            if (__result == null)
            {
                return;
            }

            BurnerRework.RegisterStrings();
            __result.GeneratorWattageRating = BurnerRework.WattageRating;
            __result.GeneratorBaseCapacity = BurnerRework.WattageRating;
            __result.InputConduitType = ConduitType.Gas;
            __result.UtilityInputOffset = BurnerRework.OxygenInputOffset;
        }
    }

    [HarmonyPatch(typeof(WoodGasGeneratorConfig), nameof(WoodGasGeneratorConfig.DoPostConfigureComplete))]
    public static class WoodGasGeneratorConfig_DoPostConfigureComplete_Burner_Patch
    {
        public static void Postfix(GameObject go)
        {
            if (go == null)
            {
                return;
            }

            Storage storage = go.AddOrGet<Storage>();
            storage.capacityKg = 2000f;
            storage.showInUI = true;

            ConduitConsumer consumer = go.AddOrGet<ConduitConsumer>();
            consumer.conduitType = ConduitType.Gas;
            consumer.capacityTag = BurnerRework.OxygenTag;
            consumer.capacityKG = BurnerRework.MaxStoredOxygen;
            consumer.consumptionRate = 2f;
            consumer.wrongElementResult = ConduitConsumer.WrongElementResult.Dump;
            consumer.alwaysConsume = false;
            consumer.forceAlwaysSatisfied = false;

            EnergyGenerator energyGenerator = go.GetComponent<EnergyGenerator>();
            if (energyGenerator != null)
            {
                energyGenerator.formula = BurnerRework.BuildWoodFormula();
            }

            ManualDeliveryKG delivery = go.GetComponent<ManualDeliveryKG>();
            if (delivery != null)
            {
                delivery.RequestedItemTag = BurnerRework.WoodTag;
                delivery.capacity = BurnerRework.SolidFuelCapacity;
                delivery.refillMass = BurnerRework.SolidFuelRefill;
            }

            go.AddOrGet<BurnerRecipeController>();
        }
    }
}
