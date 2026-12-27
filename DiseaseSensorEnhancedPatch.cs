using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Klei.AI;
using Unity.Collections;
using UnityEngine;

namespace OniUtils
{
    /// <summary>
    /// Marker component attached to LogicDiseaseSensor prefabs (preview, under construction, complete)
    /// so RangeVisualizerEffect renders a circular radius-6 range in the vanilla Auto-Sweeper style.
    /// </summary>
    public sealed class DiseaseSensorCircleRange : MonoBehaviour
    {
    }

    /// <summary>
    /// Expands LogicDiseaseSensor detection to a Euclidean radius-6 circle (with solid-wall LOS blocking,
    /// matching Auto-Sweeper style), scanning grid elements, buildings/tiles, storage contents,
    /// pickupables/debris, plants, and duplicants/critters. Intentionally excludes liquid/gas conduits
    /// and shipping rails so dedicated pipe/rail germ sensors keep their role.
    /// </summary>
    internal static class DiseaseSensorEnhanced
    {
        public const int SenseRadius = 6;
        public const int SenseRadiusSq = SenseRadius * SenseRadius;
        public const int SenseDiameter = SenseRadius * 2 + 1; // 13
        private const int WindowSize = 8;

        private static readonly HashedString TintSymbol = "germs";
        private static readonly Dictionary<int, byte> LastDominantDisease = new Dictionary<int, byte>();
        private static readonly Dictionary<byte, long> DiseaseSums = new Dictionary<byte, long>();
        private static readonly HashSet<int> SeenInstanceIds = new HashSet<int>();
        private static readonly HashSet<LogicDiseaseSensor> RegisteredSensors = new HashSet<LogicDiseaseSensor>();

        // Immutable cell -> strictest (minimum) sensor threshold snapshot for lock-free worker-thread checks.
        private static volatile Dictionary<int, float> cellMinThresholdSnapshot = new Dictionary<int, float>();
        private static float nextSnapshotRebuildTime;
        private const float SnapshotRebuildIntervalSeconds = 0.5f;

        private static Texture2D circleOcclusionTex;

        public static bool HasAnyThresholdCells => cellMinThresholdSnapshot.Count > 0;

        private static readonly AccessTools.FieldRef<LogicDiseaseSensor, int[]> SamplesRef =
            AccessTools.FieldRefAccess<LogicDiseaseSensor, int[]>("samples");
        private static readonly AccessTools.FieldRef<LogicDiseaseSensor, int> SampleIdxRef =
            AccessTools.FieldRefAccess<LogicDiseaseSensor, int>("sampleIdx");
        private static readonly AccessTools.FieldRef<LogicDiseaseSensor, float> ThresholdRef =
            AccessTools.FieldRefAccess<LogicDiseaseSensor, float>("threshold");
        private static readonly AccessTools.FieldRef<LogicDiseaseSensor, bool> ActivateAboveRef =
            AccessTools.FieldRefAccess<LogicDiseaseSensor, bool>("activateAboveThreshold");
        private static readonly AccessTools.FieldRef<LogicDiseaseSensor, KBatchedAnimController> AnimControllerRef =
            AccessTools.FieldRefAccess<LogicDiseaseSensor, KBatchedAnimController>("animController");

        private static readonly MethodInfo SwitchToggleMethod =
            AccessTools.Method(typeof(Switch), "Toggle");

        private static readonly Action<RangeVisualizerEffect, Vector2I, Vector2I, Texture2D, Color> RenderMergedOcclusionDel =
            CreateRenderMergedOcclusionDelegate();

        private static Action<RangeVisualizerEffect, Vector2I, Vector2I, Texture2D, Color> CreateRenderMergedOcclusionDelegate()
        {
            MethodInfo method = AccessTools.Method(typeof(RangeVisualizerEffect), "RenderMergedOcclusion");
            if (method == null)
            {
                return null;
            }
            return (Action<RangeVisualizerEffect, Vector2I, Vector2I, Texture2D, Color>)Delegate.CreateDelegate(
                typeof(Action<RangeVisualizerEffect, Vector2I, Vector2I, Texture2D, Color>),
                method);
        }

        public static void Reset()
        {
            LastDominantDisease.Clear();
            DiseaseSums.Clear();
            SeenInstanceIds.Clear();
            RegisteredSensors.Clear();
            cellMinThresholdSnapshot = new Dictionary<int, float>();
            nextSnapshotRebuildTime = 0f;
            DestroyCircleTexture();
        }

