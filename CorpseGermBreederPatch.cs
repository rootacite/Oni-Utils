using System;
using System.Collections.Generic;
using HarmonyLib;
using KSerialization;
using UnityEngine;

namespace OniUtils
{
    /// <summary>
    /// Shared biological germ classification and display helpers for CorpseGermBreeder and GermFilter.
    /// Excludes RadiationPoisoning ("RadiationSickness") so radiation never breeds on corpses or turns into slime.
    /// </summary>
    internal static class BiologicalGermUtil
    {
        public static bool IsBiologicalGerm(byte diseaseIdx)
        {
            if (diseaseIdx == byte.MaxValue || Db.Get() == null || Db.Get().Diseases == null)
            {
                return false;
            }

            if (diseaseIdx >= Db.Get().Diseases.Count)
            {
                return false;
            }

            Klei.AI.Disease disease = Db.Get().Diseases[diseaseIdx];
            if (disease == null)
            {
                return false;
            }

            return disease.Id != Klei.AI.RadiationPoisoning.ID;
        }

        public static string GetGermDisplayName(byte diseaseIdx)
        {
            if (!IsBiologicalGerm(diseaseIdx))
            {
                return "无";
            }

            return Db.Get().Diseases[diseaseIdx].Name;
        }

        public static string FormatGermCount(double count)
        {
            if (count <= 0d)
            {
                return "0";
            }

            if (count >= 100_000_000d)
            {
                return $"{count / 100_000_000d:F2}亿";
            }

            if (count >= 10_000d)
            {
                double wan = count / 10_000d;
                return wan >= 100d ? $"{wan:F0}万" : $"{wan:F1}万";
            }

            return $"{Math.Round(count):N0}";
        }
    }

    /// <summary>
    /// Organic Duplicant corpses breed biological germs (FoodPoisoning, SlimeLung, ZombieSpores, etc.)
    /// using saturation overflow balancing ("1 corpse feeds 2 duplicants" = ~24.9 kg slime/cycle at 5M germs/kg slime),
    /// and fossilize into 30 kg Fossil after releasing a finite lifetime budget (~35 cycles for 2 duplicants):
    ///   - 0.5 cycle (300 s) decay grace period before breeding starts.
    ///   - Paused below 0°C (cold storage) or above 100°C (sterilization), and in vacuum/solid/chlorine.
    ///   - Sterile corpses can be inoculated by the cell's germy liquid/gas or a germy item on the same tile.
    ///   - Doubling time: 20 s in Polluted Water, 60 s in other liquids, 180 s in gas/thin film.
    ///   - Corpse caps at 6,000,000 germs; excess overflows into the surrounding cell (~124.7M/cycle continuous,
    ///     capped at 500,000,000 per cell to prevent int32 overflow).
    ///   - Lifetime release cap: 4,500,000,000 germs (= 900 kg SlimeMold, ~35 cycles at max rate), then turns into 30 kg Fossil.
    /// </summary>
    [SerializationConfig(KSerialization.MemberSerialization.OptIn)]
    public class CorpseGermBreeder : KMonoBehaviour, ISim4000ms, ISaveLoadable
    {
        public const float DecayGraceSeconds = 300f;
        public const float MinBreedTempK = 273.15f;
        public const float MaxBreedTempK = 373.15f;
        public const float DoublingTimePollutedWater = 20f;
        public const float DoublingTimeOtherLiquid = 60f;
        public const float DoublingTimeGas = 180f;
        public const int MaxCorpseGerms = 6_000_000;
        public const int MaxCellGerms = 500_000_000;
        public const long MaxLifetimeEmittedGerms = 4_500_000_000L;
        public const float CorpseFossilMassKg = 30f;
        public const float MinLiquidSubmergeMassKg = 1f;
        private const int MinSeedTransfer = 10_000;
        private const int MaxSeedTransfer = 50_000;
        private const int MaxCrossExposure = 100_000;
        private const float FallbackTempK = 293.15f;
        private static readonly Vector2 FossilVelocityRange = new Vector2(0.5f, 3f);

        private static readonly System.Action<object, object> OnStoreDelegate = (object component, object data) =>
        {
            ((CorpseGermBreeder)component).OnStore();
        };

        private static StatusItem graceStatusItem;
        private static StatusItem coldPreservedStatusItem;
        private static StatusItem heatSterilizedStatusItem;
        private static StatusItem pausedEnvStatusItem;
        private static StatusItem sterileStatusItem;
        private static StatusItem breedingStatusItem;

        [MyCmpGet]
        private KPrefabID prefabID = null;

