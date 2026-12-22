using System;
using System.Collections.Generic;
using UnityEngine;

namespace OniUtils
{
    public enum PowerGroupMode
    {
        ByBuildingCategory,
        ByBuildingType
    }

    public struct PowerBuildingInstance
    {
        public GameObject GameObject;
        public int WorldId;
        public string PrefabKey;
        public string BuildingName;
        public string CategoryName;
        public float ActualWatts;
        public float RatedWatts;
        public bool IsActive;
        public Vector3 WorldCenter;
        public Vector3 WorldMin;
        public Vector3 WorldMax;
    }

    public sealed class PowerBuildingTypeEntry
    {
        public string PrefabKey;
        public string BuildingName;
        public string CategoryName;
        public float ActualWatts;
        public float RatedWatts;
        public int ActiveCount;
        public int TotalCount;
        public Color BarColor;
        public readonly List<PowerBuildingInstance> Instances = new List<PowerBuildingInstance>();
    }

    public sealed class PowerCategoryEntry
    {
        public string Key;
        public string DisplayName;
        public float ActualWatts;
        public float RatedWatts;
        public int ActiveCount;
        public int TotalCount;
        public Color BarColor;
        public readonly List<PowerBuildingTypeEntry> BuildingTypes = new List<PowerBuildingTypeEntry>();
        public readonly List<PowerBuildingInstance> Instances = new List<PowerBuildingInstance>();
    }

    public sealed class CircuitAnalysisResult
    {
        public ushort CircuitId;
        public string WireName;
        public bool ExpandTransformers;
        public int ExpandedTransformerCount;
        public int ExpandedCircuitCount;
        public float TotalActualWatts;
        public float TotalRatedWatts;
        public float CircuitReportedWatts;
        public float MaxSafeWatts;
        public int ActiveCount;
        public int TotalCount;
        public readonly List<PowerCategoryEntry> ByBuildingCategory = new List<PowerCategoryEntry>();
        public readonly List<PowerBuildingTypeEntry> ByBuildingType = new List<PowerBuildingTypeEntry>();
    }

    /// <summary>
    /// Inspects electrical wires/circuits, optionally expands through PowerTransformers into downstream circuits
    /// (excluding transformers that feed downstream consumers), and aggregates actual wattage by category and building type.
    /// </summary>
    public static class CircuitPowerAnalyzer
    {
        private static Dictionary<string, string> prefabToPlanCategory;

        // Refined warm ONI-harmonic high-contrast palette
        private static readonly Color[] Palette =
        {
            new Color(0.31f, 0.66f, 0.87f, 1f), // Sky Steel
            new Color(0.94f, 0.64f, 0.26f, 1f), // Warm Amber
            new Color(0.31f, 0.76f, 0.48f, 1f), // Operational Emerald
            new Color(0.91f, 0.36f, 0.46f, 1f), // Coral Rose
            new Color(0.65f, 0.49f, 0.89f, 1f), // Lavender Plum
            new Color(0.90f, 0.77f, 0.30f, 1f), // Goldenrod
            new Color(0.24f, 0.73f, 0.67f, 1f), // Seafoam Teal
            new Color(0.86f, 0.45f, 0.66f, 1f), // Dusty Rose
            new Color(0.55f, 0.75f, 0.30f, 1f), // Olive Lime
            new Color(0.47f, 0.55f, 0.72f, 1f)  // Slate Periwinkle
        };

        public static bool TryGetSelectedWireCircuit(KSelectable selected, out ushort circuitId, out string wireName)
        {
            circuitId = ushort.MaxValue;
            wireName = string.Empty;

            if (selected == null || Game.Instance == null || Game.Instance.electricalConduitSystem == null)
            {
                return false;
            }

            Wire wire = selected.GetComponent<Wire>();
            if (wire != null)
            {
                circuitId = wire.NetworkID;
                wireName = StripRichText(selected.GetName());
                return circuitId != ushort.MaxValue;
            }

            WireUtilityNetworkLink link = selected.GetComponent<WireUtilityNetworkLink>();
            if (link != null)
            {
                int cell = link.GetNetworkCell();
                if (Game.Instance.electricalConduitSystem.GetNetworkForCell(cell) is ElectricalUtilityNetwork net)
                {
                    circuitId = (ushort)net.id;
                    wireName = StripRichText(selected.GetName());
                    return circuitId != ushort.MaxValue;
                }
            }

            return false;
        }

