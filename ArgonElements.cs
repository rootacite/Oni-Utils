using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace OniUtils
{
    /// <summary>
    /// Registers the inert noble gas Argon (氩, Ar) with full gas / liquid / solid phases:
    ///   - Argon       (氩气,   gas, bp -185.85 °C; molarMass = 250 so it sinks below every gas in game)
    ///   - LiquidArgon (液氩,   liq, -189.34 ~ -185.85 °C)
    ///   - SolidArgon  (固态氩, sol, mp -189.34 °C)
    /// Strictly inert with no recipes or natural sources (debug/sandbox only).
    /// </summary>
    public static class ArgonElements
    {
        public const string ArgonId = "Argon";
        public const string LiquidArgonId = "LiquidArgon";
        public const string SolidArgonId = "SolidArgon";

        public static readonly SimHashes ArgonHash = (SimHashes)SulfurChemistryElements.SdbmLower(ArgonId);
        public static readonly SimHashes LiquidArgonHash = (SimHashes)SulfurChemistryElements.SdbmLower(LiquidArgonId);
        public static readonly SimHashes SolidArgonHash = (SimHashes)SulfurChemistryElements.SdbmLower(SolidArgonId);

        public static Tag ArgonTag { get; private set; }
        public static Tag LiquidArgonTag { get; private set; }
        public static Tag SolidArgonTag { get; private set; }

        public static ushort ArgonIdx { get; private set; } = ushort.MaxValue;

        // Layering weight set to 250 (> vanilla MercuryGas 200.59 & all mod gases) so Argon always sinks to the bottom.
        public const float ArgonLayerMolarMass = 250.0f;

        // Pale sky-cyan palette
        public static readonly Color32 ArgonColor = new Color32(156, 224, 240, 255);
        public static readonly Color32 LiquidArgonColor = new Color32(138, 212, 236, 255);
        public static readonly Color32 SolidArgonColor = new Color32(168, 226, 240, 255);

        private static bool indicesReady;

        public static void RegisterStrings()
        {
            Strings.Add("STRINGS.ELEMENTS.ARGON.NAME", "氩气");
            Strings.Add("STRINGS.ELEMENTS.ARGON.DESC",
                "淡天青色的单原子惰性气体（Ar），不参与任何化学反应，不可呼吸。\n" +
                "密度高于所有已知气体，会始终沉降在最底层。");

            Strings.Add("STRINGS.ELEMENTS.LIQUIDARGON.NAME", "液氩");
            Strings.Add("STRINGS.ELEMENTS.LIQUIDARGON.DESC",
                "冷却至 -185.85 °C 以下液化的惰性氩，密度 1.395 g/cm³，在 -189.34 °C 时凝固。");

            Strings.Add("STRINGS.ELEMENTS.SOLIDARGON.NAME", "固态氩");
            Strings.Add("STRINGS.ELEMENTS.SOLIDARGON.DESC",
                "冷却至 -189.34 °C 以下凝固的淡天青色氩晶体。");
        }

        public static bool EnsureIndices()
        {
            if (indicesReady && ArgonIdx != ushort.MaxValue) return true;
            if (ElementLoader.elements == null || ElementLoader.elements.Count == 0) return false;
            ArgonIdx = ElementLoader.GetElementIndex(ArgonHash);
            indicesReady = ArgonIdx != ushort.MaxValue;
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
                Debug.LogWarning("[Oni-Utils] Argon: missing base template substances.");
                return;
            }

            EnsureSubstance(baseTable, list, gasTemplate, ArgonHash, ArgonColor, false, Substance.SubstanceTexture.None, false);
            EnsureSubstance(baseTable, list, liquidClTemplate, LiquidArgonHash, LiquidArgonColor, true, Substance.SubstanceTexture.None, false);
            EnsureSubstance(baseTable, list, solidClTemplate ?? saltTemplate, SolidArgonHash, SolidArgonColor, false, Substance.SubstanceTexture.None, false);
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
            SetProp(entry, entryType, "toxicity", 0f);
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

            if (!existing.Contains(ArgonId))
            {
                resultList.Add(CreateEntry(entryType, ArgonId, Element.State.Gas,
                    0.520f, 0.0177f, ArgonLayerMolarMass, 293.15f, 1f, 101.3f, 1.8f,
                    87.30f, LiquidArgonId, 10000f, null,
                    0.1f, 0f, 0f, 0f, 0.08f, 0.06f, "Unbreathable"));
            }
            if (!existing.Contains(LiquidArgonId))
            {
                resultList.Add(CreateEntry(entryType, LiquidArgonId, Element.State.Liquid,
                    1.117f, 0.125f, ArgonLayerMolarMass, 85.5f, 1395f, 0f, 1395f,
                    83.81f, SolidArgonId, 87.30f, ArgonId,
                    0f, 125f, 0.01f, 0.01f, 0.18f, 0.78f, null));
            }
            if (!existing.Contains(SolidArgonId))
            {
                resultList.Add(CreateEntry(entryType, SolidArgonId, Element.State.Solid,
                    0.65f, 0.30f, ArgonLayerMolarMass, 75f, 1656f, 0f, 1656f,
                    0f, null, 83.81f, LiquidArgonId,
                    0f, 0f, 0f, 0f, 0.65f, 0.78f, "Liquifiable", 0.2f, 15));
            }
        }

        internal static void RegisterCustomTags()
        {
            Dictionary<SimHashes, Tag> map =
                Traverse.Create(typeof(GameTagExtensions)).Field("simHashToTag").GetValue<Dictionary<SimHashes, Tag>>();

            ArgonTag = RegisterOneTag(map, ArgonId, ArgonHash);
            LiquidArgonTag = RegisterOneTag(map, LiquidArgonId, LiquidArgonHash);
            SolidArgonTag = RegisterOneTag(map, SolidArgonId, SolidArgonHash);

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
    public static class ElementLoader_CollectElementsFromYAML_Argon_Patch
    {
        public static void Postfix(object __result)
        {
            ArgonElements.InjectElementEntries(__result as IList);
        }
    }

    [HarmonyPatch(typeof(ElementLoader), nameof(ElementLoader.Load))]
    public static class ElementLoader_Load_Argon_Patch
    {
        public static void Prefix(ref Hashtable substanceList, Dictionary<string, SubstanceTable> substanceTablesByDlc)
        {
            ArgonElements.InjectSubstances(substanceTablesByDlc);
        }

        public static void Postfix()
        {
            ArgonElements.RegisterCustomTags();
            Debug.Log($"[Oni-Utils] Argon element registered (idx={ArgonElements.ArgonIdx}, molarMass={ArgonElements.ArgonLayerMolarMass}).");
        }
    }
}
