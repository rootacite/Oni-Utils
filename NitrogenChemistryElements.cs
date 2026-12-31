using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace OniUtils
{
    /// <summary>
    /// Registers the 14 custom elements for the nitrogen / waste / urea / ammonia / ammonium chemistry set
    /// (with full solid/liquid/gas phase chains using real-world physical properties):
    ///   - SuspendedDirtyWater    (悬浊污染水,   liq, darker DirtyWater; boils into 60% Steam + 20% Urea + 20% Dirt)
    ///   - Urea                   (尿素,         sol, mp 133 °C)
    ///   - MoltenUrea             (熔融尿素,     liq, 133~200 °C)
    ///   - UreaGas                (气态尿素,     gas, 200 °C+)
    ///   - Ammonia                (氨气,         gas, bp -33.34 °C; irritant same as Chlorine)
    ///   - LiquidAmmonia          (液氨,         liq, -77.73~-33.34 °C)
    ///   - SolidAmmonia           (固态氨,       sol, mp -77.73 °C)
    ///   - AmmoniaWater           (氨水,         liq, 25.00 wt%; decomp 100 °C -> NH3 + Steam)
    ///   - AmmoniaIce             (氨冰,         sol, mp -57.5 °C)
    ///   - AmmoniumSulfate        (硫酸铵,       sol, mp 280 °C; no decomposition yet)
    ///   - MoltenAmmoniumSulfate  (熔融硫酸铵,   liq, 280~550 °C)
    ///   - AmmoniumSulfateGas     (气态硫酸铵,   gas, 550 °C+)
    ///   - AmmoniumChloride       (氯化铵,       sol, decomp 338 °C -> HCl + NH3)
    ///   - MoltenAmmoniumChloride (熔融氯化铵,   liq, fallback)
    ///   - AmmoniumChlorideGas    (气态氯化铵,   gas, fallback)
    /// </summary>
    public static class NitrogenChemistryElements
    {
        public const string SuspendedDirtyWaterId = "SuspendedDirtyWater";
        public const string UreaId = "Urea";
        public const string MoltenUreaId = "MoltenUrea";
        public const string UreaGasId = "UreaGas";
        public const string AmmoniaId = "Ammonia";
        public const string LiquidAmmoniaId = "LiquidAmmonia";
        public const string SolidAmmoniaId = "SolidAmmonia";
        public const string AmmoniaWaterId = "AmmoniaWater";
        public const string AmmoniaIceId = "AmmoniaIce";
        public const string AmmoniumSulfateId = "AmmoniumSulfate";
        public const string MoltenAmmoniumSulfateId = "MoltenAmmoniumSulfate";
        public const string AmmoniumSulfateGasId = "AmmoniumSulfateGas";
        public const string AmmoniumChlorideId = "AmmoniumChloride";
        public const string MoltenAmmoniumChlorideId = "MoltenAmmoniumChloride";
        public const string AmmoniumChlorideGasId = "AmmoniumChlorideGas";

        public static readonly SimHashes SuspendedDirtyWaterHash = (SimHashes)SulfurChemistryElements.SdbmLower(SuspendedDirtyWaterId);
        public static readonly SimHashes UreaHash = (SimHashes)SulfurChemistryElements.SdbmLower(UreaId);
        public static readonly SimHashes MoltenUreaHash = (SimHashes)SulfurChemistryElements.SdbmLower(MoltenUreaId);
        public static readonly SimHashes UreaGasHash = (SimHashes)SulfurChemistryElements.SdbmLower(UreaGasId);
        public static readonly SimHashes AmmoniaHash = (SimHashes)SulfurChemistryElements.SdbmLower(AmmoniaId);
        public static readonly SimHashes LiquidAmmoniaHash = (SimHashes)SulfurChemistryElements.SdbmLower(LiquidAmmoniaId);
        public static readonly SimHashes SolidAmmoniaHash = (SimHashes)SulfurChemistryElements.SdbmLower(SolidAmmoniaId);
        public static readonly SimHashes AmmoniaWaterHash = (SimHashes)SulfurChemistryElements.SdbmLower(AmmoniaWaterId);
        public static readonly SimHashes AmmoniaIceHash = (SimHashes)SulfurChemistryElements.SdbmLower(AmmoniaIceId);
        public static readonly SimHashes AmmoniumSulfateHash = (SimHashes)SulfurChemistryElements.SdbmLower(AmmoniumSulfateId);
        public static readonly SimHashes MoltenAmmoniumSulfateHash = (SimHashes)SulfurChemistryElements.SdbmLower(MoltenAmmoniumSulfateId);
        public static readonly SimHashes AmmoniumSulfateGasHash = (SimHashes)SulfurChemistryElements.SdbmLower(AmmoniumSulfateGasId);
        public static readonly SimHashes AmmoniumChlorideHash = (SimHashes)SulfurChemistryElements.SdbmLower(AmmoniumChlorideId);
        public static readonly SimHashes MoltenAmmoniumChlorideHash = (SimHashes)SulfurChemistryElements.SdbmLower(MoltenAmmoniumChlorideId);
        public static readonly SimHashes AmmoniumChlorideGasHash = (SimHashes)SulfurChemistryElements.SdbmLower(AmmoniumChlorideGasId);

        public static Tag SuspendedDirtyWaterTag { get; private set; }
        public static Tag UreaTag { get; private set; }
        public static Tag MoltenUreaTag { get; private set; }
        public static Tag UreaGasTag { get; private set; }
        public static Tag AmmoniaTag { get; private set; }
        public static Tag LiquidAmmoniaTag { get; private set; }
        public static Tag SolidAmmoniaTag { get; private set; }
        public static Tag AmmoniaWaterTag { get; private set; }
        public static Tag AmmoniaIceTag { get; private set; }
        public static Tag AmmoniumSulfateTag { get; private set; }
        public static Tag MoltenAmmoniumSulfateTag { get; private set; }
        public static Tag AmmoniumSulfateGasTag { get; private set; }
        public static Tag AmmoniumChlorideTag { get; private set; }
        public static Tag MoltenAmmoniumChlorideTag { get; private set; }
        public static Tag AmmoniumChlorideGasTag { get; private set; }

        public static ushort SuspendedDirtyWaterIdx { get; private set; } = ushort.MaxValue;
        public static ushort UreaIdx { get; private set; } = ushort.MaxValue;
        public static ushort AmmoniaIdx { get; private set; } = ushort.MaxValue;
        public static ushort AmmoniaWaterIdx { get; private set; } = ushort.MaxValue;
        public static ushort AmmoniumSulfateIdx { get; private set; } = ushort.MaxValue;
        public static ushort AmmoniumChlorideIdx { get; private set; } = ushort.MaxValue;
        public static ushort DirtIdx { get; private set; } = ushort.MaxValue;

        // Real molar masses (g/mol)
        public const float MolarMassUrea = 60.0556f;
        public const float MolarMassNH3 = 17.03052f;
        public const float MolarMassNH4Cl = MolarMassNH3 + ChlorAlkaliElements.MolarMassHCl;               // 53.49152f
        public const float MolarMassAmmoniumSulfate = 2f * MolarMassNH3 + SulfurChemistryElements.MolarMassH2SO4; // 132.14004f

        // Concentrations & reaction thresholds
        public const float SuspendedDirtyWaterBoilTempK = 377.15f; // 104 °C (keeps distilled Urea below its 133 °C melting point)
        public const float SuspendedDirtyWaterSteamFrac = 0.60f;
        public const float SuspendedDirtyWaterUreaFrac = 0.20f;
        public const float SuspendedDirtyWaterDirtFrac = 0.20f;

        public const float AmmoniaWaterMassFrac = 0.25f;            // 25.00 wt% concentrated aqueous ammonia
        public const float AmmoniaWaterDecompTempK = 373.15f;       // 100 °C
        public const float NH4ClDecompTempK = 611.15f;              // 338 °C -> HCl(g) + NH3(g)

        // Palette
        public static readonly Color32 SuspendedDirtyWaterColor = new Color32(102, 88, 32, 255);    // 深浑浊黄棕绿
        public static readonly Color32 UreaColor = new Color32(246, 242, 224, 255);                 // 暖米白
        public static readonly Color32 MoltenUreaColor = new Color32(238, 230, 200, 255);
        public static readonly Color32 UreaGasColor = new Color32(244, 240, 226, 255);
        public static readonly Color32 AmmoniaColor = new Color32(198, 236, 244, 255);              // 淡青雾白
        public static readonly Color32 LiquidAmmoniaColor = new Color32(174, 222, 236, 255);
        public static readonly Color32 SolidAmmoniaColor = new Color32(216, 240, 246, 255);
        public static readonly Color32 AmmoniaWaterColor = new Color32(162, 218, 228, 255);         // 淡青蓝
        public static readonly Color32 AmmoniaIceColor = new Color32(192, 230, 238, 255);
        public static readonly Color32 AmmoniumSulfateColor = new Color32(232, 238, 230, 255);      // 灰白微绿
        public static readonly Color32 MoltenAmmoniumSulfateColor = new Color32(226, 232, 214, 255);
        public static readonly Color32 AmmoniumSulfateGasColor = new Color32(234, 240, 230, 255);
        public static readonly Color32 AmmoniumChlorideColor = new Color32(226, 238, 232, 255);     // 冰白微翠
        public static readonly Color32 MoltenAmmoniumChlorideColor = new Color32(218, 232, 226, 255);
        public static readonly Color32 AmmoniumChlorideGasColor = new Color32(228, 240, 236, 255);

        private static bool indicesReady;

        public static void RegisterStrings()
        {
            Strings.Add("STRINGS.ELEMENTS.SUSPENDEDDIRTYWATER.NAME", "悬浊污染水");
            Strings.Add("STRINGS.ELEMENTS.SUSPENDEDDIRTYWATER.DESC",
                "颜色更深的富含尿素与杂质的复制人排泄废水，凝固点与污染水一致（-20.65 °C），会缓慢挥发污氧。\n" +
                "在 104 °C 蒸干（自然沸腾或蒸馏器）时，产生 60% <b>蒸汽</b>、20% <b>尿素</b> 和 20% <b>泥土</b>。");

            Strings.Add("STRINGS.ELEMENTS.UREA.NAME", "尿素");
            Strings.Add("STRINGS.ELEMENTS.UREA.DESC",
                "由悬浊污染水蒸干析出的白色含氮有机晶体，熔点 133 °C。\n" +
                "可与<b>精炼磷</b>在<b>工作台</b>无损合成<b>肥料</b>；或在<b>固液接触器</b>中与<b>氢氧化钠溶液</b>反应制取<b>氨水</b>和<b>碳酸钠</b>。");

            Strings.Add("STRINGS.ELEMENTS.MOLTENUREA.NAME", "熔融尿素");
            Strings.Add("STRINGS.ELEMENTS.MOLTENUREA.DESC",
                "133 °C 以上熔化的尿素熔液，沸点 200 °C。");

            Strings.Add("STRINGS.ELEMENTS.UREAGAS.NAME", "气态尿素");
            Strings.Add("STRINGS.ELEMENTS.UREAGAS.DESC",
                "200 °C 以上汽化的尿素蒸气。");

            Strings.Add("STRINGS.ELEMENTS.AMMONIA.NAME", "氨气");
            Strings.Add("STRINGS.ELEMENTS.AMMONIA.DESC",
                "具有强烈刺激性气味的碱性轻质气体，沸点 -33.34 °C，凝点 -77.73 °C。\n" +
                "对复制人的刺激与氯气相近；低于 100 °C 时可被<b>水</b>吸收为<b>氨水</b>，也可与<b>氯化氢</b>、<b>盐酸</b>、<b>硫酸</b>直接化合生成铵盐。");

            Strings.Add("STRINGS.ELEMENTS.LIQUIDAMMONIA.NAME", "液氨");
            Strings.Add("STRINGS.ELEMENTS.LIQUIDAMMONIA.DESC",
                "冷却至 -33.34 °C 以下液化的氨，密度 0.682 g/cm³，比热容极高，在 -77.73 °C 凝固。");

            Strings.Add("STRINGS.ELEMENTS.SOLIDAMMONIA.NAME", "固态氨");
            Strings.Add("STRINGS.ELEMENTS.SOLIDAMMONIA.DESC",
                "冷却至 -77.73 °C 以下凝固的氨晶体。");

            Strings.Add("STRINGS.ELEMENTS.AMMONIAWATER.NAME", "氨水");
            Strings.Add("STRINGS.ELEMENTS.AMMONIAWATER.DESC",
                "氨气的水溶液（25%）。\n" +
                "在 100 °C 时分解为<b>氨气</b>和<b>蒸汽</b>；可与<b>盐酸</b>、<b>氯化氢</b>、<b>硫酸</b>或<b>三氧化硫</b>反应生成对应铵盐。");

            Strings.Add("STRINGS.ELEMENTS.AMMONIAICE.NAME", "氨冰");
            Strings.Add("STRINGS.ELEMENTS.AMMONIAICE.DESC",
                "冷却至 -57.5 °C 以下冻结的氨水冰体，升温至 -57.5 °C 以上融化回<b>氨水</b>。");

            Strings.Add("STRINGS.ELEMENTS.AMMONIUMSULFATE.NAME", "硫酸铵");
            Strings.Add("STRINGS.ELEMENTS.AMMONIUMSULFATE.DESC",
                "由氨或氨水与<b>硫酸</b>（或湿润<b>三氧化硫</b>）中和生成的白色铵盐晶体，熔点 280 °C。\n" +
                "可与<b>氢氧化钠溶液</b>发生置换反应释放<b>氨水</b>并生成<b>硫酸钠</b>。");

            Strings.Add("STRINGS.ELEMENTS.MOLTENAMMONIUMSULFATE.NAME", "熔融硫酸铵");
            Strings.Add("STRINGS.ELEMENTS.MOLTENAMMONIUMSULFATE.DESC",
                "280 °C 以上熔化的硫酸铵熔液。");

            Strings.Add("STRINGS.ELEMENTS.AMMONIUMSULFATEGAS.NAME", "气态硫酸铵");
            Strings.Add("STRINGS.ELEMENTS.AMMONIUMSULFATEGAS.DESC",
                "高温汽化的硫酸铵蒸气。");

            Strings.Add("STRINGS.ELEMENTS.AMMONIUMCHLORIDE.NAME", "氯化铵");
            Strings.Add("STRINGS.ELEMENTS.AMMONIUMCHLORIDE.DESC",
                "由<b>氯化氢</b>/<b>盐酸</b>与<b>氨气</b>/<b>氨水</b>化合生成的白色铵盐晶体。\n" +
                "在 338 °C 以上分解为<b>氯化氢</b>和<b>氨气</b>；低温接触时可重新化合为固态氯化铵。也可与<b>氢氧化钠溶液</b>置换制取<b>氨水</b>和<b>浓盐水</b>。");

            Strings.Add("STRINGS.ELEMENTS.MOLTENAMMONIUMCHLORIDE.NAME", "熔融氯化铵");
            Strings.Add("STRINGS.ELEMENTS.MOLTENAMMONIUMCHLORIDE.DESC",
                "高压条件下熔化的氯化铵熔液。");

            Strings.Add("STRINGS.ELEMENTS.AMMONIUMCHLORIDEGAS.NAME", "气态氯化铵");
            Strings.Add("STRINGS.ELEMENTS.AMMONIUMCHLORIDEGAS.DESC",
                "高温汽化的氯化铵蒸气。");
        }

        public static bool EnsureIndices()
        {
            if (indicesReady && SuspendedDirtyWaterIdx != ushort.MaxValue && AmmoniaIdx != ushort.MaxValue)
            {
                return true;
            }
            if (ElementLoader.elements == null || ElementLoader.elements.Count == 0)
            {
                return false;
            }

            SuspendedDirtyWaterIdx = ElementLoader.GetElementIndex(SuspendedDirtyWaterHash);
            UreaIdx = ElementLoader.GetElementIndex(UreaHash);
            AmmoniaIdx = ElementLoader.GetElementIndex(AmmoniaHash);
            AmmoniaWaterIdx = ElementLoader.GetElementIndex(AmmoniaWaterHash);
            AmmoniumSulfateIdx = ElementLoader.GetElementIndex(AmmoniumSulfateHash);
            AmmoniumChlorideIdx = ElementLoader.GetElementIndex(AmmoniumChlorideHash);
            DirtIdx = ElementLoader.GetElementIndex(SimHashes.Dirt);

            indicesReady = SuspendedDirtyWaterIdx != ushort.MaxValue
                && UreaIdx != ushort.MaxValue
                && AmmoniaIdx != ushort.MaxValue
                && AmmoniaWaterIdx != ushort.MaxValue
                && AmmoniumSulfateIdx != ushort.MaxValue
                && AmmoniumChlorideIdx != ushort.MaxValue
                && DirtIdx != ushort.MaxValue;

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
            Substance dirtyWaterTemplate = baseTable.GetSubstance(SimHashes.DirtyWater) ?? waterTemplate;
            Substance liquidClTemplate = baseTable.GetSubstance(SimHashes.Chlorine) ?? waterTemplate;
            Substance solidClTemplate = baseTable.GetSubstance(SimHashes.SolidChlorine);
            Substance saltTemplate = baseTable.GetSubstance(SimHashes.Salt) ?? solidClTemplate;
            if (gasTemplate == null || waterTemplate == null || saltTemplate == null)
            {
                Debug.LogWarning("[Oni-Utils] NitrogenChemistry: missing base template substances.");
                return;
            }

            EnsureSubstance(baseTable, list, dirtyWaterTemplate, SuspendedDirtyWaterHash, SuspendedDirtyWaterColor, true, Substance.SubstanceTexture.None, false);

            EnsureSubstance(baseTable, list, saltTemplate, UreaHash, UreaColor, false, Substance.SubstanceTexture.None, false);
            EnsureSubstance(baseTable, list, waterTemplate, MoltenUreaHash, MoltenUreaColor, true, Substance.SubstanceTexture.Thick, false);
            EnsureSubstance(baseTable, list, gasTemplate, UreaGasHash, UreaGasColor, false, Substance.SubstanceTexture.None, false);

            EnsureSubstance(baseTable, list, gasTemplate, AmmoniaHash, AmmoniaColor, false, Substance.SubstanceTexture.None, false);
            EnsureSubstance(baseTable, list, liquidClTemplate, LiquidAmmoniaHash, LiquidAmmoniaColor, true, Substance.SubstanceTexture.None, false);
            EnsureSubstance(baseTable, list, solidClTemplate ?? saltTemplate, SolidAmmoniaHash, SolidAmmoniaColor, false, Substance.SubstanceTexture.None, false);

            EnsureSubstance(baseTable, list, waterTemplate, AmmoniaWaterHash, AmmoniaWaterColor, true, Substance.SubstanceTexture.None, false);
            EnsureSubstance(baseTable, list, solidClTemplate ?? saltTemplate, AmmoniaIceHash, AmmoniaIceColor, false, Substance.SubstanceTexture.None, false);

            EnsureSubstance(baseTable, list, saltTemplate, AmmoniumSulfateHash, AmmoniumSulfateColor, false, Substance.SubstanceTexture.None, false);
            EnsureSubstance(baseTable, list, waterTemplate, MoltenAmmoniumSulfateHash, MoltenAmmoniumSulfateColor, true, Substance.SubstanceTexture.Thick, false);
            EnsureSubstance(baseTable, list, gasTemplate, AmmoniumSulfateGasHash, AmmoniumSulfateGasColor, false, Substance.SubstanceTexture.None, false);

            EnsureSubstance(baseTable, list, saltTemplate, AmmoniumChlorideHash, AmmoniumChlorideColor, false, Substance.SubstanceTexture.None, false);
            EnsureSubstance(baseTable, list, waterTemplate, MoltenAmmoniumChlorideHash, MoltenAmmoniumChlorideColor, true, Substance.SubstanceTexture.Thick, false);
            EnsureSubstance(baseTable, list, gasTemplate, AmmoniumChlorideGasHash, AmmoniumChlorideGasColor, false, Substance.SubstanceTexture.None, false);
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
            float strength = 0f, byte hardness = 0, float toxicity = 0f,
            string[] tags = null,
            string sublimateId = null, string sublimateFx = null,
            float offGasPercentage = 0f, float sublimateEfficiency = 0f, float sublimateProbability = 0f)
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
            SetProp(entry, entryType, "toxicity", toxicity);
            SetProp(entry, entryType, "strength", strength);
            SetProp(entry, entryType, "hardness", hardness);
            SetProp(entry, entryType, "materialCategory", materialCategory);
            SetProp(entry, entryType, "isDisabled", false);
            SetProp(entry, entryType, "localizationID", locId);
            SetProp(entry, entryType, "dlcId", "");
            if (tags != null) SetProp(entry, entryType, "tags", tags);
            if (!string.IsNullOrEmpty(sublimateId)) SetProp(entry, entryType, "sublimateId", sublimateId);
            if (!string.IsNullOrEmpty(sublimateFx)) SetProp(entry, entryType, "sublimateFx", sublimateFx);
            if (offGasPercentage > 0f) SetProp(entry, entryType, "offGasPercentage", offGasPercentage);
            if (sublimateEfficiency > 0f) SetProp(entry, entryType, "sublimateEfficiency", sublimateEfficiency);
            if (sublimateProbability > 0f) SetProp(entry, entryType, "sublimateProbability", sublimateProbability);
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
                float lightAbs, float radAbs, string cat, float strength = 0f, byte hardness = 0,
                float toxicity = 0f, string[] tags = null,
                string sublimateId = null, string sublimateFx = null,
                float offGasPercentage = 0f, float sublimateEfficiency = 0f, float sublimateProbability = 0f)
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
                    strength, hardness, toxicity, tags,
                    sublimateId, sublimateFx, offGasPercentage, sublimateEfficiency, sublimateProbability));
            }

            // 1. SuspendedDirtyWater (matches vanilla DirtyWater except boils into 60% Steam + 20% Urea + 20% Dirt via C# & Distiller)
            AddIfMissing(SuspendedDirtyWaterId, Element.State.Liquid, 4.179f, 0.58f, 20f,
                300f, 1000f, 0f, 1000f, 252.5f, "DirtyIce", SuspendedDirtyWaterBoilTempK, null,
                0f, 125f, 0.01f, 0.01f, 0.70f, 0.80f, null,
                toxicity: 0.1f,
                tags: new[] { "Mixture", "AnyWater" },
                sublimateId: "ContaminatedOxygen",
                sublimateFx: "ContaminatedOxygenBubbleWater",
                offGasPercentage: 0.001f,
                sublimateEfficiency: 1f,
                sublimateProbability: 0.01f);

            // 2. Urea (CO(NH2)2): mp = 133 °C (406.15 K), bp = 200 °C (473.15 K)
            AddIfMissing(UreaId, Element.State.Solid, 1.55f, 0.50f, MolarMassUrea,
                298.15f, 1000f, 0f, 1320f, 0f, null, 406.15f, MoltenUreaId,
                0f, 0f, 0f, 0f, 1f, 0.78f, "ConsumableOre", 0.35f, 15);
            AddIfMissing(MoltenUreaId, Element.State.Liquid, 2.05f, 0.35f, MolarMassUrea,
                420f, 1220f, 0f, 1220f, 406.15f, UreaId, 473.15f, UreaGasId,
                0f, 90f, 0.02f, 0.02f, 0.45f, 0.78f, null);
            AddIfMissing(UreaGasId, Element.State.Gas, 1.25f, 0.025f, MolarMassUrea,
                500f, 1f, 101.3f, 1.8f, 473.15f, MoltenUreaId, 10000f, null,
                0.1f, 0f, 0f, 0f, 0.25f, 0.10f, "Unbreathable");

            // 3. Ammonia (NH3): bp = -33.34 °C (239.81 K), mp = -77.73 °C (195.42 K)
            AddIfMissing(AmmoniaId, Element.State.Gas, 2.175f, 0.0244f, MolarMassNH3,
                298.15f, 1f, 101.3f, 1.8f, 239.81f, LiquidAmmoniaId, 10000f, null,
                0.1f, 0f, 0f, 0f, 0.12f, 0.08f, "Unbreathable");
            AddIfMissing(LiquidAmmoniaId, Element.State.Liquid, 4.70f, 0.50f, MolarMassNH3,
                220f, 682f, 0f, 682f, 195.42f, SolidAmmoniaId, 239.81f, AmmoniaId,
                0f, 130f, 0.01f, 0.01f, 0.25f, 0.78f, null);
            AddIfMissing(SolidAmmoniaId, Element.State.Solid, 2.10f, 0.80f, MolarMassNH3,
                180f, 817f, 0f, 817f, 0f, null, 195.42f, LiquidAmmoniaId,
                0f, 0f, 0f, 0f, 0.75f, 0.78f, "Liquifiable", 0.2f, 15);

            // 4. AmmoniaWater (25.00 wt% NH3 aq): mp = -57.5 °C (215.65 K) -> AmmoniaIce; decomp 100 °C via C# & Distiller
            AddIfMissing(AmmoniaWaterId, Element.State.Liquid, 4.28f, 0.52f, MolarMassNH3,
                298.15f, 910f, 0f, 910f, 215.65f, AmmoniaIceId, AmmoniaWaterDecompTempK, null,
                0f, 120f, 0.01f, 0.01f, 0.22f, 0.78f, null);
            AddIfMissing(AmmoniaIceId, Element.State.Solid, 2.05f, 1.65f, MolarMassNH3,
                200f, 910f, 0f, 960f, 0f, null, 215.65f, AmmoniaWaterId,
                0f, 0f, 0f, 0f, 0.65f, 0.78f, "Liquifiable", 0.2f, 15);

            // 5. AmmoniumSulfate ((NH4)2SO4): mp = 280 °C (553.15 K), no thermal decomposition yet
            AddIfMissing(AmmoniumSulfateId, Element.State.Solid, 1.42f, 0.45f, MolarMassAmmoniumSulfate,
                298.15f, 1000f, 0f, 1770f, 0f, null, 553.15f, MoltenAmmoniumSulfateId,
                0f, 0f, 0f, 0f, 1f, 0.78f, "ConsumableOre", 0.45f, 20);
            AddIfMissing(MoltenAmmoniumSulfateId, Element.State.Liquid, 1.80f, 0.40f, MolarMassAmmoniumSulfate,
                580f, 1550f, 0f, 1550f, 553.15f, AmmoniumSulfateId, 823.15f, AmmoniumSulfateGasId,
                0f, 65f, 0.04f, 0.04f, 0.65f, 0.78f, null);
            AddIfMissing(AmmoniumSulfateGasId, Element.State.Gas, 1.15f, 0.03f, MolarMassAmmoniumSulfate,
                860f, 1f, 101.3f, 1.8f, 823.15f, MoltenAmmoniumSulfateId, 10000f, null,
                0.1f, 0f, 0f, 0f, 0.28f, 0.10f, "Unbreathable");

            // 6. AmmoniumChloride (NH4Cl): decomposes at 338 °C (611.15 K) via C# -> HCl(g) + NH3(g)
            AddIfMissing(AmmoniumChlorideId, Element.State.Solid, 1.57f, 0.42f, MolarMassNH4Cl,
                298.15f, 1000f, 0f, 1527f, 0f, null, NH4ClDecompTempK, null,
                0f, 0f, 0f, 0f, 1f, 0.78f, "ConsumableOre", 0.40f, 20);
            AddIfMissing(MoltenAmmoniumChlorideId, Element.State.Liquid, 1.95f, 0.38f, MolarMassNH4Cl,
                810f, 1300f, 0f, 1300f, 793.15f, AmmoniumChlorideId, 923.15f, AmmoniumChlorideGasId,
                0f, 70f, 0.04f, 0.04f, 0.65f, 0.78f, null);
            AddIfMissing(AmmoniumChlorideGasId, Element.State.Gas, 1.10f, 0.03f, MolarMassNH4Cl,
                950f, 1f, 101.3f, 1.8f, 923.15f, MoltenAmmoniumChlorideId, 10000f, null,
                0.1f, 0f, 0f, 0f, 0.25f, 0.10f, "Unbreathable");
        }

        internal static void RegisterCustomTags()
        {
            Dictionary<SimHashes, Tag> map =
                Traverse.Create(typeof(GameTagExtensions)).Field("simHashToTag").GetValue<Dictionary<SimHashes, Tag>>();

            SuspendedDirtyWaterTag = RegisterOneTag(map, SuspendedDirtyWaterId, SuspendedDirtyWaterHash);
            UreaTag = RegisterOneTag(map, UreaId, UreaHash);
            MoltenUreaTag = RegisterOneTag(map, MoltenUreaId, MoltenUreaHash);
            UreaGasTag = RegisterOneTag(map, UreaGasId, UreaGasHash);
            AmmoniaTag = RegisterOneTag(map, AmmoniaId, AmmoniaHash);
            LiquidAmmoniaTag = RegisterOneTag(map, LiquidAmmoniaId, LiquidAmmoniaHash);
            SolidAmmoniaTag = RegisterOneTag(map, SolidAmmoniaId, SolidAmmoniaHash);
            AmmoniaWaterTag = RegisterOneTag(map, AmmoniaWaterId, AmmoniaWaterHash);
            AmmoniaIceTag = RegisterOneTag(map, AmmoniaIceId, AmmoniaIceHash);
            AmmoniumSulfateTag = RegisterOneTag(map, AmmoniumSulfateId, AmmoniumSulfateHash);
            MoltenAmmoniumSulfateTag = RegisterOneTag(map, MoltenAmmoniumSulfateId, MoltenAmmoniumSulfateHash);
            AmmoniumSulfateGasTag = RegisterOneTag(map, AmmoniumSulfateGasId, AmmoniumSulfateGasHash);
            AmmoniumChlorideTag = RegisterOneTag(map, AmmoniumChlorideId, AmmoniumChlorideHash);
            MoltenAmmoniumChlorideTag = RegisterOneTag(map, MoltenAmmoniumChlorideId, MoltenAmmoniumChlorideHash);
            AmmoniumChlorideGasTag = RegisterOneTag(map, AmmoniumChlorideGasId, AmmoniumChlorideGasHash);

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
    public static class ElementLoader_CollectElementsFromYAML_NitrogenChem_Patch
    {
        public static void Postfix(object __result)
        {
            NitrogenChemistryElements.InjectElementEntries(__result as IList);
        }
    }

    [HarmonyPatch(typeof(ElementLoader), nameof(ElementLoader.Load))]
    public static class ElementLoader_Load_NitrogenChem_Patch
    {
        public static void Prefix(ref Hashtable substanceList, Dictionary<string, SubstanceTable> substanceTablesByDlc)
        {
            NitrogenChemistryElements.InjectSubstances(substanceTablesByDlc);
        }

        public static void Postfix()
        {
            NitrogenChemistryElements.RegisterCustomTags();
            Debug.Log($"[Oni-Utils] NitrogenChemistry elements registered: " +
                      $"SuspDW(idx={NitrogenChemistryElements.SuspendedDirtyWaterIdx}), " +
                      $"Urea(idx={NitrogenChemistryElements.UreaIdx}), " +
                      $"NH3(idx={NitrogenChemistryElements.AmmoniaIdx}), " +
                      $"NH3aq(idx={NitrogenChemistryElements.AmmoniaWaterIdx}), " +
                      $"NH4Cl(idx={NitrogenChemistryElements.AmmoniumChlorideIdx}), " +
                      $"(NH4)2SO4(idx={NitrogenChemistryElements.AmmoniumSulfateIdx}).");
        }
    }

    [HarmonyPatch(typeof(GasLiquidExposureMonitor), "InitializeCustomRates")]
    public static class GasLiquidExposureMonitor_InitializeCustomRates_Nitrogen_Patch
    {
        public static void Postfix()
        {
            Dictionary<SimHashes, float> rates =
                Traverse.Create(typeof(GasLiquidExposureMonitor)).Field("customExposureRates").GetValue<Dictionary<SimHashes, float>>();
            if (rates == null) return;

            rates[NitrogenChemistryElements.AmmoniaHash] = 1f;       // same as ChlorineGas
            rates[NitrogenChemistryElements.AmmoniaWaterHash] = 1f;
        }
    }
}
