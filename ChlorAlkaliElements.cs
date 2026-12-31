using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace OniUtils
{
    /// <summary>
    /// Registers the full chlor-alkali &amp; acid-base element set (including missing phase-change states
    /// so no element ever displays -273.2 °C):
    ///   - ChlorineWater            (氯水,         liq, emerald green)
    ///   - HydrochloricAcid         (盐酸,         liq, pale emerald, 20.2 wt% azeotrope)
    ///   - HydrogenChloride         (氯化氢,       gas, pale emerald)
    ///   - LiquidHydrogenChloride   (液态氯化氢,   liq, pale emerald)
    ///   - SolidHydrogenChloride    (固态氯化氢,   sol, pale emerald)
    ///   - SodiumHydroxideSolution  (氢氧化钠溶液, liq, pale blue, 25.26 wt% matching Brine electrolysis)
    ///   - SodiumHydroxide          (氢氧化钠,     sol, bluish white)
    ///   - MoltenSodiumHydroxide    (熔融氢氧化钠, liq, pearly white)
    ///   - SodiumHydroxideGas       (气态氢氧化钠, gas, misty white)
    ///   - SodiumSulfate            (硫酸钠,       sol, inert white)
    ///   - MoltenSodiumSulfate      (熔融硫酸钠,   liq, warm white)
    ///   - SodiumSulfateGas         (气态硫酸钠,   gas, misty warm white)
    ///   - SodiumSulfite            (亚硫酸钠,     sol, pale cream; debris oxidizes in O2 to Na2SO4)
    ///   - MoltenSodiumSulfite      (熔融亚硫酸钠, liq, cream amber)
    ///   - SodiumSulfiteGas         (气态亚硫酸钠, gas, pale cream mist)
    /// </summary>
    public static class ChlorAlkaliElements
    {
        public const string ChlorineWaterId = "ChlorineWater";
        public const string ChlorineIceId = "ChlorineIce";
        public const string HydrochloricAcidId = "HydrochloricAcid";
        public const string HydrochloricAcidIceId = "HydrochloricAcidIce";
        public const string HydrogenChlorideId = "HydrogenChloride";
        public const string LiquidHydrogenChlorideId = "LiquidHydrogenChloride";
        public const string SolidHydrogenChlorideId = "SolidHydrogenChloride";
        public const string SodiumHydroxideSolutionId = "SodiumHydroxideSolution";
        public const string SodiumHydroxideIceId = "SodiumHydroxideIce";
        public const string SodiumHydroxideId = "SodiumHydroxide";
        public const string MoltenSodiumHydroxideId = "MoltenSodiumHydroxide";
        public const string SodiumHydroxideGasId = "SodiumHydroxideGas";
        public const string SodiumSulfateId = "SodiumSulfate";
        public const string MoltenSodiumSulfateId = "MoltenSodiumSulfate";
        public const string SodiumSulfateGasId = "SodiumSulfateGas";
        public const string SodiumSulfiteId = "SodiumSulfite";
        public const string MoltenSodiumSulfiteId = "MoltenSodiumSulfite";
        public const string SodiumSulfiteGasId = "SodiumSulfiteGas";

        public static readonly SimHashes ChlorineWaterHash = (SimHashes)SulfurChemistryElements.SdbmLower(ChlorineWaterId);
        public static readonly SimHashes ChlorineIceHash = (SimHashes)SulfurChemistryElements.SdbmLower(ChlorineIceId);
        public static readonly SimHashes HydrochloricAcidHash = (SimHashes)SulfurChemistryElements.SdbmLower(HydrochloricAcidId);
        public static readonly SimHashes HydrochloricAcidIceHash = (SimHashes)SulfurChemistryElements.SdbmLower(HydrochloricAcidIceId);
        public static readonly SimHashes HydrogenChlorideHash = (SimHashes)SulfurChemistryElements.SdbmLower(HydrogenChlorideId);
        public static readonly SimHashes LiquidHydrogenChlorideHash = (SimHashes)SulfurChemistryElements.SdbmLower(LiquidHydrogenChlorideId);
        public static readonly SimHashes SolidHydrogenChlorideHash = (SimHashes)SulfurChemistryElements.SdbmLower(SolidHydrogenChlorideId);
        public static readonly SimHashes SodiumHydroxideSolutionHash = (SimHashes)SulfurChemistryElements.SdbmLower(SodiumHydroxideSolutionId);
        public static readonly SimHashes SodiumHydroxideIceHash = (SimHashes)SulfurChemistryElements.SdbmLower(SodiumHydroxideIceId);
        public static readonly SimHashes SodiumHydroxideHash = (SimHashes)SulfurChemistryElements.SdbmLower(SodiumHydroxideId);
        public static readonly SimHashes MoltenSodiumHydroxideHash = (SimHashes)SulfurChemistryElements.SdbmLower(MoltenSodiumHydroxideId);
        public static readonly SimHashes SodiumHydroxideGasHash = (SimHashes)SulfurChemistryElements.SdbmLower(SodiumHydroxideGasId);
        public static readonly SimHashes SodiumSulfateHash = (SimHashes)SulfurChemistryElements.SdbmLower(SodiumSulfateId);
        public static readonly SimHashes MoltenSodiumSulfateHash = (SimHashes)SulfurChemistryElements.SdbmLower(MoltenSodiumSulfateId);
        public static readonly SimHashes SodiumSulfateGasHash = (SimHashes)SulfurChemistryElements.SdbmLower(SodiumSulfateGasId);
        public static readonly SimHashes SodiumSulfiteHash = (SimHashes)SulfurChemistryElements.SdbmLower(SodiumSulfiteId);
        public static readonly SimHashes MoltenSodiumSulfiteHash = (SimHashes)SulfurChemistryElements.SdbmLower(MoltenSodiumSulfiteId);
        public static readonly SimHashes SodiumSulfiteGasHash = (SimHashes)SulfurChemistryElements.SdbmLower(SodiumSulfiteGasId);

        public static Tag ChlorineWaterTag { get; private set; }
        public static Tag ChlorineIceTag { get; private set; }
        public static Tag HydrochloricAcidTag { get; private set; }
        public static Tag HydrochloricAcidIceTag { get; private set; }
        public static Tag HydrogenChlorideTag { get; private set; }
        public static Tag LiquidHydrogenChlorideTag { get; private set; }
        public static Tag SolidHydrogenChlorideTag { get; private set; }
        public static Tag SodiumHydroxideSolutionTag { get; private set; }
        public static Tag SodiumHydroxideIceTag { get; private set; }
        public static Tag SodiumHydroxideTag { get; private set; }
        public static Tag MoltenSodiumHydroxideTag { get; private set; }
        public static Tag SodiumHydroxideGasTag { get; private set; }
        public static Tag SodiumSulfateTag { get; private set; }
        public static Tag MoltenSodiumSulfateTag { get; private set; }
        public static Tag SodiumSulfateGasTag { get; private set; }
        public static Tag SodiumSulfiteTag { get; private set; }
        public static Tag MoltenSodiumSulfiteTag { get; private set; }
        public static Tag SodiumSulfiteGasTag { get; private set; }

        public static ushort ChlorineGasIdx { get; private set; } = ushort.MaxValue;
        public static ushort ChlorineWaterIdx { get; private set; } = ushort.MaxValue;
        public static ushort HydrochloricAcidIdx { get; private set; } = ushort.MaxValue;
        public static ushort HydrogenChlorideIdx { get; private set; } = ushort.MaxValue;
        public static ushort SodiumHydroxideSolutionIdx { get; private set; } = ushort.MaxValue;
        public static ushort MoltenSodiumHydroxideIdx { get; private set; } = ushort.MaxValue;

        // Molar masses (g/mol)
        public const float MolarMassCl2 = 70.906f;
        public const float MolarMassHCl = 36.461f;
        public const float MolarMassNaOH = 39.997f;
        public const float MolarMassNaCl = 58.443f;
        public const float MolarMassNaClO = 74.442f;
        public const float MolarMassNa2SO4 = 142.04f;
        public const float MolarMassNa2SO3 = 126.04f;

        // Solution concentrations & reaction thresholds
        public const float ChlorineWaterSolubility = 0.18f; // Game-relaxed 18% (0.18 kg Cl2 per 1 kg Water)
        public const float ChlorineWaterDecompTempK = 353.15f; // 80 °C
        public const float HClSolutionMassFrac = 0.202f;       // 20.2 wt% azeotrope
        public const float HClDecompTempK = 383.15f;           // 110 °C
        public const float NaOHSolutionMassFrac = 0.2526f;     // 25.26 wt% (matches 30% Brine electrolysis exactly)
        public const float NaOHSolutionBoilTempK = 385.15f;    // 112 °C (25%~30% NaOH aqueous boiling point)

        // Colors
        public static readonly Color32 ChlorineWaterColor = new Color32(57, 201, 130, 255);          // 翠绿
        public static readonly Color32 ChlorineIceColor = new Color32(114, 214, 164, 255);
        public static readonly Color32 HydrochloricAcidColor = new Color32(122, 220, 160, 255);      // 浅翠绿
        public static readonly Color32 HydrochloricAcidIceColor = new Color32(158, 228, 186, 255);
        public static readonly Color32 HydrogenChlorideColor = new Color32(155, 232, 184, 255);      // 浅翠绿
        public static readonly Color32 LiquidHClColor = new Color32(128, 216, 164, 255);
        public static readonly Color32 SolidHClColor = new Color32(168, 232, 194, 255);
        public static readonly Color32 NaOHSolutionColor = new Color32(142, 214, 245, 255);          // 比水浅的蓝
        public static readonly Color32 NaOHIceColor = new Color32(178, 228, 248, 255);
        public static readonly Color32 NaOHSolidColor = new Color32(220, 236, 245, 255);             // 灰白偏蓝
        public static readonly Color32 MoltenNaOHColor = new Color32(238, 245, 248, 255);            // 亮乳白
        public static readonly Color32 NaOHGasColor = new Color32(226, 238, 242, 255);
        public static readonly Color32 SodiumSulfateColor = new Color32(236, 238, 232, 255);         // 惰性白
        public static readonly Color32 MoltenSodiumSulfateColor = new Color32(232, 228, 212, 255);
        public static readonly Color32 SodiumSulfateGasColor = new Color32(236, 238, 234, 255);
        public static readonly Color32 SodiumSulfiteColor = new Color32(239, 233, 200, 255);         // 淡米白
        public static readonly Color32 MoltenSodiumSulfiteColor = new Color32(235, 228, 194, 255);
        public static readonly Color32 SodiumSulfiteGasColor = new Color32(238, 232, 204, 255);

        private static bool indicesReady;

        public static void RegisterStrings()
        {
            Strings.Add("STRINGS.ELEMENTS.CHLORINEWATER.NAME", "氯水");
            Strings.Add("STRINGS.ELEMENTS.CHLORINEWATER.DESC",
                "翠绿色的氯气水溶液，含有游离氯、氯化氢与次氯酸，具有极强杀菌能力。\n" +
                "每秒清除自身格内全部病菌，并杀灭相邻格子 50% 病菌。\n" +
                "在 80 °C 时分解为<b>氯气</b>和<b>水</b>。");

            Strings.Add("STRINGS.ELEMENTS.CHLORINEICE.NAME", "氯冰");
            Strings.Add("STRINGS.ELEMENTS.CHLORINEICE.DESC",
                "冷却至 -2 °C 以下冻结的翠绿色氯水冰体，升温至 -2 °C 以上融化回<b>氯水</b>。");

            Strings.Add("STRINGS.ELEMENTS.HYDROCHLORICACID.NAME", "盐酸");
            Strings.Add("STRINGS.ELEMENTS.HYDROCHLORICACID.DESC",
                "浅翠绿色的氯化氢水溶液，会迅速腐蚀无防护复制人。\n" +
                "持续腐蚀铝、铁/钢、锌、钴、镍、铅、铀等金属结构并放出<b>氢气</b>。\n" +
                "在 110 °C 时分解为<b>氯化氢</b>和<b>蒸汽</b>；与<b>氢氧化钠溶液</b>放热中和为<b>浓盐水</b>。");

            Strings.Add("STRINGS.ELEMENTS.HYDROCHLORICACIDICE.NAME", "盐酸冰");
            Strings.Add("STRINGS.ELEMENTS.HYDROCHLORICACIDICE.DESC",
                "冷却至 -50 °C 以下冻结的浅翠绿色盐酸冰体，升温至 -50 °C 以上融化回<b>盐酸</b>。");

            Strings.Add("STRINGS.ELEMENTS.HYDROGENCHLORIDE.NAME", "氯化氢");
            Strings.Add("STRINGS.ELEMENTS.HYDROGENCHLORIDE.DESC",
                "浅翠绿色刺激性酸性气体，密度介于氧气和二氧化碳之间。\n" +
                "对复制人的刺激与氯气相近；沸点 -85.1 °C，熔点 -114.2 °C。\n" +
                "接触液态<b>水</b>且混温低于 110 °C 时，会重新溶解为<b>盐酸</b>。");

            Strings.Add("STRINGS.ELEMENTS.LIQUIDHYDROGENCHLORIDE.NAME", "液态氯化氢");
            Strings.Add("STRINGS.ELEMENTS.LIQUIDHYDROGENCHLORIDE.DESC",
                "冷却至 -85.1 °C 以下液化的氯化氢，在 -114.2 °C 时凝固。");

            Strings.Add("STRINGS.ELEMENTS.SOLIDHYDROGENCHLORIDE.NAME", "固态氯化氢");
            Strings.Add("STRINGS.ELEMENTS.SOLIDHYDROGENCHLORIDE.DESC",
                "冷却至 -114.2 °C 以下凝固的浅翠绿色氯化氢晶体。");

            Strings.Add("STRINGS.ELEMENTS.SODIUMHYDROXIDESOLUTION.NAME", "氢氧化钠溶液");
            Strings.Add("STRINGS.ELEMENTS.SODIUMHYDROXIDESOLUTION.DESC",
                "浅蓝色强碱溶液，会迅速灼蚀无防护复制人，并腐蚀铝和锌放出<b>氢气</b>。\n" +
                "在 112 °C 左右沸腾分离为<b>蒸汽</b>和<b>氢氧化钠</b>固体；可吸收<b>二氧化碳</b>或与酸放热中和。");

            Strings.Add("STRINGS.ELEMENTS.SODIUMHYDROXIDEICE.NAME", "氢氧化钠冰");
            Strings.Add("STRINGS.ELEMENTS.SODIUMHYDROXIDEICE.DESC",
                "冷却至 -18 °C 以下冻结的浅蓝色烧碱冰体，升温至 -18 °C 以上融化回<b>氢氧化钠溶液</b>。");

            Strings.Add("STRINGS.ELEMENTS.SODIUMHYDROXIDE.NAME", "氢氧化钠");
            Strings.Add("STRINGS.ELEMENTS.SODIUMHYDROXIDE.DESC",
                "强碱性白色固体（烧碱），熔点 318 °C。\n" +
                "遇<b>水</b>会放热溶解为<b>氢氧化钠溶液</b>，遇<b>二氧化碳</b>转化为<b>碳酸钠</b>；也可在<b>固液接触器</b>中稳定配制。");

            Strings.Add("STRINGS.ELEMENTS.MOLTENSODIUMHYDROXIDE.NAME", "熔融氢氧化钠");
            Strings.Add("STRINGS.ELEMENTS.MOLTENSODIUMHYDROXIDE.DESC",
                "318 °C 以上熔化的强碱熔液，沸点 1388 °C。无防护复制人浸泡其中会快速受伤。");

            Strings.Add("STRINGS.ELEMENTS.SODIUMHYDROXIDEGAS.NAME", "气态氢氧化钠");
            Strings.Add("STRINGS.ELEMENTS.SODIUMHYDROXIDEGAS.DESC",
                "1388 °C 以上汽化的强碱蒸气。");

            Strings.Add("STRINGS.ELEMENTS.SODIUMSULFATE.NAME", "硫酸钠");
            Strings.Add("STRINGS.ELEMENTS.SODIUMSULFATE.DESC",
                "硫酸与氢氧化钠中和生成的惰性白色晶体，熔点 884 °C。");

            Strings.Add("STRINGS.ELEMENTS.MOLTENSODIUMSULFATE.NAME", "熔融硫酸钠");
            Strings.Add("STRINGS.ELEMENTS.MOLTENSODIUMSULFATE.DESC",
                "884 °C 以上熔化的硫酸钠熔液，沸点 1429 °C。");

            Strings.Add("STRINGS.ELEMENTS.SODIUMSULFATEGAS.NAME", "气态硫酸钠");
            Strings.Add("STRINGS.ELEMENTS.SODIUMSULFATEGAS.DESC",
                "1429 °C 以上汽化的硫酸钠蒸气。");

            Strings.Add("STRINGS.ELEMENTS.SODIUMSULFITE.NAME", "亚硫酸钠");
            Strings.Add("STRINGS.ELEMENTS.SODIUMSULFITE.DESC",
                "亚硫酸与氢氧化钠中和生成的还原性固体，熔点 500 °C。暴露在<b>氧气</b>中的碎片会持续吸收氧气并氧化为<b>硫酸钠</b>。");

            Strings.Add("STRINGS.ELEMENTS.MOLTENSODIUMSULFITE.NAME", "熔融亚硫酸钠");
            Strings.Add("STRINGS.ELEMENTS.MOLTENSODIUMSULFITE.DESC",
                "500 °C 以上熔化的亚硫酸钠熔液，沸点 1300 °C。");

            Strings.Add("STRINGS.ELEMENTS.SODIUMSULFITEGAS.NAME", "气态亚硫酸钠");
            Strings.Add("STRINGS.ELEMENTS.SODIUMSULFITEGAS.DESC",
                "1300 °C 以上汽化的亚硫酸钠蒸气。");
        }

        public static bool EnsureIndices()
        {
            if (indicesReady && ChlorineWaterIdx != ushort.MaxValue && ChlorineGasIdx != ushort.MaxValue)
            {
                return true;
            }
            if (ElementLoader.elements == null || ElementLoader.elements.Count == 0)
            {
                return false;
            }

            ChlorineGasIdx = ElementLoader.GetElementIndex(SimHashes.ChlorineGas);
            ChlorineWaterIdx = ElementLoader.GetElementIndex(ChlorineWaterHash);
            HydrochloricAcidIdx = ElementLoader.GetElementIndex(HydrochloricAcidHash);
            HydrogenChlorideIdx = ElementLoader.GetElementIndex(HydrogenChlorideHash);
            SodiumHydroxideSolutionIdx = ElementLoader.GetElementIndex(SodiumHydroxideSolutionHash);
            MoltenSodiumHydroxideIdx = ElementLoader.GetElementIndex(MoltenSodiumHydroxideHash);

            indicesReady = ChlorineGasIdx != ushort.MaxValue
                && ChlorineWaterIdx != ushort.MaxValue
                && HydrochloricAcidIdx != ushort.MaxValue
                && HydrogenChlorideIdx != ushort.MaxValue
                && SodiumHydroxideSolutionIdx != ushort.MaxValue
                && MoltenSodiumHydroxideIdx != ushort.MaxValue;

            return indicesReady;
        }

        public static void Reset()
        {
            indicesReady = false;
        }

        internal static void InjectSubstances(Dictionary<string, SubstanceTable> substanceTablesByDlc)
        {
            if (substanceTablesByDlc == null || !substanceTablesByDlc.TryGetValue("", out SubstanceTable baseTable) || baseTable == null)
            {
                return;
            }
            List<Substance> list = baseTable.GetList();
            if (list == null)
            {
                return;
            }

            Substance gasTemplate = baseTable.GetSubstance(SimHashes.ChlorineGas);
            Substance waterTemplate = baseTable.GetSubstance(SimHashes.Water);
            Substance liquidClTemplate = baseTable.GetSubstance(SimHashes.Chlorine) ?? waterTemplate;
            Substance solidClTemplate = baseTable.GetSubstance(SimHashes.SolidChlorine);
            Substance saltTemplate = baseTable.GetSubstance(SimHashes.Salt) ?? solidClTemplate;
            if (gasTemplate == null || waterTemplate == null || saltTemplate == null)
            {
                Debug.LogWarning("[Oni-Utils] ChlorAlkali: missing base template substances.");
                return;
            }

            EnsureSubstance(baseTable, list, waterTemplate, ChlorineWaterHash, ChlorineWaterColor, true, Substance.SubstanceTexture.None, false);
            EnsureSubstance(baseTable, list, solidClTemplate ?? saltTemplate, ChlorineIceHash, ChlorineIceColor, false, Substance.SubstanceTexture.None, false);
            EnsureSubstance(baseTable, list, waterTemplate, HydrochloricAcidHash, HydrochloricAcidColor, true, Substance.SubstanceTexture.None, false);
            EnsureSubstance(baseTable, list, solidClTemplate ?? saltTemplate, HydrochloricAcidIceHash, HydrochloricAcidIceColor, false, Substance.SubstanceTexture.None, false);
            EnsureSubstance(baseTable, list, gasTemplate, HydrogenChlorideHash, HydrogenChlorideColor, false, Substance.SubstanceTexture.None, false);
            EnsureSubstance(baseTable, list, liquidClTemplate, LiquidHydrogenChlorideHash, LiquidHClColor, true, Substance.SubstanceTexture.None, false);
            EnsureSubstance(baseTable, list, solidClTemplate ?? saltTemplate, SolidHydrogenChlorideHash, SolidHClColor, false, Substance.SubstanceTexture.None, false);

            EnsureSubstance(baseTable, list, waterTemplate, SodiumHydroxideSolutionHash, NaOHSolutionColor, true, Substance.SubstanceTexture.None, false);
            EnsureSubstance(baseTable, list, solidClTemplate ?? saltTemplate, SodiumHydroxideIceHash, NaOHIceColor, false, Substance.SubstanceTexture.None, false);
            EnsureSubstance(baseTable, list, saltTemplate, SodiumHydroxideHash, NaOHSolidColor, false, Substance.SubstanceTexture.None, false);
            EnsureSubstance(baseTable, list, waterTemplate, MoltenSodiumHydroxideHash, MoltenNaOHColor, true, Substance.SubstanceTexture.Thick, false);
            EnsureSubstance(baseTable, list, gasTemplate, SodiumHydroxideGasHash, NaOHGasColor, false, Substance.SubstanceTexture.None, false);

            EnsureSubstance(baseTable, list, saltTemplate, SodiumSulfateHash, SodiumSulfateColor, false, Substance.SubstanceTexture.None, false);
            EnsureSubstance(baseTable, list, waterTemplate, MoltenSodiumSulfateHash, MoltenSodiumSulfateColor, true, Substance.SubstanceTexture.Thick, false);
            EnsureSubstance(baseTable, list, gasTemplate, SodiumSulfateGasHash, SodiumSulfateGasColor, false, Substance.SubstanceTexture.None, false);
            EnsureSubstance(baseTable, list, saltTemplate, SodiumSulfiteHash, SodiumSulfiteColor, false, Substance.SubstanceTexture.None, false);
            EnsureSubstance(baseTable, list, waterTemplate, MoltenSodiumSulfiteHash, MoltenSodiumSulfiteColor, true, Substance.SubstanceTexture.Thick, false);
            EnsureSubstance(baseTable, list, gasTemplate, SodiumSulfiteGasHash, SodiumSulfiteGasColor, false, Substance.SubstanceTexture.None, false);
        }

        private static void EnsureSubstance(
            SubstanceTable table,
            List<Substance> list,
            Substance template,
            SimHashes elementId,
            Color32 colour,
            bool usesCaustics,
            Substance.SubstanceTexture texture,
            bool isOpaqueLiquid)
        {
            Substance existing = table.GetSubstance(elementId);
            Substance s = existing ?? new Substance();

            s.elementID = elementId;
            s.colour = colour;
            s.uiColour = colour;
            s.conduitColour = colour;
            s.material = template.material;
            s.anim = template.anim;

            Traverse trTemplate = Traverse.Create(template);
            Traverse tr = Traverse.Create(s);

            KAnimFile[] templateAnims = trTemplate.Field("anims").GetValue<KAnimFile[]>();
            KAnimFile[] anims = (templateAnims != null && templateAnims.Length > 0)
                ? (KAnimFile[])templateAnims.Clone()
                : (template.anim != null ? new[] { template.anim } : null);
            tr.Field("anims").SetValue(anims);
            tr.Field("showInEditor").SetValue(true);

            FieldInfo fallStart = typeof(Substance).GetField("fallingStartSound", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            FieldInfo fallStop = typeof(Substance).GetField("fallingStopSound", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (fallStart != null) fallStart.SetValue(s, fallStart.GetValue(template));
            if (fallStop != null) fallStop.SetValue(s, fallStop.GetValue(template));

            Gradient grad = new Gradient { colorKeys = new[] { new GradientColorKey(colour, 0f) } };
            tr.Field("usesCaustics").SetValue(usesCaustics);
            tr.Field("glows").SetValue(false);
            tr.Field("metalic").SetValue(false);
            tr.Field("isOpaqueLiquid").SetValue(isOpaqueLiquid);
            tr.Field("texture").SetValue(texture);
            tr.Field("gradient").SetValue(grad);

            if (existing == null)
            {
                list.Add(s);
            }
        }

        private static void SetProp(object obj, Type t, string name, object value)
        {
            PropertyInfo pi = t.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (pi != null && pi.CanWrite)
            {
                pi.SetValue(obj, value, null);
            }
        }

        private static object GetProp(object obj, Type t, string name)
        {
            PropertyInfo pi = t.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            return pi != null ? pi.GetValue(obj, null) : null;
        }

        private static object CreateEntry(Type entryType, string elementId, Element.State state,
            float specificHeatCapacity, float thermalConductivity, float molarMass,
            float defaultTemp, float defaultMass, float defaultPressure, float maxMass,
            float? lowTemp, string lowTempTarget, float? highTemp, string highTempTarget,
            float flow, float liquidCompression, float speed,
            float minHorizontalFlow, float minVerticalFlow,
            float solidAreaMult, float liquidAreaMult, float gasAreaMult,
            float lightAbs, float radAbs, string materialCategory, string locId,
            float strength = 0f, byte hardness = 0)
        {
            object entry = Activator.CreateInstance(entryType);
            SetProp(entry, entryType, "elementId", elementId);
            SetProp(entry, entryType, "state", state);
            SetProp(entry, entryType, "specificHeatCapacity", specificHeatCapacity);
            SetProp(entry, entryType, "thermalConductivity", thermalConductivity);
            SetProp(entry, entryType, "molarMass", molarMass);
            SetProp(entry, entryType, "defaultTemperature", defaultTemp);
            SetProp(entry, entryType, "defaultMass", defaultMass);
            SetProp(entry, entryType, "defaultPressure", defaultPressure);
            SetProp(entry, entryType, "maxMass", maxMass);
            SetProp(entry, entryType, "lowTemp", lowTemp);
            SetProp(entry, entryType, "lowTempTransitionTarget", lowTempTarget);
            SetProp(entry, entryType, "highTemp", highTemp);
            SetProp(entry, entryType, "highTempTransitionTarget", highTempTarget);
            SetProp(entry, entryType, "flow", flow);
            SetProp(entry, entryType, "liquidCompression", liquidCompression);
            SetProp(entry, entryType, "speed", speed);
            SetProp(entry, entryType, "minHorizontalFlow", minHorizontalFlow);
            SetProp(entry, entryType, "minVerticalFlow", minVerticalFlow);
            SetProp(entry, entryType, "solidSurfaceAreaMultiplier", solidAreaMult);
            SetProp(entry, entryType, "liquidSurfaceAreaMultiplier", liquidAreaMult);
            SetProp(entry, entryType, "gasSurfaceAreaMultiplier", gasAreaMult);
            SetProp(entry, entryType, "lightAbsorptionFactor", lightAbs);
            SetProp(entry, entryType, "radiationAbsorptionFactor", radAbs);
            SetProp(entry, entryType, "radiationPer1000Mass", 0f);
            SetProp(entry, entryType, "toxicity", 0f);
            SetProp(entry, entryType, "strength", strength);
            SetProp(entry, entryType, "hardness", hardness);
            SetProp(entry, entryType, "materialCategory", materialCategory);
            SetProp(entry, entryType, "isDisabled", false);
            SetProp(entry, entryType, "localizationID", locId);
            SetProp(entry, entryType, "dlcId", "");
            return entry;
        }

        internal static void InjectElementEntries(IList resultList)
        {
            if (resultList == null || !resultList.GetType().IsGenericType)
            {
                return;
            }
            Type entryType = resultList.GetType().GetGenericArguments()[0];
            HashSet<string> existing = new HashSet<string>();
            for (int i = 0; i < resultList.Count; i++)
            {
                if (resultList[i] == null) continue;
                string id = GetProp(resultList[i], entryType, "elementId") as string;
                if (!string.IsNullOrEmpty(id)) existing.Add(id);
            }

            void AddIfMissing(string id, Element.State state, float shc, float tc, float molar,
                float defTemp, float defMass, float defPress, float maxMass,
                float? lowTemp, string lowTarget, float? highTemp, string highTarget,
                float flow, float speed, float minH, float minV,
                float lightAbs, float radAbs, string cat, float strength = 0f, byte hardness = 0)
            {
                if (existing.Contains(id)) return;
                bool isSolid = state == Element.State.Solid;
                bool isGas = state == Element.State.Gas;
                resultList.Add(CreateEntry(
                    entryType, id, state, shc, tc, molar,
                    defTemp, defMass, defPress, maxMass,
                    lowTemp, lowTarget, highTemp, highTarget,
                    flow, isGas || isSolid ? 1f : 1.01f, speed, minH, minV,
                    isGas ? 25f : 1f, state == Element.State.Liquid ? 25f : 1f, 1f,
                    lightAbs, radAbs, cat, "STRINGS.ELEMENTS." + id.ToUpperInvariant() + ".NAME",
                    strength, hardness));
            }

            // Chlorine water (18% relaxed solubility; decomp at 80 °C via C#)
            AddIfMissing(ChlorineWaterId, Element.State.Liquid, 4.10f, 0.60f, MolarMassCl2,
                298.15f, 1000f, 0f, 1000f, 271.15f, ChlorineIceId, 353.15f, null,
                0f, 120f, 0.01f, 0.01f, 0.25f, 0.78f, null);
            AddIfMissing(ChlorineIceId, Element.State.Solid, 2.05f, 2.18f, MolarMassCl2,
                260f, 1000f, 0f, 1000f, 0f, null, 271.15f, ChlorineWaterId,
                0f, 0f, 0f, 0f, 0.60f, 0.78f, "Liquifiable", 0.2f, 15);

            // Hydrochloric acid (20.2% azeotrope; decomp at 110 °C via C#)
            AddIfMissing(HydrochloricAcidId, Element.State.Liquid, 3.20f, 0.40f, MolarMassHCl,
                298.15f, 1100f, 0f, 1100f, 223.15f, HydrochloricAcidIceId, 383.15f, null,
                0f, 115f, 0.01f, 0.01f, 0.25f, 0.78f, null);
            AddIfMissing(HydrochloricAcidIceId, Element.State.Solid, 1.85f, 1.60f, MolarMassHCl,
                210f, 1100f, 0f, 1150f, 0f, null, 223.15f, HydrochloricAcidId,
                0f, 0f, 0f, 0f, 0.60f, 0.78f, "Liquifiable", 0.2f, 15);

            // HCl gas / liquid / solid full phase chain (-85.05 °C / -114.22 °C)
            AddIfMissing(HydrogenChlorideId, Element.State.Gas, 0.799f, 0.0198f, MolarMassHCl,
                300f, 1f, 101.3f, 1.8f, 188.10f, LiquidHydrogenChlorideId, 10000f, null,
                0.1f, 0f, 0f, 0f, 0.18f, 0.08f, "Unbreathable");
            AddIfMissing(LiquidHydrogenChlorideId, Element.State.Liquid, 1.65f, 0.21f, MolarMassHCl,
                175f, 1190f, 0f, 1190f, 158.93f, SolidHydrogenChlorideId, 188.10f, HydrogenChlorideId,
                0f, 135f, 0.01f, 0.01f, 0.30f, 0.74f, null);
            AddIfMissing(SolidHydrogenChlorideId, Element.State.Solid, 1.05f, 0.45f, MolarMassHCl,
                145f, 1190f, 0f, 1470f, 0f, null, 158.93f, LiquidHydrogenChlorideId,
                0f, 0f, 0f, 0f, 1f, 0.74f, "Liquifiable", 0.2f, 15);

            // NaOH aqueous (25.26 wt%, boils at 112 °C via C# -> Steam + solid NaOH debris)
            AddIfMissing(SodiumHydroxideSolutionId, Element.State.Liquid, 3.60f, 0.64f, MolarMassNaOH,
                298.15f, 1280f, 0f, 1280f, 255.15f, SodiumHydroxideIceId, 385.15f, null,
                0f, 105f, 0.01f, 0.01f, 0.28f, 0.80f, null);
            AddIfMissing(SodiumHydroxideIceId, Element.State.Solid, 1.95f, 1.80f, MolarMassNaOH,
                245f, 1280f, 0f, 1350f, 0f, null, 255.15f, SodiumHydroxideSolutionId,
                0f, 0f, 0f, 0f, 0.65f, 0.80f, "Liquifiable", 0.25f, 18);

            // NaOH solid / molten / gas full phase chain (318 °C / 1388 °C)
            AddIfMissing(SodiumHydroxideId, Element.State.Solid, 1.49f, 0.90f, MolarMassNaOH,
                298.15f, 1000f, 0f, 2130f, 0f, null, 591.15f, MoltenSodiumHydroxideId,
                0f, 0f, 0f, 0f, 1f, 0.78f, "Other", 0.5f, 25);
            AddIfMissing(MoltenSodiumHydroxideId, Element.State.Liquid, 2.14f, 0.60f, MolarMassNaOH,
                620f, 1780f, 0f, 1780f, 591.15f, SodiumHydroxideId, 1661.15f, SodiumHydroxideGasId,
                0f, 65f, 0.05f, 0.05f, 0.65f, 0.80f, null);
            AddIfMissing(SodiumHydroxideGasId, Element.State.Gas, 1.24f, 0.04f, MolarMassNaOH,
                1720f, 1f, 101.3f, 1.8f, 1661.15f, MoltenSodiumHydroxideId, 10000f, null,
                0.1f, 0f, 0f, 0f, 0.30f, 0.10f, "Unbreathable");

            // Sodium sulfate (inert solid, mp = 884 °C) + molten (bp = 1429 °C) + gas
            AddIfMissing(SodiumSulfateId, Element.State.Solid, 0.90f, 0.55f, MolarMassNa2SO4,
                298.15f, 1000f, 0f, 2664f, 0f, null, 1157.15f, MoltenSodiumSulfateId,
                0f, 0f, 0f, 0f, 1f, 0.80f, "Other", 0.6f, 25);
            AddIfMissing(MoltenSodiumSulfateId, Element.State.Liquid, 1.39f, 0.50f, MolarMassNa2SO4,
                1200f, 2060f, 0f, 2060f, 1157.15f, SodiumSulfateId, 1702.15f, SodiumSulfateGasId,
                0f, 55f, 0.05f, 0.05f, 0.70f, 0.80f, null);
            AddIfMissing(SodiumSulfateGasId, Element.State.Gas, 0.85f, 0.03f, MolarMassNa2SO4,
                1750f, 1f, 101.3f, 1.8f, 1702.15f, MoltenSodiumSulfateId, 10000f, null,
                0.1f, 0f, 0f, 0f, 0.30f, 0.10f, "Unbreathable");

            // Sodium sulfite (reducing solid; debris oxidizes in O2 -> Na2SO4) + molten (500 °C) + gas (1300 °C)
            AddIfMissing(SodiumSulfiteId, Element.State.Solid, 0.86f, 0.45f, MolarMassNa2SO3,
                298.15f, 1000f, 0f, 2633f, 0f, null, 773.15f, MoltenSodiumSulfiteId,
                0f, 0f, 0f, 0f, 1f, 0.78f, "Other", 0.5f, 20);
            AddIfMissing(MoltenSodiumSulfiteId, Element.State.Liquid, 1.25f, 0.45f, MolarMassNa2SO3,
                820f, 2100f, 0f, 2100f, 773.15f, SodiumSulfiteId, 1573.15f, SodiumSulfiteGasId,
                0f, 55f, 0.05f, 0.05f, 0.70f, 0.80f, null);
            AddIfMissing(SodiumSulfiteGasId, Element.State.Gas, 0.78f, 0.03f, MolarMassNa2SO3,
                1620f, 1f, 101.3f, 1.8f, 1573.15f, MoltenSodiumSulfiteId, 10000f, null,
                0.1f, 0f, 0f, 0f, 0.30f, 0.10f, "Unbreathable");
        }

        internal static void RegisterCustomTags()
        {
            Dictionary<SimHashes, Tag> map =
                Traverse.Create(typeof(GameTagExtensions)).Field("simHashToTag").GetValue<Dictionary<SimHashes, Tag>>();

            ChlorineWaterTag = RegisterOneTag(map, ChlorineWaterId, ChlorineWaterHash);
            ChlorineIceTag = RegisterOneTag(map, ChlorineIceId, ChlorineIceHash);
            HydrochloricAcidTag = RegisterOneTag(map, HydrochloricAcidId, HydrochloricAcidHash);
            HydrochloricAcidIceTag = RegisterOneTag(map, HydrochloricAcidIceId, HydrochloricAcidIceHash);
            HydrogenChlorideTag = RegisterOneTag(map, HydrogenChlorideId, HydrogenChlorideHash);
            LiquidHydrogenChlorideTag = RegisterOneTag(map, LiquidHydrogenChlorideId, LiquidHydrogenChlorideHash);
            SolidHydrogenChlorideTag = RegisterOneTag(map, SolidHydrogenChlorideId, SolidHydrogenChlorideHash);
            SodiumHydroxideSolutionTag = RegisterOneTag(map, SodiumHydroxideSolutionId, SodiumHydroxideSolutionHash);
            SodiumHydroxideIceTag = RegisterOneTag(map, SodiumHydroxideIceId, SodiumHydroxideIceHash);
            SodiumHydroxideTag = RegisterOneTag(map, SodiumHydroxideId, SodiumHydroxideHash);
            MoltenSodiumHydroxideTag = RegisterOneTag(map, MoltenSodiumHydroxideId, MoltenSodiumHydroxideHash);
            SodiumHydroxideGasTag = RegisterOneTag(map, SodiumHydroxideGasId, SodiumHydroxideGasHash);
            SodiumSulfateTag = RegisterOneTag(map, SodiumSulfateId, SodiumSulfateHash);
            MoltenSodiumSulfateTag = RegisterOneTag(map, MoltenSodiumSulfateId, MoltenSodiumSulfateHash);
            SodiumSulfateGasTag = RegisterOneTag(map, SodiumSulfateGasId, SodiumSulfateGasHash);
            SodiumSulfiteTag = RegisterOneTag(map, SodiumSulfiteId, SodiumSulfiteHash);
            MoltenSodiumSulfiteTag = RegisterOneTag(map, MoltenSodiumSulfiteId, MoltenSodiumSulfiteHash);
            SodiumSulfiteGasTag = RegisterOneTag(map, SodiumSulfiteGasId, SodiumSulfiteGasHash);

            indicesReady = false;
            EnsureIndices();
        }

        private static Tag RegisterOneTag(Dictionary<SimHashes, Tag> map, string id, SimHashes hash)
        {
            Element elem = ElementLoader.FindElementByHash(hash);
            Tag tag = (elem != null && elem.tag.IsValid) ? elem.tag : TagManager.Create(id);
            if (map != null) map[hash] = tag;
            return tag;
        }
    }

    [HarmonyPatch(typeof(ElementLoader), nameof(ElementLoader.CollectElementsFromYAML))]
    public static class ElementLoader_CollectElementsFromYAML_ChlorAlkali_Patch
    {
        public static void Postfix(object __result)
        {
            ChlorAlkaliElements.InjectElementEntries(__result as IList);
        }
    }

    [HarmonyPatch(typeof(ElementLoader), nameof(ElementLoader.Load))]
    public static class ElementLoader_Load_ChlorAlkali_Patch
    {
        public static void Prefix(ref Hashtable substanceList, Dictionary<string, SubstanceTable> substanceTablesByDlc)
        {
            ChlorAlkaliElements.InjectSubstances(substanceTablesByDlc);
        }

        public static void Postfix()
        {
            ChlorAlkaliElements.RegisterCustomTags();
            Debug.Log($"[Oni-Utils] ChlorAlkali elements registered: " +
                      $"ClWater(idx={ChlorAlkaliElements.ChlorineWaterIdx}), " +
                      $"HClAq(idx={ChlorAlkaliElements.HydrochloricAcidIdx}), " +
                      $"HCl(idx={ChlorAlkaliElements.HydrogenChlorideIdx}), " +
                      $"NaOHAq(idx={ChlorAlkaliElements.SodiumHydroxideSolutionIdx}).");
        }
    }
}
