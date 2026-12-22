using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace OniUtils
{
    public readonly struct PriorityKey : IEquatable<PriorityKey>, IComparable<PriorityKey>
    {
        public readonly PriorityScreen.PriorityClass PriorityClass;
        public readonly int PriorityValue;

        public PriorityKey(PriorityScreen.PriorityClass priorityClass, int priorityValue)
        {
            PriorityClass = priorityClass;
            PriorityValue = priorityValue;
        }

        public static PriorityKey From(PrioritySetting setting)
        {
            return new PriorityKey(setting.priority_class, setting.priority_value);
        }

        public bool IsTopPriority => PriorityClass == PriorityScreen.PriorityClass.topPriority;

        public bool Equals(PriorityKey other)
        {
            return PriorityClass == other.PriorityClass && PriorityValue == other.PriorityValue;
        }

        public override bool Equals(object obj)
        {
            return obj is PriorityKey other && Equals(other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                return ((int)PriorityClass * 397) ^ PriorityValue;
            }
        }

        public int CompareTo(PriorityKey other)
        {
            // Descending urgency: topPriority -> high -> basic (9..1) -> others
            int classCmp = other.PriorityClass.CompareTo(PriorityClass);
            if (classCmp != 0)
            {
                return classCmp;
            }
            return other.PriorityValue.CompareTo(PriorityValue);
        }

        public static bool operator ==(PriorityKey a, PriorityKey b) => a.Equals(b);
        public static bool operator !=(PriorityKey a, PriorityKey b) => !a.Equals(b);

        public string GetShortLabel()
        {
            if (PriorityClass == PriorityScreen.PriorityClass.topPriority)
            {
                return "!!";
            }
            if (PriorityClass == PriorityScreen.PriorityClass.high)
            {
                return "H" + PriorityValue;
            }
            return PriorityValue.ToString();
        }

        public string GetDisplayName()
        {
            if (PriorityClass == PriorityScreen.PriorityClass.topPriority)
            {
                return "紧急 !!";
            }
            if (PriorityClass == PriorityScreen.PriorityClass.high)
            {
                return "高级 " + PriorityValue;
            }
            return "优先级 " + PriorityValue;
        }

        public Color GetAccentColor()
        {
            if (PriorityClass == PriorityScreen.PriorityClass.topPriority)
            {
                return new Color(1.00f, 0.82f, 0.28f, 1f); // Gold #FFD147
            }

            if (PriorityClass == PriorityScreen.PriorityClass.high)
            {
                return new Color(1.00f, 0.36f, 0.44f, 1f);
            }

            return PriorityValue switch
            {
                9 => new Color(0.95f, 0.31f, 0.38f, 1f), // Warm crimson-red
                8 => new Color(0.96f, 0.46f, 0.24f, 1f), // Orange-red
                7 => new Color(0.97f, 0.66f, 0.20f, 1f), // Amber
                6 => new Color(0.70f, 0.84f, 0.30f, 1f), // Warm yellow-green
                5 => new Color(0.24f, 0.78f, 0.76f, 1f), // Cyan-teal
                4 => new Color(0.32f, 0.70f, 0.96f, 1f), // Sky blue
                3 => new Color(0.42f, 0.56f, 0.86f, 1f), // Slate blue
                2 => new Color(0.50f, 0.48f, 0.74f, 1f), // Muted indigo
                1 => new Color(0.56f, 0.60f, 0.67f, 1f), // Cool grey
                _ => new Color(0.60f, 0.65f, 0.72f, 1f)
            };
        }
    }

    public sealed class PriorityTaskEntry
    {
        public Prioritizable Prioritizable;
        public int InstanceId;
        public PriorityKey Priority;
        public string CategoryKey;
        public string CategoryName;
        public string DisplayName;
        public Vector3 WorldCenter;
        public Vector3 WorldMin;
        public Vector3 WorldMax;
    }

    public sealed class PriorityCategoryStat
    {
        public string CategoryKey;
        public string CategoryName;
        public int Count;
        public float PercentInPriority;
        public Color BarColor;
        public readonly List<PriorityTaskEntry> Items = new List<PriorityTaskEntry>();
    }

    public sealed class PriorityBucketStat
    {
        public PriorityKey Priority;
        public int Count;
        public float PercentOfWorld;
        public Color AccentColor;
        public readonly List<PriorityCategoryStat> Categories = new List<PriorityCategoryStat>();
        public readonly List<PriorityTaskEntry> Items = new List<PriorityTaskEntry>();
    }

    public sealed class PriorityWorldStats
    {
        public int WorldId;
        public string WorldName = "当前世界";
        public int TotalCount;
        public readonly List<PriorityBucketStat> Buckets = new List<PriorityBucketStat>();
    }

    /// <summary>
    /// Collects and classifies all prioritizable tasks strictly within the currently active asteroid/world.
    /// </summary>
    public static class PriorityStatsAnalyzer
    {
        private static AccessTools.FieldRef<Disinfectable, bool> disinfectFieldRef;
        private static bool disinfectFieldRefInitialized;

        private static readonly Color[] CategoryPalette =
        {
            new Color(0.32f, 0.76f, 0.98f, 1f),
            new Color(0.98f, 0.62f, 0.25f, 1f),
            new Color(0.38f, 0.86f, 0.56f, 1f),
            new Color(0.96f, 0.38f, 0.48f, 1f),
            new Color(0.74f, 0.52f, 0.98f, 1f),
            new Color(0.96f, 0.84f, 0.28f, 1f),
            new Color(0.24f, 0.86f, 0.80f, 1f),
            new Color(0.95f, 0.48f, 0.78f, 1f),
            new Color(0.64f, 0.80f, 0.36f, 1f),
            new Color(0.58f, 0.66f, 0.80f, 1f)
        };

        public static PriorityWorldStats CollectActiveWorldStats()
        {
            PriorityWorldStats result = new PriorityWorldStats
            {
                WorldId = -1,
                WorldName = "当前世界"
            };

            if (ClusterManager.Instance == null || Components.Prioritizables == null)
            {
                return result;
            }

            int activeWorldId = ClusterManager.Instance.activeWorldId;
            result.WorldId = activeWorldId;

            WorldContainer activeWorld = ClusterManager.Instance.GetWorld(activeWorldId);
            if (activeWorld != null)
            {
                ClusterGridEntity cge = activeWorld.GetComponent<ClusterGridEntity>();
                if (cge != null && !string.IsNullOrEmpty(cge.Name))
                {
                    result.WorldName = CircuitPowerAnalyzer.StripFormatting(cge.Name);
                }
            }

            Dictionary<PriorityKey, PriorityBucketStat> bucketMap = new Dictionary<PriorityKey, PriorityBucketStat>();
            Dictionary<PriorityKey, Dictionary<string, PriorityCategoryStat>> categoryMaps =
                new Dictionary<PriorityKey, Dictionary<string, PriorityCategoryStat>>();

            List<Prioritizable> items = Components.Prioritizables.Items;
            for (int i = 0; i < items.Count; i++)
            {
                Prioritizable p = items[i];
                if (p == null || !p.showIcon || !p.IsPrioritizable())
                {
                    continue;
                }

                // Strictly match activeWorldId (never parent world ID) so rockets/other asteroids don't leak in.
                if (p.GetMyWorldId() != activeWorldId)
                {
                    continue;
                }

                if (p.GetComponent<MinionIdentity>() != null)
                {
                    continue;
                }

                int cell = Grid.PosToCell(p);
                if (!Grid.IsValidCell(cell) || !Grid.IsVisible(cell))
                {
                    continue;
                }

                KPrefabID pid = p.GetComponent<KPrefabID>();
                int instanceId = pid != null ? pid.InstanceID : KPrefabID.InvalidInstanceID;

                PriorityKey pKey = PriorityKey.From(p.GetMasterPriority());
                ClassifyTask(p, out string catKey, out string catName);
                GetTaskWorldGeometry(p, cell, out Vector3 center, out Vector3 min, out Vector3 max);

                KSelectable selectable = p.GetComponent<KSelectable>();
                string displayName = selectable != null
                    ? CircuitPowerAnalyzer.StripFormatting(selectable.GetName())
                    : p.name;

                PriorityTaskEntry entry = new PriorityTaskEntry
                {
                    Prioritizable = p,
                    InstanceId = instanceId,
                    Priority = pKey,
                    CategoryKey = catKey,
                    CategoryName = catName,
                    DisplayName = displayName,
                    WorldCenter = center,
                    WorldMin = min,
                    WorldMax = max
                };

                if (!bucketMap.TryGetValue(pKey, out PriorityBucketStat bucket))
                {
                    bucket = new PriorityBucketStat
                    {
                        Priority = pKey,
                        AccentColor = pKey.GetAccentColor()
                    };
                    bucketMap[pKey] = bucket;
                    categoryMaps[pKey] = new Dictionary<string, PriorityCategoryStat>(StringComparer.Ordinal);
                }

                bucket.Count++;
                bucket.Items.Add(entry);
                result.TotalCount++;

                Dictionary<string, PriorityCategoryStat> catMap = categoryMaps[pKey];
                if (!catMap.TryGetValue(catKey, out PriorityCategoryStat catStat))
                {
                    catStat = new PriorityCategoryStat
                    {
                        CategoryKey = catKey,
                        CategoryName = catName
                    };
                    catMap[catKey] = catStat;
                }

                catStat.Count++;
                catStat.Items.Add(entry);
            }

            result.Buckets.AddRange(bucketMap.Values);
            result.Buckets.Sort((a, b) => a.Priority.CompareTo(b.Priority));

            for (int i = 0; i < result.Buckets.Count; i++)
            {
                PriorityBucketStat bucket = result.Buckets[i];
                bucket.PercentOfWorld = result.TotalCount > 0
                    ? (bucket.Count * 100f) / result.TotalCount
                    : 0f;

                Dictionary<string, PriorityCategoryStat> catMap = categoryMaps[bucket.Priority];
                bucket.Categories.AddRange(catMap.Values);
                bucket.Categories.Sort((a, b) =>
                {
                    int cmp = b.Count.CompareTo(a.Count);
                    if (cmp != 0) return cmp;
                    return string.Compare(a.CategoryName, b.CategoryName, StringComparison.Ordinal);
                });

                for (int j = 0; j < bucket.Categories.Count; j++)
                {
                    PriorityCategoryStat c = bucket.Categories[j];
                    c.PercentInPriority = bucket.Count > 0 ? (c.Count * 100f) / bucket.Count : 0f;
                    c.BarColor = CategoryPalette[j % CategoryPalette.Length];
                }
            }

            return result;
        }

        public static void ClassifyTask(Prioritizable p, out string categoryKey, out string categoryName)
        {
            if (p.GetComponent<Diggable>() != null)
            {
                categoryKey = "DIG";
                categoryName = "挖掘";
                return;
            }

            if (p.GetComponent<Constructable>() != null)
            {
                categoryKey = "BUILD";
                categoryName = "建造";
                return;
            }

            if ((p.TryGetComponent<Deconstructable>(out Deconstructable dec) && dec.IsMarkedForDeconstruction())
                || (p.TryGetComponent<Demolishable>(out Demolishable dem) && dem.chore != null))
            {
                categoryKey = "DECONSTRUCT";
                categoryName = "拆除";
                return;
            }

            if (p.GetComponent<Moppable>() != null)
            {
                categoryKey = "MOP";
                categoryName = "擦拭";
                return;
            }

            if (p.GetComponent<Clearable>() != null)
            {
                categoryKey = "SWEEP";
                categoryName = "清扫";
                return;
            }

            if (p.TryGetComponent<Uprootable>(out Uprootable uproot) && uproot.IsMarkedForUproot)
            {
                categoryKey = "UPROOT";
                categoryName = "拔除";
                return;
            }

            if (p.TryGetComponent<HarvestDesignatable>(out HarvestDesignatable harv) && harv.MarkedForHarvest)
            {
                categoryKey = "HARVEST";
                categoryName = "收获";
                return;
            }

            if (p.TryGetComponent<Disinfectable>(out Disinfectable dis) && IsMarkedForDisinfect(dis))
            {
                categoryKey = "DISINFECT";
                categoryName = "消毒";
                return;
            }

            if (p.GetComponent<StorageLocker>() != null)
            {
                categoryKey = "STORAGE";
                categoryName = "存储";
                return;
            }

            if (p.TryGetComponent<BuildingComplete>(out BuildingComplete bc) && bc.Def != null)
            {
                string planCat = CircuitPowerAnalyzer.GetBuildingPlanCategory(bc.Def.PrefabID);
                categoryKey = "BLDG_" + planCat;
                categoryName = planCat;
                return;
            }

            categoryKey = "OTHER";
            categoryName = "其他任务";
        }

        public static void GetTaskWorldGeometry(
            Prioritizable p,
            int cell,
            out Vector3 center,
            out Vector3 min,
            out Vector3 max)
        {
            if (p.TryGetComponent<Building>(out Building b))
            {
                Extents ext = b.GetExtents();
                min = new Vector3(ext.x, ext.y, 0f);
                max = new Vector3(ext.x + ext.width, ext.y + ext.height, 0f);
                center = (min + max) * 0.5f;
                return;
            }

            if (p.GetComponent<Pickupable>() != null)
            {
                Vector3 pos = p.transform.GetPosition();
                center = new Vector3(pos.x, pos.y + 0.35f, 0f);
                min = new Vector3(center.x - 0.4f, center.y - 0.4f, 0f);
                max = new Vector3(center.x + 0.4f, center.y + 0.4f, 0f);
                return;
            }

            if (Grid.IsValidCell(cell))
            {
                Grid.CellToXY(cell, out int cx, out int cy);
                min = new Vector3(cx, cy, 0f);
                max = new Vector3(cx + 1f, cy + 1f, 0f);
                center = new Vector3(cx + 0.5f, cy + 0.5f, 0f);
                return;
            }

            Vector3 fallback = p.transform.GetPosition();
            min = new Vector3(fallback.x - 0.5f, fallback.y, 0f);
            max = new Vector3(fallback.x + 0.5f, fallback.y + 1f, 0f);
            center = (min + max) * 0.5f;
        }

        private static bool IsMarkedForDisinfect(Disinfectable dis)
        {
            if (!disinfectFieldRefInitialized)
            {
                disinfectFieldRefInitialized = true;
                try
                {
                    disinfectFieldRef = AccessTools.FieldRefAccess<Disinfectable, bool>("isMarkedForDisinfect");
                }
                catch
                {
                    disinfectFieldRef = null;
                }
            }

            return disinfectFieldRef != null && disinfectFieldRef(dis);
        }
    }
}