        public static bool AnalyzeCircuit(ushort circuitId, string wireName, out CircuitAnalysisResult result)
        {
            return AnalyzeCircuit(circuitId, wireName, expandTransformers: false, out result);
        }

        public static bool AnalyzeCircuit(ushort circuitId, string wireName, bool expandTransformers, out CircuitAnalysisResult result)
        {
            result = null;
            if (circuitId == ushort.MaxValue || Game.Instance == null || Game.Instance.circuitManager == null)
            {
                return false;
            }

            CircuitManager cm = Game.Instance.circuitManager;
            float reportedUsed = cm.GetWattsUsedByCircuit(circuitId);
            if (reportedUsed < 0f)
            {
                return false;
            }

            EnsureCategoryLookup();

            result = new CircuitAnalysisResult
            {
                CircuitId = circuitId,
                WireName = string.IsNullOrEmpty(wireName) ? "导线" : wireName,
                ExpandTransformers = expandTransformers,
                CircuitReportedWatts = reportedUsed,
                MaxSafeWatts = cm.GetMaxSafeWattageForCircuit(circuitId)
            };

            Dictionary<string, PowerCategoryEntry> byCat = new Dictionary<string, PowerCategoryEntry>(StringComparer.Ordinal);
            Dictionary<string, Dictionary<string, PowerBuildingTypeEntry>> catSubTypes =
                new Dictionary<string, Dictionary<string, PowerBuildingTypeEntry>>(StringComparer.Ordinal);
            Dictionary<string, PowerBuildingTypeEntry> byType = new Dictionary<string, PowerBuildingTypeEntry>(StringComparer.Ordinal);

            if (!expandTransformers)
            {
                CollectDirectCircuitConsumers(cm, circuitId, result, byCat, catSubTypes, byType, visitedBuildingIds: null);
                CollectDirectCircuitTransformers(cm, circuitId, result, byCat, catSubTypes, byType, visitedBuildingIds: null);
            }
            else
            {
                Queue<ushort> queue = new Queue<ushort>();
                HashSet<ushort> visitedCircuits = new HashSet<ushort>();
                HashSet<int> visitedBuildingIds = new HashSet<int>();
                Dictionary<ushort, bool> hasDownstreamMemo = new Dictionary<ushort, bool>();

                queue.Enqueue(circuitId);
                visitedCircuits.Add(circuitId);

                int safety = 0;
                while (queue.Count > 0 && safety++ < 256)
                {
                    ushort curCid = queue.Dequeue();
                    CollectDirectCircuitConsumers(cm, curCid, result, byCat, catSubTypes, byType, visitedBuildingIds);

                    List<Battery> transformers = cm.GetTransformersOnCircuit(curCid);
                    if (transformers == null)
                    {
                        continue;
                    }

                    for (int i = 0; i < transformers.Count; i++)
                    {
                        Battery transformer = transformers[i];
                        if (transformer == null || transformer.gameObject == null)
                        {
                            continue;
                        }

                        ushort outCid = transformer.powerTransformer != null
                            ? transformer.powerTransformer.CircuitID
                            : ushort.MaxValue;

                        bool hasDownstream = outCid != ushort.MaxValue
                            && outCid != curCid
                            && CircuitHasDownstreamConsumers(cm, outCid, hasDownstreamMemo, new HashSet<ushort> { curCid });

                        if (hasDownstream)
                        {
                            result.ExpandedTransformerCount++;
                            if (visitedCircuits.Add(outCid))
                            {
                                queue.Enqueue(outCid);
                                result.ExpandedCircuitCount++;
                            }
                        }
                        else
                        {
                            // Keep empty / disconnected / looped transformers visible.
                            RecordTransformer(transformer, result, byCat, catSubTypes, byType, visitedBuildingIds);
                        }
                    }
                }
            }

            FinalizeCategoryList(byCat, catSubTypes, result.ByBuildingCategory);
            FinalizeTypeList(byType, result.ByBuildingType);
            return true;
        }