        [MyCmpGet]
        private MinionIdentity minionIdentity = null;

        [MyCmpGet]
        private PrimaryElement primaryElement = null;

        [MyCmpGet]
        private KSelectable selectable = null;

        [KSerialization.Serialize]
        private float deadElapsedSeconds;

        [KSerialization.Serialize]
        private long totalEmittedGerms;

        private bool fossilized;

        private Guid activeStatusGuid = Guid.Empty;
        private StatusItem activeStatusItem = null;

        // Live telemetry for status item formatting
        private byte activeGermIdx = byte.MaxValue;
        private int activeGermCount;
        private float activeDoublingTime = DoublingTimeGas;
        private string activeEnvLabel = "空气暴露";
        private bool activeCellCapReached;

        protected override void OnSpawn()
        {
            base.OnSpawn();
            if (IsBionic())
            {
                ClearStatus();
                return;
            }
            EnsureStatusItems();
            Subscribe((int)GameHashes.OnStore, OnStoreDelegate, this);
        }

        protected override void OnCleanUp()
        {
            ClearStatus();
            base.OnCleanUp();
        }

        private void OnStore()
        {
            if (prefabID != null && prefabID.HasTag(GameTags.Stored))
            {
                ClearStatus();
            }
        }

        private bool IsBionic()
        {
            if (minionIdentity != null && minionIdentity.model == GameTags.Minions.Models.Bionic)
            {
                return true;
            }

            if (prefabID != null)
            {
                return prefabID.HasTag(GameTags.Minions.Models.Bionic)
                    || prefabID.PrefabID() == BionicMinionConfig.ID;
            }

            return false;
        }

        private bool IsEligibleCorpse()
        {
            if (this == null || gameObject == null || prefabID == null || primaryElement == null)
            {
                return false;
            }

            if (IsBionic())
            {
                return false;
            }

            if (minionIdentity != null && minionIdentity.model != GameTags.Minions.Models.Standard)
            {
                return false;
            }

            if (!prefabID.HasTag(GameTags.Corpse) && !prefabID.HasTag(GameTags.Dead))
            {
                return false;
            }

            if (prefabID.HasTag(GameTags.Stored))
            {
                return false;
            }

            return true;
        }

