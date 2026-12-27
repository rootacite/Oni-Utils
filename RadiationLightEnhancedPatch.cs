using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Unity.Collections;
using UnityEngine;

namespace OniUtils
{
    /// <summary>
    /// Helper attached to RadiationLight instances to release dynamic Sim emitters and
    /// extra vertical foundation listeners cleanly when the lamp is destroyed/deconstructed.
    /// </summary>
    public sealed class RadiationLightConcentricCleanup : MonoBehaviour
    {
        private void OnDestroy()
        {
            RadiationLightEnhanced.UnregisterLight(gameObject.GetInstanceID());
        }
    }

    /// <summary>
    /// Marker attached to RadiationLight prefabs so RangeVisualizerEffect draws an unoccluded
    /// theoretical radius-16 semicircle aligned with the lamp's rotated emission direction.
    /// </summary>
    public sealed class RadiationLightRangeMarker : MonoBehaviour
    {
    }

    /// <summary>
    /// Enhances RadiationLight (Radbolt lamp):
    /// 1. Allows mounting on left, right, ceiling, or floor tiles (PermittedRotations.R360 + 4-way anchor check).
    /// 2. Drives radiation with 4 persistent concentric native Constant Sim emitters per active lamp:
    ///    - Radius is kept square (16x16) because native Sim.dll zeroes out vertical (270/-90 deg) beams
    ///      whenever emitRadiusX != emitRadiusY.
    ///    - Angles {90, 120, 150, 180} with rads {96, 48, 24, 12} sum to 180 inside the +-45 deg cone
    ///      (balanced against vanilla 240) and step down smoothly outside (84 -> 36 -> 12).
    ///    - Purely event-driven on spawn / toggle / destroy with zero per-frame polling or flicker.
    /// </summary>
    internal static class RadiationLightEnhanced
    {
        private const short ConcentricRadius = 16;
        private const int PreviewDiameter = ConcentricRadius * 2 + 1; // 33
        private const int ConcentricRadiusSq = ConcentricRadius * ConcentricRadius; // 256
        private static readonly Color RadiationRangeColor = new Color(0.22f, 1f, 0.30f, 1f);
        private static readonly float[] LayerAngles = { 90f, 120f, 150f, 180f };
        private static readonly float[] LayerRads = { 96f, 48f, 24f, 12f };

        private static Texture2D rangeOcclusionTex;

        private sealed class EmitterSlot
        {
            public int Cell;
            public float Rads;
            public float Direction;
            public float Angle;
            public int SimHandle = -1;
            public bool Removed;
        }

        // Per-thread guard so BuildingDef.CheckFoundation uses 4-way anchor rules only for RadiationLight.
        [ThreadStatic]
        private static bool useFourWayWallCheck;

        private static readonly Dictionary<int, EmitterSlot[]> LightEmitters =
            new Dictionary<int, EmitterSlot[]>();
        private static readonly Dictionary<int, HandleVector<int>.Handle> ExtraPartitionerEntries =
            new Dictionary<int, HandleVector<int>.Handle>();

        private static readonly FieldInfo ScenePartitionerInstanceField =
            AccessTools.Field(typeof(GameScenePartitioner), "instance");
        private static readonly AccessTools.FieldRef<RadiationLight, RadiationEmitter> EmitterRef =
            AccessTools.FieldRefAccess<RadiationLight, RadiationEmitter>("emitter");
        private static readonly AccessTools.FieldRef<SimComponent, int> SimHandleRef =
            AccessTools.FieldRefAccess<SimComponent, int>("simHandle");
        private static readonly MethodInfo OnFoundationChangedMethod =
            AccessTools.Method(typeof(RequiresFoundation), "OnFoundationChanged");
        private static readonly Action<object, object> OnAnchorSolidChangedDelegate = (context, data) =>
        {
            NotifyFoundationChanged(context as RadiationLight);
        };
        private static readonly Action<int, object> OnEmitterRegisteredDelegate = (handle, data) =>
        {
            OnEmitterRegistered(handle, data as EmitterSlot);
        };
        private static readonly Action<RangeVisualizerEffect, Vector2I, Vector2I, Texture2D, Color> RenderMergedOcclusionDel =
            CreateRenderMergedOcclusionDelegate();