        private static bool CircuitHasDownstreamConsumers(
            CircuitManager cm,
            ushort startCircuitId,
            Dictionary<ushort, bool> memo,
            HashSet<ushort> recursionStack)
        {
            if (startCircuitId == ushort.MaxValue)
            {
                return false;
            }

            if (memo.TryGetValue(startCircuitId, out bool cached))
            {
                return cached;
            }

            if (!recursionStack.Add(startCircuitId))
            {
                return false;
            }

            bool found = false;
            List<IEnergyConsumer> consumers = cm.GetConsumersOnCircuit(startCircuitId);
            if (consumers != null)
            {
                for (int i = 0; i < consumers.Count; i++)
                {
                    IEnergyConsumer c = consumers[i];
                    if (c != null && !(c is Battery))
                    {
                        found = true;
                        break;
                    }
                }
            }

            if (!found)
            {
                List<Battery> transformers = cm.GetTransformersOnCircuit(startCircuitId);
                if (transformers != null)
                {
                    for (int i = 0; i < transformers.Count; i++)
                    {
                        Battery t = transformers[i];
                        if (t == null || t.powerTransformer == null)
                        {
                            continue;
                        }

                        ushort nextCid = t.powerTransformer.CircuitID;
                        if (nextCid != ushort.MaxValue && CircuitHasDownstreamConsumers(cm, nextCid, memo, recursionStack))
                        {
                            found = true;
                            break;
                        }
                    }
                }
            }

            recursionStack.Remove(startCircuitId);
            memo[startCircuitId] = found;
            return found;
        }

        private static void CollectDirectCircuitConsumers(
            CircuitManager cm,
            ushort circuitId,
            CircuitAnalysisResult result,
            Dictionary<string, PowerCategoryEntry> byCat,
            Dictionary<string, Dictionary<string, PowerBuildingTypeEntry>> catSubTypes,
            Dictionary<string, PowerBuildingTypeEntry> byType,
            HashSet<int> visitedBuildingIds)
        {
            List<IEnergyConsumer> consumers = cm.GetConsumersOnCircuit(circuitId);
            if (consumers == null)
            {
                return;
            }

            for (int i = 0; i < consumers.Count; i++)
            {
                IEnergyConsumer consumer = consumers[i];
                if (consumer == null || consumer is Battery)
                {
                    continue;
                }

                Component comp = consumer as Component;
                GameObject go = comp != null ? comp.gameObject : null;
                if (go == null)
                {
                    continue;
                }

                if (visitedBuildingIds != null && !visitedBuildingIds.Add(go.GetInstanceID()))
                {
                    continue;
                }

                float actual = Mathf.Max(0f, consumer.WattsUsed);
                float rated = Mathf.Max(0f, consumer.WattsNeededWhenActive);
                bool isActive = actual > 0.01f;

                GetConsumerLabels(consumer, out string prefabKey, out string buildingName, out string categoryName);
                TryGetBuildingGeometry(go, out int worldId, out Vector3 center, out Vector3 min, out Vector3 max);

                PowerBuildingInstance inst = new PowerBuildingInstance
                {
                    GameObject = go,
                    WorldId = worldId,
                    PrefabKey = prefabKey,
                    BuildingName = buildingName,
                    CategoryName = categoryName,
                    ActualWatts = actual,
                    RatedWatts = rated,
                    IsActive = isActive,
                    WorldCenter = center,
                    WorldMin = min,
                    WorldMax = max
                };

                RecordInstance(inst, result, byCat, catSubTypes, byType);
            }
        }