        public static void RegisterSensor(LogicDiseaseSensor sensor)
        {
            if (sensor == null)
            {
                return;
            }

            RegisteredSensors.Add(sensor);
            RebuildThresholdSnapshot(interruptNow: false);
        }

        public static void OnSensorThresholdChanged()
        {
            RebuildThresholdSnapshot(interruptNow: true);
        }

        public static void RebuildThresholdSnapshotIfNeeded()
        {
            if (Time.unscaledTime >= nextSnapshotRebuildTime)
            {
                RebuildThresholdSnapshot(interruptNow: false);
            }
        }

        public static void RebuildThresholdSnapshot(bool interruptNow)
        {
            nextSnapshotRebuildTime = Time.unscaledTime + SnapshotRebuildIntervalSeconds;

            if (RegisteredSensors.Count == 0)
            {
                if (cellMinThresholdSnapshot.Count != 0)
                {
                    cellMinThresholdSnapshot = new Dictionary<int, float>();
                }
                return;
            }

            Dictionary<int, float> next = new Dictionary<int, float>();
            List<LogicDiseaseSensor> dead = null;

            foreach (LogicDiseaseSensor sensor in RegisteredSensors)
            {
                if (sensor == null || sensor.gameObject == null)
                {
                    if (dead == null) dead = new List<LogicDiseaseSensor>();
                    dead.Add(sensor);
                    continue;
                }

                int centerCell = Grid.PosToCell(sensor);
                if (!Grid.IsValidCell(centerCell))
                {
                    continue;
                }

                byte worldIdx = Grid.WorldIdx[centerCell];
                Grid.CellToXY(centerCell, out int cx, out int cy);
                float threshold = ThresholdRef != null ? ThresholdRef(sensor) : sensor.Threshold;

                for (int dy = -SenseRadius; dy <= SenseRadius; dy++)
                {
                    int ny = cy + dy;
                    if (ny < 0 || ny >= Grid.HeightInCells)
                    {
                        continue;
                    }

                    int dySq = dy * dy;
                    for (int dx = -SenseRadius; dx <= SenseRadius; dx++)
                    {
                        if (dx * dx + dySq > SenseRadiusSq)
                        {
                            continue;
                        }

                        int nx = cx + dx;
                        if (nx < 0 || nx >= Grid.WidthInCells)
                        {
                            continue;
                        }

                        int cell = Grid.XYToCell(nx, ny);
                        if (!Grid.IsValidCell(cell)
                            || Grid.WorldIdx[cell] != worldIdx
                            || !IsCellVisibleFromSensor(cx, cy, nx, ny))
                        {
                            continue;
                        }

                        if (next.TryGetValue(cell, out float existing))
                        {
                            if (threshold < existing)
                            {
                                next[cell] = threshold;
                            }
                        }
                        else
                        {
                            next[cell] = threshold;
                        }
                    }
                }
            }

            if (dead != null)
            {
                for (int i = 0; i < dead.Count; i++)
                {
                    RegisteredSensors.Remove(dead[i]);
                }
            }

            cellMinThresholdSnapshot = next;
            TransferArmPickupRestrictManager.RebuildMinionSnapshot();

            if (interruptNow && next.Count > 0)
            {
                InterruptMinionsFetchingBlockedItems();
            }
        }

        public static bool IsPickupableBlockedByThresholdThreadSafe(Pickupable pickupable)
        {
            Dictionary<int, float> map = cellMinThresholdSnapshot;
            if (map.Count == 0 || pickupable == null)
            {
                return false;
            }

            PrimaryElement pe = pickupable.PrimaryElement;
            if (pe == null || pe.DiseaseIdx == byte.MaxValue || pe.DiseaseCount <= 0)
            {
                return false;
            }

            if (!map.TryGetValue(pickupable.cachedCell, out float minThreshold))
            {
                return false;
            }

            return pe.DiseaseCount > minThreshold;
        }