        private static bool IsTeardownInProgress =>
            Game.quitting || App.IsExiting || KMonoBehaviour.isLoadingScene || Game.Instance == null;

        private static GameScenePartitioner TryGetScenePartitioner()
        {
            if (IsTeardownInProgress || ScenePartitionerInstanceField == null)
            {
                return null;
            }
            return ScenePartitionerInstanceField.GetValue(null) as GameScenePartitioner;
        }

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

        public static void DestroyRangeTexture()
        {
            if (rangeOcclusionTex != null)
            {
                UnityEngine.Object.Destroy(rangeOcclusionTex);
                rangeOcclusionTex = null;
            }
        }

        public static void AttachRangeVisualizer(GameObject go)
        {
            if (go == null)
            {
                return;
            }

            RangeVisualizer rv = go.AddOrGet<RangeVisualizer>();
            rv.OriginOffset = new Vector2I(1, 0);
            rv.RangeMin = new Vector2I(-ConcentricRadius, -ConcentricRadius);
            rv.RangeMax = new Vector2I(ConcentricRadius, ConcentricRadius);
            rv.TexSize = new Vector2I(PreviewDiameter, PreviewDiameter);
            rv.TestLineOfSight = false;
            rv.BlockingTileVisible = true;
            rv.BlockingCb = _ => false;
            rv.AllowLineOfSightInvalidCells = true;

            go.AddOrGet<RadiationLightRangeMarker>();
        }

        public static bool RenderTheoreticalRange(
            RangeVisualizerEffect effect,
            RangeVisualizer rangeVisualizer,
            Vector2I pos,
            ref int visibleTileCount)
        {
            if (effect == null || rangeVisualizer == null || RenderMergedOcclusionDel == null)
            {
                return false;
            }

            if (rangeOcclusionTex == null || rangeOcclusionTex.width != PreviewDiameter || rangeOcclusionTex.height != PreviewDiameter)
            {
                DestroyRangeTexture();
                rangeOcclusionTex = new Texture2D(PreviewDiameter, PreviewDiameter, TextureFormat.Alpha8, mipChain: false);
                rangeOcclusionTex.filterMode = FilterMode.Point;
                rangeOcclusionTex.wrapMode = TextureWrapMode.Clamp;
            }

            Orientation orientation = rangeVisualizer.TryGetComponent<Rotatable>(out Rotatable rot)
                ? rot.GetOrientation()
                : Orientation.Neutral;
            CellOffset fwd = Rotatable.GetRotatedCellOffset(new CellOffset(1, 0), orientation);
            int fx = fwd.x;
            int fy = fwd.y;
            Vector2I center = new Vector2I(pos.x + fx, pos.y + fy);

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

            NativeArray<byte> pixelData = rangeOcclusionTex.GetPixelData<byte>(0);
            visibleTileCount = 0;

            for (int iy = 0; iy < PreviewDiameter; iy++)
            {
                int dy = iy - ConcentricRadius;
                int dySq = dy * dy;
                int cellY = center.y + dy;
                int rowOffset = iy * PreviewDiameter;

                for (int ix = 0; ix < PreviewDiameter; ix++)
                {
                    int dx = ix - ConcentricRadius;
                    // Unoccluded theoretical coverage: forward half-plane (180 deg max cone) within radius 16.
                    if (dx * fx + dy * fy < 0 || dx * dx + dySq > ConcentricRadiusSq)
                    {
                        pixelData[rowOffset + ix] = 0;
                        continue;
                    }

                    int cellX = center.x + dx;
                    if (cellX < worldMin.x || cellX >= worldMax.x || cellY < worldMin.y || cellY >= worldMax.y)
                    {
                        pixelData[rowOffset + ix] = 0;
                        continue;
                    }

                    int cell = Grid.XYToCell(cellX, cellY);
                    if (!Grid.IsValidCell(cell) || (activeWorldId >= 0 && Grid.WorldIdx[cell] != activeWorldId))
                    {
                        pixelData[rowOffset + ix] = 0;
                        continue;
                    }

                    pixelData[rowOffset + ix] = byte.MaxValue;
                    visibleTileCount++;
                }
            }

            rangeOcclusionTex.Apply(updateMipmaps: false, makeNoLongerReadable: false);

            Vector2I absMin = new Vector2I(center.x - ConcentricRadius, center.y - ConcentricRadius);
            Vector2I absMax = new Vector2I(center.x + ConcentricRadius, center.y + ConcentricRadius);
            RenderMergedOcclusionDel(effect, absMin, absMax, rangeOcclusionTex, RadiationRangeColor);
            return true;
        }