        private static void CollectDirectCircuitTransformers(
            CircuitManager cm,
            ushort circuitId,
            CircuitAnalysisResult result,
            Dictionary<string, PowerCategoryEntry> byCat,
            Dictionary<string, Dictionary<string, PowerBuildingTypeEntry>> catSubTypes,
            Dictionary<string, PowerBuildingTypeEntry> byType,
            HashSet<int> visitedBuildingIds)
        {
            List<Battery> inputTransformers = cm.GetTransformersOnCircuit(circuitId);
            if (inputTransformers == null)
            {
                return;
            }

            for (int i = 0; i < inputTransformers.Count; i++)
            {
                RecordTransformer(inputTransformers[i], result, byCat, catSubTypes, byType, visitedBuildingIds);
            }
        }

        private static void RecordTransformer(
            Battery transformer,
            CircuitAnalysisResult result,
            Dictionary<string, PowerCategoryEntry> byCat,
            Dictionary<string, Dictionary<string, PowerBuildingTypeEntry>> catSubTypes,
            Dictionary<string, PowerBuildingTypeEntry> byType,
            HashSet<int> visitedBuildingIds)
        {
            if (transformer == null || transformer.gameObject == null)
            {
                return;
            }

            GameObject go = transformer.gameObject;
            if (visitedBuildingIds != null && !visitedBuildingIds.Add(go.GetInstanceID()))
            {
                return;
            }

            float actual = Mathf.Max(0f, transformer.WattsUsed);
            float rated = transformer.powerTransformer != null
                ? transformer.Capacity
                : Mathf.Max(actual, 0f);
            bool isActive = actual > 0.01f;

            Building b = transformer.GetComponent<Building>();
            string prefabKey = b != null && b.Def != null ? b.Def.PrefabID : "PowerTransformer";
            string bName = b != null && b.Def != null ? StripRichText(b.Def.Name) : StripRichText(transformer.Name);
            const string categoryName = "变压器/电力";

            TryGetBuildingGeometry(go, out int worldId, out Vector3 center, out Vector3 min, out Vector3 max);

            PowerBuildingInstance inst = new PowerBuildingInstance
            {
                GameObject = go,
                WorldId = worldId,
                PrefabKey = prefabKey,
                BuildingName = bName,
                CategoryName = categoryName,
                ActualWatts = actual,
                RatedWatts = rated,
                IsActive = isActive,
                WorldCenter = center,
                WorldMin = min,
                WorldMax = max
            };

            RecordInstance(inst, result, byCat, catSubTypes, byType);
        }

        private static void RecordInstance(
            PowerBuildingInstance inst,
            CircuitAnalysisResult result,
            Dictionary<string, PowerCategoryEntry> byCat,
            Dictionary<string, Dictionary<string, PowerBuildingTypeEntry>> catSubTypes,
            Dictionary<string, PowerBuildingTypeEntry> byType)
        {
            result.TotalActualWatts += inst.ActualWatts;
            result.TotalRatedWatts += inst.RatedWatts;
            result.TotalCount++;
            if (inst.IsActive) result.ActiveCount++;

            if (!byCat.TryGetValue(inst.CategoryName, out PowerCategoryEntry catEntry))
            {
                catEntry = new PowerCategoryEntry
                {
                    Key = inst.CategoryName,
                    DisplayName = inst.CategoryName
                };
                byCat[inst.CategoryName] = catEntry;
                catSubTypes[inst.CategoryName] = new Dictionary<string, PowerBuildingTypeEntry>(StringComparer.Ordinal);
            }

            catEntry.ActualWatts += inst.ActualWatts;
            catEntry.RatedWatts += inst.RatedWatts;
            catEntry.TotalCount++;
            if (inst.IsActive) catEntry.ActiveCount++;
            catEntry.Instances.Add(inst);

            Dictionary<string, PowerBuildingTypeEntry> subMap = catSubTypes[inst.CategoryName];
            if (!subMap.TryGetValue(inst.PrefabKey, out PowerBuildingTypeEntry subEntry))
            {
                subEntry = new PowerBuildingTypeEntry
                {
                    PrefabKey = inst.PrefabKey,
                    BuildingName = inst.BuildingName,
                    CategoryName = inst.CategoryName
                };
                subMap[inst.PrefabKey] = subEntry;
            }
            subEntry.ActualWatts += inst.ActualWatts;
            subEntry.RatedWatts += inst.RatedWatts;
            subEntry.TotalCount++;
            if (inst.IsActive) subEntry.ActiveCount++;
            subEntry.Instances.Add(inst);

            if (!byType.TryGetValue(inst.PrefabKey, out PowerBuildingTypeEntry flatEntry))
            {
                flatEntry = new PowerBuildingTypeEntry
                {
                    PrefabKey = inst.PrefabKey,
                    BuildingName = inst.BuildingName,
                    CategoryName = inst.CategoryName
                };
                byType[inst.PrefabKey] = flatEntry;
            }
            flatEntry.ActualWatts += inst.ActualWatts;
            flatEntry.RatedWatts += inst.RatedWatts;
            flatEntry.TotalCount++;
            if (inst.IsActive) flatEntry.ActiveCount++;
            flatEntry.Instances.Add(inst);
        }

