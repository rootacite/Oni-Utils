using System;
using System.Collections.Generic;
using HarmonyLib;
using TUNING;
using UnityEngine;

namespace OniUtils
{
    public static class LeadAcidBatteryRegistry
    {
        public const string BuildingId = "OniUtils_LeadAcidSmartBattery";
        public const float VanillaSmartCapacityJ = 20000f;
        public const float CapacityBonusMultiplier = 10f; // +1000% => 20000 * 11 = 220,000 J
        public const float LeakMultiplier = 0.35f;        // -65% leak => 35% of vanilla 2/3 J/s
        public const float VanillaSmartLeakJPerSec = 2f / 3f;

        public static void RegisterStrings()
        {
            string prefix = "STRINGS.BUILDINGS.PREFABS." + BuildingId.ToUpperInvariant();
            Strings.Add(prefix + ".NAME", STRINGS.UI.FormatAsLink("铅酸智能电池", BuildingId.ToUpperInvariant()));
            Strings.Add(prefix + ".DESC", "用铅酸电极和稀硫酸换来的大容量，最好别让它漏出来。");
            Strings.Add(
                prefix + ".EFFECT",
                "储存 220 千焦电力，并可通过信号端口控制通断。\n\n"
                + "漏电速度降低 65%，容量 +1000%。");

            Strings.Add("STRINGS.BUILDINGS.PREFABS.CRAFTINGTABLE.LEAD_ACID_ELECTRODE_DESC",
                "将铅与塑料压合为铅酸电极。");

            if (!Strings.TryGet("STRINGS.MISC.TAGS.COPPER", out _))
            {
                Strings.Add("STRINGS.MISC.TAGS.COPPER", STRINGS.UI.FormatAsLink("铜", "COPPER"));
            }
            if (!Strings.TryGet("STRINGS.MISC.TAGS.SULFURICACID", out _))
            {
                Strings.Add("STRINGS.MISC.TAGS.SULFURICACID", "硫酸");
            }
            if (!Strings.TryGet("STRINGS.MISC.TAGS.LEADACIDELECTRODE", out _))
            {
                Strings.Add("STRINGS.MISC.TAGS.LEADACIDELECTRODE", "铅酸电极");
            }
        }

