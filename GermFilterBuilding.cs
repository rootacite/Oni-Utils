using System;
using System.Collections.Generic;
using HarmonyLib;
using TUNING;
using UnityEngine;

namespace OniUtils
{
    public static class GermFilterRegistry
    {
        public const string BuildingId = "OniUtils_GermFilter";
        public const string AnimName = "oniutils_germfilter_kanim";

        public static void RegisterStrings()
        {
            string prefix = "STRINGS.BUILDINGS.PREFABS." + BuildingId.ToUpperInvariant();
            Strings.Add(prefix + ".NAME", STRINGS.UI.FormatAsLink("滤菌器", BuildingId.ToUpperInvariant()));
            Strings.Add(
                prefix + ".DESC",
                "从污染水中滤出病菌与干物质，并同水凝结为菌泥。内部干物质储满后，其余液体将直接流过。");
            Strings.Add(
                prefix + ".EFFECT",
                "提取" + STRINGS.UI.FormatAsLink("污染水", "DIRTYWATER")
                + "中的病菌与干物质，合成" + STRINGS.UI.FormatAsLink("菌泥", "SLIMEMOLD")
                + "并排出剩余的" + STRINGS.UI.FormatAsLink("水", "WATER") + "或污染水。");
        }

        public static void RegisterInBuildMenu()
        {
            HashedString category = new HashedString("Refining");
            int catIdx = BUILDINGS.PLANORDER.FindIndex(p => p.category == category);
            if (catIdx < 0)
            {
                return;
            }

            List<KeyValuePair<string, string>> entries = BUILDINGS.PLANORDER[catIdx].buildingAndSubcategoryData;
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].Key == BuildingId)
                {
                    BUILDINGS.PLANSUBCATEGORYSORTING[BuildingId] = "organic";
                    return;
                }
            }

            ModUtil.AddBuildingToPlanScreen(category, BuildingId, "organic", "AlgaeDistillery", ModUtil.BuildingOrdering.After);
            BUILDINGS.PLANSUBCATEGORYSORTING[BuildingId] = "organic";
        }

        public static void RegisterInTechTree(Database.Techs techs)
        {
            if (techs == null)
            {
                return;
            }

            Tech tech = techs.TryGet("Distillation");
            if (tech != null && !tech.unlockedItemIDs.Contains(BuildingId))
            {
                tech.unlockedItemIDs.Add(BuildingId);
            }
        }
    }

    public sealed class GermFilterConfig : IBuildingConfig
    {
        public override BuildingDef CreateBuildingDef()
        {
            string anim = Assets.GetAnim(GermFilterRegistry.AnimName) != null
                ? GermFilterRegistry.AnimName
                : "waterpurifier_kanim";

            BuildingDef def = BuildingTemplates.CreateBuildingDef(
                GermFilterRegistry.BuildingId,
                3,
                3,
                anim,
                100,
                30f,
                BUILDINGS.CONSTRUCTION_MASS_KG.TIER3,
                MATERIALS.ALL_METALS,
                1600f,
                BuildLocationRule.OnFloor,
                BUILDINGS.DECOR.PENALTY.TIER1,
                NOISE_POLLUTION.NOISY.TIER2);

            def.RequiresPowerInput = true;
            def.EnergyConsumptionWhenActive = 120f;
            def.ExhaustKilowattsWhenActive = 0f;
            def.SelfHeatKilowattsWhenActive = 2f;
            def.PowerInputOffset = new CellOffset(0, 0);

            def.InputConduitType = ConduitType.Liquid;
            def.OutputConduitType = ConduitType.Liquid;
            def.UtilityInputOffset = new CellOffset(-1, 0);
            def.UtilityOutputOffset = new CellOffset(1, 0);
            def.PermittedRotations = PermittedRotations.FlipH;

            def.LogicInputPorts = LogicOperationalController.CreateSingleInputPortList(new CellOffset(0, 1));
            def.ViewMode = OverlayModes.LiquidConduits.ID;
            def.AudioCategory = "HollowMetal";

            GeneratedBuildings.RegisterWithOverlay(OverlayScreen.LiquidVentIDs, GermFilterRegistry.BuildingId);
            return def;
        }

        public override void ConfigureBuildingTemplate(GameObject go, Tag prefab_tag)
        {
            go.GetComponent<KPrefabID>().AddTag(RoomConstraints.ConstraintTags.IndustrialMachinery);

            Storage storage = go.AddOrGet<Storage>();
            storage.capacityKg = 200f;
            storage.showInUI = true;
            storage.SetDefaultStoredItemModifiers(Storage.StandardSealedStorage);

            go.AddOrGet<GermFilter>();
            Prioritizable.AddRef(go);
        }

        public override void DoPostConfigureComplete(GameObject go)
        {
            go.AddOrGet<LogicOperationalController>();
            go.AddOrGetDef<PoweredActiveController.Def>().showWorkingStatus = true;
            go.GetComponent<KPrefabID>().AddTag(GameTags.OverlayBehindConduits);

            // Destroy auto-added ConduitDispenser; keep ConduitConsumer with isConsuming = false
            // (matching vanilla ElementFilter) so RequireInputs tracks pipe/power status natively.
            if (go.TryGetComponent<ConduitDispenser>(out ConduitDispenser dispenser) && dispenser != null)
            {
                UnityEngine.Object.DestroyImmediate(dispenser);
            }

            if (go.TryGetComponent<RequireInputs>(out RequireInputs requireInputs) && requireInputs != null)
            {
                // Never stall internal slime crafting when the liquid input pipe is empty or disconnected.
                requireInputs.requireConduitHasMass = false;
                requireInputs.SetRequirements(power: true, conduit: false);
                requireInputs.visualizeRequirements = RequireInputs.Requirements.AllPower;
            }
        }
    }

    /// <summary>
    /// Three-buffer germ filter ("水 + 干物质 + 生物病菌 -> 菌泥"):
    ///   - 1 kg SlimeMold = 2/3 kg Water + 1/3 kg Dry Matter + 5,000,000 biological germs (reverse of Algae Distiller).
    ///   - Polluted Water splits into 5% extractable Dry Matter and 95% Water.
    ///   - Internal capacities: Water 20 kg, Dry Matter 10 kg, Germs 150,000,000.
    ///   - Crafts SlimeMold at up to 1,500 g/s via ISim200ms independently of liquid conduit input
    ///     (drops 1 kg SlimeMold chunks whenever stored mass reaches 1 kg).
    ///   - Only absorbs biological germs (excludes RadiationSickness) from liquids at &gt;= 25,000 germs/kg.
    ///   - Extracts Dry Matter even without germs until the Dry Matter buffer is full, then passes Polluted Water through.
    ///   - Pure Water tops up the Water buffer and passes through when full; any other liquid passes straight through.
    /// </summary>
    [KSerialization.SerializationConfig(KSerialization.MemberSerialization.OptIn)]
    public class GermFilter : KMonoBehaviour, ISim200ms, IGameObjectEffectDescriptor, ISaveLoadable
    {
        public const float MaxInputRateKgPerSec = 1.0f;
        public const float MaxSlimeProductionKgPerSec = 1.5f;
        public const double DryMatterExtractRatio = 0.05;
        public const double WaterFractionInPollutedWater = 1.0 - DryMatterExtractRatio;
        public const double WaterPerKgSlime = 2.0 / 3.0;
        public const double DryMatterPerKgSlime = 1.0 / 3.0;
        public const long GermsPerKgSlime = 5_000_000L;
        public const float MinGermConcentrationPerKg = 25_000f;
        public const double MaxWaterKg = 20.0;
        public const double MaxDryMatterKg = 10.0;
        public const long MaxGermCount = 150_000_000L;
        public const float SlimeDropThresholdKg = 1f;
        private const float LiquidConduitMaxMassKg = 10f;
        private const float FallbackTempK = 293.15f;
        private const double Eps = 1e-6;
        private const double BufferSnapEps = 1e-5;
        private const float ConduitEps = 1e-5f;

        private static readonly Tag SlimeTag = SimHashes.SlimeMold.CreateTag();

        private enum FilterState
        {
            Idle,
            Filtering,
            Buffering,
            ExtractingDryMatter,
            LowConcentrationPassThrough,
            DryBufferFullPassThrough,
            WaterBufferFullPassThrough,
            WrongElementPassThrough,
            Blocked
        }

        private static StatusItem filterStatusItem;

        [MyCmpReq]
        private Building building = null;

        [MyCmpReq]
        private Operational operational = null;

        [MyCmpReq]
        private Storage storage = null;

        [MyCmpGet]
        private KSelectable selectable = null;

        [KSerialization.Serialize]
        private double waterKg;

        [KSerialization.Serialize]
        private double dryMatterKg;

        [KSerialization.Serialize]
        private long germCount;

        [KSerialization.Serialize]
        private byte germIdx = byte.MaxValue;

        [KSerialization.Serialize]
        private float lastTemperatureK = FallbackTempK;

        private int inputCell = -1;
        private int outputCell = -1;

        private FilterState liquidState = FilterState.Idle;
        private bool liquidActive;
        private bool craftingActive;
        private float lastConcentration;
        private SimHashes lastPassElement = SimHashes.Vacuum;

        protected override void OnPrefabInit()
        {
            base.OnPrefabInit();
            EnsureStatusItem();
        }

        protected override void OnSpawn()
        {
            base.OnSpawn();
            inputCell = building.GetUtilityInputCell();
            outputCell = building.GetUtilityOutputCell();

            if (TryGetComponent<ConduitConsumer>(out ConduitConsumer consumer) && consumer != null)
            {
                consumer.isConsuming = false;
            }

            if (TryGetComponent<RequireInputs>(out RequireInputs requireInputs) && requireInputs != null)
            {
                // Never stall internal slime crafting when the liquid input pipe is empty or disconnected.
                requireInputs.requireConduitHasMass = false;
                requireInputs.SetRequirements(power: true, conduit: false);
                requireInputs.visualizeRequirements = RequireInputs.Requirements.AllPower;
            }

            if (TryGetComponent<RequireOutputs>(out RequireOutputs requireOutputs) && requireOutputs != null)
            {
                requireOutputs.ignoreFullPipe = true;
            }

            if (Game.Instance != null && Game.Instance.liquidConduitFlow != null)
            {
                Game.Instance.liquidConduitFlow.AddConduitUpdater(OnConduitTick, ConduitFlowPriority.Default);
            }

            if (selectable != null && filterStatusItem != null)
            {
                selectable.SetStatusItem(Db.Get().StatusItemCategories.Main, filterStatusItem, this);
            }
        }

        protected override void OnCleanUp()
        {
            if (Game.Instance != null && Game.Instance.liquidConduitFlow != null)
            {
                Game.Instance.liquidConduitFlow.RemoveConduitUpdater(OnConduitTick);
            }
            base.OnCleanUp();
        }

        public void Sim200ms(float dt)
        {
            if (operational == null || !operational.IsOperational)
            {
                craftingActive = false;
                liquidActive = false;
                liquidState = FilterState.Idle;
                operational?.SetActive(false);
                return;
            }

            double maxCraftableKg = Math.Min(
                waterKg / WaterPerKgSlime,
                Math.Min(dryMatterKg / DryMatterPerKgSlime, germCount / (double)GermsPerKgSlime));
            double craftKg = Math.Min(maxCraftableKg, MaxSlimeProductionKgPerSec * dt);

            if (craftKg > Eps)
            {
                waterKg = Math.Max(0.0, waterKg - craftKg * WaterPerKgSlime);
                if (waterKg < Eps)
                {
                    waterKg = 0.0;
                }

                dryMatterKg = Math.Max(0.0, dryMatterKg - craftKg * DryMatterPerKgSlime);
                if (dryMatterKg < Eps)
                {
                    dryMatterKg = 0.0;
                }

                long germsToConsume = Math.Min(germCount, Math.Max(1L, (long)Math.Round(craftKg * GermsPerKgSlime)));
                germCount -= germsToConsume;
                if (germCount <= 0)
                {
                    germCount = 0;
                    germIdx = byte.MaxValue;
                }

                storage.AddOre(
                    SimHashes.SlimeMold,
                    (float)craftKg,
                    lastTemperatureK > 0f ? lastTemperatureK : FallbackTempK,
                    byte.MaxValue,
                    0,
                    keep_zero_mass: false,
                    do_disease_transfer: false);

                if (DiscoveredResources.Instance != null)
                {
                    Element slimeElem = ElementLoader.FindElementByHash(SimHashes.SlimeMold);
                    if (slimeElem != null)
                    {
                        DiscoveredResources.Instance.Discover(slimeElem.tag, slimeElem.materialCategory);
                    }
                }

                craftingActive = true;
            }
            else
            {
                craftingActive = false;
            }

            DropReadySlime();

            operational.SetActive(liquidActive || craftingActive);
        }

        private void OnConduitTick(float dt)
        {
            if (Game.Instance == null || Game.Instance.liquidConduitFlow == null)
            {
                return;
            }

            if (!operational.IsOperational)
            {
                liquidActive = false;
                craftingActive = false;
                liquidState = FilterState.Idle;
                operational.SetActive(false);
                return;
            }

            ConduitFlow flow = Game.Instance.liquidConduitFlow;
            ConduitFlow.ConduitContents inContents = flow.GetContents(inputCell);
            if (inContents.mass <= 0f)
            {
                liquidActive = false;
                liquidState = FilterState.Idle;
                operational.SetActive(craftingActive);
                return;
            }

            ConduitFlow.ConduitContents outContents = flow.GetContents(outputCell);
            float outSpace = Mathf.Max(0f, LiquidConduitMaxMassKg - outContents.mass);
            float concentration = inContents.diseaseCount / inContents.mass;
            lastConcentration = concentration;

            bool hasQualifyingGerms = BiologicalGermUtil.IsBiologicalGerm(inContents.diseaseIdx)
                && inContents.diseaseCount > 0
                && concentration >= MinGermConcentrationPerKg;

            double waterRoom = Math.Max(0.0, MaxWaterKg - waterKg);
            double dryRoom = Math.Max(0.0, MaxDryMatterKg - dryMatterKg);
            long germRoom = Math.Max(0L, MaxGermCount - germCount);

            if (inContents.element == SimHashes.DirtyWater)
            {
                HandleDirtyWater(flow, inContents, outContents, outSpace, hasQualifyingGerms, waterRoom, dryRoom, germRoom, dt);
            }
            else if (inContents.element == SimHashes.Water)
            {
                HandleCleanWater(flow, inContents, outContents, outSpace, hasQualifyingGerms, waterRoom, germRoom, dt);
            }
            else
            {
                HandlePassThrough(flow, inContents, outContents, outSpace, FilterState.WrongElementPassThrough, false);
            }

            operational.SetActive(liquidActive || craftingActive);
        }

        private void HandleDirtyWater(
            ConduitFlow flow,
            ConduitFlow.ConduitContents inContents,
            ConduitFlow.ConduitContents outContents,
            float outSpace,
            bool hasQualifyingGerms,
            double waterRoom,
            double dryRoom,
            long germRoom,
            float dt)
        {
            if (dryRoom <= BufferSnapEps)
            {
                dryMatterKg = MaxDryMatterKg;
                dryRoom = 0.0;
            }

            if (waterRoom <= BufferSnapEps)
            {
                waterKg = MaxWaterKg;
                waterRoom = 0.0;
            }

            // Case 1: Unified dry-matter extraction + water buffer top-up + excess clean Water output.
            if (dryRoom > 0.0)
            {
                double rateLimit = MaxInputRateKgPerSec * dt;
                double maxByDry = dryRoom / DryMatterExtractRatio;
                bool canOutputWater = (outContents.mass <= 0f || outContents.element == SimHashes.Water) && outSpace > ConduitEps;

                if (maxByDry < ConduitEps)
                {
                    dryMatterKg = MaxDryMatterKg;
                    dryRoom = 0.0;
                }
                else if (!canOutputWater && waterRoom <= 0.0)
                {
                    liquidActive = false;
                    liquidState = FilterState.Blocked;
                    return;
                }
                else
                {
                    double maxByWaterAndOut = canOutputWater
                        ? (waterRoom + outSpace) / WaterFractionInPollutedWater
                        : waterRoom / WaterFractionInPollutedWater;
                    double desiredTake = Math.Min(Math.Min(rateLimit, inContents.mass), Math.Min(maxByDry, maxByWaterAndOut));

                    if (desiredTake <= 0.0)
                    {
                        liquidActive = false;
                        liquidState = FilterState.Blocked;
                        return;
                    }

                    if (desiredTake < ConduitEps)
                    {
                        if (inContents.mass < ConduitEps)
                        {
                            desiredTake = inContents.mass;
                        }
                        else if (!canOutputWater)
                        {
                            waterKg = MaxWaterKg;
                            liquidActive = false;
                            liquidState = FilterState.Blocked;
                            return;
                        }
                    }

                    ConduitFlow.ConduitContents removed = flow.RemoveElement(inputCell, (float)desiredTake);
                    if (removed.mass <= 0f)
                    {
                        liquidActive = false;
                        liquidState = FilterState.Idle;
                        return;
                    }

                    double dryGain = removed.mass * DryMatterExtractRatio;
                    double waterProduced = removed.mass - dryGain;
                    double waterKeep = Math.Min(waterRoom, waterProduced);
                    float waterOut = (float)Math.Max(0.0, waterProduced - waterKeep);

                    BlendTemperature(waterKg + dryMatterKg, dryGain + waterKeep, removed.temperature);
                    dryMatterKg = Math.Min(MaxDryMatterKg, dryMatterKg + dryGain);
                    if (MaxDryMatterKg - dryMatterKg <= BufferSnapEps)
                    {
                        dryMatterKg = MaxDryMatterKg;
                    }

                    waterKg = Math.Min(MaxWaterKg, waterKg + waterKeep);
                    if (MaxWaterKg - waterKg <= BufferSnapEps)
                    {
                        waterKg = MaxWaterKg;
                    }

                    long absorbedGerms = 0;
                    if (hasQualifyingGerms && germRoom > 0)
                    {
                        absorbedGerms = Math.Min(removed.diseaseCount, germRoom);
                        if (absorbedGerms > 0)
                        {
                            AddGermsToBuffer(removed.diseaseIdx, absorbedGerms);
                        }
                    }

                    if (waterOut > 0f)
                    {
                        int outGerms = Math.Max(0, removed.diseaseCount - (int)absorbedGerms);
                        byte outGermIdx = outGerms > 0 ? removed.diseaseIdx : byte.MaxValue;
                        flow.AddElement(outputCell, SimHashes.Water, waterOut, removed.temperature, outGermIdx, outGerms);
                    }

                    if (absorbedGerms > 0)
                    {
                        liquidState = FilterState.Filtering;
                    }
                    else if (waterOut > ConduitEps)
                    {
                        liquidState = FilterState.ExtractingDryMatter;
                    }
                    else
                    {
                        liquidState = FilterState.Buffering;
                    }

                    liquidActive = true;
                    return;
                }
            }

            // Case 2: Dry matter buffer is full -> pass Polluted Water through (still absorbing qualifying germs if room exists).
            if ((outContents.mass > 0f && outContents.element != SimHashes.DirtyWater) || outSpace <= ConduitEps)
            {
                liquidActive = false;
                liquidState = FilterState.Blocked;
                return;
            }

            float passKg = Mathf.Min(inContents.mass, outSpace);
            if (passKg <= 0f)
            {
                liquidActive = false;
                liquidState = FilterState.Blocked;
                return;
            }

            ConduitFlow.ConduitContents passed = flow.RemoveElement(inputCell, passKg);
            if (passed.mass <= 0f)
            {
                liquidActive = false;
                liquidState = FilterState.Idle;
                return;
            }

            long germTaken = 0;
            if (hasQualifyingGerms && germRoom > 0)
            {
                germTaken = Math.Min(passed.diseaseCount, germRoom);
                if (germTaken > 0)
                {
                    AddGermsToBuffer(passed.diseaseIdx, germTaken);
                }
            }

            int remainingGerms = Math.Max(0, passed.diseaseCount - (int)germTaken);
            byte remainingGermIdx = remainingGerms > 0 ? passed.diseaseIdx : byte.MaxValue;
            flow.AddElement(outputCell, SimHashes.DirtyWater, passed.mass, passed.temperature, remainingGermIdx, remainingGerms);

            if (germTaken > 0)
            {
                liquidState = FilterState.Filtering;
                liquidActive = true;
            }
            else
            {
                liquidState = hasQualifyingGerms ? FilterState.DryBufferFullPassThrough : FilterState.LowConcentrationPassThrough;
                liquidActive = false;
            }
        }

        private void HandleCleanWater(
            ConduitFlow flow,
            ConduitFlow.ConduitContents inContents,
            ConduitFlow.ConduitContents outContents,
            float outSpace,
            bool hasQualifyingGerms,
            double waterRoom,
            long germRoom,
            float dt)
        {
            if (waterRoom <= BufferSnapEps)
            {
                waterKg = MaxWaterKg;
                waterRoom = 0.0;
            }

            if (waterRoom > 0.0)
            {
                if (waterRoom < ConduitEps)
                {
                    waterKg = MaxWaterKg;
                    waterRoom = 0.0;
                }
                else
                {
                    double rateLimit = MaxInputRateKgPerSec * dt;
                    bool canOutputWater = (outContents.mass <= 0f || outContents.element == SimHashes.Water) && outSpace > ConduitEps;
                    double absorbCap = Math.Min(rateLimit, waterRoom);
                    double desiredTake = canOutputWater
                        ? Math.Min(inContents.mass, absorbCap + outSpace)
                        : Math.Min(inContents.mass, absorbCap);

                    if (desiredTake <= 0.0)
                    {
                        liquidActive = false;
                        liquidState = FilterState.Blocked;
                        return;
                    }

                    ConduitFlow.ConduitContents removed = flow.RemoveElement(inputCell, (float)desiredTake);
                    if (removed.mass <= 0f)
                    {
                        liquidActive = false;
                        liquidState = FilterState.Idle;
                        return;
                    }

                    double waterKeep = Math.Min(waterRoom, removed.mass);
                    float waterOut = (float)Math.Max(0.0, removed.mass - waterKeep);

                    BlendTemperature(waterKg + dryMatterKg, waterKeep, removed.temperature);
                    waterKg = Math.Min(MaxWaterKg, waterKg + waterKeep);
                    if (MaxWaterKg - waterKg <= BufferSnapEps)
                    {
                        waterKg = MaxWaterKg;
                    }

                    long absorbedGerms = 0;
                    if (hasQualifyingGerms && germRoom > 0)
                    {
                        absorbedGerms = Math.Min(removed.diseaseCount, germRoom);
                        if (absorbedGerms > 0)
                        {
                            AddGermsToBuffer(removed.diseaseIdx, absorbedGerms);
                        }
                    }

                    if (waterOut > 0f)
                    {
                        int outGerms = Math.Max(0, removed.diseaseCount - (int)absorbedGerms);
                        byte outGermIdx = outGerms > 0 ? removed.diseaseIdx : byte.MaxValue;
                        flow.AddElement(outputCell, SimHashes.Water, waterOut, removed.temperature, outGermIdx, outGerms);
                    }

                    liquidState = absorbedGerms > 0 ? FilterState.Filtering : FilterState.Buffering;
                    liquidActive = true;
                    return;
                }
            }

            if ((outContents.mass > 0f && outContents.element != SimHashes.Water) || outSpace <= ConduitEps)
            {
                liquidActive = false;
                liquidState = FilterState.Blocked;
                return;
            }

            float passKg = Mathf.Min(inContents.mass, outSpace);
            if (passKg <= 0f)
            {
                liquidActive = false;
                liquidState = FilterState.Blocked;
                return;
            }

            ConduitFlow.ConduitContents passed = flow.RemoveElement(inputCell, passKg);
            if (passed.mass <= 0f)
            {
                liquidActive = false;
                liquidState = FilterState.Idle;
                return;
            }

            long germTaken = 0;
            if (hasQualifyingGerms && germRoom > 0)
            {
                germTaken = Math.Min(passed.diseaseCount, germRoom);
                if (germTaken > 0)
                {
                    AddGermsToBuffer(passed.diseaseIdx, germTaken);
                }
            }

            int remainingGerms = Math.Max(0, passed.diseaseCount - (int)germTaken);
            byte remainingGermIdx = remainingGerms > 0 ? passed.diseaseIdx : byte.MaxValue;
            flow.AddElement(outputCell, SimHashes.Water, passed.mass, passed.temperature, remainingGermIdx, remainingGerms);

            liquidState = germTaken > 0 ? FilterState.Filtering : FilterState.WaterBufferFullPassThrough;
            liquidActive = germTaken > 0;
        }

        private void HandlePassThrough(
            ConduitFlow flow,
            ConduitFlow.ConduitContents inContents,
            ConduitFlow.ConduitContents outContents,
            float outSpace,
            FilterState state,
            bool setActive)
        {
            if ((outContents.mass > 0f && outContents.element != inContents.element) || outSpace <= ConduitEps)
            {
                liquidActive = false;
                liquidState = FilterState.Blocked;
                return;
            }

            float passKg = Mathf.Min(inContents.mass, outSpace);
            if (passKg <= 0f)
            {
                liquidActive = false;
                liquidState = FilterState.Blocked;
                return;
            }

            ConduitFlow.ConduitContents passed = flow.RemoveElement(inputCell, passKg);
            if (passed.mass > 0f)
            {
                flow.AddElement(outputCell, passed.element, passed.mass, passed.temperature, passed.diseaseIdx, passed.diseaseCount);
                liquidState = state;
                lastPassElement = passed.element;
            }
            else
            {
                liquidState = FilterState.Idle;
            }

            liquidActive = setActive;
        }

        private void BlendTemperature(double currentMass, double addedMass, float addedTempK)
        {
            if (addedMass <= 0.0)
            {
                return;
            }

            float safeTemp = addedTempK > 0f ? addedTempK : FallbackTempK;
            double total = currentMass + addedMass;
            if (total <= 0.0)
            {
                lastTemperatureK = safeTemp;
                return;
            }

            lastTemperatureK = (float)((lastTemperatureK * currentMass + safeTemp * addedMass) / total);
        }

        private void AddGermsToBuffer(byte idx, long count)
        {
            if (count <= 0 || !BiologicalGermUtil.IsBiologicalGerm(idx))
            {
                return;
            }

            if (germCount <= 0 || !BiologicalGermUtil.IsBiologicalGerm(germIdx) || germIdx == idx)
            {
                germIdx = idx;
                germCount = Math.Min(MaxGermCount, germCount + count);
            }
            else if (count >= germCount)
            {
                germIdx = idx;
                germCount = Math.Min(MaxGermCount, germCount + count);
            }
            else
            {
                germCount = Math.Min(MaxGermCount, germCount + count);
            }
        }

        private void DropReadySlime()
        {
            if (storage != null && storage.GetMassAvailable(SlimeTag) >= SlimeDropThresholdKg)
            {
                CellOffset chuteCellOffset = building.GetRotatedOffset(new CellOffset(1, 0));
                Vector3 dropOffset = new Vector3(chuteCellOffset.x, 0.5f, 0f);
                while (storage.GetMassAvailable(SlimeTag) >= SlimeDropThresholdKg)
                {
                    storage.DropSome(
                        SlimeTag,
                        SlimeDropThresholdKg,
                        ventGas: false,
                        dumpLiquid: false,
                        dropOffset,
                        doDiseaseTransfer: false,
                        showInWorldNotification: true);
                }
            }
        }

        public void CollectDescriptors(GameObject go, List<Descriptor> descriptors)
        {
            if (descriptors == null)
            {
                return;
            }

            descriptors.Add(new Descriptor(
                "污染水 / 水：最高 1 千克/秒",
                "从污染水中提取 5% 干物质与 95% 水；水仅补充内部储水量。",
                Descriptor.DescriptorType.Requirement));
            descriptors.Add(new Descriptor(
                "菌泥：最高 1500 克/秒",
                "每产出 1 千克菌泥消耗 667 克水、333 克干物质与 500 万病菌，每满 1 千克排出；有存料时无需进液即可产出。",
                Descriptor.DescriptorType.Effect));
            descriptors.Add(new Descriptor(
                "最低病菌浓度：25,000 个/千克",
                "仅滤取达到此浓度的生物病菌（不含辐射）。",
                Descriptor.DescriptorType.Requirement));
            descriptors.Add(new Descriptor(
                "内部容量：水 20 千克 / 干物质 10 千克 / 病菌 1.5 亿",
                "干物质储满后，污染水将直接通过输出管道。",
                Descriptor.DescriptorType.Effect));
        }

        public List<Descriptor> GetDescriptors(GameObject go)
        {
            var list = new List<Descriptor>(4);
            CollectDescriptors(go, list);
            return list;
        }

        private static void EnsureStatusItem()
        {
            if (filterStatusItem != null)
            {
                return;
            }

            filterStatusItem = new StatusItem(
                "OniUtils_GermFilterStatus",
                "滤菌器状态",
                "当前储量与运行状态",
                "dash",
                StatusItem.IconType.Info,
                NotificationType.Neutral,
                allow_multiples: false,
                OverlayModes.LiquidConduits.ID,
                StatusItem.ALL_OVERLAYS,
                showWorldIcon: false,
                resolve_string_callback: (str, data) =>
                {
                    GermFilter gf = data as GermFilter;
                    if (gf == null)
                    {
                        return str;
                    }

                    if (gf.operational == null || !gf.operational.IsOperational)
                    {
                        return "已停用";
                    }

                    switch (gf.liquidState)
                    {
                        case FilterState.Blocked:
                            return "输出管道堵塞";
                        case FilterState.Filtering:
                            return $"正在过滤：{BiologicalGermUtil.GetGermDisplayName(gf.germIdx)}";
                        case FilterState.Buffering:
                            return "正在储液";
                        case FilterState.ExtractingDryMatter:
                            return "正在提取干物质";
                    }

                    if (gf.craftingActive)
                    {
                        return "正在合成菌泥";
                    }

                    switch (gf.liquidState)
                    {
                        case FilterState.LowConcentrationPassThrough:
                            return $"液体直接通过（浓度不足：{BiologicalGermUtil.FormatGermCount(gf.lastConcentration)} 个/千克）";
                        case FilterState.DryBufferFullPassThrough:
                            return "液体直接通过（干物质已满）";
                        case FilterState.WaterBufferFullPassThrough:
                            return "液体直接通过（储水已满）";
                        case FilterState.WrongElementPassThrough:
                            Element el = ElementLoader.FindElementByHash(gf.lastPassElement);
                            string name = el != null ? el.name : gf.lastPassElement.ToString();
                            return $"液体直接通过（{name}）";
                        default:
                            return "等待液体输入";
                    }
                });

            filterStatusItem.resolveTooltipCallback = (str, data) =>
            {
                GermFilter gf = data as GermFilter;
                if (gf == null)
                {
                    return str;
                }

                string germLabel = gf.germCount > 0 ? BiologicalGermUtil.GetGermDisplayName(gf.germIdx) : "无";
                return $"储水量：{gf.waterKg:F2} / {MaxWaterKg:F0} 千克\n"
                    + $"干物质：{gf.dryMatterKg:F2} / {MaxDryMatterKg:F0} 千克\n"
                    + $"病菌储量：{BiologicalGermUtil.FormatGermCount(gf.germCount)} / {BiologicalGermUtil.FormatGermCount(MaxGermCount)}（{germLabel}）\n"
                    + $"当前输入浓度：{BiologicalGermUtil.FormatGermCount(gf.lastConcentration)} 个/千克（最低 {BiologicalGermUtil.FormatGermCount(MinGermConcentrationPerKg)} 个/千克）";
            };
        }
    }

    [HarmonyPatch(typeof(GeneratedBuildings), nameof(GeneratedBuildings.LoadGeneratedBuildings))]
    public static class GeneratedBuildings_LoadGeneratedBuildings_GermFilterPatch
    {
        public static void Postfix()
        {
            GermFilterRegistry.RegisterInBuildMenu();
        }
    }

    [HarmonyPatch(typeof(Database.Techs), nameof(Database.Techs.Init))]
    public static class Techs_Init_GermFilterPatch
    {
        public static void Postfix(Database.Techs __instance)
        {
            GermFilterRegistry.RegisterInTechTree(__instance);
        }
    }
}