        private static void FinalizeCategoryList(
            Dictionary<string, PowerCategoryEntry> byCat,
            Dictionary<string, Dictionary<string, PowerBuildingTypeEntry>> catSubTypes,
            List<PowerCategoryEntry> output)
        {
            output.AddRange(byCat.Values);
            output.Sort((a, b) =>
            {
                int cmp = b.ActualWatts.CompareTo(a.ActualWatts);
                if (cmp != 0) return cmp;
                cmp = b.RatedWatts.CompareTo(a.RatedWatts);
                if (cmp != 0) return cmp;
                return string.Compare(a.DisplayName, b.DisplayName, StringComparison.Ordinal);
            });

            for (int i = 0; i < output.Count; i++)
            {
                PowerCategoryEntry cat = output[i];
                cat.BarColor = Palette[i % Palette.Length];

                if (catSubTypes.TryGetValue(cat.Key, out Dictionary<string, PowerBuildingTypeEntry> subMap))
                {
                    cat.BuildingTypes.AddRange(subMap.Values);
                    cat.BuildingTypes.Sort(CompareBuildingTypes);
                    for (int j = 0; j < cat.BuildingTypes.Count; j++)
                    {
                        float lighten = (j % 2 == 0) ? 0.14f : 0.0f;
                        cat.BuildingTypes[j].BarColor = Color.Lerp(cat.BarColor, Color.white, lighten);
                    }
                }
            }
        }

        private static void FinalizeTypeList(
            Dictionary<string, PowerBuildingTypeEntry> byType,
            List<PowerBuildingTypeEntry> output)
        {
            output.AddRange(byType.Values);
            output.Sort(CompareBuildingTypes);
            for (int i = 0; i < output.Count; i++)
            {
                output[i].BarColor = Palette[i % Palette.Length];
            }
        }

        private static int CompareBuildingTypes(PowerBuildingTypeEntry a, PowerBuildingTypeEntry b)
        {
            int cmp = b.ActualWatts.CompareTo(a.ActualWatts);
            if (cmp != 0) return cmp;
            cmp = b.RatedWatts.CompareTo(a.RatedWatts);
            if (cmp != 0) return cmp;
            return string.Compare(a.BuildingName, b.BuildingName, StringComparison.Ordinal);
        }

        public static void TryGetBuildingGeometry(
            GameObject go,
            out int worldId,
            out Vector3 center,
            out Vector3 min,
            out Vector3 max)
        {
            worldId = -1;
            center = Vector3.zero;
            min = Vector3.zero;
            max = Vector3.zero;

            if (go == null)
            {
                return;
            }

            worldId = go.GetMyWorldId();
            if (go.TryGetComponent<Building>(out Building b) && b.Def != null)
            {
                Extents ext = b.GetExtents();
                min = new Vector3(ext.x, ext.y, 0f);
                max = new Vector3(ext.x + ext.width, ext.y + ext.height, 0f);
                center = (min + max) * 0.5f;
                return;
            }

            int cell = Grid.PosToCell(go);
            if (Grid.IsValidCell(cell))
            {
                Grid.CellToXY(cell, out int cx, out int cy);
                min = new Vector3(cx, cy, 0f);
                max = new Vector3(cx + 1f, cy + 1f, 0f);
                center = new Vector3(cx + 0.5f, cy + 0.5f, 0f);
            }
            else
            {
                Vector3 pos = go.transform.GetPosition();
                min = pos - new Vector3(0.5f, 0.5f, 0f);
                max = pos + new Vector3(0.5f, 0.5f, 0f);
                center = pos;
            }
        }

