using System.Collections.Generic;
using HarmonyLib;
using TUNING;
using UnityEngine;

namespace OniUtils
{
    public readonly struct ExtendedBridgeSpec
    {
        public readonly string Id;
        public readonly ConduitType Type;
        public readonly int MiddleSpan;
        public readonly int WidthInCells;
        public readonly float MassKg;
        public readonly string DisplayName;
        public readonly string Description;
        public readonly string Effect;

        public ExtendedBridgeSpec(
            string id,
            ConduitType type,
            int middleSpan,
            float massKg,
            string displayName,
            string description,
            string effect)
        {
            Id = id;
            Type = type;
            MiddleSpan = middleSpan;
            WidthInCells = middleSpan + 2;
            MassKg = massKg;
            DisplayName = displayName;
            Description = description;
            Effect = effect;
        }
    }

    public static class ExtendedConduitBridgeRegistry
    {
        public static readonly ExtendedBridgeSpec[] Specs =
        {
            CreateSpec("OniUtils_LiquidBridgeSpan2", ConduitType.Liquid, 2, 125f),
            CreateSpec("OniUtils_LiquidBridgeSpan3", ConduitType.Liquid, 3, 150f),
            CreateSpec("OniUtils_LiquidBridgeSpan4", ConduitType.Liquid, 4, 175f),
            CreateSpec("OniUtils_LiquidBridgeSpan5", ConduitType.Liquid, 5, 200f),
            CreateSpec("OniUtils_GasBridgeSpan2", ConduitType.Gas, 2, 75f),
            CreateSpec("OniUtils_GasBridgeSpan3", ConduitType.Gas, 3, 100f),
            CreateSpec("OniUtils_GasBridgeSpan4", ConduitType.Gas, 4, 125f),
            CreateSpec("OniUtils_GasBridgeSpan5", ConduitType.Gas, 5, 150f)
        };

        private static readonly Dictionary<string, ExtendedBridgeSpec> SpecById = BuildLookup();

        private static ExtendedBridgeSpec CreateSpec(string id, ConduitType type, int middleSpan, float massKg)
        {
            string typeName = type == ConduitType.Liquid ? "液体" : "气体";
            string pipingKey = type == ConduitType.Liquid ? "LIQUIDPIPING" : "GASPIPING";
            return new ExtendedBridgeSpec(
                id,
                type,
                middleSpan,
                massKg,
                STRINGS.UI.FormatAsLink($"{middleSpan}格{typeName}管桥", id.ToUpperInvariant()),
                "分离的管道系统有助于防止管道内容物混合造成的建筑损坏。",
                $"使一条{STRINGS.UI.FormatAsLink(typeName + "管道", pipingKey)}跨越中间 {middleSpan} 格的其他管道或建筑，且互不连通。\n\n可穿过墙和地面。");
        }

        private static Dictionary<string, ExtendedBridgeSpec> BuildLookup()
        {
            var dict = new Dictionary<string, ExtendedBridgeSpec>(Specs.Length);
            for (int i = 0; i < Specs.Length; i++)
            {
                dict[Specs[i].Id] = Specs[i];
            }
            return dict;
        }

        public static bool TryGetSpec(string prefabId, out ExtendedBridgeSpec spec)
        {
            if (string.IsNullOrEmpty(prefabId))
            {
                spec = default;
                return false;
            }
            return SpecById.TryGetValue(prefabId, out spec);
        }

        public static void RegisterStrings()
        {
            for (int i = 0; i < Specs.Length; i++)
            {
                ExtendedBridgeSpec spec = Specs[i];
                string prefix = "STRINGS.BUILDINGS.PREFABS." + spec.Id.ToUpperInvariant();
                Strings.Add(prefix + ".NAME", spec.DisplayName);
                Strings.Add(prefix + ".DESC", spec.Description);
                Strings.Add(prefix + ".EFFECT", spec.Effect);
            }
        }

        public static void RegisterInBuildMenu()
        {
            RegisterGroup(new HashedString("Plumbing"), "LiquidConduitBridge", ConduitType.Liquid);
            RegisterGroup(new HashedString("HVAC"), "GasConduitBridge", ConduitType.Gas);
        }

