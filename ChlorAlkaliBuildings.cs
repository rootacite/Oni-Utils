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
    ///          - Cl2  + H2SO3  -> LiquidSulfurTrioxide + HCl(g) (Cl2 + H2SO3 -> 2 HCl + SO3)
    ///          - Cl2  + NaOHaq -> Brine + BleachStone(s)
    ///          - HCl  + Water  -> HydrochloricAcid (20.2 wt% azeotrope)
    ///          - HCl  + NaOHaq -> Brine
    ///          - CO2  + NaOHaq -> SodiumCarbonateSolution (29.385 wt%)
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
            string desc = "将气体溶于液体。气液不匹配时会暂停运行。";
            string effect =
                "支持的反应配方：\n" +
                "• 二氧化碳 + 水 → 污染水\n" +
                "• 二氧化硫 + 水 → 亚硫酸\n" +
                "• 氧气 + 亚硫酸 → 硫酸\n" +
                "• 氯气 + 水 → 氯水\n" +
                "• 氯气 + 亚硫酸 → 液态三氧化硫（16.9–44.9 °C）+ 氯化氢\n" +
                "• 氯气 + 氢氧化钠溶液 → 浓盐水 + 水 + 漂白石\n" +
                "• 氯化氢 + 水 → 盐酸\n" +
                "• 氯化氢 + 氢氧化钠溶液 → 浓盐水（放热）\n" +
                "• 二氧化碳 + 氢氧化钠溶液 → 碳酸钠溶液\n" +
                "• 三氧化硫 + 水 → 硫酸\n" +
                "• 二氧化硫 + 氢氧化钠溶液 → 水 + 亚硫酸钠\n" +
                "• 三氧化硫 + 氢氧化钠溶液 → 水 + 硫酸钠\n" +
                "• 二氧化硫 + 碳酸钠溶液 → 水 + 亚硫酸钠 + 二氧化碳\n" +
                "• 三氧化硫 + 碳酸钠溶液 → 水 + 硫酸钠 + 二氧化碳\n" +
                "• 氯化氢 + 碳酸钠溶液 → 浓盐水 + 二氧化碳\n" +
                "• 氨气 + 水 → 氨水\n" +
                "• 氨气 + 盐酸 → 水 + 氯化铵\n" +
                "• 氯化氢 + 氨水 → 水 + 氯化铵\n" +
                "• 氨气 + 硫酸 → 硫酸铵\n" +
                "• 三氧化硫 + 氨水 → 水 + 硫酸铵\n" +
                "• 氰化氢 + 氢氧化钠溶液 → 水 + 氰化钠\n" +
                "• 二氧化硫/三氧化硫/氯化氢/氨气 + 污染水 → 对应酸碱 + 泥土";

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
                // 5. Cl2 + H2SO3 -> 2 HCl(g) + SO3(l) (liquid SO3 bursts pipes outside 16.9~44.9 °C natively; HCl vents above)
                new ScrubberRecipe
                {
                    GasIn = SimHashes.ChlorineGas, GasRate = ChlorAlkaliReactions.Cl2PerH2SO3,
                    LiquidIn = SulfurChemistryElements.SulfurousAcidHash, LiquidInRate = 1.000f,
                    LiquidOut = SulfurChemistryElements.LiquidSulfurTrioxideHash, LiquidOutRate = ChlorAlkaliReactions.SO3PerH2SO3Cl2,
                    GasOut1 = ChlorAlkaliElements.HydrogenChlorideHash, GasOut1Rate = ChlorAlkaliReactions.HClPerH2SO3Cl2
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
                },
                // 9. CO2 + 2 NaOH(25.26%) -> Na2CO3(29.385 wt%)
                new ScrubberRecipe
                {
                    GasIn = SimHashes.CarbonDioxide, GasRate = CalciumCarbonateReactions.CO2PerNaOHAq,
                    LiquidIn = ChlorAlkaliElements.SodiumHydroxideSolutionHash, LiquidInRate = 1.000f,
                    LiquidOut = CalciumCarbonateElements.SodiumCarbonateSolutionHash, LiquidOutRate = 1.000f + CalciumCarbonateReactions.CO2PerNaOHAq
                },
                // 10. SO3(g) + H2O -> H2SO4
                new ScrubberRecipe
                {
                    GasIn = SulfurChemistryElements.SulfurTrioxideHash, GasRate = 1.000f,
                    LiquidIn = SimHashes.Water, LiquidInRate = SulfurChemistryReactions.WaterPerSO3,
                    LiquidOut = SulfurChemistryElements.SulfuricAcidHash, LiquidOutRate = 1.000f + SulfurChemistryReactions.WaterPerSO3
                },
                // 11. SO2(g) + 2 NaOH(25.26%) -> Water + Na2SO3(s)
                new ScrubberRecipe
                {
                    GasIn = SulfurChemistryElements.SulfurDioxideHash, GasRate = CalciumCarbonateReactions.SO2PerNaOHAq,
                    LiquidIn = ChlorAlkaliElements.SodiumHydroxideSolutionHash, LiquidInRate = 1.000f,
                    LiquidOut = SimHashes.Water, LiquidOutRate = CalciumCarbonateReactions.WaterOutPerNaOHAqSO2,
                    SolidOut = ChlorAlkaliElements.SodiumSulfiteHash, SolidOutRate = CalciumCarbonateReactions.Na2SO3PerNaOHAqSO2
                },
                // 12. SO3(g) + 2 NaOH(25.26%) -> Water + Na2SO4(s)
                new ScrubberRecipe
                {
                    GasIn = SulfurChemistryElements.SulfurTrioxideHash, GasRate = CalciumCarbonateReactions.SO3PerNaOHAq,
                    LiquidIn = ChlorAlkaliElements.SodiumHydroxideSolutionHash, LiquidInRate = 1.000f,
                    LiquidOut = SimHashes.Water, LiquidOutRate = CalciumCarbonateReactions.WaterOutPerNaOHAqSO3,
                    SolidOut = ChlorAlkaliElements.SodiumSulfateHash, SolidOutRate = CalciumCarbonateReactions.Na2SO4PerNaOHAqSO3
                },
                // 13. SO2(g) + Na2CO3(29.385%) -> Water + Na2SO3(s) + CO2(g)
                new ScrubberRecipe
                {
                    GasIn = SulfurChemistryElements.SulfurDioxideHash, GasRate = CalciumCarbonateReactions.SO2PerNa2CO3Aq,
                    LiquidIn = CalciumCarbonateElements.SodiumCarbonateSolutionHash, LiquidInRate = 1.000f,
                    LiquidOut = SimHashes.Water, LiquidOutRate = CalciumCarbonateReactions.WaterOutPerNa2CO3AqSO2,
                    SolidOut = ChlorAlkaliElements.SodiumSulfiteHash, SolidOutRate = CalciumCarbonateReactions.Na2SO3PerNa2CO3AqSO2,
                    GasOut1 = SimHashes.CarbonDioxide, GasOut1Rate = CalciumCarbonateReactions.CO2PerNa2CO3AqSO2
                },
                // 14. SO3(g) + Na2CO3(29.385%) -> Water + Na2SO4(s) + CO2(g)
                new ScrubberRecipe
                {
                    GasIn = SulfurChemistryElements.SulfurTrioxideHash, GasRate = CalciumCarbonateReactions.SO3PerNa2CO3Aq,
                    LiquidIn = CalciumCarbonateElements.SodiumCarbonateSolutionHash, LiquidInRate = 1.000f,
                    LiquidOut = SimHashes.Water, LiquidOutRate = CalciumCarbonateReactions.WaterOutPerNa2CO3AqSO3,
                    SolidOut = ChlorAlkaliElements.SodiumSulfateHash, SolidOutRate = CalciumCarbonateReactions.Na2SO4PerNa2CO3AqSO3,
                    GasOut1 = SimHashes.CarbonDioxide, GasOut1Rate = CalciumCarbonateReactions.CO2PerNa2CO3AqSO3
                },
                // 15. 2 HCl(g) + Na2CO3(29.385%) -> Brine(30%) + CO2(g)
                new ScrubberRecipe
                {
                    GasIn = ChlorAlkaliElements.HydrogenChlorideHash, GasRate = CalciumCarbonateReactions.HClGasPerNa2CO3Aq,
                    LiquidIn = CalciumCarbonateElements.SodiumCarbonateSolutionHash, LiquidInRate = 1.000f,
                    LiquidOut = SimHashes.Brine, LiquidOutRate = CalciumCarbonateReactions.BrineOutPerNa2CO3AqHCl,
                    GasOut1 = SimHashes.CarbonDioxide, GasOut1Rate = CalciumCarbonateReactions.CO2PerNa2CO3AqHCl
                },
                // 16. NH3(g) + H2O -> AmmoniaWater(25%)
                new ScrubberRecipe
                {
                    GasIn = NitrogenChemistryElements.AmmoniaHash, GasRate = NitrogenChemistryReactions.NH3PerWater,
                    LiquidIn = SimHashes.Water, LiquidInRate = 1.000f,
                    LiquidOut = NitrogenChemistryElements.AmmoniaWaterHash, LiquidOutRate = 1.000f + NitrogenChemistryReactions.NH3PerWater
                },
                // 17. NH3(g) + HCl(aq, 20.2%) -> Water + NH4Cl(s)
                new ScrubberRecipe
                {
                    GasIn = NitrogenChemistryElements.AmmoniaHash, GasRate = NitrogenChemistryReactions.NH3GasPerHClAq,
                    LiquidIn = ChlorAlkaliElements.HydrochloricAcidHash, LiquidInRate = 1.000f,
                    LiquidOut = SimHashes.Water, LiquidOutRate = NitrogenChemistryReactions.WaterOutPerHClAqNH3,
                    SolidOut = NitrogenChemistryElements.AmmoniumChlorideHash, SolidOutRate = NitrogenChemistryReactions.NH4ClPerHClAq
                },
                // 18. HCl(g) + NH3(aq, 25%) -> Water + NH4Cl(s)
                new ScrubberRecipe
                {
                    GasIn = ChlorAlkaliElements.HydrogenChlorideHash, GasRate = NitrogenChemistryReactions.HClGasPerNH3Aq,
                    LiquidIn = NitrogenChemistryElements.AmmoniaWaterHash, LiquidInRate = 1.000f,
                    LiquidOut = SimHashes.Water, LiquidOutRate = NitrogenChemistryReactions.WaterOutPerNH3AqHClGas,
                    SolidOut = NitrogenChemistryElements.AmmoniumChlorideHash, SolidOutRate = NitrogenChemistryReactions.NH4ClPerNH3AqHClGas
                },
                // 19. 2 NH3(g) + H2SO4 -> (NH4)2SO4(s)
                new ScrubberRecipe
                {
                    GasIn = NitrogenChemistryElements.AmmoniaHash, GasRate = NitrogenChemistryReactions.NH3GasPerH2SO4,
                    LiquidIn = SulfurChemistryElements.SulfuricAcidHash, LiquidInRate = 1.000f,
                    LiquidOut = SimHashes.Vacuum, LiquidOutRate = 0f,
                    SolidOut = NitrogenChemistryElements.AmmoniumSulfateHash, SolidOutRate = NitrogenChemistryReactions.AmmSulfatePerH2SO4
                },
                // 20. SO3(g) + 2 NH3(aq, 25%) -> Water + (NH4)2SO4(s)
                new ScrubberRecipe
                {
                    GasIn = SulfurChemistryElements.SulfurTrioxideHash, GasRate = 1.000f / NitrogenChemistryReactions.NH3AqPerSO3,
                    LiquidIn = NitrogenChemistryElements.AmmoniaWaterHash, LiquidInRate = 1.000f,
                    LiquidOut = SimHashes.Water, LiquidOutRate = NitrogenChemistryReactions.WaterOutPerSO3NH3Aq / NitrogenChemistryReactions.NH3AqPerSO3,
                    SolidOut = NitrogenChemistryElements.AmmoniumSulfateHash, SolidOutRate = NitrogenChemistryReactions.AmmSulfatePerSO3 / NitrogenChemistryReactions.NH3AqPerSO3
                },
                // 21. HCN(g) + NaOH(aq, 25.26%) -> Water + NaCN(s)
                new ScrubberRecipe
                {
                    GasIn = CyanideChemistryElements.HydrogenCyanideHash, GasRate = CyanideChemistryReactions.HCNPerNaOHAq,
                    LiquidIn = ChlorAlkaliElements.SodiumHydroxideSolutionHash, LiquidInRate = 1.000f,
                    LiquidOut = SimHashes.Water, LiquidOutRate = CyanideChemistryReactions.WaterOutPerNaOHAqHCN,
                    SolidOut = CyanideChemistryElements.SodiumCyanideHash, SolidOutRate = CyanideChemistryReactions.NaCNPerNaOHAq
                },
                // 22. SO2(g) + DirtyWater (95% H2O + 5% dry) -> SulfurousAcid + Dirt
                new ScrubberRecipe
                {
                    GasIn = SulfurChemistryElements.SulfurDioxideHash,
                    GasRate = SulfurChemistryReactions.DirtyWaterWaterFrac * SulfurChemistryReactions.SO2PerWater,
                    LiquidIn = SimHashes.DirtyWater, LiquidInRate = 1.000f,
                    LiquidOut = SulfurChemistryElements.SulfurousAcidHash,
                    LiquidOutRate = SulfurChemistryReactions.DirtyWaterWaterFrac * (1f + SulfurChemistryReactions.SO2PerWater),
                    SolidOut = SimHashes.Dirt, SolidOutRate = SulfurChemistryReactions.DirtyWaterDryMatterFrac
                },
                // 23. SO3(g) + DirtyWater -> SulfuricAcid + Dirt
                new ScrubberRecipe
                {
                    GasIn = SulfurChemistryElements.SulfurTrioxideHash,
                    GasRate = SulfurChemistryReactions.DirtyWaterWaterFrac * SulfurChemistryReactions.SO3PerWater,
                    LiquidIn = SimHashes.DirtyWater, LiquidInRate = 1.000f,
                    LiquidOut = SulfurChemistryElements.SulfuricAcidHash,
                    LiquidOutRate = SulfurChemistryReactions.DirtyWaterWaterFrac * (1f + SulfurChemistryReactions.SO3PerWater),
                    SolidOut = SimHashes.Dirt, SolidOutRate = SulfurChemistryReactions.DirtyWaterDryMatterFrac
                },
                // 24. HCl(g) + DirtyWater -> HydrochloricAcid + Dirt
                new ScrubberRecipe
                {
                    GasIn = ChlorAlkaliElements.HydrogenChlorideHash,
                    GasRate = SulfurChemistryReactions.DirtyWaterWaterFrac * ChlorAlkaliReactions.HClPerWater,
                    LiquidIn = SimHashes.DirtyWater, LiquidInRate = 1.000f,
                    LiquidOut = ChlorAlkaliElements.HydrochloricAcidHash,
                    LiquidOutRate = SulfurChemistryReactions.DirtyWaterWaterFrac * (1f + ChlorAlkaliReactions.HClPerWater),
                    SolidOut = SimHashes.Dirt, SolidOutRate = SulfurChemistryReactions.DirtyWaterDryMatterFrac
                },
                // 25. NH3(g) + DirtyWater -> AmmoniaWater(25%) + Dirt
                new ScrubberRecipe
                {
                    GasIn = NitrogenChemistryElements.AmmoniaHash,
                    GasRate = SulfurChemistryReactions.DirtyWaterWaterFrac * NitrogenChemistryReactions.NH3PerWater,
                    LiquidIn = SimHashes.DirtyWater, LiquidInRate = 1.000f,
                    LiquidOut = NitrogenChemistryElements.AmmoniaWaterHash,
                    LiquidOutRate = SulfurChemistryReactions.DirtyWaterWaterFrac * (1f + NitrogenChemistryReactions.NH3PerWater),
                    SolidOut = SimHashes.Dirt, SolidOutRate = SulfurChemistryReactions.DirtyWaterDryMatterFrac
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

            if (!SulfurChemistryElements.EnsureIndices() || !ChlorAlkaliElements.EnsureIndices()
                || !CalciumCarbonateElements.EnsureIndices() || !NitrogenChemistryElements.EnsureIndices()
                || !CyanideChemistryElements.EnsureIndices())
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
            if (r.LiquidOutRate > 0f && r.LiquidOut != SimHashes.Vacuum)
            {
                float liqOutMass = r.LiquidOutRate * dt * scale;
                outStorage.AddLiquid(r.LiquidOut, liqOutMass, outTemp, byte.MaxValue, 0, keep_zero_mass: false);
            }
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
        [MyCmpGet] private ConduitConsumer conduitConsumer = null;
        [MyCmpGet] private KSelectable selectable = null;
        [MyCmpGet] private Building building = null;

        private const float OutputTempK = 343.15f; // 70 °C (vanilla Electrolyzer)
        private const float WaterRateKgPerSec = 1.0f;
        private const float BrineRateKgPerSec = 3.0f; // Brine electrolysis runs 3x faster than Water
        private const float EmptyGraceSec = 0.6f;

        // 30% Brine electrolysis: 2 NaCl + 2 H2O -> 2 NaOH + H2 + Cl2
        // Per 1000 g Brine (300 g NaCl + 700 g H2O):
        //   5.17 g H2 + 181.99 g Cl2 + 812.84 g NaOH(25.26 wt%)
        private const float BrineH2Frac = 0.00517f;
        private const float BrineCl2Frac = 0.18199f;
        private const float BrineNaOHAqFrac = 0.81284f;

        private bool isOverpressured;
        private float emptyTimer;
        private float stallWarnTimer;
        private bool loggedStallWarning;
        private System.Func<int, bool> overPressureFn;

        protected override void OnSpawn()
        {
            base.OnSpawn();
            overPressureFn = c => Grid.Mass[c] > (electrolyzer != null ? electrolyzer.maxMass : 1.8f);
        }

        protected override void OnCleanUp()
        {
            SetOverpressured(false);
            base.OnCleanUp();
        }

        public void Sim200ms(float dt)
        {
            if (storage == null || operational == null || electrolyzer == null || !operational.IsOperational)
            {
                SetOverpressured(false);
                emptyTimer = 0f;
                stallWarnTimer = 0f;
                operational?.SetActive(false);
                return;
            }
            if (!SulfurChemistryElements.EnsureIndices() || !ChlorAlkaliElements.EnsureIndices()
                || !CalciumCarbonateElements.EnsureIndices() || !NitrogenChemistryElements.EnsureIndices()
                || !CyanideChemistryElements.EnsureIndices())
            {
                SetOverpressured(false);
                operational.SetActive(false);
                return;
            }

            int baseCell = Grid.PosToCell(transform.GetPosition());
            int emitCell = Grid.OffsetCell(baseCell, electrolyzer.emissionOffset);
            if (overPressureFn == null)
            {
                overPressureFn = c => Grid.Mass[c] > (electrolyzer != null ? electrolyzer.maxMass : 1.8f);
            }
            // Match vanilla Electrolyzer.RoomForPressure exactly (stop_at_liquid: true enables standard Hydra SPOMs).
            bool blocked = !Grid.IsValidCell(emitCell)
                || FloodFill.Any(overPressureFn, emitCell, new FloodFill.MaxDepth(3), stop_at_solid: true, stop_at_liquid: true);
            SetOverpressured(blocked);
            if (blocked)
            {
                emptyTimer = 0f;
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
                UpdateConduitInputRate(null);
                if (storage.MassStored() >= 1.9f && !loggedStallWarning)
                {
                    stallWarnTimer += dt;
                    if (stallWarnTimer >= 3f)
                    {
                        loggedStallWarning = true;
                        string contents = storage.items.Count > 0 && storage.items[0] != null
                            ? storage.items[0].name + ":" + (storage.items[0].GetComponent<PrimaryElement>()?.Mass ?? 0f)
                            : "empty";
                        Debug.LogWarning($"[Oni-Utils] DualElectrolyzer stalled with full storage ({storage.MassStored():F2} kg, first={contents}, emitMass={(Grid.IsValidCell(emitCell) ? Grid.Mass[emitCell] : -1f):F2}).");
                    }
                }
                else
                {
                    stallWarnTimer = 0f;
                }

                // Avoid cutting the active animation on the brief refill gap between 1 s conduit ticks.
                if (conduitConsumer != null && conduitConsumer.IsSatisfied && emptyTimer < EmptyGraceSec)
                {
                    emptyTimer += dt;
                    return;
                }
                operational.SetActive(false);
                return;
            }

            emptyTimer = 0f;
            stallWarnTimer = 0f;
            loggedStallWarning = false;

            UpdateConduitInputRate(liq);
            float rateKgPerSec = liq.ElementID == SimHashes.Brine ? BrineRateKgPerSec : WaterRateKgPerSec;
            float consume = Mathf.Min(liq.Mass, rateKgPerSec * dt);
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
                // Leak NaOH solution directly into a semi-permeable tile beneath the electrolyzer if present, else base cell (0,0).
                int leakCell = SemiPermeableTileManager.RedirectBuildingWideLiquidEmitCell(baseCell, 2, ChlorAlkaliElements.SodiumHydroxideSolutionHash);
                if (DebugHandler.enabled && leakCell == baseCell && (SemiPermeableTileManager.IsSemiPermeableTile(Grid.CellBelow(baseCell)) || SemiPermeableTileManager.IsSemiPermeableTile(Grid.CellBelow(Grid.OffsetCell(baseCell, new CellOffset(1, 0))))))
                {
                    int b0 = Grid.CellBelow(baseCell);
                    int b1 = Grid.CellBelow(Grid.OffsetCell(baseCell, new CellOffset(1, 0)));
                    int w = Grid.WidthInCells;
                    string e0 = Grid.IsValidCell(b0) && Grid.Element[b0] != null ? Grid.Element[b0].id.ToString() : "invalid";
                    string e1 = Grid.IsValidCell(b1) && Grid.Element[b1] != null ? Grid.Element[b1].id.ToString() : "invalid";
                    Debug.Log($"[Oni-Utils][SemiPermDebug] DualElectrolyzer FAILED redirect to below! base=({baseCell % w},{baseCell / w}) b0=({b0 % w},{b0 / w}):{e0}={Grid.Mass[b0]:F3}kg(semi={SemiPermeableTileManager.IsSemiPermeableTile(b0)}) b1=({b1 % w},{b1 / w}):{e1}={Grid.Mass[b1]:F3}kg(semi={SemiPermeableTileManager.IsSemiPermeableTile(b1)})");
                }
                SimMessages.AddRemoveSubstance(leakCell, ChlorAlkaliElements.SodiumHydroxideSolutionHash, CellEventLogger.Instance.ExhaustSimUpdate, consume * BrineNaOHAqFrac, outTemp, byte.MaxValue, 0);
            }

            electrolyzer.UpdateMeter();
            operational.SetActive(true);
        }

        private void UpdateConduitInputRate(PrimaryElement currentLiq)
        {
            if (conduitConsumer == null)
            {
                return;
            }

            bool wantsBrineRate = currentLiq != null && currentLiq.ElementID == SimHashes.Brine;
            if (!wantsBrineRate && building != null)
            {
                ConduitFlow liquidFlow = Conduit.GetFlowManager(ConduitType.Liquid);
                if (liquidFlow != null)
                {
                    ConduitFlow.ConduitContents pipeContents = liquidFlow.GetContents(building.GetUtilityInputCell());
                    wantsBrineRate = pipeContents.mass > 0.001f && pipeContents.element == SimHashes.Brine;
                }
            }

            float targetRate = wantsBrineRate ? BrineRateKgPerSec : WaterRateKgPerSec;
            if (Mathf.Abs(conduitConsumer.consumptionRate - targetRate) > 0.01f)
            {
                conduitConsumer.consumptionRate = targetRate;
            }
        }

        private void SetOverpressured(bool value)
        {
            if (isOverpressured == value) return;
            isOverpressured = value;
            if (selectable != null && Db.Get() != null && Db.Get().BuildingStatusItems != null)
            {
                selectable.ToggleStatusItem(Db.Get().BuildingStatusItems.PressureOk, value);
            }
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

    // Prevent vanilla Electrolyzer.States from fighting DualElectrolyzerController over SetActive and PressureOk
    // (since ElementConverter is emptied and disabled). Keeps storage meter updates intact.
    [HarmonyPatch(typeof(Electrolyzer.States), nameof(Electrolyzer.States.InitializeStates))]
    public static class Electrolyzer_States_InitializeStates_Dual_Patch
    {
        public static bool Prefix(Electrolyzer.States __instance, out StateMachine.BaseState default_state)
        {
            default_state = __instance.root;
            __instance.root.EventHandler(GameHashes.OnStorageChange, smi => smi.master.UpdateMeter());
            return false;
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
