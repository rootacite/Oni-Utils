using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace OniUtils
{
    /// <summary>
    /// Upgrades:
    ///   1. Kiln ("窑炉"):
    ///        - Adds power input (AddLogicPowerPort = false so existing logic port at (0,1) is untouched).
    ///        - Dynamic wattage via KilnDynamicPowerController:
    ///            Lime calcination    : 1800 W (40 s = 72 kJ; covers 900 °C products + carbonation/hydration exotherm)
    ///            Ca(OH)2 calcination : 1200 W (40 s = 48 kJ; covers 520 °C products + hydration exotherm)
    ///            Other Kiln recipes  :  120 W (never 0 W, avoiding EnergyConsumer fallback)
    ///        - Calcination recipes emit gas (CO2 / Steam) directly into world at offset (0,1).
    ///   2. ChemicalRefinery ("乳化器" -> "固液接触器"):
    ///        - Retains all vanilla recipes &amp; ChlorAlkali NaOH(s)+Water recipe.
    ///        - Adds 11 stoichiometric acid/base/causticizing/dissolution recipes.
    ///        - Gas byproducts (CO2) vent directly into world at offset (0,1); CaO hydration applies exotherm capped &lt;= 520 °C.
    /// </summary>
    public static class CalciumCarbonateBuildings
    {
        public const float KilnLimePowerW = 1800f;
        public const float KilnCaOH2PowerW = 1200f;
        public const float KilnOtherPowerW = 120f;

        public static string KilnLimeRecipeId { get; private set; }
        public static string KilnCaOH2RecipeId { get; private set; }
        public static string KilnRustRecipeId { get; private set; }
        public static string KilnWoodAshRecipeId { get; private set; }
        public static string ContactorCaOHydrationRecipeId { get; private set; }
        public static readonly HashSet<string> ContactorCustomRecipeIds = new HashSet<string>();

        private static Tag ResolveTag(Tag preferred, string fallbackId)
        {
            return preferred.IsValid ? preferred : TagManager.Create(fallbackId);
        }

        public static void RegisterStrings()
        {
            string name = STRINGS.UI.FormatAsLink("固液接触器", "CHEMICALREFINERY");
            string desc = "将固体与液体混合以引发化学反应。\n\n生成的二氧化碳会原地逸散。";
            Strings.Add("STRINGS.BUILDINGS.PREFABS.CHEMICALREFINERY.NAME", name);
            Strings.Add("STRINGS.BUILDINGS.PREFABS.CHEMICALREFINERY.DESC", desc);
            STRINGS.BUILDINGS.PREFABS.CHEMICALREFINERY.NAME = name;
            STRINGS.BUILDINGS.PREFABS.CHEMICALREFINERY.DESC = desc;

            Strings.Add("STRINGS.BUILDINGS.PREFABS.KILN.LIME_CALCINATION_DESC",
                "消耗 1800 瓦电力，将石灰高温煅烧至 900 °C 分解为生石灰，二氧化碳经气体输出管道排出。");
            Strings.Add("STRINGS.BUILDINGS.PREFABS.KILN.CAOH2_CALCINATION_DESC",
                "消耗 1200 瓦电力，将氢氧化钙煅烧至 520 °C 脱水为生石灰，蒸汽经气体输出管道排出。");
            Strings.Add("STRINGS.BUILDINGS.PREFABS.KILN.WOOD_ASH_CALCINATION_DESC",
                "将木料煅烧为草木灰，二氧化碳经气体输出管道排出。");
            Strings.Add("STRINGS.BUILDINGS.PREFABS.KILN.RUST_REDUCTION_DESC",
                "用精炼碳还原铁锈，得到精炼铁，二氧化碳经气体输出管道排出。");

            Strings.Add("STRINGS.BUILDINGS.PREFABS.GLASSFORGE.SODALIME_GLASS_DESC",
                "以沙子、纯碱与生石灰熔炼玻璃，总质量 100% 转化为熔融玻璃。");

            Strings.Add("STRINGS.BUILDINGS.PREFABS.CHEMICALREFINERY.PULPING_DESC",
                "用氢氧化钠溶液与硫酸钠蒸煮木料，分离出芦苇纤维与水。");
            Strings.Add("STRINGS.BUILDINGS.PREFABS.CHEMICALREFINERY.ASH_LEACH_DESC",
                "用水浸出草木灰中的可溶碱，生成碳酸钠溶液与泥土。");

            Strings.Add("STRINGS.BUILDINGS.PREFABS.CHEMICALREFINERY.LIME_HCL_DESC",
                "石灰与盐酸反应生成氯化钙与水，并原地逸散二氧化碳。");
            Strings.Add("STRINGS.BUILDINGS.PREFABS.CHEMICALREFINERY.NA2CO3_HCL_DESC",
                "碳酸钠与盐酸反应生成浓盐水与水，并原地逸散二氧化碳。");
            Strings.Add("STRINGS.BUILDINGS.PREFABS.CHEMICALREFINERY.NA2CO3_H2SO4_DESC",
                "碳酸钠与硫酸反应生成硫酸钠与水，并原地逸散二氧化碳。");
            Strings.Add("STRINGS.BUILDINGS.PREFABS.CHEMICALREFINERY.NA2CO3_H2SO3_DESC",
                "碳酸钠与亚硫酸反应生成亚硫酸钠与水，并原地逸散二氧化碳。");
            Strings.Add("STRINGS.BUILDINGS.PREFABS.CHEMICALREFINERY.LIME_H2SO4_DESC",
                "石灰与硫酸反应生成石膏与水，并原地逸散二氧化碳。");
            Strings.Add("STRINGS.BUILDINGS.PREFABS.CHEMICALREFINERY.CAUSTICIZE_AQ_DESC",
                "氢氧化钙与碳酸钠溶液苛化反应，再生氢氧化钠溶液并沉淀石灰。");
            Strings.Add("STRINGS.BUILDINGS.PREFABS.CHEMICALREFINERY.CAUSTICIZE_SOLID_DESC",
                "碳酸钠、氢氧化钙与水苛化反应，制取氢氧化钠溶液并沉淀石灰。");
            Strings.Add("STRINGS.BUILDINGS.PREFABS.CHEMICALREFINERY.NA2CO3_AQ_DESC",
                "将碳酸钠溶解于水中，配制出约 29.39 wt% 的碳酸钠溶液。");
            Strings.Add("STRINGS.BUILDINGS.PREFABS.CHEMICALREFINERY.CAO_HYDRATION_DESC",
                "生石灰与水剧烈放热化合生成氢氧化钙。");
            Strings.Add("STRINGS.BUILDINGS.PREFABS.CHEMICALREFINERY.CAOH2_HCL_DESC",
                "氢氧化钙与盐酸中和生成氯化钙与水。");
            Strings.Add("STRINGS.BUILDINGS.PREFABS.CHEMICALREFINERY.CAOH2_H2SO4_DESC",
                "氢氧化钙与硫酸中和生成石膏与水。");
        }

        internal static void RegisterKilnRecipes()
        {
            const float inputKg = 100f;
            float caoFromLime = inputKg * CalciumCarbonateReactions.CaOPerCaCO3;
            float co2FromLime = inputKg - caoFromLime;

            ComplexRecipe.RecipeElement[] limeIn =
            {
                new ComplexRecipe.RecipeElement(SimHashes.Lime.CreateTag(), inputKg)
            };
            ComplexRecipe.RecipeElement[] limeOut =
            {
                new ComplexRecipe.RecipeElement(CalciumCarbonateElements.CalciumOxideTag, caoFromLime, ComplexRecipe.RecipeElement.TemperatureOperation.AverageTemperature),
                new ComplexRecipe.RecipeElement(SimHashes.CarbonDioxide.CreateTag(), co2FromLime, ComplexRecipe.RecipeElement.TemperatureOperation.AverageTemperature)
            };
            KilnLimeRecipeId = ComplexRecipeManager.MakeRecipeID("Kiln", limeIn, limeOut);
            if (ComplexRecipeManager.Get().GetRecipe(KilnLimeRecipeId) == null)
            {
                new ComplexRecipe(KilnLimeRecipeId, limeIn, limeOut)
                {
                    time = 40f,
                    description = Strings.Get("STRINGS.BUILDINGS.PREFABS.KILN.LIME_CALCINATION_DESC"),
                    nameDisplay = ComplexRecipe.RecipeNameDisplay.IngredientToResult,
                    fabricators = new List<Tag> { TagManager.Create("Kiln") },
                    sortOrder = 300
                };
            }

            float caoFromCaOH2 = inputKg * CalciumCarbonateReactions.CaOPerCaOH2;
            float steamFromCaOH2 = inputKg - caoFromCaOH2;

            ComplexRecipe.RecipeElement[] caohIn =
            {
                new ComplexRecipe.RecipeElement(CalciumCarbonateElements.CalciumHydroxideTag, inputKg)
            };
            ComplexRecipe.RecipeElement[] caohOut =
            {
                new ComplexRecipe.RecipeElement(CalciumCarbonateElements.CalciumOxideTag, caoFromCaOH2, ComplexRecipe.RecipeElement.TemperatureOperation.AverageTemperature),
                new ComplexRecipe.RecipeElement(SimHashes.Steam.CreateTag(), steamFromCaOH2, ComplexRecipe.RecipeElement.TemperatureOperation.AverageTemperature)
            };
            KilnCaOH2RecipeId = ComplexRecipeManager.MakeRecipeID("Kiln", caohIn, caohOut);
            if (ComplexRecipeManager.Get().GetRecipe(KilnCaOH2RecipeId) == null)
            {
                new ComplexRecipe(KilnCaOH2RecipeId, caohIn, caohOut)
                {
                    time = 40f,
                    description = Strings.Get("STRINGS.BUILDINGS.PREFABS.KILN.CAOH2_CALCINATION_DESC"),
                    nameDisplay = ComplexRecipe.RecipeNameDisplay.IngredientToResult,
                    fabricators = new List<Tag> { TagManager.Create("Kiln") },
                    sortOrder = 400
                };
            }

            // Wood calcination: 100 kg WoodLog -> 40 kg WoodAsh + 60 kg CO2 (piped out)
            const float woodInKg = 100f;
            const float woodAshKg = 40f;
            float woodCo2Kg = woodInKg - woodAshKg;
            Tag woodAshTag = ResolveTag(CalciumCarbonateElements.WoodAshTag, CalciumCarbonateElements.WoodAshId);
            ComplexRecipe.RecipeElement[] woodIn =
            {
                new ComplexRecipe.RecipeElement(SimHashes.WoodLog.CreateTag(), woodInKg)
            };
            ComplexRecipe.RecipeElement[] woodOut =
            {
                new ComplexRecipe.RecipeElement(woodAshTag, woodAshKg, ComplexRecipe.RecipeElement.TemperatureOperation.Heated),
                new ComplexRecipe.RecipeElement(SimHashes.CarbonDioxide.CreateTag(), woodCo2Kg, ComplexRecipe.RecipeElement.TemperatureOperation.Heated)
            };
            KilnWoodAshRecipeId = ComplexRecipeManager.MakeRecipeID("Kiln", woodIn, woodOut);
            if (ComplexRecipeManager.Get().GetRecipe(KilnWoodAshRecipeId) == null)
            {
                new ComplexRecipe(KilnWoodAshRecipeId, woodIn, woodOut)
                {
                    time = 40f,
                    description = Strings.Get("STRINGS.BUILDINGS.PREFABS.KILN.WOOD_ASH_CALCINATION_DESC"),
                    nameDisplay = ComplexRecipe.RecipeNameDisplay.IngredientToResult,
                    fabricators = new List<Tag> { TagManager.Create("Kiln") },
                    sortOrder = 500
                };
            }

            // Rust reduction: 2 Fe2O3 + 3 C -> 4 Fe + 3 CO2
            // 100 kg Rust + ~11.283 kg RefinedCarbon -> ~69.944 kg Iron + ~41.339 kg CO2 (piped out)
            const float rustInKg = 100f;
            const float mFe = 55.845f;
            const float mO = 15.999f;
            float mFe2O3 = 2f * mFe + 3f * mO;
            float rustIronOutKg = rustInKg * (2f * mFe / mFe2O3);
            float rustCo2OutKg = rustInKg * (1.5f * CalciumCarbonateElements.MolarMassCO2 / mFe2O3);
            float rustCarbonInKg = (rustIronOutKg + rustCo2OutKg) - rustInKg;
            ComplexRecipe.RecipeElement[] rustIn =
            {
                new ComplexRecipe.RecipeElement(SimHashes.Rust.CreateTag(), rustInKg),
                new ComplexRecipe.RecipeElement(SimHashes.RefinedCarbon.CreateTag(), rustCarbonInKg)
            };
            ComplexRecipe.RecipeElement[] rustOut =
            {
                new ComplexRecipe.RecipeElement(SimHashes.Iron.CreateTag(), rustIronOutKg, ComplexRecipe.RecipeElement.TemperatureOperation.Heated),
                new ComplexRecipe.RecipeElement(SimHashes.CarbonDioxide.CreateTag(), rustCo2OutKg, ComplexRecipe.RecipeElement.TemperatureOperation.Heated)
            };
            KilnRustRecipeId = ComplexRecipeManager.MakeRecipeID("Kiln", rustIn, rustOut);
            if (ComplexRecipeManager.Get().GetRecipe(KilnRustRecipeId) == null)
            {
                new ComplexRecipe(KilnRustRecipeId, rustIn, rustOut)
                {
                    time = 40f,
                    description = Strings.Get("STRINGS.BUILDINGS.PREFABS.KILN.RUST_REDUCTION_DESC"),
                    nameDisplay = ComplexRecipe.RecipeNameDisplay.IngredientToResult,
                    fabricators = new List<Tag> { TagManager.Create("Kiln") },
                    sortOrder = 600
                };
            }
        }

        private static string AddContactorRecipe(
            ComplexRecipe.RecipeElement[] inputs,
            ComplexRecipe.RecipeElement[] outputs,
            float time,
            string descKey)
        {
            string id = ComplexRecipeManager.MakeRecipeID("ChemicalRefinery", inputs, outputs);
            ContactorCustomRecipeIds.Add(id);
            if (ComplexRecipeManager.Get().GetRecipe(id) == null)
            {
                new ComplexRecipe(id, inputs, outputs)
                {
                    time = time,
                    description = Strings.Get(descKey),
                    nameDisplay = ComplexRecipe.RecipeNameDisplay.IngredientToResult,
                    fabricators = new List<Tag> { TagManager.Create("ChemicalRefinery") }
                };
            }
            return id;
        }

        internal static void RegisterContactorRecipes()
        {
            var avg = ComplexRecipe.RecipeElement.TemperatureOperation.AverageTemperature;

            // 1. Lime + HCl(aq) -> CaCl2 + Water(store) + CO2(vent)
            AddContactorRecipe(
                new[]
                {
                    new ComplexRecipe.RecipeElement(SimHashes.Lime.CreateTag(), 27.725f),
                    new ComplexRecipe.RecipeElement(ChlorAlkaliElements.HydrochloricAcidTag, 100f)
                },
                new[]
                {
                    new ComplexRecipe.RecipeElement(CalciumCarbonateElements.CalciumChlorideTag, 30.744f, avg, storeElement: false),
                    new ComplexRecipe.RecipeElement(SimHashes.Water.CreateTag(), 84.790f, avg, storeElement: true),
                    new ComplexRecipe.RecipeElement(SimHashes.CarbonDioxide.CreateTag(), 12.191f, avg, storeElement: false)
                },
                30f, "STRINGS.BUILDINGS.PREFABS.CHEMICALREFINERY.LIME_HCL_DESC");

            // 2. Na2CO3 + HCl(aq) -> Brine(store) + Water(store) + CO2(vent)
            AddContactorRecipe(
                new[]
                {
                    new ComplexRecipe.RecipeElement(CalciumCarbonateElements.SodiumCarbonateTag, 29.360f),
                    new ComplexRecipe.RecipeElement(ChlorAlkaliElements.HydrochloricAcidTag, 100f)
                },
                new[]
                {
                    new ComplexRecipe.RecipeElement(SimHashes.Brine.CreateTag(), 107.928f, avg, storeElement: true),
                    new ComplexRecipe.RecipeElement(SimHashes.Water.CreateTag(), 9.241f, avg, storeElement: true),
                    new ComplexRecipe.RecipeElement(SimHashes.CarbonDioxide.CreateTag(), 12.191f, avg, storeElement: false)
                },
                30f, "STRINGS.BUILDINGS.PREFABS.CHEMICALREFINERY.NA2CO3_HCL_DESC");

            // 3. Na2CO3 + H2SO4 -> Na2SO4 + Water(store) + CO2(vent)
            AddContactorRecipe(
                new[]
                {
                    new ComplexRecipe.RecipeElement(CalciumCarbonateElements.SodiumCarbonateTag, 108.065f),
                    new ComplexRecipe.RecipeElement(SulfurChemistryElements.SulfuricAcidTag, 100f)
                },
                new[]
                {
                    new ComplexRecipe.RecipeElement(ChlorAlkaliElements.SodiumSulfateTag, 144.822f, avg, storeElement: false),
                    new ComplexRecipe.RecipeElement(SimHashes.Water.CreateTag(), 18.371f, avg, storeElement: true),
                    new ComplexRecipe.RecipeElement(SimHashes.CarbonDioxide.CreateTag(), 44.872f, avg, storeElement: false)
                },
                30f, "STRINGS.BUILDINGS.PREFABS.CHEMICALREFINERY.NA2CO3_H2SO4_DESC");

            // 4. Na2CO3 + H2SO3 -> Na2SO3 + Water(store) + CO2(vent)
            AddContactorRecipe(
                new[]
                {
                    new ComplexRecipe.RecipeElement(CalciumCarbonateElements.SodiumCarbonateTag, 129.130f),
                    new ComplexRecipe.RecipeElement(SulfurChemistryElements.SulfurousAcidTag, 100f)
                },
                new[]
                {
                    new ComplexRecipe.RecipeElement(ChlorAlkaliElements.SodiumSulfiteTag, 153.559f, avg, storeElement: false),
                    new ComplexRecipe.RecipeElement(SimHashes.Water.CreateTag(), 21.953f, avg, storeElement: true),
                    new ComplexRecipe.RecipeElement(SimHashes.CarbonDioxide.CreateTag(), 53.618f, avg, storeElement: false)
                },
                30f, "STRINGS.BUILDINGS.PREFABS.CHEMICALREFINERY.NA2CO3_H2SO3_DESC");

            // 5. Lime + H2SO4 -> Gypsum + Water(store) + CO2(vent)
            AddContactorRecipe(
                new[]
                {
                    new ComplexRecipe.RecipeElement(SimHashes.Lime.CreateTag(), 102.047f),
                    new ComplexRecipe.RecipeElement(SulfurChemistryElements.SulfuricAcidTag, 100f)
                },
                new[]
                {
                    new ComplexRecipe.RecipeElement(CalciumCarbonateElements.GypsumTag, 138.807f, avg, storeElement: false),
                    new ComplexRecipe.RecipeElement(SimHashes.Water.CreateTag(), 18.368f, avg, storeElement: true),
                    new ComplexRecipe.RecipeElement(SimHashes.CarbonDioxide.CreateTag(), 44.872f, avg, storeElement: false)
                },
                30f, "STRINGS.BUILDINGS.PREFABS.CHEMICALREFINERY.LIME_H2SO4_DESC");

            // 6. Ca(OH)2 + Na2CO3(aq) -> NaOH(aq, store) + Water(store) + Lime (causticizing from solution)
            AddContactorRecipe(
                new[]
                {
                    new ComplexRecipe.RecipeElement(CalciumCarbonateElements.CalciumHydroxideTag, 20.542f),
                    new ComplexRecipe.RecipeElement(CalciumCarbonateElements.SodiumCarbonateSolutionTag, 100f)
                },
                new[]
                {
                    new ComplexRecipe.RecipeElement(ChlorAlkaliElements.SodiumHydroxideSolutionTag, 87.800f, avg, storeElement: true),
                    new ComplexRecipe.RecipeElement(SimHashes.Water.CreateTag(), 4.993f, avg, storeElement: true),
                    new ComplexRecipe.RecipeElement(SimHashes.Lime.CreateTag(), 27.749f, avg, storeElement: false)
                },
                30f, "STRINGS.BUILDINGS.PREFABS.CHEMICALREFINERY.CAUSTICIZE_AQ_DESC");

            // 7. Na2CO3 + Ca(OH)2 + Water -> NaOH(aq, store) + Lime (causticizing from solids)
            AddContactorRecipe(
                new[]
                {
                    new ComplexRecipe.RecipeElement(CalciumCarbonateElements.SodiumCarbonateTag, 33.468f),
                    new ComplexRecipe.RecipeElement(CalciumCarbonateElements.CalciumHydroxideTag, 23.397f),
                    new ComplexRecipe.RecipeElement(SimHashes.Water.CreateTag(), 74.740f)
                },
                new[]
                {
                    new ComplexRecipe.RecipeElement(ChlorAlkaliElements.SodiumHydroxideSolutionTag, 100f, avg, storeElement: true),
                    new ComplexRecipe.RecipeElement(SimHashes.Lime.CreateTag(), 31.605f, avg, storeElement: false)
                },
                30f, "STRINGS.BUILDINGS.PREFABS.CHEMICALREFINERY.CAUSTICIZE_SOLID_DESC");

            // 8. Na2CO3 + Water -> Na2CO3(aq, 29.385 wt%)
            AddContactorRecipe(
                new[]
                {
                    new ComplexRecipe.RecipeElement(CalciumCarbonateElements.SodiumCarbonateTag, 29.385f),
                    new ComplexRecipe.RecipeElement(SimHashes.Water.CreateTag(), 70.615f)
                },
                new[]
                {
                    new ComplexRecipe.RecipeElement(CalciumCarbonateElements.SodiumCarbonateSolutionTag, 100f, avg, storeElement: true)
                },
                30f, "STRINGS.BUILDINGS.PREFABS.CHEMICALREFINERY.NA2CO3_AQ_DESC");

            // 9. CaO + Water -> Ca(OH)2 (exothermic, capped <= 520 °C in SpawnOrderProduct Postfix)
            ContactorCaOHydrationRecipeId = AddContactorRecipe(
                new[]
                {
                    new ComplexRecipe.RecipeElement(CalciumCarbonateElements.CalciumOxideTag, 75.685f),
                    new ComplexRecipe.RecipeElement(SimHashes.Water.CreateTag(), 24.315f)
                },
                new[]
                {
                    new ComplexRecipe.RecipeElement(CalciumCarbonateElements.CalciumHydroxideTag, 100f, avg, storeElement: false)
                },
                20f, "STRINGS.BUILDINGS.PREFABS.CHEMICALREFINERY.CAO_HYDRATION_DESC");

            // 10. Ca(OH)2 + HCl(aq) -> CaCl2 + Water(store)
            AddContactorRecipe(
                new[]
                {
                    new ComplexRecipe.RecipeElement(CalciumCarbonateElements.CalciumHydroxideTag, 20.525f),
                    new ComplexRecipe.RecipeElement(ChlorAlkaliElements.HydrochloricAcidTag, 100f)
                },
                new[]
                {
                    new ComplexRecipe.RecipeElement(CalciumCarbonateElements.CalciumChlorideTag, 30.744f, avg, storeElement: false),
                    new ComplexRecipe.RecipeElement(SimHashes.Water.CreateTag(), 89.781f, avg, storeElement: true)
                },
                30f, "STRINGS.BUILDINGS.PREFABS.CHEMICALREFINERY.CAOH2_HCL_DESC");

            // 11. Ca(OH)2 + H2SO4 -> Gypsum + Water(store)
            AddContactorRecipe(
                new[]
                {
                    new ComplexRecipe.RecipeElement(CalciumCarbonateElements.CalciumHydroxideTag, 75.544f),
                    new ComplexRecipe.RecipeElement(SulfurChemistryElements.SulfuricAcidTag, 100f)
                },
                new[]
                {
                    new ComplexRecipe.RecipeElement(CalciumCarbonateElements.GypsumTag, 138.807f, avg, storeElement: false),
                    new ComplexRecipe.RecipeElement(SimHashes.Water.CreateTag(), 36.737f, avg, storeElement: true)
                },
                30f, "STRINGS.BUILDINGS.PREFABS.CHEMICALREFINERY.CAOH2_H2SO4_DESC");

            // 12. Kraft pulping: 100 kg WoodLog + 20 kg NaOH(aq) + 5 kg Na2SO4 -> 5 kg ReedFiber + 120 kg Water
            AddContactorRecipe(
                new[]
                {
                    new ComplexRecipe.RecipeElement(SimHashes.WoodLog.CreateTag(), 100f),
                    new ComplexRecipe.RecipeElement(ChlorAlkaliElements.SodiumHydroxideSolutionTag, 20f),
                    new ComplexRecipe.RecipeElement(ChlorAlkaliElements.SodiumSulfateTag, 5f)
                },
                new[]
                {
                    new ComplexRecipe.RecipeElement(BasicFabricConfig.ID.ToTag(), 5f, avg, storeElement: false),
                    new ComplexRecipe.RecipeElement(SimHashes.Water.CreateTag(), 120f, avg, storeElement: true)
                },
                40f, "STRINGS.BUILDINGS.PREFABS.CHEMICALREFINERY.PULPING_DESC");

            // 13. Wood ash leaching: 100 kg WoodAsh + 150 kg Water -> 50 kg Dirt + 200 kg Na2CO3(aq)
            Tag woodAshTag = ResolveTag(CalciumCarbonateElements.WoodAshTag, CalciumCarbonateElements.WoodAshId);
            AddContactorRecipe(
                new[]
                {
                    new ComplexRecipe.RecipeElement(woodAshTag, 100f),
                    new ComplexRecipe.RecipeElement(SimHashes.Water.CreateTag(), 150f)
                },
                new[]
                {
                    new ComplexRecipe.RecipeElement(SimHashes.Dirt.CreateTag(), 50f, avg, storeElement: false),
                    new ComplexRecipe.RecipeElement(CalciumCarbonateElements.SodiumCarbonateSolutionTag, 200f, avg, storeElement: true)
                },
                40f, "STRINGS.BUILDINGS.PREFABS.CHEMICALREFINERY.ASH_LEACH_DESC");
        }

        internal static void RegisterSodaLimeGlassRecipe()
        {
            var melted = ComplexRecipe.RecipeElement.TemperatureOperation.Melted;
            Tag sandTag = SimHashes.Sand.CreateTag();
            Tag sodaTag = ResolveTag(CalciumCarbonateElements.SodiumCarbonateTag, CalciumCarbonateElements.SodiumCarbonateId);
            Tag limeTag = ResolveTag(CalciumCarbonateElements.CalciumOxideTag, CalciumCarbonateElements.CalciumOxideId);
            Tag glassTag = SimHashes.MoltenGlass.CreateTag();

            // Soda-lime batch: 75 kg Sand + 15 kg Na2CO3 + 10 kg CaO -> 100 kg Molten Glass (100% lossless)
            ComplexRecipe.RecipeElement[] inputs =
            {
                new ComplexRecipe.RecipeElement(sandTag, 75f),
                new ComplexRecipe.RecipeElement(sodaTag, 15f),
                new ComplexRecipe.RecipeElement(limeTag, 10f)
            };
            ComplexRecipe.RecipeElement[] outputs =
            {
                new ComplexRecipe.RecipeElement(glassTag, 100f, melted)
            };
            string id = ComplexRecipeManager.MakeRecipeID("GlassForge", inputs, outputs);
            if (ComplexRecipeManager.Get().GetRecipe(id) == null)
            {
                new ComplexRecipe(id, inputs, outputs)
                {
                    time = 40f,
                    description = Strings.Get("STRINGS.BUILDINGS.PREFABS.GLASSFORGE.SODALIME_GLASS_DESC"),
                    nameDisplay = ComplexRecipe.RecipeNameDisplay.IngredientToResult,
                    fabricators = new List<Tag> { TagManager.Create("GlassForge") },
                    sortOrder = 200
                };
            }
        }

        internal static void PatchSteelRecipeToQuicklime()
        {
            Tag limeTag = SimHashes.Lime.CreateTag();
            Tag steelTag = SimHashes.Steel.CreateTag();
            Tag caoTag = ResolveTag(CalciumCarbonateElements.CalciumOxideTag, CalciumCarbonateElements.CalciumOxideId);
            List<ComplexRecipe> recipes = ComplexRecipeManager.Get().recipes;
            if (recipes == null)
            {
                return;
            }
            for (int i = 0; i < recipes.Count; i++)
            {
                ComplexRecipe r = recipes[i];
                if (r == null || r.fabricators == null || !r.fabricators.Contains(MetalRefineryConfig.ID)) continue;
                if (r.results == null || r.ingredients == null) continue;

                bool makesSteel = false;
                for (int j = 0; j < r.results.Length; j++)
                {
                    if (r.results[j].material == steelTag)
                    {
                        makesSteel = true;
                        break;
                    }
                }
                if (!makesSteel) continue;

                for (int j = 0; j < r.ingredients.Length; j++)
                {
                    if (r.ingredients[j].material == limeTag)
                    {
                        r.ingredients[j] = new ComplexRecipe.RecipeElement(caoTag, r.ingredients[j].amount);
                    }
                }
            }
        }

        internal static void AllowGypsumInBuildingDef(BuildingDef def)
        {
            if (def == null || def.MaterialCategory == null)
            {
                return;
            }
            string[] cats = (string[])def.MaterialCategory.Clone();
            bool changed = false;
            for (int i = 0; i < cats.Length; i++)
            {
                string c = cats[i];
                if (string.IsNullOrEmpty(c) || c.Contains("Gypsum"))
                {
                    continue;
                }
                if (c.Contains("BuildableRaw") || c.Contains("BuildingWood"))
                {
                    cats[i] = c + "&Gypsum";
                    changed = true;
                }
            }
            if (changed)
            {
                def.MaterialCategory = cats;
            }
        }
    }

    public class KilnDynamicPowerController : KMonoBehaviour, ISim200ms
    {
        [MyCmpGet] private ComplexFabricator fabricator = null;
        [MyCmpGet] private EnergyConsumer energyConsumer = null;

        public void Sim200ms(float dt)
        {
            if (fabricator == null || energyConsumer == null)
            {
                return;
            }

            ComplexRecipe active = fabricator.CurrentWorkingOrder ?? fabricator.NextOrder;
            float targetW = CalciumCarbonateBuildings.KilnOtherPowerW;
            if (active != null)
            {
                if (!string.IsNullOrEmpty(CalciumCarbonateBuildings.KilnLimeRecipeId) && active.id == CalciumCarbonateBuildings.KilnLimeRecipeId)
                {
                    targetW = CalciumCarbonateBuildings.KilnLimePowerW;
                }
                else if (!string.IsNullOrEmpty(CalciumCarbonateBuildings.KilnCaOH2RecipeId) && active.id == CalciumCarbonateBuildings.KilnCaOH2RecipeId)
                {
                    targetW = CalciumCarbonateBuildings.KilnCaOH2PowerW;
                }
            }

            if (Mathf.Abs(energyConsumer.BaseWattageRating - targetW) > 0.1f)
            {
                energyConsumer.BaseWattageRating = targetW;
            }
        }
    }

    [HarmonyPatch(typeof(Localization), nameof(Localization.Initialize))]
    public static class Localization_Initialize_CalciumCarbBuildings_Patch
    {
        public static void Postfix()
        {
            CalciumCarbonateBuildings.RegisterStrings();
        }
    }

    [HarmonyPatch(typeof(Db), nameof(Db.Initialize))]
    public static class Db_Initialize_CalciumCarbBuildings_Patch
    {
        public static void Postfix()
        {
            CalciumCarbonateBuildings.RegisterStrings();
        }
    }

    [HarmonyPatch(typeof(KilnConfig), nameof(KilnConfig.CreateBuildingDef))]
    public static class KilnConfig_CreateBuildingDef_Calcination_Patch
    {
        public static void Postfix(BuildingDef __result)
        {
            if (__result == null) return;
            __result.RequiresPowerInput = true;
            __result.AddLogicPowerPort = false; // Kiln already defines logic port at (0, 1)
            __result.PowerInputOffset = new CellOffset(0, 0);
            __result.EnergyConsumptionWhenActive = CalciumCarbonateBuildings.KilnCaOH2PowerW;

            // Gas output conduit (top-right (1, 1); power is (0, 0), logic is (0, 1))
            __result.OutputConduitType = ConduitType.Gas;
            __result.UtilityOutputOffset = new CellOffset(1, 1);
            __result.ViewMode = OverlayModes.GasConduits.ID;
            GeneratedBuildings.RegisterWithOverlay(OverlayScreen.GasVentIDs, KilnConfig.ID);
        }
    }

    [HarmonyPatch(typeof(KilnConfig), nameof(KilnConfig.ConfigureBuildingTemplate))]
    public static class KilnConfig_ConfigureBuildingTemplate_Calcination_Patch
    {
        public static void Postfix(GameObject go)
        {
            if (go == null) return;
            go.AddOrGet<KilnDynamicPowerController>();
            CalciumCarbonateBuildings.RegisterKilnRecipes();

            ComplexFabricator fabricator = go.GetComponent<ComplexFabricator>();
            if (fabricator != null && fabricator.outStorage != null)
            {
                fabricator.outStorage.allowItemRemoval = false;
                ConduitDispenser dispenser = go.AddOrGet<ConduitDispenser>();
                dispenser.storage = fabricator.outStorage;
                dispenser.conduitType = ConduitType.Gas;
                dispenser.elementFilter = null;
                dispenser.alwaysDispense = true;
            }
        }
    }

    [HarmonyPatch(typeof(ChemicalRefineryConfig), nameof(ChemicalRefineryConfig.CreateBuildingDef))]
    public static class ChemicalRefineryConfig_CreateBuildingDef_Contactor_Patch
    {
        public static void Postfix()
        {
            CalciumCarbonateBuildings.RegisterStrings();
        }
    }

    [HarmonyPatch(typeof(ChemicalRefineryConfig), nameof(ChemicalRefineryConfig.ConfigureBuildingTemplate))]
    public static class ChemicalRefineryConfig_ConfigureBuildingTemplate_Contactor_Patch
    {
        public static void Postfix()
        {
            CalciumCarbonateBuildings.RegisterContactorRecipes();
        }
    }

    [HarmonyPatch(typeof(ComplexFabricator), "SpawnOrderProduct")]
    public static class ComplexFabricator_SpawnOrderProduct_CalciumCarb_Patch
    {
        public static void Postfix(ComplexFabricator __instance, ComplexRecipe recipe, List<GameObject> __result)
        {
            if (__instance == null || recipe == null || __result == null || __result.Count == 0)
            {
                return;
            }

            bool isKiln = __instance.GetComponent<KilnDynamicPowerController>() != null;
            bool isKilnLime = !string.IsNullOrEmpty(CalciumCarbonateBuildings.KilnLimeRecipeId) && recipe.id == CalciumCarbonateBuildings.KilnLimeRecipeId;
            bool isKilnCaOH2 = !string.IsNullOrEmpty(CalciumCarbonateBuildings.KilnCaOH2RecipeId) && recipe.id == CalciumCarbonateBuildings.KilnCaOH2RecipeId;
            bool isContactor = CalciumCarbonateBuildings.ContactorCustomRecipeIds.Contains(recipe.id);
            if (!isKiln && !isContactor)
            {
                return;
            }

            int baseCell = Grid.PosToCell(__instance.transform.GetPosition());
            int emitCell = Grid.OffsetCell(baseCell, new CellOffset(0, 1));
            if (!Grid.IsValidCell(emitCell) || Grid.Solid[emitCell])
            {
                emitCell = baseCell;
            }

            float minTempK = isKilnLime
                ? CalciumCarbonateElements.CaCO3DecompTempK
                : (isKilnCaOH2 ? CalciumCarbonateElements.CaOH2DecompTempK : 0f);
            bool isCaOHydration = !string.IsNullOrEmpty(CalciumCarbonateBuildings.ContactorCaOHydrationRecipeId)
                && recipe.id == CalciumCarbonateBuildings.ContactorCaOHydrationRecipeId;

            for (int i = __result.Count - 1; i >= 0; i--)
            {
                GameObject go = __result[i];
                if (go == null) continue;
                PrimaryElement pe = go.GetComponent<PrimaryElement>();
                if (pe == null || pe.Element == null) continue;

                if (minTempK > 0f && pe.Temperature < minTempK)
                {
                    pe.Temperature = minTempK;
                }
                if (isCaOHydration && pe.ElementID == CalciumCarbonateElements.CalciumHydroxideHash)
                {
                    // Real CaO hydration exotherm (~1162.7 kDTU/kg CaO, 75.685 kg CaO per 100 kg Ca(OH)2, Cp=1.18) capped at 520 °C.
                    float caoKg = pe.Mass * CalciumCarbonateReactions.CaOPerCaOH2;
                    float dT = (caoKg * CalciumCarbonateReactions.CaOHydrationHeatKDTUPerKg) / Mathf.Max(0.1f, pe.Mass * pe.Element.specificHeatCapacity);
                    pe.Temperature = Mathf.Min(CalciumCarbonateElements.CaOH2DecompTempK, pe.Temperature + dT);
                }

                if (pe.Element.IsGas && (isKiln || Grid.IsValidCell(emitCell)))
                {
                    if (isKiln)
                    {
                        // Kiln no longer vents to the world: buffer gas into outStorage for its Gas Conduit output.
                        Storage outStorage = __instance.outStorage;
                        if (outStorage != null)
                        {
                            outStorage.AddGasChunk(pe.ElementID, pe.Mass, pe.Temperature, pe.DiseaseIdx, pe.DiseaseCount, keep_zero_mass: false);
                        }
                    }
                    else
                    {
                        SimMessages.AddRemoveSubstance(
                            emitCell,
                            pe.ElementID,
                            CellEventLogger.Instance.ExhaustSimUpdate,
                            pe.Mass,
                            pe.Temperature,
                            pe.DiseaseIdx,
                            pe.DiseaseCount);
                    }
                    __result.RemoveAt(i);
                    Util.KDestroyGameObject(go);
                }
            }
        }
    }

    [HarmonyPatch(typeof(GlassForgeConfig), nameof(GlassForgeConfig.ConfigureBuildingTemplate))]
    public static class GlassForgeConfig_SodaLimeGlass_Patch
    {
        public static void Postfix()
        {
            CalciumCarbonateBuildings.RegisterSodaLimeGlassRecipe();
        }
    }

    [HarmonyPatch(typeof(MetalRefineryConfig), nameof(MetalRefineryConfig.ConfigureBuildingTemplate))]
    public static class MetalRefineryConfig_SteelQuicklime_Patch
    {
        public static void Postfix()
        {
            CalciumCarbonateBuildings.PatchSteelRecipeToQuicklime();
        }
    }

    [HarmonyPatch(typeof(ExteriorWallConfig), nameof(ExteriorWallConfig.CreateBuildingDef))]
    public static class ExteriorWallConfig_GypsumMaterial_Patch
    {
        public static void Postfix(BuildingDef __result)
        {
            CalciumCarbonateBuildings.AllowGypsumInBuildingDef(__result);
        }
    }

    [HarmonyPatch(typeof(TileConfig), nameof(TileConfig.CreateBuildingDef))]
    public static class TileConfig_GypsumMaterial_Patch
    {
        public static void Postfix(BuildingDef __result)
        {
            CalciumCarbonateBuildings.AllowGypsumInBuildingDef(__result);
        }
    }

    [HarmonyPatch(typeof(SculptureConfig), nameof(SculptureConfig.CreateBuildingDef))]
    public static class SculptureConfig_GypsumMaterial_Patch
    {
        public static void Postfix(BuildingDef __result)
        {
            CalciumCarbonateBuildings.AllowGypsumInBuildingDef(__result);
        }
    }

    [HarmonyPatch(typeof(SmallSculptureConfig), nameof(SmallSculptureConfig.CreateBuildingDef))]
    public static class SmallSculptureConfig_GypsumMaterial_Patch
    {
        public static void Postfix(BuildingDef __result)
        {
            CalciumCarbonateBuildings.AllowGypsumInBuildingDef(__result);
        }
    }
}
