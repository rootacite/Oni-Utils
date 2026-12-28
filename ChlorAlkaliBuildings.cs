using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace OniUtils
{
    /// <summary>
    /// Upgrades three vanilla buildings for the chlor-alkali / acid-base chain:
    ///   1. CO2Scrubber ("碳素分离器" -> "气溶器"):
    ///        Checks ONLY the gas in the sample cell (offset 0,0) and the input liquid in storage.
    ///        Mismatched gas/liquid blocks with a status item ("气液不匹配").
    ///        Uses a dedicated outStorage for ConduitDispenser so input SulfurousAcid never leaks out.
    ///        Recipes:
    ///          - CO2  + Water  -> DirtyWater (vanilla)
    ///          - SO2  + Water  -> SulfurousAcid
    ///          - O2   + H2SO3  -> SulfuricAcid
    ///          - Cl2  + Water  -> ChlorineWater (18% relaxed solubility)
    ///          - Cl2  + H2SO3  -> HydrochloricAcid + SO2(g) + O2(g) (2 Cl2 + 2 H2SO3 -> 4 HCl + 2 SO2 + O2)
    ///          - Cl2  + NaOHaq -> Brine + BleachStone(s)
    ///          - HCl  + Water  -> HydrochloricAcid (20.2 wt% azeotrope)
    ///   2. Electrolyzer ("电解器"):
    ///        Retains Water electrolysis (O2 + H2) AND accepts 30% Brine (H2 + Cl2 + leaks NaOH(aq) at base).
    ///        Rejects SaltWater and all other liquids with vanilla wrong-element behavior.
    ///        Keeps Floodable = true so players must mount it on mesh/airflow tiles when electrolyzing Brine.
    ///   3. ChemicalRefinery ("乳化器"):
    ///        Adds recipe: 74.74 kg Water + 25.26 kg solid NaOH -> 100 kg NaOH solution (25.26 wt%).
    /// </summary>
    public static class ChlorAlkaliBuildings
    {
        public const string ScrubberMismatchStatusId = "OniUtils_ScrubberMismatch";
        public static StatusItem ScrubberMismatchStatusItem;

        public static void RegisterStrings()
        {
            string name = STRINGS.UI.FormatAsLink("气溶器", "CO2SCRUBBER");
            string desc = "将判定格中的特定气体与管道输入的液体进行吸收反应，生成对应溶液或副产物。\n若判定格气体与输入液体不匹配，设备将自动阻塞。";
            string effect =
                "支持的反应配方：\n" +
                "• 二氧化碳 + 水 → 污染水\n" +
                "• 二氧化硫 + 水 → 亚硫酸\n" +
                "• 氧气 + 亚硫酸 → 硫酸\n" +
                "• 氯气 + 水 → 氯水\n" +
                "• 氯气 + 亚硫酸 → 液态氯化氢（高于 -85.1°C 会爆管汽化） + 二氧化硫 + 氧气\n" +
                "• 氯气 + 氢氧化钠溶液 → 浓盐水 + 水 + 漂白石\n" +
                "• 氯化氢 + 水 → 盐酸\n" +
                "• 氯化氢 + 氢氧化钠溶液 → 浓盐水（放热）";

            Strings.Add("STRINGS.BUILDINGS.PREFABS.CO2SCRUBBER.NAME", name);
            Strings.Add("STRINGS.BUILDINGS.PREFABS.CO2SCRUBBER.DESC", desc);
            Strings.Add("STRINGS.BUILDINGS.PREFABS.CO2SCRUBBER.EFFECT", effect);
            STRINGS.BUILDINGS.PREFABS.CO2SCRUBBER.NAME = name;
            STRINGS.BUILDINGS.PREFABS.CO2SCRUBBER.DESC = desc;
            STRINGS.BUILDINGS.PREFABS.CO2SCRUBBER.EFFECT = effect;

            Strings.Add("STRINGS.BUILDING.STATUSITEMS.ONIUTILS_SCRUBBERMISMATCH.NAME", "气液不匹配");
            Strings.Add("STRINGS.BUILDING.STATUSITEMS.ONIUTILS_SCRUBBERMISMATCH.TOOLTIP",
                "当前判定格内的气体与输入的液体无法发生反应，设备已阻塞。");

            Strings.Add("STRINGS.BUILDINGS.PREFABS.CHEMICALREFINERY.NAOH_RECIPE_DESCRIPTION",
                "将固体氢氧化钠溶解于水中，配制出约 25.26 wt% 的氢氧化钠溶液。");
        }

        public static void EnsureDbEntries()
        {
            if (ScrubberMismatchStatusItem == null)
            {
                ScrubberMismatchStatusItem = new StatusItem(
                    ScrubberMismatchStatusId,
                    "BUILDING",
                    "",
                    StatusItem.IconType.Exclamation,
                    NotificationType.BadMinor,
                    allow_multiples: false,
                    OverlayModes.None.ID);
            }
        }
    }

    public class AerosolScrubberController : KMonoBehaviour, ISim200ms
    {
        public struct ScrubberRecipe
        {
            public SimHashes GasIn;
            public float GasRate;
            public SimHashes LiquidIn;
            public float LiquidInRate;
            public SimHashes LiquidOut;
            public float LiquidOutRate;
            public SimHashes LiquidOut2;
            public float LiquidOut2Rate;
            public SimHashes SolidOut;
            public float SolidOutRate;
            public SimHashes GasOut1;
            public float GasOut1Rate;
            public SimHashes GasOut2;
            public float GasOut2Rate;
        }

        [MyCmpGet] private Operational operational = null;
        [MyCmpGet] private ConduitDispenser dispenser = null;
        [MyCmpGet] private ConduitConsumer consumer = null;
        [MyCmpGet] private KSelectable selectable = null;

        private Storage inStorage;
        private Storage outStorage;
        private bool isMismatched;

        private static ScrubberRecipe[] recipes;

        private static ScrubberRecipe[] GetRecipes()
        {
            if (recipes != null) return recipes;
            // Exact balanced rates
            recipes = new[]
            {
                // 1. CO2 + Water -> DirtyWater (vanilla)
                new ScrubberRecipe
                {
                    GasIn = SimHashes.CarbonDioxide, GasRate = 0.300f,
                    LiquidIn = SimHashes.Water, LiquidInRate = 1.000f,
                    LiquidOut = SimHashes.DirtyWater, LiquidOutRate = 1.000f
                },
                // 2. SO2 + Water -> SulfurousAcid (64.064 : 18.015 : 82.079)
                new ScrubberRecipe
                {
                    GasIn = SulfurChemistryElements.SulfurDioxideHash, GasRate = 1.000f,
                    LiquidIn = SimHashes.Water, LiquidInRate = 0.2812f,
                    LiquidOut = SulfurChemistryElements.SulfurousAcidHash, LiquidOutRate = 1.2812f
                },
                // 3. O2 + H2SO3 -> H2SO4 (2 H2SO3 + O2 -> 2 H2SO4)
                new ScrubberRecipe
                {
                    GasIn = SimHashes.Oxygen, GasRate = 0.1949f,
                    LiquidIn = SulfurChemistryElements.SulfurousAcidHash, LiquidInRate = 1.000f,
                    LiquidOut = SulfurChemistryElements.SulfuricAcidHash, LiquidOutRate = 1.1949f
                },
                // 4. Cl2 + Water -> ChlorineWater (18% relaxed solubility)
                new ScrubberRecipe
                {
                    GasIn = SimHashes.ChlorineGas, GasRate = 0.180f,
                    LiquidIn = SimHashes.Water, LiquidInRate = 1.000f,
                    LiquidOut = ChlorAlkaliElements.ChlorineWaterHash, LiquidOutRate = 1.180f
                },
                // 5. 2 Cl2 + 2 H2SO3 -> 4 HCl(liquid) + 2 SO2 + O2 (flashes/bursts pipes above -85.05 °C natively)
                new ScrubberRecipe
                {
                    GasIn = SimHashes.ChlorineGas, GasRate = 0.8639f,
                    LiquidIn = SulfurChemistryElements.SulfurousAcidHash, LiquidInRate = 1.000f,
                    LiquidOut = ChlorAlkaliElements.LiquidHydrogenChlorideHash, LiquidOutRate = 0.8884f,
                    GasOut1 = SulfurChemistryElements.SulfurDioxideHash, GasOut1Rate = 0.7805f,
                    GasOut2 = SimHashes.Oxygen, GasOut2Rate = 0.1950f
                },
                // 6. Cl2 + 2 NaOH(25.26%) -> Brine(30%) + Water + BleachStone (Cl-capped to 0.5 * Cl2 consumed)
                new ScrubberRecipe
                {
                    GasIn = SimHashes.ChlorineGas, GasRate = 0.2239f,
                    LiquidIn = ChlorAlkaliElements.SodiumHydroxideSolutionHash, LiquidInRate = 1.000f,
                    LiquidOut = SimHashes.Brine, LiquidOutRate = 0.6152f,
                    LiquidOut2 = SimHashes.Water, LiquidOut2Rate = 0.3737f,
                    SolidOut = SimHashes.BleachStone, SolidOutRate = 0.1120f
                },
                // 7. HCl(g) + Water -> HydrochloricAcid (20.2 wt% azeotrope)
                new ScrubberRecipe
                {
                    GasIn = ChlorAlkaliElements.HydrogenChlorideHash, GasRate = 0.2531f,
                    LiquidIn = SimHashes.Water, LiquidInRate = 1.000f,
                    LiquidOut = ChlorAlkaliElements.HydrochloricAcidHash, LiquidOutRate = 1.2531f
                },
                // 8. HCl(g) + NaOH(25.26%) -> Brine (EXACTLY 30.00% NaCl!)
                new ScrubberRecipe
                {
                    GasIn = ChlorAlkaliElements.HydrogenChlorideHash, GasRate = 0.2303f,
                    LiquidIn = ChlorAlkaliElements.SodiumHydroxideSolutionHash, LiquidInRate = 1.000f,
                    LiquidOut = SimHashes.Brine, LiquidOutRate = 1.2303f
                }
            };
            return recipes;
        }

        protected override void OnSpawn()
        {
            base.OnSpawn();
            Storage[] storages = GetComponents<Storage>();
            if (storages != null && storages.Length >= 2)
            {
                inStorage = storages[0];
                outStorage = storages[1];
            }
            else if (storages != null && storages.Length == 1)
            {
                inStorage = storages[0];
                outStorage = gameObject.AddComponent<Storage>();
                outStorage.showInUI = true;
                outStorage.capacityKg = 20f;
                outStorage.SetDefaultStoredItemModifiers(Storage.StandardSealedStorage);
            }

            if (consumer != null && inStorage != null)
            {
                consumer.storage = inStorage;
            }
            if (dispenser != null && outStorage != null)
            {
                dispenser.storage = outStorage;
                dispenser.elementFilter = null;
                dispenser.invertElementFilter = false;
                dispenser.alwaysDispense = true;
            }
        }

        public void Sim200ms(float dt)
        {
            if (operational == null || inStorage == null || outStorage == null || !operational.IsOperational)
            {
                SetMismatch(false);
                operational?.SetActive(false);
                return;
            }

            if (!SulfurChemistryElements.EnsureIndices() || !ChlorAlkaliElements.EnsureIndices())
            {
                operational.SetActive(false);
                return;
            }

            // Sample cell matches vanilla CO2Scrubber (offset 0,0)
            int baseCell = Grid.PosToCell(transform.GetPosition());
            if (!Grid.IsValidCell(baseCell) || outStorage.RemainingCapacity() < 1f || ChemistryTickLock.IsCellLocked(baseCell))
            {
                SetMismatch(false);
                operational.SetActive(false);
                return;
            }

            SimHashes sampleGas = Grid.Element[baseCell] != null ? Grid.Element[baseCell].id : SimHashes.Vacuum;
            float sampleGasMass = ChemistryTickLock.GetAvailableGasMass(baseCell);

            // Find a liquid currently in input storage
            PrimaryElement inputLiq = null;
            for (int i = 0; i < inStorage.items.Count; i++)
            {
                GameObject go = inStorage.items[i];
                if (go == null) continue;
                PrimaryElement pe = go.GetComponent<PrimaryElement>();
                if (pe != null && pe.Mass > 0.001f && pe.Element != null && pe.Element.IsLiquid)
                {
                    inputLiq = pe;
                    break;
                }
            }

            if (inputLiq == null || sampleGasMass < 0.001f)
            {
                SetMismatch(false);
                operational.SetActive(false);
                return;
            }

            ScrubberRecipe[] all = GetRecipes();
            int matchIdx = -1;
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i].GasIn == sampleGas && all[i].LiquidIn == inputLiq.ElementID)
                {
                    matchIdx = i;
                    break;
                }
            }

            if (matchIdx < 0)
            {
                SetMismatch(true);
                operational.SetActive(false);
                return;
            }

            SetMismatch(false);
            ScrubberRecipe r = all[matchIdx];

            float scaleByGas = Mathf.Min(1f, sampleGasMass / Mathf.Max(0.0001f, r.GasRate * dt));
            float scaleByLiq = Mathf.Min(1f, inputLiq.Mass / Mathf.Max(0.0001f, r.LiquidInRate * dt));
            float scale = Mathf.Min(scaleByGas, scaleByLiq);
            if (scale <= 0.01f)
            {
                operational.SetActive(false);
                return;
            }

            float gasUsed = r.GasRate * dt * scale;
            float liqUsed = r.LiquidInRate * dt * scale;
            float liqTemp = inputLiq.Temperature;
            float gasTemp = Grid.Temperature[baseCell];
            float outTemp = Mathf.Max(liqTemp, (liqTemp + gasTemp) * 0.5f);

            // Consume gas from sample cell and liquid from input storage
            ChemistryTickLock.ReserveGasConsume(baseCell, gasUsed);
            SimMessages.ConsumeMass(baseCell, r.GasIn, gasUsed, 1);
            inStorage.ConsumeIgnoringDisease(r.LiquidIn.CreateTag(), liqUsed);

            // Emit liquid product(s) to dedicated output storage
            float liqOutMass = r.LiquidOutRate * dt * scale;
            outStorage.AddLiquid(r.LiquidOut, liqOutMass, outTemp, byte.MaxValue, 0, keep_zero_mass: false);
            if (r.LiquidOut2Rate > 0f && r.LiquidOut2 != SimHashes.Vacuum)
            {
                float liqOut2Mass = r.LiquidOut2Rate * dt * scale;
                outStorage.AddLiquid(r.LiquidOut2, liqOut2Mass, outTemp, byte.MaxValue, 0, keep_zero_mass: false);
            }

            // Emit solid byproduct on floor (e.g. BleachStone)
            if (r.SolidOutRate > 0f && r.SolidOut != SimHashes.Vacuum)
            {
                Element solidElem = ElementLoader.FindElementByHash(r.SolidOut);
                if (solidElem != null && solidElem.substance != null)
                {
                    solidElem.substance.SpawnResource(Grid.CellToPosCCC(baseCell, Grid.SceneLayer.Ore), r.SolidOutRate * dt * scale, outTemp, byte.MaxValue, 0);
                }
            }

            // Emit gas byproducts at top port offset (0, 1)
            int emitCell = Grid.OffsetCell(baseCell, new CellOffset(0, 1));
            if (!Grid.IsValidCell(emitCell) || Grid.Solid[emitCell]) emitCell = baseCell;
            if (r.GasOut1Rate > 0f && r.GasOut1 != SimHashes.Vacuum)
            {
                SimMessages.AddRemoveSubstance(emitCell, r.GasOut1, CellEventLogger.Instance.ExhaustSimUpdate, r.GasOut1Rate * dt * scale, outTemp, byte.MaxValue, 0);
            }
            if (r.GasOut2Rate > 0f && r.GasOut2 != SimHashes.Vacuum)
            {
                SimMessages.AddRemoveSubstance(emitCell, r.GasOut2, CellEventLogger.Instance.ExhaustSimUpdate, r.GasOut2Rate * dt * scale, outTemp, byte.MaxValue, 0);
            }

            operational.SetActive(true);
        }

        private void SetMismatch(bool value)
        {
            if (isMismatched == value) return;
            isMismatched = value;
            ChlorAlkaliBuildings.EnsureDbEntries();
            if (selectable != null && ChlorAlkaliBuildings.ScrubberMismatchStatusItem != null)
            {
                selectable.ToggleStatusItem(ChlorAlkaliBuildings.ScrubberMismatchStatusItem, value);
            }
        }
    }

    public class DualElectrolyzerController : KMonoBehaviour, ISim200ms
    {
        [MyCmpGet] private Storage storage = null;
        [MyCmpGet] private Operational operational = null;
        [MyCmpGet] private Electrolyzer electrolyzer = null;

        private const float OutputTempK = 343.15f; // 70 °C (vanilla Electrolyzer)
        private const float RateKgPerSec = 1.0f;

        // 30% Brine electrolysis: 2 NaCl + 2 H2O -> 2 NaOH + H2 + Cl2
        // Per 1000 g Brine (300 g NaCl + 700 g H2O):
        //   5.17 g H2 + 181.99 g Cl2 + 812.84 g NaOH(25.26 wt%)
        private const float BrineH2Frac = 0.00517f;
        private const float BrineCl2Frac = 0.18199f;
        private const float BrineNaOHAqFrac = 0.81284f;

        public void Sim200ms(float dt)
        {
            if (storage == null || operational == null || electrolyzer == null || !operational.IsOperational)
            {
                operational?.SetActive(false);
                return;
            }
            if (!SulfurChemistryElements.EnsureIndices() || !ChlorAlkaliElements.EnsureIndices())
            {
                operational.SetActive(false);
                return;
            }

            int baseCell = Grid.PosToCell(transform.GetPosition());
            int emitCell = Grid.OffsetCell(baseCell, electrolyzer.emissionOffset);
            if (!Grid.IsValidCell(emitCell) || Grid.Mass[emitCell] > electrolyzer.maxMass)
            {
                operational.SetActive(false);
                return;
            }

            PrimaryElement liq = null;
            for (int i = 0; i < storage.items.Count; i++)
            {
                GameObject go = storage.items[i];
                if (go == null) continue;
                PrimaryElement pe = go.GetComponent<PrimaryElement>();
                if (pe != null && pe.Mass > 0.001f && (pe.ElementID == SimHashes.Water || pe.ElementID == SimHashes.Brine))
                {
                    liq = pe;
                    break;
                }
            }

            if (liq == null)
            {
                operational.SetActive(false);
                return;
            }

            float consume = Mathf.Min(liq.Mass, RateKgPerSec * dt);
            if (consume <= 0.0005f)
            {
                operational.SetActive(false);
                return;
            }

            float outTemp = Mathf.Max(liq.Temperature, OutputTempK);
            if (liq.ElementID == SimHashes.Water)
            {
                storage.ConsumeIgnoringDisease(SimHashes.Water.CreateTag(), consume);
                SimMessages.AddRemoveSubstance(emitCell, SimHashes.Oxygen, CellEventLogger.Instance.ExhaustSimUpdate, consume * 0.888f, outTemp, byte.MaxValue, 0);
                SimMessages.AddRemoveSubstance(emitCell, SimHashes.Hydrogen, CellEventLogger.Instance.ExhaustSimUpdate, consume * 0.112f, outTemp, byte.MaxValue, 0);
            }
            else
            {
                storage.ConsumeIgnoringDisease(SimHashes.Brine.CreateTag(), consume);
                SimMessages.AddRemoveSubstance(emitCell, SimHashes.Hydrogen, CellEventLogger.Instance.ExhaustSimUpdate, consume * BrineH2Frac, outTemp, byte.MaxValue, 0);
                SimMessages.AddRemoveSubstance(emitCell, SimHashes.ChlorineGas, CellEventLogger.Instance.ExhaustSimUpdate, consume * BrineCl2Frac, outTemp, byte.MaxValue, 0);
                // Leak NaOH solution directly at base cell (0,0) -> floods unless placed on mesh tiles!
                SimMessages.AddRemoveSubstance(baseCell, ChlorAlkaliElements.SodiumHydroxideSolutionHash, CellEventLogger.Instance.ExhaustSimUpdate, consume * BrineNaOHAqFrac, outTemp, byte.MaxValue, 0);
            }

            electrolyzer.UpdateMeter();
            operational.SetActive(true);
        }
    }

    [HarmonyPatch(typeof(Localization), nameof(Localization.Initialize))]
    public static class Localization_Initialize_ChlorAlkali_Patch
    {
        public static void Postfix()
        {
            ChlorAlkaliBuildings.RegisterStrings();
        }
    }

    [HarmonyPatch(typeof(Db), nameof(Db.Initialize))]
    public static class Db_Initialize_ChlorAlkaliBuildings_Patch
    {
        public static void Postfix()
        {
            ChlorAlkaliBuildings.RegisterStrings();
            ChlorAlkaliBuildings.EnsureDbEntries();
        }
    }

    [HarmonyPatch(typeof(CO2ScrubberConfig), nameof(CO2ScrubberConfig.CreateBuildingDef))]
    public static class CO2ScrubberConfig_CreateBuildingDef_Aerosol_Patch
    {
        public static void Postfix()
        {
            ChlorAlkaliBuildings.RegisterStrings();
        }
    }

    [HarmonyPatch(typeof(CO2ScrubberConfig), nameof(CO2ScrubberConfig.ConfigureBuildingTemplate))]
    public static class CO2ScrubberConfig_ConfigureBuildingTemplate_Aerosol_Patch
    {
        public static void Postfix(GameObject go)
        {
            if (go == null) return;

            AirFilter af = go.GetComponent<AirFilter>();
            if (af != null) af.enabled = false;

            PassiveElementConsumer pec = go.GetComponent<PassiveElementConsumer>();
            if (pec != null) UnityEngine.Object.DestroyImmediate(pec);

            ElementConverter ec = go.GetComponent<ElementConverter>();
            if (ec != null)
            {
                ec.consumedElements = new ElementConverter.ConsumedElement[0];
                ec.outputElements = new ElementConverter.OutputElement[0];
                ec.enabled = false;
            }

            Storage inStorage = go.GetComponent<Storage>();
            if (inStorage != null)
            {
                inStorage.capacityKg = 20f;
            }

            ConduitConsumer consumer = go.GetComponent<ConduitConsumer>();
            if (consumer != null)
            {
                consumer.capacityTag = GameTags.Liquid;
                consumer.capacityKG = 4f;
                consumer.consumptionRate = 2f;
                consumer.wrongElementResult = ConduitConsumer.WrongElementResult.Store;
                consumer.forceAlwaysSatisfied = true;
            }

            ConduitDispenser dispenser = go.GetComponent<ConduitDispenser>();
            if (dispenser != null)
            {
                dispenser.invertElementFilter = false;
                dispenser.elementFilter = null;
                dispenser.alwaysDispense = true;
            }

            go.AddOrGet<AerosolScrubberController>();
        }
    }

    [HarmonyPatch(typeof(ElectrolyzerConfig), nameof(ElectrolyzerConfig.ConfigureBuildingTemplate))]
    public static class ElectrolyzerConfig_ConfigureBuildingTemplate_Dual_Patch
    {
        public static void Postfix(GameObject go)
        {
            if (go == null) return;

            ElementConverter ec = go.GetComponent<ElementConverter>();
            if (ec != null)
            {
                ec.consumedElements = new ElementConverter.ConsumedElement[0];
                ec.outputElements = new ElementConverter.OutputElement[0];
                ec.enabled = false;
            }

            go.AddOrGet<DualElectrolyzerController>();
        }
    }

    // Allow Electrolyzer's ConduitConsumer to accept BOTH Water and Brine (rejecting SaltWater & others).
    [HarmonyPatch(typeof(ConduitConsumer), "Consume")]
    public static class ConduitConsumer_Consume_DualElectrolyzer_Patch
    {
        public static void Prefix(ConduitConsumer __instance, ConduitFlow conduit_mgr, out Tag __state)
        {
            __state = default;
            if (__instance == null || conduit_mgr == null || __instance.conduitType != ConduitType.Liquid)
            {
                return;
            }
            if (__instance.GetComponent<DualElectrolyzerController>() == null)
            {
                return;
            }
            Building b = __instance.GetComponent<Building>();
            if (b == null) return;
            int cell = b.GetUtilityInputCell();
            if (!Grid.IsValidCell(cell)) return;

            ConduitFlow.ConduitContents contents = conduit_mgr.GetContents(cell);
            if (contents.element == SimHashes.Brine || contents.element == SimHashes.Water)
            {
                __state = __instance.capacityTag;
                __instance.capacityTag = contents.element.CreateTag();
            }
        }

        public static void Finalizer(ConduitConsumer __instance, Tag __state)
        {
            if (__instance != null && __state.IsValid)
            {
                __instance.capacityTag = __state;
            }
        }
    }

    [HarmonyPatch(typeof(ChemicalRefineryConfig), nameof(ChemicalRefineryConfig.ConfigureBuildingTemplate))]
    public static class ChemicalRefineryConfig_ConfigureBuildingTemplate_NaOH_Patch
    {
        public static void Postfix()
        {
            ComplexRecipe.RecipeElement[] inputs =
            {
                new ComplexRecipe.RecipeElement(SimHashes.Water.CreateTag(), 74.74f),
                new ComplexRecipe.RecipeElement(ChlorAlkaliElements.SodiumHydroxideTag, 25.26f)
            };
            ComplexRecipe.RecipeElement[] outputs =
            {
                new ComplexRecipe.RecipeElement(
                    ChlorAlkaliElements.SodiumHydroxideSolutionTag,
                    100f,
                    ComplexRecipe.RecipeElement.TemperatureOperation.AverageTemperature,
                    storeElement: true)
            };
            string id = ComplexRecipeManager.MakeRecipeID("ChemicalRefinery", inputs, outputs);
            if (ComplexRecipeManager.Get().GetRecipe(id) == null)
            {
                new ComplexRecipe(id, inputs, outputs)
                {
                    time = 40f,
                    description = Strings.Get("STRINGS.BUILDINGS.PREFABS.CHEMICALREFINERY.NAOH_RECIPE_DESCRIPTION"),
                    nameDisplay = ComplexRecipe.RecipeNameDisplay.Result,
                    fabricators = new List<Tag> { TagManager.Create("ChemicalRefinery") }
                };
            }
        }
    }
}