        public static void Reset()
        {
            DestroyRangeTexture();
            foreach (KeyValuePair<int, EmitterSlot[]> kv in LightEmitters)
            {
                EmitterSlot[] slots = kv.Value;
                if (slots == null)
                {
                    continue;
                }
                for (int i = 0; i < slots.Length; i++)
                {
                    if (slots[i] != null)
                    {
                        slots[i].Removed = true;
                        slots[i].SimHandle = -1;
                    }
                }
            }
            LightEmitters.Clear();
            ExtraPartitionerEntries.Clear();
            useFourWayWallCheck = false;
        }

        public static void EnterFourWayCheck(out bool prev)
        {
            prev = useFourWayWallCheck;
            useFourWayWallCheck = true;
        }

        public static void ExitFourWayCheck(bool prev)
        {
            useFourWayWallCheck = prev;
        }

        public static bool IsFourWayCheckActive => useFourWayWallCheck;

        public static void RegisterLight(RadiationLight light)
        {
            if (light == null || light.gameObject == null)
            {
                return;
            }

            light.gameObject.AddOrGet<RadiationLightConcentricCleanup>();
            ConfigureBuiltinEmitter(light);
            AttachVerticalFoundationListener(light);

            bool isOn = light.smi != null && light.smi.IsInsideState(light.smi.sm.ready.on);
            SyncLightEmitters(light, isOn);
        }

        public static void UnregisterLight(int instanceId)
        {
            if (LightEmitters.TryGetValue(instanceId, out EmitterSlot[] slots))
            {
                DestroySlots(slots);
                LightEmitters.Remove(instanceId);
            }

            if (ExtraPartitionerEntries.TryGetValue(instanceId, out HandleVector<int>.Handle h))
            {
                GameScenePartitioner sp = TryGetScenePartitioner();
                if (sp != null && h.IsValid())
                {
                    sp.Free(ref h);
                }
                ExtraPartitionerEntries.Remove(instanceId);
            }
        }

        public static void ConfigureBuiltinEmitter(RadiationLight light)
        {
            if (light == null)
            {
                return;
            }

            RadiationEmitter emitter = EmitterRef != null ? EmitterRef(light) : light.GetComponent<RadiationEmitter>();
            Rotatable rot = light.GetComponent<Rotatable>();
            if (emitter == null || rot == null)
            {
                return;
            }

            Orientation orientation = rot.GetOrientation();
            emitter.emitDirection = GetEmitDirectionDegrees(orientation);
            emitter.emissionOffset = Rotatable.GetRotatedOffset(Vector3.right, orientation);
            emitter.emitRadiusX = ConcentricRadius;
            emitter.emitRadiusY = ConcentricRadius;
            // Silence the lamp's single built-in emitter so the 4 concentric layers drive emission uniformly.
            emitter.emitRads = 0f;
            emitter.emitAngle = 90f;
            if (SimHandleRef != null && Sim.IsValidHandle(SimHandleRef(emitter)))
            {
                emitter.Refresh();
            }
        }