        public void Sim4000ms(float dt)
        {
            if (fossilized || !IsEligibleCorpse())
            {
                ClearStatus();
                return;
            }

            if (totalEmittedGerms >= MaxLifetimeEmittedGerms)
            {
                TransformIntoFossil(Grid.PosToCell(transform.GetPosition()));
                return;
            }

            deadElapsedSeconds += dt;

            if (deadElapsedSeconds < DecayGraceSeconds)
            {
                SetStatus(graceStatusItem);
                return;
            }

            float tempK = primaryElement.Temperature;
            if (tempK <= 0f)
            {
                tempK = primaryElement.InternalTemperature > 0f ? primaryElement.InternalTemperature : FallbackTempK;
            }

            if (tempK < MinBreedTempK)
            {
                SetStatus(coldPreservedStatusItem);
                return;
            }

            if (tempK > MaxBreedTempK)
            {
                SetStatus(heatSterilizedStatusItem);
                return;
            }

            int cell = Grid.PosToCell(transform.GetPosition());
            if (!Grid.IsValidCell(cell) || Grid.Solid[cell])
            {
                SetStatus(pausedEnvStatusItem);
                return;
            }

            Element element = Grid.Element[cell];
            float cellMass = Grid.Mass[cell];
            if (element == null
                || element.IsVacuum
                || cellMass <= 0.001f
                || element.id == SimHashes.ChlorineGas
                || element.id == SimHashes.Chlorine)
            {
                SetStatus(pausedEnvStatusItem);
                return;
            }

            if (element.id == SimHashes.DirtyWater && cellMass >= MinLiquidSubmergeMassKg)
            {
                activeDoublingTime = DoublingTimePollutedWater;
                activeEnvLabel = "污染水加速";
            }
            else if (element.IsLiquid && cellMass >= MinLiquidSubmergeMassKg)
            {
                activeDoublingTime = DoublingTimeOtherLiquid;
                activeEnvLabel = "液体浸泡";
            }
            else
            {
                activeDoublingTime = DoublingTimeGas;
                activeEnvLabel = "空气暴露";
            }

            byte corpseIdx = primaryElement.DiseaseIdx;
            int corpseCount = BiologicalGermUtil.IsBiologicalGerm(corpseIdx) ? primaryElement.DiseaseCount : 0;

            byte cellIdx = Grid.DiseaseIdx[cell];
            int cellCount = BiologicalGermUtil.IsBiologicalGerm(cellIdx) ? Grid.DiseaseCount[cell] : 0;

            if (corpseCount <= 0)
            {
                if (!TryInoculateFromCellOrItems(cell, cellIdx, cellCount))
                {
                    SetStatus(sterileStatusItem);
                    return;
                }

                corpseIdx = primaryElement.DiseaseIdx;
                corpseCount = BiologicalGermUtil.IsBiologicalGerm(corpseIdx) ? primaryElement.DiseaseCount : 0;
                if (corpseCount <= 0)
                {
                    SetStatus(sterileStatusItem);
                    return;
                }
            }
            else if (cellCount > 0 && cellIdx != corpseIdx)
            {
                int cross = Math.Min(cellCount, Math.Min(MaxCrossExposure, Math.Max(100, cellCount / 200)));
                if (cross > 0)
                {
                    primaryElement.AddDisease(cellIdx, cross, "CorpseStrainCompetition");
                    corpseIdx = primaryElement.DiseaseIdx;
                    corpseCount = BiologicalGermUtil.IsBiologicalGerm(corpseIdx) ? primaryElement.DiseaseCount : 0;
                    if (corpseCount <= 0)
                    {
                        SetStatus(sterileStatusItem);
                        return;
                    }
                }
            }

            double growth = Math.Pow(2.0, dt / activeDoublingTime) - 1.0;
            long delta = Math.Max(1L, (long)Math.Round(corpseCount * growth));
            long roomOnCorpse = Math.Max(0L, (long)MaxCorpseGerms - corpseCount);
            long toCorpse = Math.Min(delta, roomOnCorpse);
            long overflow = delta - toCorpse;

            if (toCorpse > 0)
            {
                primaryElement.AddDisease(corpseIdx, (int)toCorpse, "CorpseGermBreed");
            }

            activeCellCapReached = false;
            long remainingBudget = Math.Max(0L, MaxLifetimeEmittedGerms - totalEmittedGerms);
            if (overflow > 0 && remainingBudget > 0)
            {
                int currentCellGerms = Grid.DiseaseCount[cell];
                if (currentCellGerms < MaxCellGerms)
                {
                    long maxEmit = Math.Min(remainingBudget, (long)MaxCellGerms - currentCellGerms);
                    int emit = (int)Math.Min(overflow, maxEmit);
                    if (emit > 0)
                    {
                        SimMessages.ModifyDiseaseOnCell(cell, corpseIdx, emit);
                        totalEmittedGerms += emit;
                    }
                }
                else
                {
                    activeCellCapReached = true;
                }
            }

            if (totalEmittedGerms >= MaxLifetimeEmittedGerms)
            {
                TransformIntoFossil(cell);
                return;
            }

            activeGermIdx = corpseIdx;
            activeGermCount = Math.Min(MaxCorpseGerms, corpseCount + (int)toCorpse);
            SetStatus(breedingStatusItem);
        }

        private void TransformIntoFossil(int cell)
        {
            if (fossilized || this == null || gameObject == null)
            {
                return;
            }

            fossilized = true;
            ClearStatus();

            if (TryGetComponent<CorpseDeconstructable>(out CorpseDeconstructable deconstructable) && deconstructable != null)
            {
                deconstructable.CancelDeconstruction();
            }

            if (DetailsScreen.Instance != null && DetailsScreen.Instance.CompareTargetWith(gameObject))
            {
                DetailsScreen.Instance.Show(show: false);
            }

            float temperature = FallbackTempK;
            if (primaryElement != null)
            {
                temperature = primaryElement.Temperature > 0f
                    ? primaryElement.Temperature
                    : (primaryElement.InternalTemperature > 0f ? primaryElement.InternalTemperature : FallbackTempK);
            }

            Vector3 spawnPos = transform.GetPosition();
            Vector3 worldPos = Grid.IsValidCell(cell)
                ? Grid.CellToPosCBC(cell, Grid.SceneLayer.Ore)
                : spawnPos;

            Element fossil = ElementLoader.FindElementByHash(SimHashes.Fossil);
            if (fossil != null && fossil.substance != null)
            {
                GameObject spawned = fossil.substance.SpawnResource(worldPos, CorpseFossilMassKg, temperature, byte.MaxValue, 0);
                if (spawned != null)
                {
                    int itemCell = Grid.PosToCell(spawned.transform.GetPosition());
                    int aboveCell = Grid.CellAbove(itemCell);
                    Vector2 velocity = (!Grid.IsValidCell(itemCell) || !Grid.Solid[itemCell])
                        && (!Grid.IsValidCell(aboveCell) || !Grid.Solid[aboveCell])
                        ? new Vector2(UnityEngine.Random.Range(-1f, 1f) * FossilVelocityRange.x, FossilVelocityRange.y)
                        : Vector2.zero;

                    if (GameComps.Fallers.Has(spawned))
                    {
                        GameComps.Fallers.Remove(spawned);
                    }
                    GameComps.Fallers.Add(spawned, velocity);

                    if (PopFXManager.Instance != null)
                    {
                        PopFXManager.Instance.SpawnFX(
                            Def.GetUISprite(spawned).first,
                            PopFXManager.Instance.sprite_Plus,
                            spawned.GetProperName() + " " + GameUtil.GetFormattedMass(CorpseFossilMassKg),
                            spawned.transform,
                            Vector3.zero);
                    }
                }
            }
            else
            {
                Debug.LogWarning("[Oni-Utils] Fossil element not found when fossilizing corpse.");
            }

            gameObject.DeleteObject();
        }

