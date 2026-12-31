using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace OniUtils
{
    /// <summary>
    /// Building recipes &amp; vanilla nerfs for the cyanide / gold-cyanidation chain:
    ///   1. SupermaterialRefinery ("分子熔炉"):
    ///        - Methane bottle + Ammonia bottle -&gt; HCN bottle + Hydrogen bottle (CH4 + NH3 -&gt; HCN + 3 H2)
    ///   2. MetalRefinery ("金属精炼器"):
    ///        - Nerfs vanilla GoldAmalgam -&gt; Gold from 100 kg down to 20 kg (-80% efficiency).
    ///        - Adds cyanidation recipe: 99 kg GoldAmalgam + 1 kg SodiumCyanide -&gt; 99 kg Gold (lossless).
    ///   3. RockCrusher ("碎石机"):
    ///        - Nerfs vanilla GoldAmalgam -&gt; Gold + Sand from 50 kg Gold down to 10 kg Gold (-80% efficiency).
    ///        - No cyanidation recipe (only MetalRefinery supports SodiumCyanide leaching).
    /// </summary>
    public static class CyanideChemistryBuildings
    {
        public static void RegisterStrings()
        {
            Strings.Add("STRINGS.BUILDINGS.PREFABS.SUPERMATERIALREFINERY.HCN_RECIPE_DESC",
                "使用天然气与氨气气瓶在高温催化下合成氰化氢与氢气，产物以气瓶形式掉落。");
            Strings.Add("STRINGS.BUILDINGS.PREFABS.METALREFINERY.GOLD_CYANIDATION_DESC",
                "以 1 千克氰化钠浸出 99 千克金汞齐，可无损提取 99 千克金。");
        }

        internal static void RegisterMolecularForgeRecipe()
        {
            const float ch4Kg = 16.0425f;
            float nh3Kg = ch4Kg * CyanideChemistryReactions.NH3PerCH4;
            float hcnKg = ch4Kg * CyanideChemistryReactions.HCNPerCH4;
            float h2Kg = ch4Kg * CyanideChemistryReactions.H2PerCH4;

            var avg = ComplexRecipe.RecipeElement.TemperatureOperation.AverageTemperature;
            ComplexRecipe.RecipeElement[] inputs =
            {
                new ComplexRecipe.RecipeElement(SimHashes.Methane.CreateTag(), ch4Kg),
                new ComplexRecipe.RecipeElement(NitrogenChemistryElements.AmmoniaTag, nh3Kg)
            };
            // Gas elements produced by ComplexFabricator drop as gas bottles in world (storeElement: false).
            ComplexRecipe.RecipeElement[] outputs =
            {
                new ComplexRecipe.RecipeElement(CyanideChemistryElements.HydrogenCyanideTag, hcnKg, avg, storeElement: false),
                new ComplexRecipe.RecipeElement(SimHashes.Hydrogen.CreateTag(), h2Kg, avg, storeElement: false)
            };

            string id = ComplexRecipeManager.MakeRecipeID("SupermaterialRefinery", inputs, outputs);
            if (ComplexRecipeManager.Get().GetRecipe(id) == null)
            {
                new ComplexRecipe(id, inputs, outputs)
                {
                    time = 40f,
                    description = Strings.Get("STRINGS.BUILDINGS.PREFABS.SUPERMATERIALREFINERY.HCN_RECIPE_DESC"),
                    nameDisplay = ComplexRecipe.RecipeNameDisplay.IngredientToResult,
                    fabricators = new List<Tag> { TagManager.Create("SupermaterialRefinery") }
                };
            }
        }

        internal static void PatchGoldRefining(string fabricatorId, bool isRockCrusher)
        {
            Tag goldAmalgamTag = SimHashes.GoldAmalgam.CreateTag();
            Tag goldTag = SimHashes.Gold.CreateTag();
            List<ComplexRecipe> recipes = ComplexRecipeManager.Get().recipes;
            if (recipes != null)
            {
                for (int i = 0; i < recipes.Count; i++)
                {
                    ComplexRecipe r = recipes[i];
                    if (r == null || r.fabricators == null || !r.fabricators.Contains(fabricatorId)) continue;
                    if (r.ingredients == null || r.ingredients.Length != 1 || r.ingredients[0].material != goldAmalgamTag) continue;
                    if (r.results == null) continue;

                    for (int j = 0; j < r.results.Length; j++)
                    {
                        if (r.results[j].material == goldTag)
                        {
                            // -80% efficiency: MetalRefinery 100->20 kg, RockCrusher 50->10 kg
                            float targetGold = isRockCrusher ? 10f : 20f;
                            if (r.results[j].amount > targetGold + 0.1f)
                            {
                                r.results[j] = new ComplexRecipe.RecipeElement(goldTag, targetGold, r.results[j].temperatureOperation);
                            }
                        }
                    }
                }
            }

            if (isRockCrusher)
            {
                return;
            }

            // Lossless cyanidation recipe (MetalRefinery only): 99 kg GoldAmalgam + 1 kg SodiumCyanide -> 99 kg Gold
            var avg = ComplexRecipe.RecipeElement.TemperatureOperation.AverageTemperature;
            ComplexRecipe.RecipeElement[] cyanIn =
            {
                new ComplexRecipe.RecipeElement(goldAmalgamTag, 99f),
                new ComplexRecipe.RecipeElement(CyanideChemistryElements.SodiumCyanideTag, 1f)
            };
            ComplexRecipe.RecipeElement[] cyanOut =
            {
                new ComplexRecipe.RecipeElement(goldTag, 99f, avg)
            };

            string id = ComplexRecipeManager.MakeRecipeID(fabricatorId, cyanIn, cyanOut);
            if (ComplexRecipeManager.Get().GetRecipe(id) == null)
            {
                new ComplexRecipe(id, cyanIn, cyanOut)
                {
                    time = 40f,
                    description = Strings.Get("STRINGS.BUILDINGS.PREFABS.METALREFINERY.GOLD_CYANIDATION_DESC"),
                    nameDisplay = ComplexRecipe.RecipeNameDisplay.IngredientToResult,
                    fabricators = new List<Tag> { TagManager.Create(fabricatorId) }
                };
            }
        }
    }

    [HarmonyPatch(typeof(Localization), nameof(Localization.Initialize))]
    public static class Localization_Initialize_CyanideBuildings_Patch
    {
        public static void Postfix()
        {
            CyanideChemistryBuildings.RegisterStrings();
        }
    }

    [HarmonyPatch(typeof(Db), nameof(Db.Initialize))]
    public static class Db_Initialize_CyanideBuildings_Patch
    {
        public static void Postfix()
        {
            CyanideChemistryBuildings.RegisterStrings();
        }
    }

    [HarmonyPatch(typeof(SupermaterialRefineryConfig), nameof(SupermaterialRefineryConfig.ConfigureBuildingTemplate))]
    public static class SupermaterialRefineryConfig_HCN_Patch
    {
        public static void Postfix()
        {
            CyanideChemistryBuildings.RegisterMolecularForgeRecipe();
        }
    }

    [HarmonyPatch(typeof(MetalRefineryConfig), nameof(MetalRefineryConfig.ConfigureBuildingTemplate))]
    public static class MetalRefineryConfig_CyanideGold_Patch
    {
        public static void Postfix()
        {
            CyanideChemistryBuildings.PatchGoldRefining("MetalRefinery", isRockCrusher: false);
        }
    }

    [HarmonyPatch(typeof(RockCrusherConfig), nameof(RockCrusherConfig.ConfigureBuildingTemplate))]
    public static class RockCrusherConfig_CyanideGold_Patch
    {
        public static void Postfix()
        {
            CyanideChemistryBuildings.PatchGoldRefining("RockCrusher", isRockCrusher: true);
        }
    }
}