        public static void SyncLightEmitters(RadiationLight light, bool shouldEmit)
        {
            if (light == null || light.gameObject == null)
            {
                return;
            }

            int instanceId = light.gameObject.GetInstanceID();

            if (!shouldEmit || IsTeardownInProgress || Game.Instance.simComponentCallbackManager == null)
            {
                if (LightEmitters.TryGetValue(instanceId, out EmitterSlot[] existing))
                {
                    DestroySlots(existing);
                    LightEmitters.Remove(instanceId);
                }
                return;
            }

            RadiationEmitter emitter = EmitterRef != null ? EmitterRef(light) : light.GetComponent<RadiationEmitter>();
            Rotatable rot = light.GetComponent<Rotatable>();
            if (emitter == null || rot == null)
            {
                return;
            }

            int emitCell = emitter.GetEmissionCell();
            if (!Grid.IsValidCell(emitCell))
            {
                return;
            }

            float dir = GetEmitDirectionDegrees(rot.GetOrientation());

            if (LightEmitters.TryGetValue(instanceId, out EmitterSlot[] current)
                && current != null
                && current.Length == LayerAngles.Length
                && current[0] != null
                && current[0].Cell == emitCell
                && Mathf.Approximately(current[0].Direction, dir))
            {
                return;
            }

            if (current != null)
            {
                DestroySlots(current);
                LightEmitters.Remove(instanceId);
            }

            EmitterSlot[] slots = new EmitterSlot[LayerAngles.Length];
            for (int i = 0; i < LayerAngles.Length; i++)
            {
                var slot = new EmitterSlot
                {
                    Cell = emitCell,
                    Rads = LayerRads[i],
                    Direction = dir,
                    Angle = LayerAngles[i],
                    SimHandle = -2,
                    Removed = false
                };
                slots[i] = slot;

                HandleVector<Game.ComplexCallbackInfo<int>>.Handle cbHandle =
                    Game.Instance.simComponentCallbackManager.Add(
                        OnEmitterRegisteredDelegate,
                        slot,
                        "OniUtils.RadLightLayer");

                SimMessages.AddRadiationEmitter(
                    cbHandle.index,
                    slot.Cell,
                    0,
                    0,
                    0f,
                    0f,
                    0f,
                    0f,
                    0f,
                    RadiationEmitter.RadiationEmitterType.Constant);
            }

            LightEmitters[instanceId] = slots;
        }

        private static void OnEmitterRegistered(int handle, object data)
        {
            EmitterSlot slot = data as EmitterSlot;
            if (slot == null || slot.Removed || IsTeardownInProgress)
            {
                if (Sim.IsValidHandle(handle) && !IsTeardownInProgress)
                {
                    SimMessages.RemoveRadiationEmitter(-1, handle);
                }
                return;
            }

            if (!Sim.IsValidHandle(handle))
            {
                slot.SimHandle = -1;
                return;
            }

            slot.SimHandle = handle;
            SimMessages.ModifyRadiationEmitter(
                handle,
                slot.Cell,
                ConcentricRadius,
                ConcentricRadius,
                slot.Rads,
                1f,
                1f,
                slot.Direction,
                slot.Angle,
                RadiationEmitter.RadiationEmitterType.Constant);
        }

        private static void DestroySlots(EmitterSlot[] slots)
        {
            if (slots == null)
            {
                return;
            }

            for (int i = 0; i < slots.Length; i++)
            {
                EmitterSlot slot = slots[i];
                if (slot == null)
                {
                    continue;
                }

                slot.Removed = true;
                if (Sim.IsValidHandle(slot.SimHandle) && !IsTeardownInProgress)
                {
                    SimMessages.RemoveRadiationEmitter(-1, slot.SimHandle);
                }
                slot.SimHandle = -1;
            }
        }

        public static float GetEmitDirectionDegrees(Orientation orientation)
        {
            switch (orientation)
            {
                case Orientation.R90:
                    return 270f; // down (ceiling mounted)
                case Orientation.R180:
                case Orientation.FlipH:
                    return 180f; // left (right-wall mounted)
                case Orientation.R270:
                    return 90f;  // up (floor mounted)
                default:
                    return 0f;   // right (left-wall mounted)
            }
        }

        public static bool CheckFourWayWallFoundation(int cell, Orientation orientation, Tag optionalFoundationForbiddenTag)
        {
            // In Neutral orientation the lamp faces right (+1, 0), so its mounting block is on the left (-1, 0).
            CellOffset anchorOffset = Rotatable.GetRotatedCellOffset(new CellOffset(-1, 0), orientation);
            int anchorCell = Grid.OffsetCell(cell, anchorOffset);
            if (!Grid.IsValidBuildingCell(anchorCell))
            {
                return false;
            }

            if (Grid.Solid[anchorCell])
            {
                return true;
            }

            GameObject buildingObj = Grid.Objects[anchorCell, (int)ObjectLayer.Building];
            if (buildingObj != null)
            {
                BuildingUnderConstruction buc = buildingObj.GetComponent<BuildingUnderConstruction>();
                if (buc != null
                    && buc.Def != null
                    && buc.Def.IsFoundation
                    && (!optionalFoundationForbiddenTag.IsValid || !buc.KPrefabID.HasTag(optionalFoundationForbiddenTag)))
                {
                    return true;
                }
            }

            return false;
        }