        private static void InterruptMinionsFetchingBlockedItems()
        {
            if (Components.LiveMinionIdentities == null)
            {
                return;
            }

            List<MinionIdentity> minions = Components.LiveMinionIdentities.Items;
            for (int i = 0; i < minions.Count; i++)
            {
                MinionIdentity mi = minions[i];
                if (mi == null || !mi.TryGetComponent<ChoreDriver>(out ChoreDriver driver))
                {
                    continue;
                }

                Chore current = driver.GetCurrentChore();
                if (current == null)
                {
                    continue;
                }

                if (current is FetchAreaChore fac && fac.smi != null && TransferArmPickupRestrictManager.FetchAreaFetchablesField != null)
                {
                    if (TransferArmPickupRestrictManager.FetchAreaFetchablesField.GetValue(fac.smi) is List<Pickupable> fetchables)
                    {
                        for (int f = 0; f < fetchables.Count; f++)
                        {
                            Pickupable p = fetchables[f];
                            if (p != null && p.storage == null && IsPickupableBlockedByThresholdThreadSafe(p))
                            {
                                driver.StopChore();
                                break;
                            }
                        }
                    }
                }
                else if (current is MovePickupableChore mpc && mpc.smi != null)
                {
                    GameObject srcGo = mpc.smi.sm.pickupablesource.Get(mpc.smi);
                    if (srcGo != null && srcGo.TryGetComponent<Pickupable>(out Pickupable p)
                        && p.storage == null
                        && IsPickupableBlockedByThresholdThreadSafe(p))
                    {
                        driver.StopChore();
                    }
                }
            }
        }

        public static void DestroyCircleTexture()
        {
            if (circleOcclusionTex != null)
            {
                UnityEngine.Object.Destroy(circleOcclusionTex);
                circleOcclusionTex = null;
            }
        }

        public static void AttachCircleVisualizer(GameObject go)
        {
            if (go == null)
            {
                return;
            }

            RangeVisualizer rv = go.AddOrGet<RangeVisualizer>();
            rv.OriginOffset = new Vector2I(0, 0);
            rv.RangeMin = new Vector2I(-SenseRadius, -SenseRadius);
            rv.RangeMax = new Vector2I(SenseRadius, SenseRadius);
            rv.TexSize = new Vector2I(SenseDiameter, SenseDiameter);
            rv.TestLineOfSight = true;
            rv.BlockingTileVisible = true;
            rv.BlockingCb = Grid.IsSolidCell;
            rv.AllowLineOfSightInvalidCells = false;

            go.AddOrGet<DiseaseSensorCircleRange>();
        }

        private static bool IsCellVisibleFromSensor(int originX, int originY, int targetX, int targetY)
        {
            return Grid.TestLineOfSight(
                originX,
                originY,
                targetX,
                targetY,
                Grid.IsSolidCell,
                blocking_tile_visible: true);
        }

        public static bool RenderCircularRange(
            RangeVisualizerEffect effect,
            RangeVisualizer rangeVisualizer,
            Vector2I pos,
            ref int visibleTileCount,
            Color color)
        {
            if (effect == null || rangeVisualizer == null || RenderMergedOcclusionDel == null)
            {
                return false;
            }

            if (circleOcclusionTex == null || circleOcclusionTex.width != SenseDiameter || circleOcclusionTex.height != SenseDiameter)
            {
                DestroyCircleTexture();
                circleOcclusionTex = new Texture2D(SenseDiameter, SenseDiameter, TextureFormat.Alpha8, mipChain: false);
                circleOcclusionTex.filterMode = FilterMode.Point;
                circleOcclusionTex.wrapMode = TextureWrapMode.Clamp;
            }

            Vector2I worldMin;
            Vector2I worldMax;
            int activeWorldId = -1;
            if (ClusterManager.Instance != null && ClusterManager.Instance.activeWorld != null)
            {
                WorldContainer activeWorld = ClusterManager.Instance.activeWorld;
                worldMin = activeWorld.WorldOffset;
                worldMax = activeWorld.WorldOffset + activeWorld.WorldSize;
                activeWorldId = activeWorld.id;
            }
            else
            {
                worldMin = new Vector2I(0, 0);
                worldMax = new Vector2I(Grid.WidthInCells, Grid.HeightInCells);
            }

            Vector2I center = pos + rangeVisualizer.OriginOffset;
            NativeArray<byte> pixelData = circleOcclusionTex.GetPixelData<byte>(0);
            visibleTileCount = 0;

            for (int iy = 0; iy < SenseDiameter; iy++)
            {
                int dy = iy - SenseRadius;
                int dySq = dy * dy;
                int cellY = center.y + dy;
                int rowOffset = iy * SenseDiameter;

                for (int ix = 0; ix < SenseDiameter; ix++)
                {
                    int dx = ix - SenseRadius;
                    bool inCircle = dx * dx + dySq <= SenseRadiusSq;
                    if (!inCircle)
                    {
                        pixelData[rowOffset + ix] = 0;
                        continue;
                    }

                    int cellX = center.x + dx;
                    bool inBounds = cellX >= worldMin.x && cellX < worldMax.x
                        && cellY >= worldMin.y && cellY < worldMax.y;
                    if (!inBounds)
                    {
                        pixelData[rowOffset + ix] = 0;
                        continue;
                    }

                    int cell = Grid.XYToCell(cellX, cellY);
                    if (!Grid.IsValidCell(cell)
                        || (activeWorldId >= 0 && Grid.WorldIdx[cell] != activeWorldId)
                        || !IsCellVisibleFromSensor(center.x, center.y, cellX, cellY))
                    {
                        pixelData[rowOffset + ix] = 0;
                        continue;
                    }

                    pixelData[rowOffset + ix] = byte.MaxValue;
                    visibleTileCount++;
                }
            }

            circleOcclusionTex.Apply(updateMipmaps: false, makeNoLongerReadable: false);

            Vector2I absMin = new Vector2I(center.x - SenseRadius, center.y - SenseRadius);
            Vector2I absMax = new Vector2I(center.x + SenseRadius, center.y + SenseRadius);
            RenderMergedOcclusionDel(effect, absMin, absMax, circleOcclusionTex, color);
            return true;
        }