        private bool TryInoculateFromCellOrItems(int cell, byte cellIdx, int cellCount)
        {
            if (cellCount > 0 && BiologicalGermUtil.IsBiologicalGerm(cellIdx))
            {
                int seed = Math.Min(cellCount, Math.Max(Math.Min(cellCount, MinSeedTransfer), Math.Min(MaxSeedTransfer, cellCount / 20)));
                if (seed > 0)
                {
                    primaryElement.AddDisease(cellIdx, seed, "CorpseInoculate");
                    SimMessages.ModifyDiseaseOnCell(cell, byte.MaxValue, -seed);
                    return true;
                }
            }

            if (GameScenePartitioner.Instance == null)
            {
                return false;
            }

            Grid.CellToXY(cell, out int x, out int y);
            ListPool<ScenePartitionerEntry, CorpseGermBreeder>.PooledList entries =
                ListPool<ScenePartitionerEntry, CorpseGermBreeder>.Allocate();
            try
            {
                GameScenePartitioner.Instance.GatherEntries(
                    x,
                    y,
                    1,
                    1,
                    GameScenePartitioner.Instance.pickupablesLayer,
                    entries);

                for (int i = 0; i < entries.Count; i++)
                {
                    Pickupable other = entries[i].obj as Pickupable;
                    if (other == null || other.gameObject == gameObject)
                    {
                        continue;
                    }

                    PrimaryElement otherPe = other.PrimaryElement;
                    if (otherPe == null || otherPe.DiseaseCount <= 0)
                    {
                        continue;
                    }

                    byte otherIdx = otherPe.DiseaseIdx;
                    if (!BiologicalGermUtil.IsBiologicalGerm(otherIdx))
                    {
                        continue;
                    }

                    int seed = Math.Min(otherPe.DiseaseCount, MaxSeedTransfer);
                    if (seed > 0)
                    {
                        primaryElement.AddDisease(otherIdx, seed, "CorpseInoculateItem");
                        otherPe.ModifyDiseaseCount(-seed, "CorpseInoculateItem");
                        return true;
                    }
                }
            }
            finally
            {
                entries.Recycle();
            }

            return false;
        }

        private void SetStatus(StatusItem item)
        {
            if (selectable == null || item == null)
            {
                return;
            }

            if (activeStatusItem == item && activeStatusGuid != Guid.Empty)
            {
                return;
            }

            ClearStatus();
            activeStatusItem = item;
            activeStatusGuid = selectable.AddStatusItem(item, this);
        }

        private void ClearStatus()
        {
            if (selectable != null && activeStatusGuid != Guid.Empty)
            {
                selectable.RemoveStatusItem(activeStatusGuid, immediate: false);
            }

            activeStatusGuid = Guid.Empty;
            activeStatusItem = null;
        }