        private static void AttachVerticalFoundationListener(RadiationLight light)
        {
            GameScenePartitioner sp = TryGetScenePartitioner();
            if (light == null || light.gameObject == null || sp == null || GameComps.RequiresFoundations == null)
            {
                return;
            }

            Rotatable rot = light.GetComponent<Rotatable>();
            if (rot == null)
            {
                return;
            }

            Orientation orientation = rot.GetOrientation();
            if (orientation != Orientation.R90 && orientation != Orientation.R270)
            {
                return;
            }

            int id = light.gameObject.GetInstanceID();
            if (ExtraPartitionerEntries.ContainsKey(id))
            {
                return;
            }

            int baseCell = Grid.PosToCell(light.transform.GetPosition());
            CellOffset anchorOffset = Rotatable.GetRotatedCellOffset(new CellOffset(-1, 0), orientation);
            int anchorCell = Grid.OffsetCell(baseCell, anchorOffset);
            if (!Grid.IsValidCell(anchorCell))
            {
                return;
            }

            HandleVector<int>.Handle entry = sp.Add(
                "OniUtils.RadiationLightAnchor",
                light.gameObject,
                anchorCell,
                sp.solidChangedLayer,
                OnAnchorSolidChangedDelegate,
                light);
            ExtraPartitionerEntries[id] = entry;
        }

        private static void NotifyFoundationChanged(RadiationLight light)
        {
            if (light == null || light.gameObject == null || GameComps.RequiresFoundations == null || OnFoundationChangedMethod == null)
            {
                return;
            }

            HandleVector<int>.Handle h = GameComps.RequiresFoundations.GetHandle(light.gameObject);
            if (h.IsValid())
            {
                OnFoundationChangedMethod.Invoke(GameComps.RequiresFoundations, new object[] { h });
            }
        }
    }

    [HarmonyPatch(typeof(RadiationLightConfig), nameof(RadiationLightConfig.CreateBuildingDef))]
    public static class RadiationLightConfig_CreateBuildingDef_Patch
    {
        public static void Postfix(BuildingDef __result)
        {
            if (__result != null)
            {
                __result.PermittedRotations = PermittedRotations.R360;
            }
        }
    }

    [HarmonyPatch(typeof(RadiationLight), "OnSpawn")]
    public static class RadiationLight_OnSpawn_Patch
    {
        public static void Postfix(RadiationLight __instance)
        {
            RadiationLightEnhanced.RegisterLight(__instance);
        }
    }

    [HarmonyPatch(typeof(RadiationLight.StatesInstance), nameof(RadiationLight.StatesInstance.ToggleEmitter))]
    public static class RadiationLight_ToggleEmitter_Patch
    {
        public static void Postfix(RadiationLight.StatesInstance __instance, bool on)
        {
            RadiationLightEnhanced.SyncLightEmitters(__instance?.master, on);
        }
    }

    [HarmonyPatch(typeof(BuildingDef), nameof(BuildingDef.IsValidPlaceLocation), new[]
    {
        typeof(GameObject), typeof(int), typeof(Orientation), typeof(bool), typeof(string), typeof(bool)
    }, new[]
    {
        ArgumentType.Normal, ArgumentType.Normal, ArgumentType.Normal, ArgumentType.Normal, ArgumentType.Out, ArgumentType.Normal
    })]
    public static class BuildingDef_IsValidPlaceLocation_RadLightPatch
    {
        public static void Prefix(BuildingDef __instance, out bool __state)
        {
            if (__instance != null && __instance.PrefabID == RadiationLightConfig.ID)
            {
                RadiationLightEnhanced.EnterFourWayCheck(out __state);
                return;
            }

            __state = false;
        }

        public static void Finalizer(BuildingDef __instance, bool __state)
        {
            if (__instance != null && __instance.PrefabID == RadiationLightConfig.ID)
            {
                RadiationLightEnhanced.ExitFourWayCheck(__state);
            }
        }
    }