        public static void RegisterInBuildMenu()
        {
            HashedString category = new HashedString("Power");
            int catIdx = BUILDINGS.PLANORDER.FindIndex(p => p.category == category);
            if (catIdx < 0)
            {
                return;
            }

            List<KeyValuePair<string, string>> entries = BUILDINGS.PLANORDER[catIdx].buildingAndSubcategoryData;
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].Key == BuildingId)
                {
                    BUILDINGS.PLANSUBCATEGORYSORTING[BuildingId] = "batteries";
                    return;
                }
            }

            ModUtil.AddBuildingToPlanScreen(category, BuildingId, "batteries", BatterySmartConfig.ID, ModUtil.BuildingOrdering.After);
            BUILDINGS.PLANSUBCATEGORYSORTING[BuildingId] = "batteries";
        }

        public static void RegisterInTechTree(Database.Techs techs)
        {
            if (techs == null)
            {
                return;
            }

            Tech tech = techs.TryGetTechForTechItem(BatterySmartConfig.ID) ?? techs.TryGet("AdvancedPowerRegulation");
            if (tech != null && !tech.unlockedItemIDs.Contains(BuildingId))
            {
                tech.unlockedItemIDs.Add(BuildingId);
            }
        }

        public static void RegisterCraftingTableRecipe()
        {
            Tag electrodeTag = CalciumCarbonateElements.LeadAcidElectrodeTag.IsValid
                ? CalciumCarbonateElements.LeadAcidElectrodeTag
                : TagManager.Create(CalciumCarbonateElements.LeadAcidElectrodeId);

            ComplexRecipe.RecipeElement[] inputs =
            {
                new ComplexRecipe.RecipeElement(SimHashes.Lead.CreateTag(), 70f),
                new ComplexRecipe.RecipeElement(SimHashes.Polypropylene.CreateTag(), 30f)
            };
            ComplexRecipe.RecipeElement[] outputs =
            {
                new ComplexRecipe.RecipeElement(
                    electrodeTag,
                    100f,
                    ComplexRecipe.RecipeElement.TemperatureOperation.AverageTemperature)
            };

            string id = ComplexRecipeManager.MakeRecipeID("CraftingTable", inputs, outputs);
            if (ComplexRecipeManager.Get().GetRecipe(id) == null)
            {
                new ComplexRecipe(id, inputs, outputs)
                {
                    time = 20f,
                    description = Strings.Get("STRINGS.BUILDINGS.PREFABS.CRAFTINGTABLE.LEAD_ACID_ELECTRODE_DESC"),
                    nameDisplay = ComplexRecipe.RecipeNameDisplay.Result,
                    fabricators = new List<Tag> { TagManager.Create("CraftingTable") },
                    sortOrder = 100
                };
            }
        }
    }

    public sealed class LeadAcidBatteryConfig : BaseBatteryConfig
    {
        public override BuildingDef CreateBuildingDef()
        {
            BuildingDef def = CreateBuildingDef(
                LeadAcidBatteryRegistry.BuildingId,
                2,
                2,
                60,
                "smartbattery_kanim",
                60f,
                new float[] { 200f, 500f, 350f },
                new string[] { "Copper", "LeadAcidElectrode", "SulfuricAcid" },
                800f,
                0f,
                0.5f,
                noise: NOISE_POLLUTION.NOISY.TIER1,
                decor: BUILDINGS.DECOR.PENALTY.TIER2);

            def.LogicOutputPorts = new List<LogicPorts.Port>
            {
                LogicPorts.Port.OutputPort(
                    BatterySmart.PORT_ID,
                    new CellOffset(0, 0),
                    STRINGS.BUILDINGS.PREFABS.BATTERYSMART.LOGIC_PORT,
                    STRINGS.BUILDINGS.PREFABS.BATTERYSMART.LOGIC_PORT_ACTIVE,
                    STRINGS.BUILDINGS.PREFABS.BATTERYSMART.LOGIC_PORT_INACTIVE,
                    show_wire_missing_icon: true)
            };
            def.AddSearchTerms(STRINGS.SEARCH_TERMS.POWER);
            def.AddSearchTerms(STRINGS.SEARCH_TERMS.BATTERY);
            return def;
        }

        public override void ConfigureBuildingTemplate(GameObject go, Tag prefab_tag)
        {
            base.ConfigureBuildingTemplate(go, prefab_tag);
            go.GetComponent<KPrefabID>().AddTag(RoomConstraints.ConstraintTags.PowerBuilding);
        }

        public override void DoPostConfigureComplete(GameObject go)
        {
            BatterySmart batterySmart = go.AddOrGet<BatterySmart>();
            batterySmart.capacity = LeadAcidBatteryRegistry.VanillaSmartCapacityJ * (1f + LeadAcidBatteryRegistry.CapacityBonusMultiplier);
            batterySmart.joulesLostPerSecond = LeadAcidBatteryRegistry.VanillaSmartLeakJPerSec * LeadAcidBatteryRegistry.LeakMultiplier;
            batterySmart.powerSortOrder = 1000;
            base.DoPostConfigureComplete(go);
        }
    }

    [HarmonyPatch(typeof(Localization), nameof(Localization.Initialize))]
    public static class Localization_Initialize_LeadAcidBattery_Patch
    {
        public static void Postfix()
        {
            LeadAcidBatteryRegistry.RegisterStrings();
        }
    }

    [HarmonyPatch(typeof(Db), nameof(Db.Initialize))]
    public static class Db_Initialize_LeadAcidBattery_Patch
    {
        public static void Postfix()
        {
            LeadAcidBatteryRegistry.RegisterStrings();
        }
    }

    [HarmonyPatch(typeof(GeneratedBuildings), nameof(GeneratedBuildings.LoadGeneratedBuildings))]
    public static class GeneratedBuildings_LoadGeneratedBuildings_LeadAcidBatteryPatch
    {
        public static void Postfix()
        {
            LeadAcidBatteryRegistry.RegisterInBuildMenu();
        }
    }

    [HarmonyPatch(typeof(Database.Techs), nameof(Database.Techs.Init))]
    public static class Techs_Init_LeadAcidBatteryPatch
    {
        public static void Postfix(Database.Techs __instance)
        {
            LeadAcidBatteryRegistry.RegisterInTechTree(__instance);
        }
    }

    [HarmonyPatch(typeof(CraftingTableConfig), nameof(CraftingTableConfig.ConfigureBuildingTemplate))]
    public static class CraftingTableConfig_LeadAcidElectrodeRecipe_Patch
    {
        public static void Postfix()
        {
            LeadAcidBatteryRegistry.RegisterCraftingTableRecipe();
        }
    }

    // Allow liquid SulfuricAcid to appear as a building construction material selector option
    // (vanilla GetValidMaterials filters out non-solid elements).
    [HarmonyPatch(typeof(MaterialSelector), nameof(MaterialSelector.GetValidMaterials))]
    public static class MaterialSelector_GetValidMaterials_SulfuricAcidPatch
    {
        public static void Postfix(Tag __0, List<Tag> __result)
        {
            if (__result == null || !IsSulfuricAcidCategory(__0))
            {
                return;
            }
            Element elem = ElementLoader.FindElementByHash(SulfurChemistryElements.SulfuricAcidHash);
            if (elem != null && elem.tag.IsValid && !__result.Contains(elem.tag))
            {
                __result.Add(elem.tag);
            }
        }

        private static bool IsSulfuricAcidCategory(Tag tag)
        {
            if (!tag.IsValid)
            {
                return false;
            }
            Tag acidTag = SulfurChemistryElements.SulfuricAcidTag;
            if (acidTag.IsValid && tag == acidTag)
            {
                return true;
            }
            return string.Equals(tag.ToString(), SulfurChemistryElements.SulfuricAcidId, StringComparison.OrdinalIgnoreCase);
        }
    }

    [HarmonyPatch(typeof(Recipe.Ingredient), nameof(Recipe.Ingredient.GetElementOptions))]
    public static class RecipeIngredient_GetElementOptions_SulfuricAcidPatch
    {
        public static void Postfix(Recipe.Ingredient __instance, List<Element> __result)
        {
            if (__instance == null || __result == null || !__instance.tag.IsValid)
            {
                return;
            }
            if (!string.Equals(__instance.tag.ToString(), SulfurChemistryElements.SulfuricAcidId, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
            Element elem = ElementLoader.FindElementByHash(SulfurChemistryElements.SulfuricAcidHash);
            if (elem != null && !__result.Contains(elem))
            {
                __result.Add(elem);
            }
        }
    }
}
