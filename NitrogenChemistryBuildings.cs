using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace OniUtils
{
    /// <summary>
    /// Adds building recipes for the nitrogen / urea / ammonium chemistry chain:
    ///   1. CraftingTable ("工作台"):
    ///        - 50 kg Urea + 50 kg Refined Phosphorus -&gt; 100 kg Fertilizer (mass lossless)
    ///   2. ChemicalRefinery ("固液接触器"):
    ///        - Urea + NaOH(25.26%) -&gt; Na2CO3(s, drop) + AmmoniaWater(25%, store) + Water(store)  [Contactor-only]
    ///        - NH4Cl + NaOH(25.26%) -&gt; AmmoniaWater(25%, store) + Brine(30%, store) + Salt(s, drop)
    ///        - (NH4)2SO4 + NaOH(25.26%) -&gt; AmmoniaWater(25%, store) + Water(store) + Na2SO4(s, drop)
    /// </summary>
    public static class NitrogenChemistryBuildings
    {
        public static void RegisterStrings()
        {
            Strings.Add("STRINGS.BUILDINGS.PREFABS.CRAFTINGTABLE.UREA_FERTILIZER_DESC",
                "将尿素与精炼磷按等质量混合压制为肥料，全程无质量损失。");

            Strings.Add("STRINGS.BUILDINGS.PREFABS.CHEMICALREFINERY.UREA_NAOH_DESC",
                "尿素与氢氧化钠溶液发生碱性水解，生成 25% 氨水、水与碳酸钠沉淀。");
            Strings.Add("STRINGS.BUILDINGS.PREFABS.CHEMICALREFINERY.NH4CL_NAOH_DESC",
                "氯化铵与氢氧化钠溶液置换生成 25% 氨水、浓盐水并析出少量盐。");
            Strings.Add("STRINGS.BUILDINGS.PREFABS.CHEMICALREFINERY.NH42SO4_NAOH_DESC",
                "硫酸铵与氢氧化钠溶液置换生成 25% 氨水、水与硫酸钠沉淀。");
        }

        private static void AddRecipe(string fabricatorId, ComplexRecipe.RecipeElement[] inputs, ComplexRecipe.RecipeElement[] outputs, float time, string descKey)
        {
            string id = ComplexRecipeManager.MakeRecipeID(fabricatorId, inputs, outputs);
            if (fabricatorId == "ChemicalRefinery")
            {
                CalciumCarbonateBuildings.ContactorCustomRecipeIds.Add(id);
            }
            if (ComplexRecipeManager.Get().GetRecipe(id) == null)
            {
                new ComplexRecipe(id, inputs, outputs)
                {
                    time = time,
                    description = Strings.Get(descKey),
                    nameDisplay = ComplexRecipe.RecipeNameDisplay.IngredientToResult,
                    fabricators = new List<Tag> { TagManager.Create(fabricatorId) }
                };
            }
        }

        internal static void RegisterCraftingTableRecipes()
        {
            var avg = ComplexRecipe.RecipeElement.TemperatureOperation.AverageTemperature;

            AddRecipe(
                "CraftingTable",
                new[]
                {
                    new ComplexRecipe.RecipeElement(NitrogenChemistryElements.UreaTag, 50f),
                    new ComplexRecipe.RecipeElement(SimHashes.Phosphorus.CreateTag(), 50f)
                },
                new[]
                {
                    new ComplexRecipe.RecipeElement(SimHashes.Fertilizer.CreateTag(), 100f, avg)
                },
                20f,
                "STRINGS.BUILDINGS.PREFABS.CRAFTINGTABLE.UREA_FERTILIZER_DESC");
        }

        internal static void RegisterContactorRecipes()
        {
            var avg = ComplexRecipe.RecipeElement.TemperatureOperation.AverageTemperature;

            // 1. Urea + 2 NaOH(25.26%) -> Na2CO3(s, drop) + AmmoniaWater(25%, store) + Water(store) [Contactor-only]
            const float ureaKg = 100f;
            float naohForUrea = ureaKg * NitrogenChemistryReactions.NaOHAqPerUrea;
            float na2co3Out = ureaKg * NitrogenChemistryReactions.Na2CO3PerUrea;
            float nh3AqOut = ureaKg * NitrogenChemistryReactions.NH3AqPerUrea;
            float waterOut = ureaKg * NitrogenChemistryReactions.WaterOutPerUrea;
            AddRecipe(
                "ChemicalRefinery",
                new[]
                {
                    new ComplexRecipe.RecipeElement(NitrogenChemistryElements.UreaTag, ureaKg),
                    new ComplexRecipe.RecipeElement(ChlorAlkaliElements.SodiumHydroxideSolutionTag, naohForUrea)
                },
                new[]
                {
                    new ComplexRecipe.RecipeElement(CalciumCarbonateElements.SodiumCarbonateTag, na2co3Out, avg, storeElement: false),
                    new ComplexRecipe.RecipeElement(NitrogenChemistryElements.AmmoniaWaterTag, nh3AqOut, avg, storeElement: true),
                    new ComplexRecipe.RecipeElement(SimHashes.Water.CreateTag(), waterOut, avg, storeElement: true)
                },
                30f,
                "STRINGS.BUILDINGS.PREFABS.CHEMICALREFINERY.UREA_NAOH_DESC");

            // 2. NH4Cl(s) + NaOH(25.26%) -> AmmoniaWater(25%, store) + Brine(30%, store) + Salt(s, drop)
            const float naohBatch = 100f;
            AddRecipe(
                "ChemicalRefinery",
                new[]
                {
                    new ComplexRecipe.RecipeElement(NitrogenChemistryElements.AmmoniumChlorideTag, naohBatch * NitrogenChemistryReactions.NH4ClPerNaOHAq),
                    new ComplexRecipe.RecipeElement(ChlorAlkaliElements.SodiumHydroxideSolutionTag, naohBatch)
                },
                new[]
                {
                    new ComplexRecipe.RecipeElement(NitrogenChemistryElements.AmmoniaWaterTag, naohBatch * NitrogenChemistryReactions.NH3AqPerNaOHAq, avg, storeElement: true),
                    new ComplexRecipe.RecipeElement(SimHashes.Brine.CreateTag(), naohBatch * NitrogenChemistryReactions.BrinePerNaOHAqNH4Cl, avg, storeElement: true),
                    new ComplexRecipe.RecipeElement(SimHashes.Salt.CreateTag(), naohBatch * NitrogenChemistryReactions.SaltPrecipPerNaOHAqNH4Cl, avg, storeElement: false)
                },
                30f,
                "STRINGS.BUILDINGS.PREFABS.CHEMICALREFINERY.NH4CL_NAOH_DESC");

            // 3. (NH4)2SO4(s) + 2 NaOH(25.26%) -> AmmoniaWater(25%, store) + Water(store) + Na2SO4(s, drop)
            AddRecipe(
                "ChemicalRefinery",
                new[]
                {
                    new ComplexRecipe.RecipeElement(NitrogenChemistryElements.AmmoniumSulfateTag, naohBatch * NitrogenChemistryReactions.AmmSulfatePerNaOHAq),
                    new ComplexRecipe.RecipeElement(ChlorAlkaliElements.SodiumHydroxideSolutionTag, naohBatch)
                },
                new[]
                {
                    new ComplexRecipe.RecipeElement(NitrogenChemistryElements.AmmoniaWaterTag, naohBatch * NitrogenChemistryReactions.NH3AqPerNaOHAq, avg, storeElement: true),
                    new ComplexRecipe.RecipeElement(SimHashes.Water.CreateTag(), naohBatch * NitrogenChemistryReactions.WaterOutPerNaOHAqAmmSulfate, avg, storeElement: true),
                    new ComplexRecipe.RecipeElement(ChlorAlkaliElements.SodiumSulfateTag, naohBatch * NitrogenChemistryReactions.Na2SO4PerNaOHAqAmmSulfate, avg, storeElement: false)
                },
                30f,
                "STRINGS.BUILDINGS.PREFABS.CHEMICALREFINERY.NH42SO4_NAOH_DESC");
        }
    }

    [HarmonyPatch(typeof(Localization), nameof(Localization.Initialize))]
    public static class Localization_Initialize_NitrogenBuildings_Patch
    {
        public static void Postfix()
        {
            NitrogenChemistryBuildings.RegisterStrings();
        }
    }

    [HarmonyPatch(typeof(Db), nameof(Db.Initialize))]
    public static class Db_Initialize_NitrogenBuildings_Patch
    {
        public static void Postfix()
        {
            NitrogenChemistryBuildings.RegisterStrings();
        }
    }

    [HarmonyPatch(typeof(CraftingTableConfig), nameof(CraftingTableConfig.ConfigureBuildingTemplate))]
    public static class CraftingTableConfig_ConfigureBuildingTemplate_Nitrogen_Patch
    {
        public static void Postfix()
        {
            NitrogenChemistryBuildings.RegisterCraftingTableRecipes();
        }
    }

    [HarmonyPatch(typeof(ChemicalRefineryConfig), nameof(ChemicalRefineryConfig.ConfigureBuildingTemplate))]
    public static class ChemicalRefineryConfig_ConfigureBuildingTemplate_Nitrogen_Patch
    {
        public static void Postfix()
        {
            NitrogenChemistryBuildings.RegisterContactorRecipes();
        }
    }
}
