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
        public static string ContactorCaOHydrationRecipeId { get; private set; }
        public static readonly HashSet<string> ContactorCustomRecipeIds = new HashSet<string>();

        public static void RegisterStrings()
        {
            string name = STRINGS.UI.FormatAsLink("固液接触器", "CHEMICALREFINERY");
            string desc = "将固体矿物或盐类与管道输入的液体充分混合反应，可用于溶液配制、酸碱中和、苛化制碱及乳化配方。\n反应生成的二氧化碳将在设备上方原地逸散。";
            Strings.Add("STRINGS.BUILDINGS.PREFABS.CHEMICALREFINERY.NAME", name);
            Strings.Add("STRINGS.BUILDINGS.PREFABS.CHEMICALREFINERY.DESC", desc);
            STRINGS.BUILDINGS.PREFABS.CHEMICALREFINERY.NAME = name;
            STRINGS.BUILDINGS.PREFABS.CHEMICALREFINERY.DESC = desc;

            Strings.Add("STRINGS.BUILDINGS.PREFABS.KILN.LIME_CALCINATION_DESC",
                "消耗 1800 瓦电力，将石灰高温煅烧至 900 °C 分解为生石灰并原地逸散二氧化碳。");
            Strings.Add("STRINGS.BUILDINGS.PREFABS.KILN.CAOH2_CALCINATION_DESC",
                "消耗 1200 瓦电力，将氢氧化钙煅烧至 520 °C 脱水为生石灰并原地逸散蒸汽。");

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

            bool isKilnLime = !string.IsNullOrEmpty(CalciumCarbonateBuildings.KilnLimeRecipeId) && recipe.id == CalciumCarbonateBuildings.KilnLimeRecipeId;
            bool isKilnCaOH2 = !string.IsNullOrEmpty(CalciumCarbonateBuildings.KilnCaOH2RecipeId) && recipe.id == CalciumCarbonateBuildings.KilnCaOH2RecipeId;
            bool isContactor = CalciumCarbonateBuildings.ContactorCustomRecipeIds.Contains(recipe.id);
            if (!isKilnLime && !isKilnCaOH2 && !isContactor)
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

                if (pe.Element.IsGas && Grid.IsValidCell(emitCell))
                {
                    SimMessages.AddRemoveSubstance(
                        emitCell,
                        pe.ElementID,
                        CellEventLogger.Instance.ExhaustSimUpdate,
                        pe.Mass,
                        pe.Temperature,
                        pe.DiseaseIdx,
                        pe.DiseaseCount);
                    __result.RemoveAt(i);
                    Util.KDestroyGameObject(go);
                }
            }
        }
    }
}
