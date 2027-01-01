using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace OniUtils
{
    /// <summary>
    /// Registers three real custom elements directly into ONI's ElementLoader &amp; sim.dll:
    ///   - SulfurDioxide  (二氧化硫, gas,  goose yellow)
    ///   - SulfurousAcid  (亚硫酸,   liq,  goose yellow)
    ///   - SulfuricAcid   (硫酸,     liq,  deep goose yellow)
    /// Pre-populates GameTagExtensions.simHashToTag so custom SimHashes (outside the compiled
    /// enum) always resolve to their proper element Tag instead of a raw numeric string.
    /// </summary>
    public static class SulfurChemistryElements
    {
        public const string SulfurDioxideId = "SulfurDioxide";
        public const string LiquidSulfurDioxideId = "LiquidSulfurDioxide";
        public const string SolidSulfurDioxideId = "SolidSulfurDioxide";
        public const string SulfurTrioxideId = "SulfurTrioxide";
        public const string LiquidSulfurTrioxideId = "LiquidSulfurTrioxide";
        public const string SolidSulfurTrioxideId = "SolidSulfurTrioxide";
        public const string SulfurousAcidId = "SulfurousAcid";
        public const string SulfurousAcidIceId = "SulfurousAcidIce";
        public const string SulfuricAcidId = "SulfuricAcid";
        public const string SulfuricAcidIceId = "SulfuricAcidIce";

        public static int SdbmLower(string s)
        {
            if (s == null) return 0;
            uint num = 0u;
            for (int i = 0; i < s.Length; i++)
            {
                num = char.ToLowerInvariant(s[i]) + (num << 6) + (num << 16) - num;
            }
            return (int)num;
        }

        public static readonly SimHashes SulfurDioxideHash = (SimHashes)SdbmLower(SulfurDioxideId);
        public static readonly SimHashes LiquidSulfurDioxideHash = (SimHashes)SdbmLower(LiquidSulfurDioxideId);
        public static readonly SimHashes SolidSulfurDioxideHash = (SimHashes)SdbmLower(SolidSulfurDioxideId);
        public static readonly SimHashes SulfurTrioxideHash = (SimHashes)SdbmLower(SulfurTrioxideId);
        public static readonly SimHashes LiquidSulfurTrioxideHash = (SimHashes)SdbmLower(LiquidSulfurTrioxideId);
        public static readonly SimHashes SolidSulfurTrioxideHash = (SimHashes)SdbmLower(SolidSulfurTrioxideId);
        public static readonly SimHashes SulfurousAcidHash = (SimHashes)SdbmLower(SulfurousAcidId);
        public static readonly SimHashes SulfurousAcidIceHash = (SimHashes)SdbmLower(SulfurousAcidIceId);
        public static readonly SimHashes SulfuricAcidHash = (SimHashes)SdbmLower(SulfuricAcidId);
        public static readonly SimHashes SulfuricAcidIceHash = (SimHashes)SdbmLower(SulfuricAcidIceId);

        public static Tag SulfurDioxideTag { get; private set; }
        public static Tag LiquidSulfurDioxideTag { get; private set; }
        public static Tag SolidSulfurDioxideTag { get; private set; }
        public static Tag SulfurTrioxideTag { get; private set; }
        public static Tag LiquidSulfurTrioxideTag { get; private set; }
        public static Tag SolidSulfurTrioxideTag { get; private set; }
        public static Tag SulfurousAcidTag { get; private set; }
        public static Tag SulfurousAcidIceTag { get; private set; }
        public static Tag SulfuricAcidTag { get; private set; }
        public static Tag SulfuricAcidIceTag { get; private set; }

        public static ushort SulfurDioxideIdx { get; private set; } = ushort.MaxValue;
        public static ushort SulfurTrioxideIdx { get; private set; } = ushort.MaxValue;
        public static ushort LiquidSulfurTrioxideIdx { get; private set; } = ushort.MaxValue;
        public static ushort SolidSulfurTrioxideIdx { get; private set; } = ushort.MaxValue;
        public static ushort SulfurousAcidIdx { get; private set; } = ushort.MaxValue;
        public static ushort SulfuricAcidIdx { get; private set; } = ushort.MaxValue;

        public static ushort WaterIdx { get; private set; } = ushort.MaxValue;
        public static ushort DirtyWaterIdx { get; private set; } = ushort.MaxValue;
        public static ushort DirtIdx { get; private set; } = ushort.MaxValue;
        public static ushort OxygenIdx { get; private set; } = ushort.MaxValue;
        public static ushort SteamIdx { get; private set; } = ushort.MaxValue;
        public static ushort VacuumIdx { get; private set; } = ushort.MaxValue;

        // Real molar masses (g/mol)
        public const float MolarMassS = 32.065f;
        public const float MolarMassO2 = 31.999f;
        public const float MolarMassH2O = 18.01528f;
        public const float MolarMassSO2 = 64.064f;
        public const float MolarMassSO3 = MolarMassH2SO4 - MolarMassH2O; // 80.06372 g/mol (exact mass balance with H2SO4)
        public const float MolarMassH2SO3 = 82.07928f;
        public const float MolarMassH2SO4 = 98.079f;

        // Reaction temperatures (Kelvin)
        public const float H2SO3DecompTempK = 373.15f; // 100 °C
        public const float H2SO4DecompTempK = 873.15f; // 600 °C

        // Goose yellow / fuming ivory palette
        public static readonly Color32 SulfurDioxideColor = new Color32(242, 226, 102, 255);
        public static readonly Color32 LiquidSulfurDioxideColor = new Color32(236, 220, 96, 255);
        public static readonly Color32 SolidSulfurDioxideColor = new Color32(232, 218, 128, 255);
        public static readonly Color32 SulfurTrioxideColor = new Color32(246, 240, 196, 255);
        public static readonly Color32 LiquidSulfurTrioxideColor = new Color32(240, 232, 178, 255);
        public static readonly Color32 SolidSulfurTrioxideColor = new Color32(244, 240, 214, 255);
        public static readonly Color32 SulfurousAcidColor = new Color32(232, 214, 92, 255);
        public static readonly Color32 SulfurousAcidIceColor = new Color32(226, 212, 126, 255);
        public static readonly Color32 SulfuricAcidColor = new Color32(182, 154, 28, 255);
        public static readonly Color32 SulfuricAcidIceColor = new Color32(198, 174, 68, 255);

        private static bool indicesReady;

        public static void RegisterStrings()
        {
            Strings.Add("STRINGS.ELEMENTS.SULFURDIOXIDE.NAME", "二氧化硫");
            Strings.Add("STRINGS.ELEMENTS.SULFURDIOXIDE.DESC",
                "无色至淡鹅黄色的刺激性有毒气体，密度高于二氧化碳，会下沉并积聚在低处。\n" +
                "沸点 -10 °C，凝点 -72.7 °C。\n" +
                "接触液态<b>水</b>且混合温度低于 100 °C 时，会被吸收并转化为<b>亚硫酸</b>。");

            Strings.Add("STRINGS.ELEMENTS.LIQUIDSULFURDIOXIDE.NAME", "液态二氧化硫");
            Strings.Add("STRINGS.ELEMENTS.LIQUIDSULFURDIOXIDE.DESC",
                "冷却至 -10 °C 以下液化的二氧化硫。密度 1.46 g/cm³，在 -72.7 °C 时凝固为固态二氧化硫。");

            Strings.Add("STRINGS.ELEMENTS.SOLIDSULFURDIOXIDE.NAME", "固态二氧化硫");
            Strings.Add("STRINGS.ELEMENTS.SOLIDSULFURDIOXIDE.DESC",
                "冷却至 -72.7 °C 以下凝固的鹅黄色晶体二氧化硫。");

            Strings.Add("STRINGS.ELEMENTS.SULFURTRIOXIDE.NAME", "三氧化硫");
            Strings.Add("STRINGS.ELEMENTS.SULFURTRIOXIDE.DESC",
                "淡乳黄色的强腐蚀性发烟气体，沸点 44.9 °C，熔点 16.9 °C（γ 型）。\n" +
                "无论何种形态（包括碎块与瓶装），接触<b>水</b>都会剧烈放热并转化为<b>硫酸</b>；若反应后硫酸温度超过 600 °C 则停止吸收。");

            Strings.Add("STRINGS.ELEMENTS.LIQUIDSULFURTRIOXIDE.NAME", "液态三氧化硫");
            Strings.Add("STRINGS.ELEMENTS.LIQUIDSULFURTRIOXIDE.DESC",
                "仅在 16.9 °C 至 44.9 °C 之间保持液态的强氧化性发烟液体，密度 1.92 g/cm³。\n" +
                "接触<b>水</b>时会剧烈放热转化为<b>硫酸</b>；超出液态温区会在管道内凝固或汽化爆管。");

            Strings.Add("STRINGS.ELEMENTS.SOLIDSULFURTRIOXIDE.NAME", "固态三氧化硫");
            Strings.Add("STRINGS.ELEMENTS.SOLIDSULFURTRIOXIDE.DESC",
                "16.9 °C 以下凝固的 γ 型类冰三氧化硫晶体。\n" +
                "接触<b>水</b>时会剧烈放热转化为<b>硫酸</b>；若反应后硫酸温度超过 600 °C 则停止吸收。");

            Strings.Add("STRINGS.ELEMENTS.SULFUROUSACID.NAME", "亚硫酸");
            Strings.Add("STRINGS.ELEMENTS.SULFUROUSACID.DESC",
                "由二氧化硫溶于水形成的鹅黄色弱酸。\n" +
                "在 100 °C 时分解为<b>蒸汽</b>和<b>二氧化硫</b>；接触<b>氧气</b>会被氧化为<b>硫酸</b>。");

            Strings.Add("STRINGS.ELEMENTS.SULFUROUSACIDICE.NAME", "亚硫酸冰");
            Strings.Add("STRINGS.ELEMENTS.SULFUROUSACIDICE.DESC",
                "冷却至 -5 °C 以下冻结的鹅黄色亚硫酸固体，升温至 -5 °C 以上融化回<b>亚硫酸</b>。");

            Strings.Add("STRINGS.ELEMENTS.SULFURICACID.NAME", "硫酸");
            Strings.Add("STRINGS.ELEMENTS.SULFURICACID.DESC",
                "粘稠的深鹅黄色强酸，会迅速腐蚀无防护复制人。\n" +
                "持续腐蚀铝、铁/钢、锌、钴、镍、铀等活性金属并放出<b>氢气</b>，铅会钝化。\n" +
                "在 600 °C 且周围空间充足时，分解为<b>三氧化硫</b>和<b>蒸汽</b>。");

            Strings.Add("STRINGS.ELEMENTS.SULFURICACIDICE.NAME", "硫酸冰");
            Strings.Add("STRINGS.ELEMENTS.SULFURICACIDICE.DESC",
                "冷却至 3 °C 以下凝固的深鹅黄色硫酸晶体，升温至 3 °C 以上融化回<b>硫酸</b>。");

            if (!Strings.TryGet("STRINGS.MISC.TAGS.SULFURICACID", out _))
            {
                Strings.Add("STRINGS.MISC.TAGS.SULFURICACID", "硫酸");
            }
        }

        public static bool EnsureIndices()
        {
            if (indicesReady && SulfurDioxideIdx != ushort.MaxValue && WaterIdx != ushort.MaxValue && DirtyWaterIdx != ushort.MaxValue)
            {
                return true;
            }
            if (ElementLoader.elements == null || ElementLoader.elements.Count == 0)
            {
                return false;
            }

            SulfurDioxideIdx = ElementLoader.GetElementIndex(SulfurDioxideHash);
            SulfurTrioxideIdx = ElementLoader.GetElementIndex(SulfurTrioxideHash);
            LiquidSulfurTrioxideIdx = ElementLoader.GetElementIndex(LiquidSulfurTrioxideHash);
            SolidSulfurTrioxideIdx = ElementLoader.GetElementIndex(SolidSulfurTrioxideHash);
            SulfurousAcidIdx = ElementLoader.GetElementIndex(SulfurousAcidHash);
            SulfuricAcidIdx = ElementLoader.GetElementIndex(SulfuricAcidHash);
            WaterIdx = ElementLoader.GetElementIndex(SimHashes.Water);
            DirtyWaterIdx = ElementLoader.GetElementIndex(SimHashes.DirtyWater);
            DirtIdx = ElementLoader.GetElementIndex(SimHashes.Dirt);
            OxygenIdx = ElementLoader.GetElementIndex(SimHashes.Oxygen);
            SteamIdx = ElementLoader.GetElementIndex(SimHashes.Steam);
            VacuumIdx = ElementLoader.GetElementIndex(SimHashes.Vacuum);

            indicesReady = SulfurDioxideIdx != ushort.MaxValue
                && SulfurTrioxideIdx != ushort.MaxValue
                && LiquidSulfurTrioxideIdx != ushort.MaxValue
                && SolidSulfurTrioxideIdx != ushort.MaxValue
                && SulfurousAcidIdx != ushort.MaxValue
                && SulfuricAcidIdx != ushort.MaxValue
                && WaterIdx != ushort.MaxValue
                && DirtyWaterIdx != ushort.MaxValue
                && DirtIdx != ushort.MaxValue
                && OxygenIdx != ushort.MaxValue
                && SteamIdx != ushort.MaxValue
                && VacuumIdx != ushort.MaxValue;

            return indicesReady;
        }

        public static void Reset()
        {
            indicesReady = false;
        }

        public static bool IsCustomElement(SimHashes hash)
        {
            return hash == SulfurDioxideHash
                || hash == LiquidSulfurDioxideHash
                || hash == SolidSulfurDioxideHash
                || hash == SulfurTrioxideHash
                || hash == LiquidSulfurTrioxideHash
                || hash == SolidSulfurTrioxideHash
                || hash == SulfurousAcidHash
                || hash == SulfuricAcidHash;
        }

        internal static void InjectSubstances(Dictionary<string, SubstanceTable> substanceTablesByDlc)
        {
            if (substanceTablesByDlc == null || !substanceTablesByDlc.TryGetValue("", out SubstanceTable baseTable) || baseTable == null)
            {
                Debug.LogWarning("[Oni-Utils] SulfurChemistry: base SubstanceTable not found.");
                return;
            }

            List<Substance> list = baseTable.GetList();
            if (list == null)
            {
                return;
            }

            Substance chlorineTemplate = baseTable.GetSubstance(SimHashes.ChlorineGas);
            Substance liquidChlorineTemplate = baseTable.GetSubstance(SimHashes.Chlorine);
            Substance solidChlorineTemplate = baseTable.GetSubstance(SimHashes.SolidChlorine);
            Substance waterTemplate = baseTable.GetSubstance(SimHashes.Water);
            if (chlorineTemplate == null || waterTemplate == null)
            {
                Debug.LogWarning("[Oni-Utils] SulfurChemistry: template substances (ChlorineGas/Water) missing.");
                return;
            }

            EnsureSubstance(baseTable, list, chlorineTemplate, SulfurDioxideHash,
                SulfurDioxideColor, SulfurDioxideColor, SulfurDioxideColor,
                usesCaustics: false, texture: Substance.SubstanceTexture.None, isOpaqueLiquid: false);

            EnsureSubstance(baseTable, list, liquidChlorineTemplate ?? waterTemplate, LiquidSulfurDioxideHash,
                LiquidSulfurDioxideColor, LiquidSulfurDioxideColor, LiquidSulfurDioxideColor,
                usesCaustics: true, texture: Substance.SubstanceTexture.None, isOpaqueLiquid: false);

            EnsureSubstance(baseTable, list, solidChlorineTemplate ?? chlorineTemplate, SolidSulfurDioxideHash,
                SolidSulfurDioxideColor, SolidSulfurDioxideColor, SolidSulfurDioxideColor,
                usesCaustics: false, texture: Substance.SubstanceTexture.None, isOpaqueLiquid: false);

            EnsureSubstance(baseTable, list, chlorineTemplate, SulfurTrioxideHash,
                SulfurTrioxideColor, SulfurTrioxideColor, SulfurTrioxideColor,
                usesCaustics: false, texture: Substance.SubstanceTexture.None, isOpaqueLiquid: false);

            EnsureSubstance(baseTable, list, liquidChlorineTemplate ?? waterTemplate, LiquidSulfurTrioxideHash,
                LiquidSulfurTrioxideColor, LiquidSulfurTrioxideColor, LiquidSulfurTrioxideColor,
                usesCaustics: true, texture: Substance.SubstanceTexture.None, isOpaqueLiquid: false);

            EnsureSubstance(baseTable, list, solidChlorineTemplate ?? chlorineTemplate, SolidSulfurTrioxideHash,
                SolidSulfurTrioxideColor, SolidSulfurTrioxideColor, SolidSulfurTrioxideColor,
                usesCaustics: false, texture: Substance.SubstanceTexture.None, isOpaqueLiquid: false);

            EnsureSubstance(baseTable, list, waterTemplate, SulfurousAcidHash,
                SulfurousAcidColor, SulfurousAcidColor, SulfurousAcidColor,
                usesCaustics: true, texture: Substance.SubstanceTexture.None, isOpaqueLiquid: false);

            EnsureSubstance(baseTable, list, solidChlorineTemplate ?? chlorineTemplate, SulfurousAcidIceHash,
                SulfurousAcidIceColor, SulfurousAcidIceColor, SulfurousAcidIceColor,
                usesCaustics: false, texture: Substance.SubstanceTexture.None, isOpaqueLiquid: false);

            EnsureSubstance(baseTable, list, waterTemplate, SulfuricAcidHash,
                SulfuricAcidColor, SulfuricAcidColor, SulfuricAcidColor,
                usesCaustics: true, texture: Substance.SubstanceTexture.Thick, isOpaqueLiquid: false);

            EnsureSubstance(baseTable, list, solidChlorineTemplate ?? chlorineTemplate, SulfuricAcidIceHash,
                SulfuricAcidIceColor, SulfuricAcidIceColor, SulfuricAcidIceColor,
                usesCaustics: false, texture: Substance.SubstanceTexture.None, isOpaqueLiquid: false);
        }

        private static void EnsureSubstance(
            SubstanceTable table,
            List<Substance> list,
            Substance template,
            SimHashes elementId,
            Color32 colour,
            Color32 uiColour,
            Color32 conduitColour,
            bool usesCaustics,
            Substance.SubstanceTexture texture,
            bool isOpaqueLiquid)
        {
            Substance existing = table.GetSubstance(elementId);
            Substance s = existing ?? new Substance();

            s.elementID = elementId;
            s.colour = colour;
            s.uiColour = uiColour;
            s.conduitColour = conduitColour;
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

            // Copy FMODUnity.EventReference fields via reflection so we don't need an extra assembly ref.
            FieldInfo fallStart = typeof(Substance).GetField("fallingStartSound", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            FieldInfo fallStop = typeof(Substance).GetField("fallingStopSound", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (fallStart != null) fallStart.SetValue(s, fallStart.GetValue(template));
            if (fallStop != null) fallStop.SetValue(s, fallStop.GetValue(template));

            Gradient grad = new Gradient
            {
                colorKeys = new[]
                {
                    new GradientColorKey(colour, 0f)
                }
            };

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
            if (resultList == null)
            {
                return;
            }
            Type listType = resultList.GetType();
            if (!listType.IsGenericType)
            {
                return;
            }
            Type entryType = listType.GetGenericArguments()[0];

            HashSet<string> existing = new HashSet<string>();
            for (int i = 0; i < resultList.Count; i++)
            {
                object item = resultList[i];
                if (item == null) continue;
                string id = GetProp(item, entryType, "elementId") as string;
                if (!string.IsNullOrEmpty(id))
                {
                    existing.Add(id);
                }
            }

            // Gas SO2 (NIST 298.15 K: Cp = 39.84 / 64.064 = 0.622 J/(g·K), k = 0.0096 W/(m·K), bp = -10.0 °C / 263.15 K)
            if (!existing.Contains(SulfurDioxideId))
            {
                resultList.Add(CreateEntry(
                    entryType, SulfurDioxideId, Element.State.Gas,
                    specificHeatCapacity: 0.622f, thermalConductivity: 0.0096f, molarMass: MolarMassSO2,
                    defaultTemp: 553.15f, defaultMass: 1f, defaultPressure: 101.3f, maxMass: 1.8f,
                    lowTemp: 263.15f, lowTempTarget: LiquidSulfurDioxideId,
                    highTemp: 10000f, highTempTarget: null,
                    flow: 0.1f, liquidCompression: 1f, speed: 0f,
                    minHorizontalFlow: 0f, minVerticalFlow: 0f,
                    solidAreaMult: 25f, liquidAreaMult: 1f, gasAreaMult: 1f,
                    lightAbs: 0.25f, radAbs: 0.12f,
                    materialCategory: "Unbreathable",
                    locId: "STRINGS.ELEMENTS.SULFURDIOXIDE.NAME"));
            }

            // Liquid SO2 (-10 °C ~ -72.7 °C, density 1.46 g/cm³, Cp ≈ 1.36, k ≈ 0.20)
            if (!existing.Contains(LiquidSulfurDioxideId))
            {
                resultList.Add(CreateEntry(
                    entryType, LiquidSulfurDioxideId, Element.State.Liquid,
                    specificHeatCapacity: 1.36f, thermalConductivity: 0.20f, molarMass: MolarMassSO2,
                    defaultTemp: 250f, defaultMass: 1460f, defaultPressure: 0f, maxMass: 1460f,
                    lowTemp: 200.45f, lowTempTarget: SolidSulfurDioxideId,
                    highTemp: 263.15f, highTempTarget: SulfurDioxideId,
                    flow: 0f, liquidCompression: 1.01f, speed: 130f,
                    minHorizontalFlow: 0.01f, minVerticalFlow: 0.01f,
                    solidAreaMult: 1f, liquidAreaMult: 25f, gasAreaMult: 1f,
                    lightAbs: 0.35f, radAbs: 0.78f,
                    materialCategory: null,
                    locId: "STRINGS.ELEMENTS.LIQUIDSULFURDIOXIDE.NAME"));
            }

            // Solid SO2 (mp = -72.7 °C / 200.45 K, density ≈ 1.92 g/cm³, Cp ≈ 0.90, k ≈ 0.40)
            if (!existing.Contains(SolidSulfurDioxideId))
            {
                resultList.Add(CreateEntry(
                    entryType, SolidSulfurDioxideId, Element.State.Solid,
                    specificHeatCapacity: 0.90f, thermalConductivity: 0.40f, molarMass: MolarMassSO2,
                    defaultTemp: 180f, defaultMass: 1460f, defaultPressure: 0f, maxMass: 1920f,
                    lowTemp: 0f, lowTempTarget: null,
                    highTemp: 200.45f, highTempTarget: LiquidSulfurDioxideId,
                    flow: 0f, liquidCompression: 1f, speed: 0f,
                    minHorizontalFlow: 0f, minVerticalFlow: 0f,
                    solidAreaMult: 1f, liquidAreaMult: 1f, gasAreaMult: 1f,
                    lightAbs: 1f, radAbs: 0.78f,
                    materialCategory: "Liquifiable",
                    locId: "STRINGS.ELEMENTS.SOLIDSULFURDIOXIDE.NAME",
                    strength: 0.2f, hardness: 15));
            }

            // Gas SO3 (NIST 298.15 K: Cp = 50.62 / 80.064 = 0.633 J/(g·K), k ≈ 0.011 W/(m·K), bp = 44.9 °C / 318.05 K)
            if (!existing.Contains(SulfurTrioxideId))
            {
                resultList.Add(CreateEntry(
                    entryType, SulfurTrioxideId, Element.State.Gas,
                    specificHeatCapacity: 0.633f, thermalConductivity: 0.011f, molarMass: MolarMassSO3,
                    defaultTemp: 330f, defaultMass: 1f, defaultPressure: 101.3f, maxMass: 1.8f,
                    lowTemp: 318.05f, lowTempTarget: LiquidSulfurTrioxideId,
                    highTemp: 10000f, highTempTarget: null,
                    flow: 0.1f, liquidCompression: 1f, speed: 0f,
                    minHorizontalFlow: 0f, minVerticalFlow: 0f,
                    solidAreaMult: 25f, liquidAreaMult: 1f, gasAreaMult: 1f,
                    lightAbs: 0.30f, radAbs: 0.12f,
                    materialCategory: "Unbreathable",
                    locId: "STRINGS.ELEMENTS.SULFURTRIOXIDE.NAME"));
            }

            // Liquid SO3 (gamma form: mp = 16.9 °C / 290.05 K, bp = 44.9 °C / 318.05 K, density 1.92 g/cm³, Cp ≈ 3.22 J/(g·K), k ≈ 0.22)
            if (!existing.Contains(LiquidSulfurTrioxideId))
            {
                resultList.Add(CreateEntry(
                    entryType, LiquidSulfurTrioxideId, Element.State.Liquid,
                    specificHeatCapacity: 3.22f, thermalConductivity: 0.22f, molarMass: MolarMassSO3,
                    defaultTemp: 303.15f, defaultMass: 1920f, defaultPressure: 0f, maxMass: 1920f,
                    lowTemp: 290.05f, lowTempTarget: SolidSulfurTrioxideId,
                    highTemp: 318.05f, highTempTarget: SulfurTrioxideId,
                    flow: 0f, liquidCompression: 1.01f, speed: 100f,
                    minHorizontalFlow: 0.01f, minVerticalFlow: 0.01f,
                    solidAreaMult: 1f, liquidAreaMult: 25f, gasAreaMult: 1f,
                    lightAbs: 0.38f, radAbs: 0.80f,
                    materialCategory: null,
                    locId: "STRINGS.ELEMENTS.LIQUIDSULFURTRIOXIDE.NAME"));
            }

            // Solid SO3 (gamma form ice-like trimer: mp = 16.9 °C / 290.05 K, density ≈ 1.97 g/cm³, Cp ≈ 1.20, k ≈ 0.45)
            if (!existing.Contains(SolidSulfurTrioxideId))
            {
                resultList.Add(CreateEntry(
                    entryType, SolidSulfurTrioxideId, Element.State.Solid,
                    specificHeatCapacity: 1.20f, thermalConductivity: 0.45f, molarMass: MolarMassSO3,
                    defaultTemp: 280f, defaultMass: 1000f, defaultPressure: 0f, maxMass: 1970f,
                    lowTemp: 0f, lowTempTarget: null,
                    highTemp: 290.05f, highTempTarget: LiquidSulfurTrioxideId,
                    flow: 0f, liquidCompression: 1f, speed: 0f,
                    minHorizontalFlow: 0f, minVerticalFlow: 0f,
                    solidAreaMult: 1f, liquidAreaMult: 1f, gasAreaMult: 1f,
                    lightAbs: 1f, radAbs: 0.80f,
                    materialCategory: "Liquifiable",
                    locId: "STRINGS.ELEMENTS.SOLIDSULFURTRIOXIDE.NAME",
                    strength: 0.25f, hardness: 15));
            }

            // Sulfurous Acid (Cp matched to 0.78051*0.622 + 0.21949*4.179 = 1.403 to prevent heat creation; decomp 100 °C handled by C#)
            if (!existing.Contains(SulfurousAcidId))
            {
                resultList.Add(CreateEntry(
                    entryType, SulfurousAcidId, Element.State.Liquid,
                    specificHeatCapacity: 1.40f, thermalConductivity: 0.55f, molarMass: MolarMassH2SO3,
                    defaultTemp: 300f, defaultMass: 1000f, defaultPressure: 0f, maxMass: 1000f,
                    lowTemp: 268.15f, lowTempTarget: SulfurousAcidIceId,
                    highTemp: 373.15f, highTempTarget: null,
                    flow: 0f, liquidCompression: 1.01f, speed: 120f,
                    minHorizontalFlow: 0.01f, minVerticalFlow: 0.01f,
                    solidAreaMult: 1f, liquidAreaMult: 25f, gasAreaMult: 1f,
                    lightAbs: 0.30f, radAbs: 0.80f,
                    materialCategory: null,
                    locId: "STRINGS.ELEMENTS.SULFUROUSACID.NAME"));
            }

            if (!existing.Contains(SulfurousAcidIceId))
            {
                resultList.Add(CreateEntry(
                    entryType, SulfurousAcidIceId, Element.State.Solid,
                    specificHeatCapacity: 1.25f, thermalConductivity: 1.20f, molarMass: MolarMassH2SO3,
                    defaultTemp: 255f, defaultMass: 1000f, defaultPressure: 0f, maxMass: 1050f,
                    lowTemp: 0f, lowTempTarget: null,
                    highTemp: 268.15f, highTempTarget: SulfurousAcidId,
                    flow: 0f, liquidCompression: 1f, speed: 0f,
                    minHorizontalFlow: 0f, minVerticalFlow: 0f,
                    solidAreaMult: 1f, liquidAreaMult: 1f, gasAreaMult: 1f,
                    lightAbs: 0.70f, radAbs: 0.80f,
                    materialCategory: "Liquifiable",
                    locId: "STRINGS.ELEMENTS.SULFUROUSACIDICE.NAME",
                    strength: 0.25f, hardness: 15));
            }

            // Sulfuric Acid (98% conc.: density 1.84 g/cm³, Cp = 1.42 J/(g·K), k = 0.33 W/(m·K), mp ≈ 3 °C, decomp 600 °C handled by C#)
            if (!existing.Contains(SulfuricAcidId))
            {
                resultList.Add(CreateEntry(
                    entryType, SulfuricAcidId, Element.State.Liquid,
                    specificHeatCapacity: 1.42f, thermalConductivity: 0.33f, molarMass: MolarMassH2SO4,
                    defaultTemp: 300f, defaultMass: 1840f, defaultPressure: 0f, maxMass: 1840f,
                    lowTemp: 276.15f, lowTempTarget: SulfuricAcidIceId,
                    highTemp: 873.15f, highTempTarget: null,
                    flow: 0f, liquidCompression: 1.01f, speed: 50f,
                    minHorizontalFlow: 0.1f, minVerticalFlow: 0.1f,
                    solidAreaMult: 1f, liquidAreaMult: 25f, gasAreaMult: 1f,
                    lightAbs: 0.45f, radAbs: 0.85f,
                    materialCategory: null,
                    locId: "STRINGS.ELEMENTS.SULFURICACID.NAME"));
            }

            if (!existing.Contains(SulfuricAcidIceId))
            {
                resultList.Add(CreateEntry(
                    entryType, SulfuricAcidIceId, Element.State.Solid,
                    specificHeatCapacity: 1.15f, thermalConductivity: 0.90f, molarMass: MolarMassH2SO4,
                    defaultTemp: 260f, defaultMass: 1840f, defaultPressure: 0f, maxMass: 1960f,
                    lowTemp: 0f, lowTempTarget: null,
                    highTemp: 276.15f, highTempTarget: SulfuricAcidId,
                    flow: 0f, liquidCompression: 1f, speed: 0f,
                    minHorizontalFlow: 0f, minVerticalFlow: 0f,
                    solidAreaMult: 1f, liquidAreaMult: 1f, gasAreaMult: 1f,
                    lightAbs: 0.80f, radAbs: 0.85f,
                    materialCategory: "Liquifiable",
                    locId: "STRINGS.ELEMENTS.SULFURICACIDICE.NAME",
                    strength: 0.35f, hardness: 20));
            }
        }

        internal static void RegisterCustomTags()
        {
            Dictionary<SimHashes, Tag> simHashToTag =
                Traverse.Create(typeof(GameTagExtensions)).Field("simHashToTag").GetValue<Dictionary<SimHashes, Tag>>();

            RegisterOneTag(simHashToTag, SulfurDioxideId, SulfurDioxideHash, out Tag so2Tag);
            RegisterOneTag(simHashToTag, LiquidSulfurDioxideId, LiquidSulfurDioxideHash, out Tag lso2Tag);
            RegisterOneTag(simHashToTag, SolidSulfurDioxideId, SolidSulfurDioxideHash, out Tag sso2Tag);
            RegisterOneTag(simHashToTag, SulfurTrioxideId, SulfurTrioxideHash, out Tag so3Tag);
            RegisterOneTag(simHashToTag, LiquidSulfurTrioxideId, LiquidSulfurTrioxideHash, out Tag lso3Tag);
            RegisterOneTag(simHashToTag, SolidSulfurTrioxideId, SolidSulfurTrioxideHash, out Tag sso3Tag);
            RegisterOneTag(simHashToTag, SulfurousAcidId, SulfurousAcidHash, out Tag h2so3Tag);
            RegisterOneTag(simHashToTag, SulfurousAcidIceId, SulfurousAcidIceHash, out Tag h2so3IceTag);
            RegisterOneTag(simHashToTag, SulfuricAcidId, SulfuricAcidHash, out Tag h2so4Tag);
            RegisterOneTag(simHashToTag, SulfuricAcidIceId, SulfuricAcidIceHash, out Tag h2so4IceTag);

            SulfurDioxideTag = so2Tag;
            LiquidSulfurDioxideTag = lso2Tag;
            SolidSulfurDioxideTag = sso2Tag;
            SulfurTrioxideTag = so3Tag;
            LiquidSulfurTrioxideTag = lso3Tag;
            SolidSulfurTrioxideTag = sso3Tag;
            SulfurousAcidTag = h2so3Tag;
            SulfurousAcidIceTag = h2so3IceTag;
            SulfuricAcidTag = h2so4Tag;
            SulfuricAcidIceTag = h2so4IceTag;

            indicesReady = false;
            EnsureIndices();
        }

        private static void RegisterOneTag(Dictionary<SimHashes, Tag> map, string id, SimHashes hash, out Tag tag)
        {
            Element elem = ElementLoader.FindElementByHash(hash);
            if (elem != null && elem.tag.IsValid)
            {
                tag = elem.tag;
            }
            else
            {
                tag = TagManager.Create(id);
            }
            if (map != null)
            {
                map[hash] = tag;
            }
        }
    }

    [HarmonyPatch(typeof(ElementLoader), nameof(ElementLoader.CollectElementsFromYAML))]
    public static class ElementLoader_CollectElementsFromYAML_SulfurChem_Patch
    {
        public static void Postfix(object __result)
        {
            SulfurChemistryElements.InjectElementEntries(__result as IList);
        }
    }

    [HarmonyPatch(typeof(ElementLoader), nameof(ElementLoader.Load))]
    public static class ElementLoader_Load_SulfurChem_Patch
    {
        public static void Prefix(ref Hashtable substanceList, Dictionary<string, SubstanceTable> substanceTablesByDlc)
        {
            SulfurChemistryElements.InjectSubstances(substanceTablesByDlc);
        }

        public static void Postfix()
        {
            SulfurChemistryElements.RegisterCustomTags();
            Debug.Log($"[Oni-Utils] SulfurChemistry elements registered: " +
                      $"SO2(idx={SulfurChemistryElements.SulfurDioxideIdx}), " +
                      $"SO3(idx={SulfurChemistryElements.SulfurTrioxideIdx}), " +
                      $"H2SO3(idx={SulfurChemistryElements.SulfurousAcidIdx}), " +
                      $"H2SO4(idx={SulfurChemistryElements.SulfuricAcidIdx}).");
        }
    }
}