    [HarmonyPatch(typeof(BuildingDef), nameof(BuildingDef.IsValidBuildLocation), new[]
    {
        typeof(GameObject), typeof(int), typeof(Orientation), typeof(bool), typeof(string)
    }, new[]
    {
        ArgumentType.Normal, ArgumentType.Normal, ArgumentType.Normal, ArgumentType.Normal, ArgumentType.Out
    })]
    public static class BuildingDef_IsValidBuildLocation_RadLightPatch
    {
        public static void Prefix(BuildingDef __instance, out bool __state)
        {
            if (__instance != null && __instance.PrefabID == RadiationLightConfig.ID)
            {
                RadiationLightEnhanced.EnterFourWayCheck(out __state);
                return;
            }

            __state = false;
        }

        public static void Finalizer(BuildingDef __instance, bool __state)
        {
            if (__instance != null && __instance.PrefabID == RadiationLightConfig.ID)
            {
                RadiationLightEnhanced.ExitFourWayCheck(__state);
            }
        }
    }

    [HarmonyPatch(typeof(RequiresFoundation), "OnFoundationChanged")]
    public static class RequiresFoundation_OnFoundationChanged_RadLightPatch
    {
        public struct FoundationCheckState
        {
            public bool Prev;
            public bool Entered;
        }

        public static void Prefix(RequiresFoundation __instance, HandleVector<int>.Handle h, out FoundationCheckState __state)
        {
            __state = default;
            if (__instance == null || !h.IsValid())
            {
                return;
            }

            RequiresFoundation.Data data = __instance.GetData(h);
            if (data.go != null && data.go.GetComponent<RadiationLight>() != null)
            {
                RadiationLightEnhanced.EnterFourWayCheck(out bool prev);
                __state = new FoundationCheckState { Prev = prev, Entered = true };
            }
        }

        public static void Finalizer(FoundationCheckState __state)
        {
            if (__state.Entered)
            {
                RadiationLightEnhanced.ExitFourWayCheck(__state.Prev);
            }
        }
    }

    [HarmonyPatch(typeof(BuildingDef), nameof(BuildingDef.CheckFoundation), new[]
    {
        typeof(int), typeof(Orientation), typeof(BuildLocationRule), typeof(int), typeof(int), typeof(Tag), typeof(Tag)
    })]
    public static class BuildingDef_CheckFoundation_RadLightPatch
    {
        public static bool Prefix(
            int cell,
            Orientation orientation,
            BuildLocationRule location_rule,
            Tag optionalFoundationForbiddenTag,
            ref bool __result)
        {
            if (!RadiationLightEnhanced.IsFourWayCheckActive || location_rule != BuildLocationRule.OnWall)
            {
                return true;
            }

            __result = RadiationLightEnhanced.CheckFourWayWallFoundation(cell, orientation, optionalFoundationForbiddenTag);
            return false;
        }
    }

    [HarmonyPatch(typeof(BuildingConfigManager), nameof(BuildingConfigManager.RegisterBuilding))]
    public static class BuildingConfigManager_RegisterBuilding_RadLightRangePatch
    {
        public static void Postfix(IBuildingConfig config)
        {
            if (!(config is RadiationLightConfig))
            {
                return;
            }

            BuildingDef def = Assets.GetBuildingDef(RadiationLightConfig.ID);
            if (def == null)
            {
                return;
            }

            RadiationLightEnhanced.AttachRangeVisualizer(def.BuildingPreview);
            RadiationLightEnhanced.AttachRangeVisualizer(def.BuildingUnderConstruction);
            RadiationLightEnhanced.AttachRangeVisualizer(def.BuildingComplete);
        }
    }

    [HarmonyPatch(typeof(RangeVisualizerEffect), "RenderRangeVisualizer")]
    public static class RangeVisualizerEffect_RenderRangeVisualizer_RadLightPatch
    {
        public static bool Prefix(
            RangeVisualizerEffect __instance,
            RangeVisualizer rangeVisualizer,
            Vector2I pos,
            ref int visible_tile_count)
        {
            if (rangeVisualizer == null || rangeVisualizer.GetComponent<RadiationLightRangeMarker>() == null)
            {
                return true;
            }

            return !RadiationLightEnhanced.RenderTheoreticalRange(__instance, rangeVisualizer, pos, ref visible_tile_count);
        }
    }

    [HarmonyPatch(typeof(RangeVisualizerEffect), "OnDestroy")]
    public static class RangeVisualizerEffect_OnDestroy_RadLightPatch
    {
        public static void Postfix()
        {
            RadiationLightEnhanced.DestroyRangeTexture();
        }
    }
}
