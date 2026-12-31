using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace OniUtils
{
    /// <summary>
    /// Registers the 6 custom elements for the cyanide / gold-cyanidation chain (full solid/liquid/gas phases):
    ///   - HydrogenCyanide       (氰化氢,     gas, bp 25.6 °C; lethal toxic gas: +300% breath drain &amp; lowers max breath)
    ///   - LiquidHydrogenCyanide (液态氰化氢, liq, -13.4~25.6 °C)
    ///   - SolidHydrogenCyanide  (固态氰化氢, sol, mp -13.4 °C)
    ///   - SodiumCyanide         (氰化钠,     sol, mp 563.7 °C; formed from HCN + NaOH(aq), enables lossless GoldAmalgam refining)
    ///   - MoltenSodiumCyanide   (熔融氰化钠, liq, 563.7~1496 °C)
    ///   - SodiumCyanideGas      (气态氰化钠, gas, bp 1496 °C)
    /// </summary>
    public static class CyanideChemistryElements
    {
        public const string HydrogenCyanideId = "HydrogenCyanide";
        public const string LiquidHydrogenCyanideId = "LiquidHydrogenCyanide";
        public const string SolidHydrogenCyanideId = "SolidHydrogenCyanide";
        public const string SodiumCyanideId = "SodiumCyanide";
        public const string MoltenSodiumCyanideId = "MoltenSodiumCyanide";
        public const string SodiumCyanideGasId = "SodiumCyanideGas";

        public static readonly SimHashes HydrogenCyanideHash = (SimHashes)SulfurChemistryElements.SdbmLower(HydrogenCyanideId);
        public static readonly SimHashes LiquidHydrogenCyanideHash = (SimHashes)SulfurChemistryElements.SdbmLower(LiquidHydrogenCyanideId);
        public static readonly SimHashes SolidHydrogenCyanideHash = (SimHashes)SulfurChemistryElements.SdbmLower(SolidHydrogenCyanideId);
        public static readonly SimHashes SodiumCyanideHash = (SimHashes)SulfurChemistryElements.SdbmLower(SodiumCyanideId);
        public static readonly SimHashes MoltenSodiumCyanideHash = (SimHashes)SulfurChemistryElements.SdbmLower(MoltenSodiumCyanideId);
        public static readonly SimHashes SodiumCyanideGasHash = (SimHashes)SulfurChemistryElements.SdbmLower(SodiumCyanideGasId);

        public static Tag HydrogenCyanideTag { get; private set; }
        public static Tag LiquidHydrogenCyanideTag { get; private set; }
        public static Tag SolidHydrogenCyanideTag { get; private set; }
        public static Tag SodiumCyanideTag { get; private set; }
        public static Tag MoltenSodiumCyanideTag { get; private set; }
        public static Tag SodiumCyanideGasTag { get; private set; }

        public static ushort HydrogenCyanideIdx { get; private set; } = ushort.MaxValue;
        public static ushort SodiumCyanideIdx { get; private set; } = ushort.MaxValue;

        // Real molar masses (g/mol)
        public const float MolarMassCH4 = 16.0425f;
        public const float MolarMassH2 = 2.01588f;
        public const float MolarMassHCN = 27.0253f;
        public const float MolarMassNaCN = 49.0072f;

        // Palette
        public static readonly Color32 HydrogenCyanideColor = new Color32(182, 208, 232, 255);       // 淡青蓝剧毒雾
        public static readonly Color32 LiquidHydrogenCyanideColor = new Color32(162, 194, 224, 255);
        public static readonly Color32 SolidHydrogenCyanideColor = new Color32(204, 222, 238, 255);
        public static readonly Color32 SodiumCyanideColor = new Color32(226, 234, 240, 255);         // 淡蓝白晶体
        public static readonly Color32 MoltenSodiumCyanideColor = new Color32(220, 228, 236, 255);
        public static readonly Color32 SodiumCyanideGasColor = new Color32(228, 236, 242, 255);

        private static bool indicesReady;

        public static void RegisterStrings()
        {
            Strings.Add("STRINGS.ELEMENTS.HYDROGENCYANIDE.NAME", "氰化氢");
            Strings.Add("STRINGS.ELEMENTS.HYDROGENCYANIDE.DESC",
                "带苦杏仁味的无色至淡青色剧毒气体，沸点 25.6 °C，凝点 -13.4 °C。\n" +
                "在大范围内急剧削减无防护复制人的呼吸值与呼吸上限。\n" +
                "可被<b>氢氧化钠溶液</b>吸收生成<b>氰化钠</b>。");

            Strings.Add("STRINGS.ELEMENTS.LIQUIDHYDROGENCYANIDE.NAME", "液态氰化氢");
            Strings.Add("STRINGS.ELEMENTS.LIQUIDHYDROGENCYANIDE.DESC",
                "冷却至 25.6 °C 以下液化的剧毒氰化氢，密度 0.687 g/cm³，在 -13.4 °C 时凝固。");

            Strings.Add("STRINGS.ELEMENTS.SOLIDHYDROGENCYANIDE.NAME", "固态氰化氢");
            Strings.Add("STRINGS.ELEMENTS.SOLIDHYDROGENCYANIDE.DESC",
                "冷却至 -13.4 °C 以下凝固的氰化氢晶体。");

            Strings.Add("STRINGS.ELEMENTS.SODIUMCYANIDE.NAME", "氰化钠");
            Strings.Add("STRINGS.ELEMENTS.SODIUMCYANIDE.DESC",
                "由<b>氢氧化钠溶液</b>吸收<b>氰化氢</b>生成的白色剧毒盐晶体，熔点 563.7 °C。\n" +
                "在金属精炼器中加入 1 千克氰化钠，即可将 99 千克<b>金汞齐</b>无损转化为 99 千克<b>金</b>。");

            Strings.Add("STRINGS.ELEMENTS.MOLTENSODIUMCYANIDE.NAME", "熔融氰化钠");
            Strings.Add("STRINGS.ELEMENTS.MOLTENSODIUMCYANIDE.DESC",
                "563.7 °C 以上熔化的氰化钠熔液，沸点 1496 °C。");

            Strings.Add("STRINGS.ELEMENTS.SODIUMCYANIDEGAS.NAME", "气态氰化钠");
            Strings.Add("STRINGS.ELEMENTS.SODIUMCYANIDEGAS.DESC",
                "1496 °C 以上汽化的氰化钠蒸气。");
        }

        public static bool EnsureIndices()
        {
            if (indicesReady && HydrogenCyanideIdx != ushort.MaxValue && SodiumCyanideIdx != ushort.MaxValue)
            {
                return true;
            }
            if (ElementLoader.elements == null || ElementLoader.elements.Count == 0)
            {
                return false;
            }

            HydrogenCyanideIdx = ElementLoader.GetElementIndex(HydrogenCyanideHash);
            SodiumCyanideIdx = ElementLoader.GetElementIndex(SodiumCyanideHash);
            indicesReady = HydrogenCyanideIdx != ushort.MaxValue && SodiumCyanideIdx != ushort.MaxValue;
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
            if (list == null) return;

            Substance gasTemplate = baseTable.GetSubstance(SimHashes.ChlorineGas);
            Substance waterTemplate = baseTable.GetSubstance(SimHashes.Water);
            Substance liquidClTemplate = baseTable.GetSubstance(SimHashes.Chlorine) ?? waterTemplate;
            Substance solidClTemplate = baseTable.GetSubstance(SimHashes.SolidChlorine);
            Substance saltTemplate = baseTable.GetSubstance(SimHashes.Salt) ?? solidClTemplate;
            if (gasTemplate == null || waterTemplate == null || saltTemplate == null)
            {
                Debug.LogWarning("[Oni-Utils] CyanideChemistry: missing base template substances.");
                return;
            }

            EnsureSubstance(baseTable, list, gasTemplate, HydrogenCyanideHash, HydrogenCyanideColor, false, Substance.SubstanceTexture.None, false);
            EnsureSubstance(baseTable, list, liquidClTemplate, LiquidHydrogenCyanideHash, LiquidHydrogenCyanideColor, true, Substance.SubstanceTexture.None, false);
            EnsureSubstance(baseTable, list, solidClTemplate ?? saltTemplate, SolidHydrogenCyanideHash, SolidHydrogenCyanideColor, false, Substance.SubstanceTexture.None, false);

            EnsureSubstance(baseTable, list, saltTemplate, SodiumCyanideHash, SodiumCyanideColor, false, Substance.SubstanceTexture.None, false);
            EnsureSubstance(baseTable, list, waterTemplate, MoltenSodiumCyanideHash, MoltenSodiumCyanideColor, true, Substance.SubstanceTexture.Thick, false);
            EnsureSubstance(baseTable, list, gasTemplate, SodiumCyanideGasHash, SodiumCyanideGasColor, false, Substance.SubstanceTexture.None, false);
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

            if (existing == null) list.Add(s);
        }

        private static void SetProp(object obj, Type t, string name, object value)
        {
            PropertyInfo pi = t.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (pi != null && pi.CanWrite) pi.SetValue(obj, value, null);
        }

        private static object GetProp(object obj, Type t, string name)
        {
            PropertyInfo pi = t.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            return pi != null ? pi.GetValue(obj, null) : null;
        }

        private static object CreateEntry(Type entryType, string elementId, Element.State state,
            float shc, float tc, float molar,
            float defTemp, float defMass, float defPress, float maxMass,
            float? lowTemp, string lowTarget, float? highTemp, string highTarget,
            float flow, float speed, float minH, float minV,
            float lightAbs, float radAbs, string cat, float strength = 0f, byte hardness = 0)
        {
            bool isSolid = state == Element.State.Solid;
            bool isGas = state == Element.State.Gas;
            object entry = Activator.CreateInstance(entryType);
            SetProp(entry, entryType, "elementId", elementId);
            SetProp(entry, entryType, "state", state);
            SetProp(entry, entryType, "specificHeatCapacity", shc);
            SetProp(entry, entryType, "thermalConductivity", tc);
            SetProp(entry, entryType, "molarMass", molar);
            SetProp(entry, entryType, "defaultTemperature", defTemp);
            SetProp(entry, entryType, "defaultMass", defMass);
            SetProp(entry, entryType, "defaultPressure", defPress);
            SetProp(entry, entryType, "maxMass", maxMass);
            SetProp(entry, entryType, "lowTemp", lowTemp);
            SetProp(entry, entryType, "lowTempTransitionTarget", lowTarget);
            SetProp(entry, entryType, "highTemp", highTemp);
            SetProp(entry, entryType, "highTempTransitionTarget", highTarget);
            SetProp(entry, entryType, "flow", flow);
            SetProp(entry, entryType, "liquidCompression", isGas || isSolid ? 1f : 1.01f);
            SetProp(entry, entryType, "speed", speed);
            SetProp(entry, entryType, "minHorizontalFlow", minH);
            SetProp(entry, entryType, "minVerticalFlow", minV);
            SetProp(entry, entryType, "solidSurfaceAreaMultiplier", isGas ? 25f : 1f);
            SetProp(entry, entryType, "liquidSurfaceAreaMultiplier", state == Element.State.Liquid ? 25f : 1f);
            SetProp(entry, entryType, "gasSurfaceAreaMultiplier", 1f);
            SetProp(entry, entryType, "lightAbsorptionFactor", lightAbs);
            SetProp(entry, entryType, "radiationAbsorptionFactor", radAbs);
            SetProp(entry, entryType, "radiationPer1000Mass", 0f);
            SetProp(entry, entryType, "toxicity", isGas ? 1f : 0f);
            SetProp(entry, entryType, "strength", strength);
            SetProp(entry, entryType, "hardness", hardness);
            SetProp(entry, entryType, "materialCategory", cat);
            SetProp(entry, entryType, "isDisabled", false);
            SetProp(entry, entryType, "localizationID", "STRINGS.ELEMENTS." + elementId.ToUpperInvariant() + ".NAME");
            SetProp(entry, entryType, "dlcId", "");
            return entry;
        }

        internal static void InjectElementEntries(IList resultList)
        {
            if (resultList == null || !resultList.GetType().IsGenericType) return;
            Type entryType = resultList.GetType().GetGenericArguments()[0];
            HashSet<string> existing = new HashSet<string>();
            for (int i = 0; i < resultList.Count; i++)
            {
                if (resultList[i] == null) continue;
                string id = GetProp(resultList[i], entryType, "elementId") as string;
                if (!string.IsNullOrEmpty(id)) existing.Add(id);
            }

            if (!existing.Contains(HydrogenCyanideId))
            {
                resultList.Add(CreateEntry(entryType, HydrogenCyanideId, Element.State.Gas,
                    1.33f, 0.015f, MolarMassHCN, 310f, 1f, 101.3f, 1.8f,
                    298.75f, LiquidHydrogenCyanideId, 10000f, null,
                    0.1f, 0f, 0f, 0f, 0.16f, 0.08f, "Unbreathable"));
            }
            if (!existing.Contains(LiquidHydrogenCyanideId))
            {
                resultList.Add(CreateEntry(entryType, LiquidHydrogenCyanideId, Element.State.Liquid,
                    2.60f, 0.25f, MolarMassHCN, 280f, 687f, 0f, 687f,
                    259.75f, SolidHydrogenCyanideId, 298.75f, HydrogenCyanideId,
                    0f, 130f, 0.01f, 0.01f, 0.25f, 0.78f, null));
            }
            if (!existing.Contains(SolidHydrogenCyanideId))
            {
                resultList.Add(CreateEntry(entryType, SolidHydrogenCyanideId, Element.State.Solid,
                    1.50f, 0.45f, MolarMassHCN, 245f, 900f, 0f, 900f,
                    0f, null, 259.75f, LiquidHydrogenCyanideId,
                    0f, 0f, 0f, 0f, 0.75f, 0.78f, "Liquifiable", 0.2f, 15));
            }

            if (!existing.Contains(SodiumCyanideId))
            {
                resultList.Add(CreateEntry(entryType, SodiumCyanideId, Element.State.Solid,
                    1.40f, 0.60f, MolarMassNaCN, 298.15f, 1000f, 0f, 1600f,
                    0f, null, 836.85f, MoltenSodiumCyanideId,
                    0f, 0f, 0f, 0f, 1f, 0.78f, "ConsumableOre", 0.45f, 20));
            }
            if (!existing.Contains(MoltenSodiumCyanideId))
            {
                resultList.Add(CreateEntry(entryType, MoltenSodiumCyanideId, Element.State.Liquid,
                    1.75f, 0.50f, MolarMassNaCN, 880f, 1250f, 0f, 1250f,
                    836.85f, SodiumCyanideId, 1769.15f, SodiumCyanideGasId,
                    0f, 65f, 0.04f, 0.04f, 0.65f, 0.78f, null));
            }
            if (!existing.Contains(SodiumCyanideGasId))
            {
                resultList.Add(CreateEntry(entryType, SodiumCyanideGasId, Element.State.Gas,
                    1.05f, 0.03f, MolarMassNaCN, 1820f, 1f, 101.3f, 1.8f,
                    1769.15f, MoltenSodiumCyanideId, 10000f, null,
                    0.1f, 0f, 0f, 0f, 0.25f, 0.10f, "Unbreathable"));
            }
        }

        internal static void RegisterCustomTags()
        {
            Dictionary<SimHashes, Tag> map =
                Traverse.Create(typeof(GameTagExtensions)).Field("simHashToTag").GetValue<Dictionary<SimHashes, Tag>>();

            HydrogenCyanideTag = RegisterOneTag(map, HydrogenCyanideId, HydrogenCyanideHash);
            LiquidHydrogenCyanideTag = RegisterOneTag(map, LiquidHydrogenCyanideId, LiquidHydrogenCyanideHash);
            SolidHydrogenCyanideTag = RegisterOneTag(map, SolidHydrogenCyanideId, SolidHydrogenCyanideHash);
            SodiumCyanideTag = RegisterOneTag(map, SodiumCyanideId, SodiumCyanideHash);
            MoltenSodiumCyanideTag = RegisterOneTag(map, MoltenSodiumCyanideId, MoltenSodiumCyanideHash);
            SodiumCyanideGasTag = RegisterOneTag(map, SodiumCyanideGasId, SodiumCyanideGasHash);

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
    public static class ElementLoader_CollectElementsFromYAML_CyanideChem_Patch
    {
        public static void Postfix(object __result)
        {
            CyanideChemistryElements.InjectElementEntries(__result as IList);
        }
    }

    [HarmonyPatch(typeof(ElementLoader), nameof(ElementLoader.Load))]
    public static class ElementLoader_Load_CyanideChem_Patch
    {
        public static void Prefix(ref Hashtable substanceList, Dictionary<string, SubstanceTable> substanceTablesByDlc)
        {
            CyanideChemistryElements.InjectSubstances(substanceTablesByDlc);
        }

        public static void Postfix()
        {
            CyanideChemistryElements.RegisterCustomTags();
            Debug.Log($"[Oni-Utils] CyanideChemistry elements registered: " +
                      $"HCN(idx={CyanideChemistryElements.HydrogenCyanideIdx}), " +
                      $"NaCN(idx={CyanideChemistryElements.SodiumCyanideIdx}).");
        }
    }
}