        public static void HandleSim200ms(LogicDiseaseSensor sensor)
        {
            if (sensor == null || SamplesRef == null || SampleIdxRef == null)
            {
                return;
            }

            RegisteredSensors.Add(sensor);
            RebuildThresholdSnapshotIfNeeded();

            int sampleIdx = SampleIdxRef(sensor);
            int[] samples = SamplesRef(sensor);
            if (samples == null || samples.Length < WindowSize)
            {
                return;
            }

            if (sampleIdx < WindowSize)
            {
                ScanCircleGerms(sensor, out int totalGerms, out byte dominantIdx);
                samples[sampleIdx] = totalGerms;
                SampleIdxRef(sensor) = sampleIdx + 1;
                LastDominantDisease[sensor.gameObject.GetInstanceID()] = dominantIdx;
                return;
            }

            SampleIdxRef(sensor) = 0;
            float currentValue = sensor.CurrentValue;
            float threshold = ThresholdRef != null ? ThresholdRef(sensor) : sensor.Threshold;
            bool activateAbove = ActivateAboveRef != null ? ActivateAboveRef(sensor) : sensor.ActivateAboveThreshold;
            bool isOn = sensor.IsSwitchedOn;

            bool shouldToggle = activateAbove
                ? (currentValue > threshold && !isOn) || (currentValue <= threshold && isOn)
                : (currentValue > threshold && isOn) || (currentValue <= threshold && !isOn);

            if (shouldToggle && SwitchToggleMethod != null)
            {
                SwitchToggleMethod.Invoke(sensor, null);
            }

            KBatchedAnimController anim = AnimControllerRef != null ? AnimControllerRef(sensor) : sensor.GetComponent<KBatchedAnimController>();
            if (anim != null)
            {
                anim.SetSymbolVisiblity(TintSymbol, currentValue > 0f);
                if (currentValue > 0f)
                {
                    anim.SetSymbolTint(TintSymbol, ResolveSensorTint(sensor));
                }
            }
        }

        public static Color32 ResolveSensorTint(LogicDiseaseSensor sensor)
        {
            if (sensor == null || Db.Get() == null || Db.Get().Diseases == null || GlobalAssets.Instance == null || GlobalAssets.Instance.colorSet == null)
            {
                return Color.white;
            }

            byte idx = byte.MaxValue;
            if (LastDominantDisease.TryGetValue(sensor.gameObject.GetInstanceID(), out byte cachedIdx))
            {
                idx = cachedIdx;
            }
            else
            {
                int centerCell = Grid.PosToCell(sensor);
                if (Grid.IsValidCell(centerCell))
                {
                    idx = Grid.DiseaseIdx[centerCell];
                }
            }

            if (idx != byte.MaxValue && idx < Db.Get().Diseases.Count)
            {
                Disease disease = Db.Get().Diseases[idx];
                return GlobalAssets.Instance.colorSet.GetColorByName(disease.overlayColourName);
            }

            return Color.white;
        }

