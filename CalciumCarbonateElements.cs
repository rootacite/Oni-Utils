using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace OniUtils
{
    /// <summary>
    /// Registers the 17 custom elements for the calcium / carbonate / gypsum chemistry expansion
    /// (with full solid/liquid/gas phase chains using real-world transition temperatures):
    ///   - CalciumOxide            (生石灰,       sol,  mp 2572 °C)
    ///   - MoltenCalciumOxide      (熔融生石灰,   liq,  2572~2850 °C)
    ///   - CalciumOxideGas         (气态氧化钙,   gas,  bp 2850 °C)
    ///   - CalciumHydroxide        (氢氧化钙,     sol,  decomp 520 °C -> CaO + Steam)
    ///   - SodiumCarbonateSolution (碳酸钠溶液,   liq,  29.385 wt%, boils 105 °C -> Steam + Na2CO3)
    ///   - SodiumCarbonate         (碳酸钠,       sol,  mp 851 °C)
    ///   - MoltenSodiumCarbonate   (熔融碳酸钠,   liq,  851~1600 °C)
    ///   - SodiumCarbonateGas      (气态碳酸钠,   gas,  bp 1600 °C)
    ///   - CalciumChloride         (氯化钙,       sol,  mp 772 °C)
    ///   - MoltenCalciumChloride   (熔融氯化钙,   liq,  772~1935 °C)
    ///   - CalciumChlorideGas      (气态氯化钙,   gas,  bp 1935 °C)
    ///   - Gypsum                  (石膏,         sol,  mp 1460 °C; also medical cast item)
    ///   - MoltenGypsum            (熔融石膏,     liq,  1460~2000 °C)
    ///   - GypsumGas               (气态硫酸钙,   gas,  bp 2000 °C)
    ///   - WoodAsh                 (草木灰,       sol,  lumber calcination byproduct)
    ///   - LeadAcidElectrode       (铅酸电极,     sol,  CraftingTable battery electrode)
    /// </summary>
    public static class CalciumCarbonateElements
    {
        public const string CalciumOxideId = "CalciumOxide";
        public const string MoltenCalciumOxideId = "MoltenCalciumOxide";
        public const string CalciumOxideGasId = "CalciumOxideGas";
        public const string CalciumHydroxideId = "CalciumHydroxide";
        public const string SodiumCarbonateSolutionId = "SodiumCarbonateSolution";
        public const string SodiumCarbonateIceId = "SodiumCarbonateIce";
        public const string SodiumCarbonateId = "SodiumCarbonate";
        public const string MoltenSodiumCarbonateId = "MoltenSodiumCarbonate";
        public const string SodiumCarbonateGasId = "SodiumCarbonateGas";
        public const string CalciumChlorideId = "CalciumChloride";
        public const string MoltenCalciumChlorideId = "MoltenCalciumChloride";
        public const string CalciumChlorideGasId = "CalciumChlorideGas";
        public const string GypsumId = "Gypsum";
        public const string MoltenGypsumId = "MoltenGypsum";
        public const string GypsumGasId = "GypsumGas";
        public const string WoodAshId = "WoodAsh";
        public const string LeadAcidElectrodeId = "LeadAcidElectrode";

        public static readonly SimHashes CalciumOxideHash = (SimHashes)SulfurChemistryElements.SdbmLower(CalciumOxideId);
        public static readonly SimHashes MoltenCalciumOxideHash = (SimHashes)SulfurChemistryElements.SdbmLower(MoltenCalciumOxideId);
        public static readonly SimHashes CalciumOxideGasHash = (SimHashes)SulfurChemistryElements.SdbmLower(CalciumOxideGasId);
        public static readonly SimHashes CalciumHydroxideHash = (SimHashes)SulfurChemistryElements.SdbmLower(CalciumHydroxideId);
        public static readonly SimHashes SodiumCarbonateSolutionHash = (SimHashes)SulfurChemistryElements.SdbmLower(SodiumCarbonateSolutionId);
        public static readonly SimHashes SodiumCarbonateIceHash = (SimHashes)SulfurChemistryElements.SdbmLower(SodiumCarbonateIceId);
        public static readonly SimHashes SodiumCarbonateHash = (SimHashes)SulfurChemistryElements.SdbmLower(SodiumCarbonateId);
        public static readonly SimHashes MoltenSodiumCarbonateHash = (SimHashes)SulfurChemistryElements.SdbmLower(MoltenSodiumCarbonateId);
        public static readonly SimHashes SodiumCarbonateGasHash = (SimHashes)SulfurChemistryElements.SdbmLower(SodiumCarbonateGasId);
        public static readonly SimHashes CalciumChlorideHash = (SimHashes)SulfurChemistryElements.SdbmLower(CalciumChlorideId);
        public static readonly SimHashes MoltenCalciumChlorideHash = (SimHashes)SulfurChemistryElements.SdbmLower(MoltenCalciumChlorideId);
        public static readonly SimHashes CalciumChlorideGasHash = (SimHashes)SulfurChemistryElements.SdbmLower(CalciumChlorideGasId);
        public static readonly SimHashes GypsumHash = (SimHashes)SulfurChemistryElements.SdbmLower(GypsumId);
        public static readonly SimHashes MoltenGypsumHash = (SimHashes)SulfurChemistryElements.SdbmLower(MoltenGypsumId);
        public static readonly SimHashes GypsumGasHash = (SimHashes)SulfurChemistryElements.SdbmLower(GypsumGasId);
        public static readonly SimHashes WoodAshHash = (SimHashes)SulfurChemistryElements.SdbmLower(WoodAshId);
        public static readonly SimHashes LeadAcidElectrodeHash = (SimHashes)SulfurChemistryElements.SdbmLower(LeadAcidElectrodeId);

        public static Tag CalciumOxideTag { get; private set; }
        public static Tag MoltenCalciumOxideTag { get; private set; }
        public static Tag CalciumOxideGasTag { get; private set; }
        public static Tag CalciumHydroxideTag { get; private set; }
        public static Tag SodiumCarbonateSolutionTag { get; private set; }
        public static Tag SodiumCarbonateIceTag { get; private set; }
        public static Tag SodiumCarbonateTag { get; private set; }
        public static Tag MoltenSodiumCarbonateTag { get; private set; }
        public static Tag SodiumCarbonateGasTag { get; private set; }
        public static Tag CalciumChlorideTag { get; private set; }
        public static Tag MoltenCalciumChlorideTag { get; private set; }
        public static Tag CalciumChlorideGasTag { get; private set; }
        public static Tag GypsumTag { get; private set; }
        public static Tag MoltenGypsumTag { get; private set; }
        public static Tag GypsumGasTag { get; private set; }
        public static Tag WoodAshTag { get; private set; }
        public static Tag LeadAcidElectrodeTag { get; private set; }

        public static ushort LimeIdx { get; private set; } = ushort.MaxValue;
        public static ushort CO2Idx { get; private set; } = ushort.MaxValue;
        public static ushort CalciumOxideIdx { get; private set; } = ushort.MaxValue;
        public static ushort CalciumHydroxideIdx { get; private set; } = ushort.MaxValue;
        public static ushort SodiumCarbonateSolutionIdx { get; private set; } = ushort.MaxValue;
        public static ushort SodiumCarbonateIdx { get; private set; } = ushort.MaxValue;
        public static ushort CalciumChlorideIdx { get; private set; } = ushort.MaxValue;
        public static ushort GypsumIdx { get; private set; } = ushort.MaxValue;
        public static ushort WoodAshIdx { get; private set; } = ushort.MaxValue;
        public static ushort LeadAcidElectrodeIdx { get; private set; } = ushort.MaxValue;
        public static ushort SodiumHydroxideSolidIdx { get; private set; } = ushort.MaxValue;

        // Molar masses (g/mol)
        public const float MolarMassCaCO3 = 100.0869f;
        public const float MolarMassCO2 = 44.0095f;
        public const float MolarMassCaO = MolarMassCaCO3 - MolarMassCO2; // 56.0774f
        public const float MolarMassCaOH2 = MolarMassCaO + SulfurChemistryElements.MolarMassH2O; // 74.09268f
        public const float MolarMassNa2CO3 = 105.9888f;
        public const float MolarMassCaCl2 = 110.984f;
        public const float MolarMassCaSO4 = 136.141f;

        // Thresholds (Kelvin) & solution mass fraction
        public const float CaCO3DecompTempK = 1173.15f; // 900 °C
        public const float CaOH2DecompTempK = 793.15f;  // 520 °C
        public const float Na2CO3SolutionBoilTempK = 378.15f; // 105 °C

        // Exact match to 2 NaOH(25.26%) + CO2 -> Na2CO3(aq)
        private const float NaOHMolesPerKgSol = ChlorAlkaliElements.NaOHSolutionMassFrac / ChlorAlkaliElements.MolarMassNaOH;
        public const float CO2PerNaOHAq = 0.5f * NaOHMolesPerKgSol * MolarMassCO2; // ~0.13897f
        public const float Na2CO3PerNaOHAq = 0.5f * NaOHMolesPerKgSol * MolarMassNa2CO3; // ~0.33468f
        public const float Na2CO3SolutionMassFrac = Na2CO3PerNaOHAq / (1f + CO2PerNaOHAq); // ~0.29385f

        // Palette
        public static readonly Color32 CalciumOxideColor = new Color32(245, 242, 230, 255);
        public static readonly Color32 MoltenCalciumOxideColor = new Color32(248, 236, 214, 255);
        public static readonly Color32 CalciumOxideGasColor = new Color32(248, 242, 226, 255);
        public static readonly Color32 CalciumHydroxideColor = new Color32(238, 240, 236, 255);
        public static readonly Color32 Na2CO3SolutionColor = new Color32(196, 232, 242, 255);
        public static readonly Color32 Na2CO3IceColor = new Color32(214, 236, 244, 255);
        public static readonly Color32 SodiumCarbonateColor = new Color32(235, 242, 246, 255);
        public static readonly Color32 MoltenSodiumCarbonateColor = new Color32(232, 238, 242, 255);
        public static readonly Color32 SodiumCarbonateGasColor = new Color32(236, 242, 246, 255);
        public static readonly Color32 CalciumChlorideColor = new Color32(224, 232, 236, 255);
        public static readonly Color32 MoltenCalciumChlorideColor = new Color32(220, 228, 234, 255);
        public static readonly Color32 CalciumChlorideGasColor = new Color32(228, 234, 238, 255);
        public static readonly Color32 GypsumColor = new Color32(242, 236, 224, 255);
        public static readonly Color32 MoltenGypsumColor = new Color32(240, 232, 216, 255);
        public static readonly Color32 GypsumGasColor = new Color32(244, 238, 226, 255);
        public static readonly Color32 WoodAshColor = new Color32(126, 120, 112, 255);
        public static readonly Color32 LeadAcidElectrodeColor = new Color32(138, 126, 122, 255);

        private static bool indicesReady;

        public static void RegisterStrings()
        {
            Strings.Add("STRINGS.ELEMENTS.CALCIUMOXIDE.NAME", "生石灰");
            Strings.Add("STRINGS.ELEMENTS.CALCIUMOXIDE.DESC",
                "由<b>石灰</b>或<b>氢氧化钙</b>高温煅烧得到的碱性氧化物（氧化钙），熔点 2572 °C。\n" +
                "遇<b>水</b>剧烈放热生成<b>氢氧化钙</b>；遇<b>二氧化碳</b>放热化合为<b>石灰</b>；也可与<b>盐酸</b>或<b>硫酸</b>反应。");

            Strings.Add("STRINGS.ELEMENTS.MOLTENCALCIUMOXIDE.NAME", "熔融生石灰");
            Strings.Add("STRINGS.ELEMENTS.MOLTENCALCIUMOXIDE.DESC",
                "2572 °C 以上熔化的氧化钙熔液，沸点 2850 °C。");

            Strings.Add("STRINGS.ELEMENTS.CALCIUMOXIDEGAS.NAME", "气态氧化钙");
            Strings.Add("STRINGS.ELEMENTS.CALCIUMOXIDEGAS.DESC",
                "2850 °C 以上汽化的氧化钙蒸气。");

            Strings.Add("STRINGS.ELEMENTS.CALCIUMHYDROXIDE.NAME", "氢氧化钙");
            Strings.Add("STRINGS.ELEMENTS.CALCIUMHYDROXIDE.DESC",
                "生石灰水化得到的白色碱性粉末（熟石灰）。\n" +
                "在 520 °C 时脱水分解为<b>生石灰</b>和<b>蒸汽</b>；吸收<b>二氧化碳</b>放热生成<b>石灰</b>和<b>水</b>；可与<b>碳酸钠溶液</b>发生苛化反应制取<b>氢氧化钠溶液</b>。");

            Strings.Add("STRINGS.ELEMENTS.SODIUMCARBONATESOLUTION.NAME", "碳酸钠溶液");
            Strings.Add("STRINGS.ELEMENTS.SODIUMCARBONATESOLUTION.DESC",
                "淡蓝色碱性溶液。\n" +
                "在 105 °C 时沸腾分离为<b>蒸汽</b>和<b>碳酸钠</b>固体；可与<b>氢氧化钙</b>苛化再生<b>氢氧化钠溶液</b>，或与酸反应放出<b>二氧化碳</b>。");

            Strings.Add("STRINGS.ELEMENTS.SODIUMCARBONATEICE.NAME", "碱冰");
            Strings.Add("STRINGS.ELEMENTS.SODIUMCARBONATEICE.DESC",
                "冷却至 -2.1 °C 以下冻结的淡蓝色碳酸钠溶液冰体，升温至 -2.1 °C 以上融化回<b>碳酸钠溶液</b>。");

            Strings.Add("STRINGS.ELEMENTS.SODIUMCARBONATE.NAME", "碳酸钠");
            Strings.Add("STRINGS.ELEMENTS.SODIUMCARBONATE.DESC",
                "白色碱性盐晶体（纯碱），熔点 851 °C。\n" +
                "溶于<b>水</b>生成<b>碳酸钠溶液</b>；与<b>盐酸</b>反应生成<b>浓盐水</b>和<b>二氧化碳</b>，与<b>硫酸</b>/<b>亚硫酸</b>反应生成<b>硫酸钠</b>/<b>亚硫酸钠</b>。");

            Strings.Add("STRINGS.ELEMENTS.MOLTENSODIUMCARBONATE.NAME", "熔融碳酸钠");
            Strings.Add("STRINGS.ELEMENTS.MOLTENSODIUMCARBONATE.DESC",
                "851 °C 以上熔化的碳酸钠熔液，沸点 1600 °C。");

            Strings.Add("STRINGS.ELEMENTS.SODIUMCARBONATEGAS.NAME", "气态碳酸钠");
            Strings.Add("STRINGS.ELEMENTS.SODIUMCARBONATEGAS.DESC",
                "1600 °C 以上汽化的碳酸钠蒸气。");

            Strings.Add("STRINGS.ELEMENTS.CALCIUMCHLORIDE.NAME", "氯化钙");
            Strings.Add("STRINGS.ELEMENTS.CALCIUMCHLORIDE.DESC",
                "由含钙碱或石灰与<b>盐酸</b>反应生成的白色氯盐固体，熔点 772 °C。");

            Strings.Add("STRINGS.ELEMENTS.MOLTENCALCIUMCHLORIDE.NAME", "熔融氯化钙");
            Strings.Add("STRINGS.ELEMENTS.MOLTENCALCIUMCHLORIDE.DESC",
                "772 °C 以上熔化的氯化钙熔液，沸点 1935 °C。");

            Strings.Add("STRINGS.ELEMENTS.CALCIUMCHLORIDEGAS.NAME", "气态氯化钙");
            Strings.Add("STRINGS.ELEMENTS.CALCIUMCHLORIDEGAS.DESC",
                "1935 °C 以上汽化的氯化钙蒸气。");

            Strings.Add("STRINGS.ELEMENTS.GYPSUM.NAME", "石膏");
            Strings.Add("STRINGS.ELEMENTS.GYPSUM.DESC",
                "由含钙碱或石灰与<b>硫酸</b>反应生成的白色硫酸钙晶体，熔点 1460 °C。\n" +
                "复制人受伤时，其他复制人会自动运送 5 千克石膏进行固定，使其生命值回复速度 +50%。");

            Strings.Add("STRINGS.ELEMENTS.MOLTENGYPSUM.NAME", "熔融石膏");
            Strings.Add("STRINGS.ELEMENTS.MOLTENGYPSUM.DESC",
                "1460 °C 以上熔化的硫酸钙熔液，沸点 2000 °C。");

            Strings.Add("STRINGS.ELEMENTS.GYPSUMGAS.NAME", "气态硫酸钙");
            Strings.Add("STRINGS.ELEMENTS.GYPSUMGAS.DESC",
                "2000 °C 以上汽化的硫酸钙蒸气。");

            Strings.Add("STRINGS.ELEMENTS.WOODASH.NAME", "草木灰");
            Strings.Add("STRINGS.ELEMENTS.WOODASH.DESC",
                "木料在窑炉中煅烧后留下的灰白色碱性灰烬。\n" +
                "在固液接触器中与水混合，可浸出<b>碳酸钠溶液</b>并留下<b>泥土</b>。");

            Strings.Add("STRINGS.ELEMENTS.LEADACIDELECTRODE.NAME", "铅酸电极");
            Strings.Add("STRINGS.ELEMENTS.LEADACIDELECTRODE.DESC",
                "用铅与塑料压合而成的电极组件。\n" +
                "在<b>工作台</b>合成，用于建造<b>铅酸智能电池</b>。");

            if (!Strings.TryGet("STRINGS.MISC.TAGS.GYPSUM", out _))
            {
                Strings.Add("STRINGS.MISC.TAGS.GYPSUM", "石膏");
            }
            if (!Strings.TryGet("STRINGS.MISC.TAGS.WOODASH", out _))
            {
                Strings.Add("STRINGS.MISC.TAGS.WOODASH", "草木灰");
            }
            if (!Strings.TryGet("STRINGS.MISC.TAGS.LEADACIDELECTRODE", out _))
            {
                Strings.Add("STRINGS.MISC.TAGS.LEADACIDELECTRODE", "铅酸电极");
            }
        }

        public static bool EnsureIndices()
        {
            if (indicesReady && CalciumOxideIdx != ushort.MaxValue && LimeIdx != ushort.MaxValue)
            {
                return true;
            }
            if (ElementLoader.elements == null || ElementLoader.elements.Count == 0)
            {
                return false;
            }

            LimeIdx = ElementLoader.GetElementIndex(SimHashes.Lime);
            CO2Idx = ElementLoader.GetElementIndex(SimHashes.CarbonDioxide);
            CalciumOxideIdx = ElementLoader.GetElementIndex(CalciumOxideHash);
            CalciumHydroxideIdx = ElementLoader.GetElementIndex(CalciumHydroxideHash);
            SodiumCarbonateSolutionIdx = ElementLoader.GetElementIndex(SodiumCarbonateSolutionHash);
            SodiumCarbonateIdx = ElementLoader.GetElementIndex(SodiumCarbonateHash);
            CalciumChlorideIdx = ElementLoader.GetElementIndex(CalciumChlorideHash);
            GypsumIdx = ElementLoader.GetElementIndex(GypsumHash);
            WoodAshIdx = ElementLoader.GetElementIndex(WoodAshHash);
            LeadAcidElectrodeIdx = ElementLoader.GetElementIndex(LeadAcidElectrodeHash);
            SodiumHydroxideSolidIdx = ElementLoader.GetElementIndex(ChlorAlkaliElements.SodiumHydroxideHash);

            indicesReady = LimeIdx != ushort.MaxValue
                && CO2Idx != ushort.MaxValue
                && CalciumOxideIdx != ushort.MaxValue
                && CalciumHydroxideIdx != ushort.MaxValue
                && SodiumCarbonateSolutionIdx != ushort.MaxValue
                && SodiumCarbonateIdx != ushort.MaxValue
                && CalciumChlorideIdx != ushort.MaxValue
                && GypsumIdx != ushort.MaxValue
                && WoodAshIdx != ushort.MaxValue
                && LeadAcidElectrodeIdx != ushort.MaxValue
                && SodiumHydroxideSolidIdx != ushort.MaxValue;

            return indicesReady;
        }

        internal static void ApplyGypsumMaterialModifiers()
        {
            Element gypsum = ElementLoader.FindElementByHash(GypsumHash);
            if (gypsum == null || gypsum.attributeModifiers == null)
            {
                return;
            }
            for (int i = 0; i < gypsum.attributeModifiers.Count; i++)
            {
                Klei.AI.AttributeModifier existing = gypsum.attributeModifiers[i];
                if (existing != null && existing.AttributeId == "Decor" && existing.IsMultiplier)
                {
                    return;
                }
            }
            // ONI multiplier math: total = base + |base| * value; value = 1f adds +100% => 2x decor.
            gypsum.attributeModifiers.Add(new Klei.AI.AttributeModifier("Decor", 1f, gypsum.name, is_multiplier: true));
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
            Substance limeTemplate = baseTable.GetSubstance(SimHashes.Lime);
            Substance saltTemplate = baseTable.GetSubstance(SimHashes.Salt) ?? limeTemplate;
            if (gasTemplate == null || waterTemplate == null || saltTemplate == null)
            {
                Debug.LogWarning("[Oni-Utils] CalciumCarbonate: missing base template substances.");
                return;
            }
            Substance mineralTemplate = limeTemplate ?? saltTemplate;

            EnsureSubstance(baseTable, list, mineralTemplate, CalciumOxideHash, CalciumOxideColor, false, Substance.SubstanceTexture.None, false);
            EnsureSubstance(baseTable, list, waterTemplate, MoltenCalciumOxideHash, MoltenCalciumOxideColor, true, Substance.SubstanceTexture.Thick, false);
            EnsureSubstance(baseTable, list, gasTemplate, CalciumOxideGasHash, CalciumOxideGasColor, false, Substance.SubstanceTexture.None, false);

            EnsureSubstance(baseTable, list, saltTemplate, CalciumHydroxideHash, CalciumHydroxideColor, false, Substance.SubstanceTexture.None, false);

            EnsureSubstance(baseTable, list, waterTemplate, SodiumCarbonateSolutionHash, Na2CO3SolutionColor, true, Substance.SubstanceTexture.None, false);
            EnsureSubstance(baseTable, list, saltTemplate, SodiumCarbonateIceHash, Na2CO3IceColor, false, Substance.SubstanceTexture.None, false);
            EnsureSubstance(baseTable, list, saltTemplate, SodiumCarbonateHash, SodiumCarbonateColor, false, Substance.SubstanceTexture.None, false);
            EnsureSubstance(baseTable, list, waterTemplate, MoltenSodiumCarbonateHash, MoltenSodiumCarbonateColor, true, Substance.SubstanceTexture.Thick, false);
            EnsureSubstance(baseTable, list, gasTemplate, SodiumCarbonateGasHash, SodiumCarbonateGasColor, false, Substance.SubstanceTexture.None, false);

            EnsureSubstance(baseTable, list, saltTemplate, CalciumChlorideHash, CalciumChlorideColor, false, Substance.SubstanceTexture.None, false);
            EnsureSubstance(baseTable, list, waterTemplate, MoltenCalciumChlorideHash, MoltenCalciumChlorideColor, true, Substance.SubstanceTexture.Thick, false);
            EnsureSubstance(baseTable, list, gasTemplate, CalciumChlorideGasHash, CalciumChlorideGasColor, false, Substance.SubstanceTexture.None, false);

            EnsureSubstance(baseTable, list, mineralTemplate, GypsumHash, GypsumColor, false, Substance.SubstanceTexture.None, false);
            EnsureSubstance(baseTable, list, waterTemplate, MoltenGypsumHash, MoltenGypsumColor, true, Substance.SubstanceTexture.Thick, false);
            EnsureSubstance(baseTable, list, gasTemplate, GypsumGasHash, GypsumGasColor, false, Substance.SubstanceTexture.None, false);
            EnsureSubstance(baseTable, list, mineralTemplate, WoodAshHash, WoodAshColor, false, Substance.SubstanceTexture.None, false);
            EnsureSubstance(baseTable, list, mineralTemplate, LeadAcidElectrodeHash, LeadAcidElectrodeColor, false, Substance.SubstanceTexture.None, false);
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

            // 1. Calcium Oxide (CaO): mp 2572 °C (2845.15 K), bp 2850 °C (3123.15 K)
            AddIfMissing(CalciumOxideId, Element.State.Solid, 0.75f, 2.0f, MolarMassCaO,
                298.15f, 1000f, 0f, 3340f, 0f, null, 2845.15f, MoltenCalciumOxideId,
                0f, 0f, 0f, 0f, 1f, 0.78f, "ConsumableOre", 0.4f, 25);
            AddIfMissing(MoltenCalciumOxideId, Element.State.Liquid, 1.12f, 1.5f, MolarMassCaO,
                2900f, 2900f, 0f, 2900f, 2845.15f, CalciumOxideId, 3123.15f, CalciumOxideGasId,
                0f, 55f, 0.05f, 0.05f, 0.75f, 0.80f, null);
            AddIfMissing(CalciumOxideGasId, Element.State.Gas, 0.65f, 0.04f, MolarMassCaO,
                3200f, 1f, 101.3f, 1.8f, 3123.15f, MoltenCalciumOxideId, 10000f, null,
                0.1f, 0f, 0f, 0f, 0.30f, 0.10f, "Unbreathable");

            // 2. Calcium Hydroxide (Ca(OH)2): decomposes at 520 °C (793.15 K) via C# -> CaO + Steam
            AddIfMissing(CalciumHydroxideId, Element.State.Solid, 1.18f, 0.85f, MolarMassCaOH2,
                298.15f, 1000f, 0f, 2210f, 0f, null, 793.15f, null,
                0f, 0f, 0f, 0f, 1f, 0.78f, "ConsumableOre", 0.35f, 20);

            // 3. Sodium Carbonate Solution (29.385 wt%): boils at 105 °C (378.15 K) via C# & Distiller -> Steam + Na2CO3
            AddIfMissing(SodiumCarbonateSolutionId, Element.State.Liquid, 3.30f, 0.58f, MolarMassNa2CO3,
                298.15f, 1320f, 0f, 1320f, 271.05f, SodiumCarbonateIceId, 378.15f, null,
                0f, 110f, 0.01f, 0.01f, 0.28f, 0.80f, null);
            AddIfMissing(SodiumCarbonateIceId, Element.State.Solid, 1.85f, 1.90f, MolarMassNa2CO3,
                260f, 1320f, 0f, 1380f, 0f, null, 271.05f, SodiumCarbonateSolutionId,
                0f, 0f, 0f, 0f, 0.65f, 0.80f, "Liquifiable", 0.22f, 16);

            // 4. Sodium Carbonate (Na2CO3): mp 851 °C (1124.15 K), bp 1600 °C (1873.15 K)
            AddIfMissing(SodiumCarbonateId, Element.State.Solid, 1.06f, 0.70f, MolarMassNa2CO3,
                298.15f, 1000f, 0f, 2540f, 0f, null, 1124.15f, MoltenSodiumCarbonateId,
                0f, 0f, 0f, 0f, 1f, 0.78f, "ConsumableOre", 0.5f, 25);
            AddIfMissing(MoltenSodiumCarbonateId, Element.State.Liquid, 1.79f, 0.65f, MolarMassNa2CO3,
                1180f, 1970f, 0f, 1970f, 1124.15f, SodiumCarbonateId, 1873.15f, SodiumCarbonateGasId,
                0f, 55f, 0.05f, 0.05f, 0.70f, 0.80f, null);
            AddIfMissing(SodiumCarbonateGasId, Element.State.Gas, 0.95f, 0.035f, MolarMassNa2CO3,
                1920f, 1f, 101.3f, 1.8f, 1873.15f, MoltenSodiumCarbonateId, 10000f, null,
                0.1f, 0f, 0f, 0f, 0.30f, 0.10f, "Unbreathable");

            // 5. Calcium Chloride (CaCl2): mp 772 °C (1045.15 K), bp 1935 °C (2208.15 K)
            AddIfMissing(CalciumChlorideId, Element.State.Solid, 0.66f, 0.60f, MolarMassCaCl2,
                298.15f, 1000f, 0f, 2150f, 0f, null, 1045.15f, MoltenCalciumChlorideId,
                0f, 0f, 0f, 0f, 1f, 0.78f, "ConsumableOre", 0.5f, 25);
            AddIfMissing(MoltenCalciumChlorideId, Element.State.Liquid, 0.92f, 0.55f, MolarMassCaCl2,
                1100f, 2085f, 0f, 2085f, 1045.15f, CalciumChlorideId, 2208.15f, CalciumChlorideGasId,
                0f, 55f, 0.05f, 0.05f, 0.70f, 0.80f, null);
            AddIfMissing(CalciumChlorideGasId, Element.State.Gas, 0.54f, 0.03f, MolarMassCaCl2,
                2250f, 1f, 101.3f, 1.8f, 2208.15f, MoltenCalciumChlorideId, 10000f, null,
                0.1f, 0f, 0f, 0f, 0.30f, 0.10f, "Unbreathable");

            // 6. Gypsum / Calcium Sulfate (CaSO4): mp 1460 °C (1733.15 K), bp 2000 °C (2273.15 K)
            AddIfMissing(GypsumId, Element.State.Solid, 0.73f, 0.52f, MolarMassCaSO4,
                298.15f, 1000f, 0f, 2960f, 0f, null, 1733.15f, MoltenGypsumId,
                0f, 0f, 0f, 0f, 1f, 0.78f, "ConsumableOre", 0.55f, 25);
            AddIfMissing(MoltenGypsumId, Element.State.Liquid, 1.10f, 0.50f, MolarMassCaSO4,
                1780f, 2500f, 0f, 2500f, 1733.15f, GypsumId, 2273.15f, GypsumGasId,
                0f, 55f, 0.05f, 0.05f, 0.72f, 0.80f, null);
            AddIfMissing(GypsumGasId, Element.State.Gas, 0.65f, 0.03f, MolarMassCaSO4,
                2320f, 1f, 101.3f, 1.8f, 2273.15f, MoltenGypsumId, 10000f, null,
                0.1f, 0f, 0f, 0f, 0.30f, 0.10f, "Unbreathable");

            // 7. Wood Ash (草木灰): solid ash byproduct of lumber calcination
            AddIfMissing(WoodAshId, Element.State.Solid, 0.85f, 0.65f, 100f,
                298.15f, 1000f, 0f, 1600f, 0f, null, 10000f, null,
                0f, 0f, 0f, 0f, 1f, 0.78f, "ConsumableOre", 0.25f, 5);

            // 8. Lead-Acid Electrode (铅酸电极): CraftingTable component for Lead-Acid Smart Battery
            AddIfMissing(LeadAcidElectrodeId, Element.State.Solid, 0.80f, 0.55f, 200f,
                298.15f, 1000f, 0f, 1600f, 0f, null, 10000f, null,
                0f, 0f, 0f, 0f, 1f, 0.78f, "ConsumableOre", 0.45f, 15);
        }

        internal static void RegisterCustomTags()
        {
            Dictionary<SimHashes, Tag> map =
                Traverse.Create(typeof(GameTagExtensions)).Field("simHashToTag").GetValue<Dictionary<SimHashes, Tag>>();

            CalciumOxideTag = RegisterOneTag(map, CalciumOxideId, CalciumOxideHash);
            MoltenCalciumOxideTag = RegisterOneTag(map, MoltenCalciumOxideId, MoltenCalciumOxideHash);
            CalciumOxideGasTag = RegisterOneTag(map, CalciumOxideGasId, CalciumOxideGasHash);
            CalciumHydroxideTag = RegisterOneTag(map, CalciumHydroxideId, CalciumHydroxideHash);
            SodiumCarbonateSolutionTag = RegisterOneTag(map, SodiumCarbonateSolutionId, SodiumCarbonateSolutionHash);
            SodiumCarbonateIceTag = RegisterOneTag(map, SodiumCarbonateIceId, SodiumCarbonateIceHash);
            SodiumCarbonateTag = RegisterOneTag(map, SodiumCarbonateId, SodiumCarbonateHash);
            MoltenSodiumCarbonateTag = RegisterOneTag(map, MoltenSodiumCarbonateId, MoltenSodiumCarbonateHash);
            SodiumCarbonateGasTag = RegisterOneTag(map, SodiumCarbonateGasId, SodiumCarbonateGasHash);
            CalciumChlorideTag = RegisterOneTag(map, CalciumChlorideId, CalciumChlorideHash);
            MoltenCalciumChlorideTag = RegisterOneTag(map, MoltenCalciumChlorideId, MoltenCalciumChlorideHash);
            CalciumChlorideGasTag = RegisterOneTag(map, CalciumChlorideGasId, CalciumChlorideGasHash);
            GypsumTag = RegisterOneTag(map, GypsumId, GypsumHash);
            MoltenGypsumTag = RegisterOneTag(map, MoltenGypsumId, MoltenGypsumHash);
            GypsumGasTag = RegisterOneTag(map, GypsumGasId, GypsumGasHash);
            WoodAshTag = RegisterOneTag(map, WoodAshId, WoodAshHash);
            LeadAcidElectrodeTag = RegisterOneTag(map, LeadAcidElectrodeId, LeadAcidElectrodeHash);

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
    public static class ElementLoader_CollectElementsFromYAML_CalciumCarb_Patch
    {
        public static void Postfix(object __result)
        {
            CalciumCarbonateElements.InjectElementEntries(__result as IList);
        }
    }

    [HarmonyPatch(typeof(ElementLoader), nameof(ElementLoader.Load))]
    public static class ElementLoader_Load_CalciumCarb_Patch
    {
        public static void Prefix(ref Hashtable substanceList, Dictionary<string, SubstanceTable> substanceTablesByDlc)
        {
            CalciumCarbonateElements.InjectSubstances(substanceTablesByDlc);
        }

        public static void Postfix()
        {
            CalciumCarbonateElements.RegisterCustomTags();
            CalciumCarbonateElements.ApplyGypsumMaterialModifiers();
            Debug.Log($"[Oni-Utils] CalciumCarbonate elements registered: " +
                      $"CaO(idx={CalciumCarbonateElements.CalciumOxideIdx}), " +
                      $"Ca(OH)2(idx={CalciumCarbonateElements.CalciumHydroxideIdx}), " +
                      $"Na2CO3aq(idx={CalciumCarbonateElements.SodiumCarbonateSolutionIdx}), " +
                      $"CaCl2(idx={CalciumCarbonateElements.CalciumChlorideIdx}), " +
                      $"Gypsum(idx={CalciumCarbonateElements.GypsumIdx}), " +
                      $"WoodAsh(idx={CalciumCarbonateElements.WoodAshIdx}), " +
                      $"LeadAcidElectrode(idx={CalciumCarbonateElements.LeadAcidElectrodeIdx}).");
        }
    }
}