        private static void GetConsumerLabels(
            IEnergyConsumer consumer,
            out string prefabKey,
            out string buildingName,
            out string categoryName)
        {
            Component comp = consumer as Component;
            Building building = comp != null ? comp.GetComponent<Building>() : null;
            if (building != null && building.Def != null)
            {
                prefabKey = building.Def.PrefabID;
                buildingName = StripRichText(building.Def.Name);
                if (!prefabToPlanCategory.TryGetValue(prefabKey, out categoryName))
                {
                    categoryName = "其他设备";
                }
                return;
            }

            prefabKey = consumer.Name ?? "Unknown";
            buildingName = StripRichText(prefabKey);
            categoryName = "其他设备";
        }

        internal static string GetBuildingPlanCategory(string prefabId)
        {
            if (string.IsNullOrEmpty(prefabId))
            {
                return "其他建筑";
            }

            EnsureCategoryLookup();
            return prefabToPlanCategory.TryGetValue(prefabId, out string categoryName)
                ? categoryName
                : "其他建筑";
        }

        internal static string StripFormatting(string input)
        {
            return StripRichText(input);
        }

        private static void EnsureCategoryLookup()
        {
            if (prefabToPlanCategory != null)
            {
                return;
            }

            prefabToPlanCategory = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (PlanScreen.PlanInfo plan in TUNING.BUILDINGS.PLANORDER)
            {
                string catName = ResolveCategoryDisplayName(plan.category);
                if (plan.buildingAndSubcategoryData == null)
                {
                    continue;
                }

                for (int i = 0; i < plan.buildingAndSubcategoryData.Count; i++)
                {
                    string prefabId = plan.buildingAndSubcategoryData[i].Key;
                    if (!string.IsNullOrEmpty(prefabId) && !prefabToPlanCategory.ContainsKey(prefabId))
                    {
                        prefabToPlanCategory[prefabId] = catName;
                    }
                }
            }

            if (!prefabToPlanCategory.ContainsKey("Headquarters"))
            {
                prefabToPlanCategory["Headquarters"] = "基地核心";
            }
        }

        private static string ResolveCategoryDisplayName(HashedString category)
        {
            string raw = category.ToString();
            string resolved = HashCache.Get().Get(category);
            if (!string.IsNullOrEmpty(resolved))
            {
                raw = resolved;
            }

            string key = "STRINGS.UI.BUILDCATEGORIES." + raw.ToUpperInvariant() + ".NAME";
            if (Strings.TryGet(key, out StringEntry entry) && entry != null && !string.IsNullOrEmpty(entry.String))
            {
                return StripRichText(entry.String);
            }

            return raw switch
            {
                "Base" => "基础",
                "Oxygen" => "氧气",
                "Power" => "电力",
                "Food" => "食物",
                "Plumbing" => "管道",
                "HVAC" => "气体",
                "Refining" => "精炼",
                "Medical" => "医疗",
                "Furniture" => "家具",
                "Equipment" => "站点",
                "Utilities" => "实用",
                "Automation" => "自动化",
                "Conveyance" => "运输",
                "Rocketry" => "火箭",
                "HEP" => "辐射",
                _ => raw
            };
        }

        private static string StripRichText(string input)
        {
            if (string.IsNullOrEmpty(input))
            {
                return string.Empty;
            }
            return STRINGS.UI.StripLinkFormatting(input);
        }
    }
}