        private static void ScanCircleGerms(LogicDiseaseSensor sensor, out int totalGerms, out byte dominantIdx)
        {
            totalGerms = 0;
            dominantIdx = byte.MaxValue;

            int centerCell = Grid.PosToCell(sensor);
            if (!Grid.IsValidCell(centerCell))
            {
                return;
            }

            byte worldIdx = Grid.WorldIdx[centerCell];
            Grid.CellToXY(centerCell, out int cx, out int cy);

            DiseaseSums.Clear();
            SeenInstanceIds.Clear();
            long total = 0;

            for (int dy = -SenseRadius; dy <= SenseRadius; dy++)
            {
                int ny = cy + dy;
                if (ny < 0 || ny >= Grid.HeightInCells)
                {
                    continue;
                }

                int dySq = dy * dy;
                for (int dx = -SenseRadius; dx <= SenseRadius; dx++)
                {
                    if (dx * dx + dySq > SenseRadiusSq)
                    {
                        continue;
                    }

                    int nx = cx + dx;
                    if (nx < 0 || nx >= Grid.WidthInCells)
                    {
                        continue;
                    }

                    int cell = Grid.XYToCell(nx, ny);
                    if (!Grid.IsValidCell(cell)
                        || Grid.WorldIdx[cell] != worldIdx
                        || !IsCellVisibleFromSensor(cx, cy, nx, ny))
                    {
                        continue;
                    }

                    // 1. Grid medium (gas / liquid / natural solid tile)
                    byte gridIdx = Grid.DiseaseIdx[cell];
                    int gridCount = Grid.DiseaseCount[cell];
                    if (gridIdx != byte.MaxValue && gridCount > 0)
                    {
                        AddDisease(gridIdx, gridCount, ref total);
                    }

                    // 2. Pickupables linked list on this cell (debris, food, corpses, critters)
                    GameObject pickupHead = Grid.Objects[cell, (int)ObjectLayer.Pickupables];
                    if (pickupHead != null)
                    {
                        Pickupable first = pickupHead.GetComponent<Pickupable>();
                        ObjectLayerListItem node = first != null ? first.objectLayerListItem : null;
                        int safety = 0;
                        while (node != null && safety < 256)
                        {
                            safety++;
                            Pickupable p = node.pickupable;
                            if (p != null && p.gameObject != null)
                            {
                                AddPrimaryElement(p.gameObject, p.PrimaryElement, ref total);
                            }
                            node = node.nextItem;
                        }
                    }

                    // 3. Buildings / machines / storage bins + items inside storage
                    GameObject buildingObj = Grid.Objects[cell, (int)ObjectLayer.Building];
                    if (buildingObj != null && SeenInstanceIds.Add(buildingObj.GetInstanceID()))
                    {
                        AddPrimaryElementNoDedup(buildingObj.GetComponent<PrimaryElement>(), ref total);
                        Storage storage = buildingObj.GetComponent<Storage>();
                        if (storage != null && storage.items != null)
                        {
                            for (int i = 0; i < storage.items.Count; i++)
                            {
                                GameObject item = storage.items[i];
                                if (item != null)
                                {
                                    AddPrimaryElement(item, item.GetComponent<PrimaryElement>(), ref total);
                                }
                            }
                        }
                    }

                    // 4. Foundation / constructed tiles
                    GameObject tileObj = Grid.Objects[cell, (int)ObjectLayer.FoundationTile];
                    if (tileObj != null)
                    {
                        AddPrimaryElement(tileObj, tileObj.GetComponent<PrimaryElement>(), ref total);
                    }

                    // 5. Plants
                    GameObject plantObj = Grid.Objects[cell, (int)ObjectLayer.Plants];
                    if (plantObj != null)
                    {
                        AddPrimaryElement(plantObj, plantObj.GetComponent<PrimaryElement>(), ref total);
                    }

                    // 6. Duplicants / bionics standing on this cell
                    GameObject minionObj = Grid.Objects[cell, (int)ObjectLayer.Minion];
                    if (minionObj != null)
                    {
                        AddPrimaryElement(minionObj, minionObj.GetComponent<PrimaryElement>(), ref total);
                    }
                }
            }

            totalGerms = total > int.MaxValue ? int.MaxValue : (int)total;

            long bestCount = 0;
            foreach (var kv in DiseaseSums)
            {
                if (kv.Value > bestCount)
                {
                    bestCount = kv.Value;
                    dominantIdx = kv.Key;
                }
            }
        }