        private static void RegisterGroup(HashedString category, string anchorId, ConduitType conduitType)
        {
            int catIdx = BUILDINGS.PLANORDER.FindIndex(p => p.category == category);
            if (catIdx < 0)
            {
                return;
            }

            List<KeyValuePair<string, string>> entries = BUILDINGS.PLANORDER[catIdx].buildingAndSubcategoryData;
            string relativeId = anchorId;

            for (int i = 0; i < Specs.Length; i++)
            {
                ExtendedBridgeSpec spec = Specs[i];
                if (spec.Type != conduitType)
                {
                    continue;
                }

                bool alreadyInPlan = false;
                for (int j = 0; j < entries.Count; j++)
                {
                    if (entries[j].Key == spec.Id)
                    {
                        alreadyInPlan = true;
                        break;
                    }
                }

                if (!alreadyInPlan)
                {
                    ModUtil.AddBuildingToPlanScreen(category, spec.Id, "pipes", relativeId, ModUtil.BuildingOrdering.After);
                }

                BUILDINGS.PLANSUBCATEGORYSORTING[spec.Id] = "pipes";
                relativeId = spec.Id;
            }
        }

        public static void RegisterInTechTree(Database.Techs techs)
        {
            if (techs == null)
            {
                return;
            }

            AddToTech(techs.TryGet("LiquidPiping"), ConduitType.Liquid);
            AddToTech(techs.TryGet("GasPiping"), ConduitType.Gas);
        }

        private static void AddToTech(Tech tech, ConduitType conduitType)
        {
            if (tech == null)
            {
                return;
            }

            for (int i = 0; i < Specs.Length; i++)
            {
                ExtendedBridgeSpec spec = Specs[i];
                if (spec.Type == conduitType && !tech.unlockedItemIDs.Contains(spec.Id))
                {
                    tech.unlockedItemIDs.Add(spec.Id);
                }
            }
        }
    }

    public abstract class ExtendedConduitBridgeConfigBase : IBuildingConfig
    {
        public abstract string BridgeId { get; }
        public abstract ConduitType BridgeConduitType { get; }
        public abstract int MiddleSpan { get; }
        public abstract float MassKg { get; }

        protected int WidthInCells => MiddleSpan + 2;

        public override BuildingDef CreateBuildingDef()
        {
            bool isLiquid = BridgeConduitType == ConduitType.Liquid;
            string customAnim = $"oniutils_{(isLiquid ? "liquid" : "gas")}bridge_span{MiddleSpan}_kanim";
            string fallbackAnim = isLiquid ? "utilityliquidbridge_kanim" : "utilitygasbridge_kanim";
            string anim = Assets.GetAnim(customAnim) != null ? customAnim : fallbackAnim;

            BuildingDef def = BuildingTemplates.CreateBuildingDef(
                BridgeId,
                WidthInCells,
                1,
                anim,
                10,
                3f,
                new[] { MassKg },
                MATERIALS.RAW_MINERALS,
                1600f,
                BuildLocationRule.Conduit,
                BUILDINGS.DECOR.NONE,
                NOISE_POLLUTION.NONE);

            def.ObjectLayer = isLiquid ? ObjectLayer.LiquidConduitConnection : ObjectLayer.GasConduitConnection;
            def.SceneLayer = isLiquid ? Grid.SceneLayer.LiquidConduitBridges : Grid.SceneLayer.GasConduitBridges;
            def.InputConduitType = BridgeConduitType;
            def.OutputConduitType = BridgeConduitType;
            def.Floodable = false;
            def.Entombable = false;
            def.Overheatable = false;
            def.ViewMode = isLiquid ? OverlayModes.LiquidConduits.ID : OverlayModes.GasConduits.ID;
            def.AudioCategory = "Metal";
            def.AudioSize = "small";
            def.BaseTimeUntilRepair = -1f;
            def.PermittedRotations = PermittedRotations.R360;

            int minX = WidthInCells / 2 - WidthInCells + 1;
            int maxX = minX + WidthInCells - 1;
            def.UtilityInputOffset = new CellOffset(minX, 0);
            def.UtilityOutputOffset = new CellOffset(maxX, 0);

            GeneratedBuildings.RegisterWithOverlay(
                isLiquid ? OverlayScreen.LiquidVentIDs : OverlayScreen.GasVentIDs,
                BridgeId);

            return def;
        }

