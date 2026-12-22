using System.Collections.Generic;
using HarmonyLib;
using STRINGS;
using UnityEngine;

namespace OniUtils
{
    public static class MetalRefineryGraphiteRecipe
    {
        public const float InputRefinedCarbonKg = 100f;
        public const float OutputGraphiteKg = 1f;
        public const float OutputCoalKg = 99f;
        public const float RecipeTimeSeconds = 200f;
        public const float IronReferenceMassKg = 100f;

        public static string RecipeId { get; internal set; }

        public static bool IsGraphiteRecipe(ComplexRecipe recipe)
        {
            return recipe != null && !string.IsNullOrEmpty(RecipeId) && recipe.id == RecipeId;
        }

        public static float CalculateIronEquivalentHeatKdtu(float outputTemperature)
        {
            Element iron = ElementLoader.FindElementByHash(SimHashes.Iron);
            if (iron == null)
            {
                return 0f;
            }

            return 0f - GameUtil.CalculateEnergyDeltaForElementChange(
                iron.specificHeatCapacity,
                IronReferenceMassKg,
                iron.highTemp,
                outputTemperature);
        }
    }

    [HarmonyPatch(typeof(MetalRefineryConfig), nameof(MetalRefineryConfig.ConfigureBuildingTemplate))]
    public static class MetalRefineryConfig_ConfigureBuildingTemplate_Patch
    {
        public static void Postfix()
        {
            Element refinedCarbon = ElementLoader.FindElementByHash(SimHashes.RefinedCarbon);
            Element graphite = ElementLoader.FindElementByHash(SimHashes.Graphite);
            Element coal = ElementLoader.FindElementByHash(SimHashes.Carbon);
            if (refinedCarbon == null || graphite == null || coal == null)
            {
                Debug.LogWarning("[Oni-Utils] Failed to register RefinedCarbon -> Graphite + Coal recipe: element not found.");
                return;
            }

            var ingredients = new ComplexRecipe.RecipeElement[]
            {
                new ComplexRecipe.RecipeElement(refinedCarbon.tag, MetalRefineryGraphiteRecipe.InputRefinedCarbonKg)
            };
            var results = new ComplexRecipe.RecipeElement[]
            {
                new ComplexRecipe.RecipeElement(
                    graphite.tag,
                    MetalRefineryGraphiteRecipe.OutputGraphiteKg,
                    ComplexRecipe.RecipeElement.TemperatureOperation.AverageTemperature),
                new ComplexRecipe.RecipeElement(
                    coal.tag,
                    MetalRefineryGraphiteRecipe.OutputCoalKg,
                    ComplexRecipe.RecipeElement.TemperatureOperation.AverageTemperature)
            };

            string recipeId = ComplexRecipeManager.MakeRecipeID(MetalRefineryConfig.ID, ingredients, results);
            MetalRefineryGraphiteRecipe.RecipeId = recipeId;

            if (ComplexRecipeManager.Get().GetRecipe(recipeId) != null)
            {
                return;
            }

            new ComplexRecipe(recipeId, ingredients, results)
            {
                time = MetalRefineryGraphiteRecipe.RecipeTimeSeconds,
                nameDisplay = ComplexRecipe.RecipeNameDisplay.IngredientToResult,
                description = string.Format(
                    STRINGS.BUILDINGS.PREFABS.METALREFINERY.RECIPE_DESCRIPTION,
                    graphite.name,
                    refinedCarbon.name),
                fabricators = new List<Tag> { TagManager.Create(MetalRefineryConfig.ID) }
            };
        }
    }

    [HarmonyPatch(typeof(LiquidCooledRefinery), "SpawnOrderProduct")]
    public static class LiquidCooledRefinery_SpawnOrderProduct_Patch
    {
        public static void Prefix(LiquidCooledRefinery __instance, ComplexRecipe recipe, out float __state)
        {
            __state = -1f;
            if (!MetalRefineryGraphiteRecipe.IsGraphiteRecipe(recipe) || recipe.results == null || recipe.results.Length == 0)
            {
                return;
            }

            Element graphite = ElementLoader.FindElementByHash(SimHashes.Graphite);
            if (graphite == null)
            {
                return;
            }

            float graphiteOutputMass = recipe.results[0].amount;
            float graphiteEnergy = 0f - GameUtil.CalculateEnergyDeltaForElementChange(
                graphite.specificHeatCapacity,
                graphiteOutputMass,
                graphite.highTemp,
                __instance.outputTemperature);
            float targetEnergy = MetalRefineryGraphiteRecipe.CalculateIronEquivalentHeatKdtu(__instance.outputTemperature);

            if (graphiteEnergy > 1e-4f && targetEnergy > 0f)
            {
                __state = __instance.thermalFudge;
                __instance.thermalFudge = __state * (targetEnergy / graphiteEnergy);
            }
        }

        public static void Finalizer(LiquidCooledRefinery __instance, float __state)
        {
            if (__state >= 0f)
            {
                __instance.thermalFudge = __state;
            }
        }
    }

    [HarmonyPatch(typeof(LiquidCooledRefinery), nameof(LiquidCooledRefinery.AdditionalEffectsForRecipe))]
    public static class LiquidCooledRefinery_AdditionalEffectsForRecipe_Patch
    {
        public static void Postfix(LiquidCooledRefinery __instance, ComplexRecipe recipe, List<Descriptor> __result)
        {
            if (!MetalRefineryGraphiteRecipe.IsGraphiteRecipe(recipe)
                || __result == null
                || __result.Count == 0
                || recipe.results == null
                || recipe.results.Length == 0)
            {
                return;
            }

            float num = MetalRefineryGraphiteRecipe.CalculateIronEquivalentHeatKdtu(__instance.outputTemperature);
            if (num <= 0f)
            {
                return;
            }

            PrimaryElement primaryElement = __instance.inStorage.FindFirstWithMass(__instance.coolantTag);
            string format = STRINGS.UI.BUILDINGEFFECTS.TOOLTIPS.REFINEMENT_ENERGY_HAS_COOLANT;
            if (primaryElement == null)
            {
                primaryElement = Assets.GetPrefab(GameTags.Water).GetComponent<PrimaryElement>();
                format = STRINGS.UI.BUILDINGEFFECTS.TOOLTIPS.REFINEMENT_ENERGY_NO_COOLANT;
            }

            float temp = GameUtil.CalculateTemperatureChange(
                primaryElement.Element.specificHeatCapacity,
                __instance.minCoolantMass,
                num * __instance.thermalFudge);

            __result[__result.Count - 1] = new Descriptor(
                string.Format(STRINGS.UI.BUILDINGEFFECTS.REFINEMENT_ENERGY, GameUtil.GetFormattedJoules(num)),
                string.Format(
                    format,
                    GameUtil.GetFormattedJoules(num),
                    primaryElement.GetProperName(),
                    GameUtil.GetFormattedTemperature(
                        temp,
                        GameUtil.TimeSlice.None,
                        GameUtil.TemperatureInterpretation.Relative)));
        }
    }
}