        private static void EnsureStatusItems()
        {
            if (graceStatusItem != null)
            {
                return;
            }

            graceStatusItem = new StatusItem(
                "OniUtils_CorpseGrace",
                "尸体腐败中",
                "生命体征停止后，将在 {0} 后开始滋生病菌。",
                "dash",
                StatusItem.IconType.Info,
                NotificationType.Neutral,
                allow_multiples: false,
                OverlayModes.Disease.ID,
                StatusItem.ALL_OVERLAYS,
                showWorldIcon: false,
                resolve_string_callback: (str, data) =>
                {
                    CorpseGermBreeder breeder = data as CorpseGermBreeder;
                    if (breeder == null)
                    {
                        return str;
                    }
                    float remain = Mathf.Max(0f, DecayGraceSeconds - breeder.deadElapsedSeconds);
                    return $"尸体腐败中（{remain:F0} 秒）";
                });
            graceStatusItem.resolveTooltipCallback = (str, data) =>
            {
                CorpseGermBreeder breeder = data as CorpseGermBreeder;
                float remain = breeder != null ? Mathf.Max(0f, DecayGraceSeconds - breeder.deadElapsedSeconds) : 0f;
                return string.Format(str, GameUtil.GetFormattedTime(remain));
            };

            coldPreservedStatusItem = new StatusItem(
                "OniUtils_CorpseColdPreserved",
                "低温抑制",
                "尸体温度低于 0°C，病菌停止繁殖。",
                "dash",
                StatusItem.IconType.Info,
                NotificationType.Neutral,
                allow_multiples: false,
                OverlayModes.Disease.ID,
                StatusItem.ALL_OVERLAYS,
                showWorldIcon: false);

            heatSterilizedStatusItem = new StatusItem(
                "OniUtils_CorpseHeatSterilized",
                "高温灭菌",
                "尸体温度高于 100°C，病菌停止繁殖。",
                "dash",
                StatusItem.IconType.Info,
                NotificationType.Neutral,
                allow_multiples: false,
                OverlayModes.Disease.ID,
                StatusItem.ALL_OVERLAYS,
                showWorldIcon: false);

            pausedEnvStatusItem = new StatusItem(
                "OniUtils_CorpsePausedEnv",
                "环境抑制",
                "处于真空、氯气或固体中，病菌无法繁殖。",
                "dash",
                StatusItem.IconType.Info,
                NotificationType.Neutral,
                allow_multiples: false,
                OverlayModes.Disease.ID,
                StatusItem.ALL_OVERLAYS,
                showWorldIcon: false);

            sterileStatusItem = new StatusItem(
                "OniUtils_CorpseSterile",
                "无菌尸体",
                "尸体表面不含活跃生物病菌。",
                "dash",
                StatusItem.IconType.Info,
                NotificationType.Neutral,
                allow_multiples: false,
                OverlayModes.Disease.ID,
                StatusItem.ALL_OVERLAYS,
                showWorldIcon: false);

            breedingStatusItem = new StatusItem(
                "OniUtils_CorpseBreeding",
                "病菌滋生",
                "{0}正在尸体上滋生（{1}）\n表面储菌：{2} / {3}\n累计释放：{4} / {5}（耗尽后化为化石）{6}",
                "status_item_exclamation",
                StatusItem.IconType.Custom,
                NotificationType.BadMinor,
                allow_multiples: false,
                OverlayModes.Disease.ID,
                StatusItem.ALL_OVERLAYS,
                showWorldIcon: false,
                resolve_string_callback: (str, data) =>
                {
                    CorpseGermBreeder breeder = data as CorpseGermBreeder;
                    if (breeder == null)
                    {
                        return str;
                    }
                    string germName = BiologicalGermUtil.GetGermDisplayName(breeder.activeGermIdx);
                    return $"病菌滋生：{germName}";
                });
            breedingStatusItem.resolveTooltipCallback = (str, data) =>
            {
                CorpseGermBreeder breeder = data as CorpseGermBreeder;
                if (breeder == null)
                {
                    return str;
                }
                string germName = BiologicalGermUtil.GetGermDisplayName(breeder.activeGermIdx);
                string capNote = breeder.activeCellCapReached
                    ? $"\n所在格已达 {BiologicalGermUtil.FormatGermCount(MaxCellGerms)} 上限"
                    : string.Empty;
                return string.Format(
                    str,
                    germName,
                    breeder.activeEnvLabel,
                    BiologicalGermUtil.FormatGermCount(breeder.activeGermCount),
                    BiologicalGermUtil.FormatGermCount(MaxCorpseGerms),
                    BiologicalGermUtil.FormatGermCount(breeder.totalEmittedGerms),
                    BiologicalGermUtil.FormatGermCount(MaxLifetimeEmittedGerms),
                    capNote);
            };
        }
    }

    [HarmonyPatch(typeof(BaseMinionConfig), nameof(BaseMinionConfig.BaseMinion))]
    public static class BaseMinionConfig_BaseMinion_CorpseGermBreeder_Patch
    {
        public static void Postfix(Tag model, GameObject __result)
        {
            if (__result != null && model == GameTags.Minions.Models.Standard)
            {
                __result.AddOrGet<CorpseGermBreeder>();
            }
        }
    }
}