        public override void ConfigureBuildingTemplate(GameObject go, Tag prefab_tag)
        {
            GeneratedBuildings.MakeBuildingAlwaysOperational(go);
            BuildingConfigManager.Instance.IgnoreDefaultKComponent(typeof(RequiresFoundation), prefab_tag);
            go.AddOrGet<ConduitBridge>().type = BridgeConduitType;
        }

        public override void DoPostConfigureComplete(GameObject go)
        {
            DestroyIfPresent<RequireInputs>(go);
            DestroyIfPresent<ConduitConsumer>(go);
            DestroyIfPresent<ConduitDispenser>(go);
        }

        private static void DestroyIfPresent<T>(GameObject go) where T : Component
        {
            if (go != null && go.TryGetComponent<T>(out T comp) && comp != null)
            {
                UnityEngine.Object.DestroyImmediate(comp);
            }
        }
    }

    public sealed class LiquidConduitBridgeSpan2Config : ExtendedConduitBridgeConfigBase
    {
        public override string BridgeId => "OniUtils_LiquidBridgeSpan2";
        public override ConduitType BridgeConduitType => ConduitType.Liquid;
        public override int MiddleSpan => 2;
        public override float MassKg => 125f;
    }

    public sealed class LiquidConduitBridgeSpan3Config : ExtendedConduitBridgeConfigBase
    {
        public override string BridgeId => "OniUtils_LiquidBridgeSpan3";
        public override ConduitType BridgeConduitType => ConduitType.Liquid;
        public override int MiddleSpan => 3;
        public override float MassKg => 150f;
    }

    public sealed class LiquidConduitBridgeSpan4Config : ExtendedConduitBridgeConfigBase
    {
        public override string BridgeId => "OniUtils_LiquidBridgeSpan4";
        public override ConduitType BridgeConduitType => ConduitType.Liquid;
        public override int MiddleSpan => 4;
        public override float MassKg => 175f;
    }

    public sealed class LiquidConduitBridgeSpan5Config : ExtendedConduitBridgeConfigBase
    {
        public override string BridgeId => "OniUtils_LiquidBridgeSpan5";
        public override ConduitType BridgeConduitType => ConduitType.Liquid;
        public override int MiddleSpan => 5;
        public override float MassKg => 200f;
    }

    public sealed class GasConduitBridgeSpan2Config : ExtendedConduitBridgeConfigBase
    {
        public override string BridgeId => "OniUtils_GasBridgeSpan2";
        public override ConduitType BridgeConduitType => ConduitType.Gas;
        public override int MiddleSpan => 2;
        public override float MassKg => 75f;
    }

    public sealed class GasConduitBridgeSpan3Config : ExtendedConduitBridgeConfigBase
    {
        public override string BridgeId => "OniUtils_GasBridgeSpan3";
        public override ConduitType BridgeConduitType => ConduitType.Gas;
        public override int MiddleSpan => 3;
        public override float MassKg => 100f;
    }

    public sealed class GasConduitBridgeSpan4Config : ExtendedConduitBridgeConfigBase
    {
        public override string BridgeId => "OniUtils_GasBridgeSpan4";
        public override ConduitType BridgeConduitType => ConduitType.Gas;
        public override int MiddleSpan => 4;
        public override float MassKg => 125f;
    }

    public sealed class GasConduitBridgeSpan5Config : ExtendedConduitBridgeConfigBase
    {
        public override string BridgeId => "OniUtils_GasBridgeSpan5";
        public override ConduitType BridgeConduitType => ConduitType.Gas;
        public override int MiddleSpan => 5;
        public override float MassKg => 150f;
    }

    [HarmonyPatch(typeof(GeneratedBuildings), nameof(GeneratedBuildings.LoadGeneratedBuildings))]
    public static class GeneratedBuildings_LoadGeneratedBuildings_ExtendedBridgesPatch
    {
        public static void Postfix()
        {
            ExtendedConduitBridgeRegistry.RegisterInBuildMenu();
        }
    }

    [HarmonyPatch(typeof(Database.Techs), nameof(Database.Techs.Init))]
    public static class Techs_Init_ExtendedBridgesPatch
    {
        public static void Postfix(Database.Techs __instance)
        {
            ExtendedConduitBridgeRegistry.RegisterInTechTree(__instance);
        }
    }
}