        private static void AddPrimaryElement(GameObject go, PrimaryElement pe, ref long total)
        {
            if (go == null || pe == null || pe.DiseaseIdx == byte.MaxValue || pe.DiseaseCount <= 0)
            {
                return;
            }

            if (SeenInstanceIds.Add(go.GetInstanceID()))
            {
                AddDisease(pe.DiseaseIdx, pe.DiseaseCount, ref total);
            }
        }

        private static void AddPrimaryElementNoDedup(PrimaryElement pe, ref long total)
        {
            if (pe == null || pe.DiseaseIdx == byte.MaxValue || pe.DiseaseCount <= 0)
            {
                return;
            }

            AddDisease(pe.DiseaseIdx, pe.DiseaseCount, ref total);
        }

        private static void AddDisease(byte idx, int count, ref long total)
        {
            total += count;
            if (DiseaseSums.TryGetValue(idx, out long existing))
            {
                DiseaseSums[idx] = existing + count;
            }
            else
            {
                DiseaseSums[idx] = count;
            }
        }
    }

    [HarmonyPatch(typeof(BuildingConfigManager), nameof(BuildingConfigManager.RegisterBuilding))]
    public static class BuildingConfigManager_RegisterBuilding_DiseaseSensorPatch
    {
        public static void Postfix(IBuildingConfig config)
        {
            if (!(config is LogicDiseaseSensorConfig))
            {
                return;
            }

            BuildingDef def = Assets.GetBuildingDef(LogicDiseaseSensorConfig.ID);
            if (def == null)
            {
                return;
            }

            DiseaseSensorEnhanced.AttachCircleVisualizer(def.BuildingComplete);
            DiseaseSensorEnhanced.AttachCircleVisualizer(def.BuildingPreview);
            DiseaseSensorEnhanced.AttachCircleVisualizer(def.BuildingUnderConstruction);
        }
    }

    [HarmonyPatch(typeof(RangeVisualizerEffect), "RenderRangeVisualizer")]
    public static class RangeVisualizerEffect_RenderRangeVisualizer_DiseaseSensorPatch
    {
        public static bool Prefix(
            RangeVisualizerEffect __instance,
            RangeVisualizer rangeVisualizer,
            Vector2I pos,
            ref int visible_tile_count,
            Color color)
        {
            if (rangeVisualizer == null || rangeVisualizer.GetComponent<DiseaseSensorCircleRange>() == null)
            {
                return true;
            }

            return !DiseaseSensorEnhanced.RenderCircularRange(__instance, rangeVisualizer, pos, ref visible_tile_count, color);
        }
    }

    [HarmonyPatch(typeof(RangeVisualizerEffect), "OnDestroy")]
    public static class RangeVisualizerEffect_OnDestroy_DiseaseSensorPatch
    {
        public static void Postfix()
        {
            DiseaseSensorEnhanced.DestroyCircleTexture();
        }
    }

    [HarmonyPatch(typeof(LogicDiseaseSensor), "OnSpawn")]
    public static class LogicDiseaseSensor_OnSpawn_Patch
    {
        public static void Postfix(LogicDiseaseSensor __instance)
        {
            DiseaseSensorEnhanced.RegisterSensor(__instance);
        }
    }

    [HarmonyPatch(typeof(LogicDiseaseSensor), nameof(LogicDiseaseSensor.Threshold), MethodType.Setter)]
    public static class LogicDiseaseSensor_ThresholdSetter_Patch
    {
        public static void Postfix()
        {
            DiseaseSensorEnhanced.OnSensorThresholdChanged();
        }
    }

    [HarmonyPatch(typeof(LogicDiseaseSensor), nameof(LogicDiseaseSensor.Sim200ms))]
    public static class LogicDiseaseSensor_Sim200ms_Patch
    {
        public static bool Prefix(LogicDiseaseSensor __instance)
        {
            DiseaseSensorEnhanced.HandleSim200ms(__instance);
            return false;
        }
    }

    [HarmonyPatch(typeof(LogicDiseaseSensor), "UpdateVisualState")]
    public static class LogicDiseaseSensor_UpdateVisualState_Patch
    {
        public static void Postfix(LogicDiseaseSensor __instance)
        {
            if (__instance == null || !__instance.IsSwitchedOn)
            {
                return;
            }

            KBatchedAnimController anim = __instance.GetComponent<KBatchedAnimController>();
            if (anim != null)
            {
                anim.SetSymbolTint("germs", DiseaseSensorEnhanced.ResolveSensorTint(__instance));
            }
        }
    }
}
