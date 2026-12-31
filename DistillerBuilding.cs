using System;
using System.Collections.Generic;
using HarmonyLib;
using KSerialization;
using TUNING;
using UnityEngine;

namespace OniUtils
{
    public static class DistillerRegistry
    {
        public const string BuildingId = "OniUtils_Distiller";
        public const string AnimName = "oniutils_distiller_kanim";

        public static void RegisterStrings()
        {
            string prefix = "STRINGS.BUILDINGS.PREFABS." + BuildingId.ToUpperInvariant();
            Strings.Add(prefix + ".NAME", STRINGS.UI.FormatAsLink("蒸馏器", BuildingId.ToUpperInvariant()));
            Strings.Add(
                prefix + ".DESC",
                "加热混合液体，优先分离并排出低沸点气体组分。");
            Strings.Add(
                prefix + ".EFFECT",
                "以可调电力（320–4,096 瓦）向内部液体均匀供热，按沸点由低到高分批汽化。\n"
                + "气态产物不含病菌，经顶部管道排出；液态产物留存继续蒸馏，固态残渣落入底部抽屉。\n"
                + "与周围环境直接进行热交换。");
            Strings.Add("STRINGS.UI.UISIDESCREENS.ONIUTILS_DISTILLER.TITLE", "加热功率");
            Strings.Add("STRINGS.UI.UISIDESCREENS.ONIUTILS_DISTILLER.TOOLTIP", "设定运行功率（当前供热速率：{0}）");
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

            ModUtil.AddBuildingToPlanScreen(category, BuildingId, "organic", GermFilterRegistry.BuildingId, ModUtil.BuildingOrdering.After);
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

    public sealed class DistillerConfig : IBuildingConfig
    {
        public override BuildingDef CreateBuildingDef()
        {
            string anim = Assets.GetAnim(DistillerRegistry.AnimName) != null
                ? DistillerRegistry.AnimName
                : "waterpurifier_kanim";

            BuildingDef def = BuildingTemplates.CreateBuildingDef(
                DistillerRegistry.BuildingId,
                2,
                3,
                anim,
                100,
                30f,
                BUILDINGS.CONSTRUCTION_MASS_KG.TIER4,
                MATERIALS.REFINED_METALS,
                1600f,
                BuildLocationRule.OnFloor,
                BUILDINGS.DECOR.PENALTY.TIER1,
                NOISE_POLLUTION.NOISY.TIER2);

            def.RequiresPowerInput = true;
            def.EnergyConsumptionWhenActive = 960f;
            def.ExhaustKilowattsWhenActive = 0f;
            def.SelfHeatKilowattsWhenActive = 0f;
            // Native sim.dll owns all building <-> cell/tempshift-plate heat exchange.
            def.ThermalConductivity = 1f;
            def.PowerInputOffset = new CellOffset(0, 0);
            def.Floodable = false;
            def.Overheatable = true;
            def.OverheatTemperature = 398.15f; // Matches LiquidHeater base overheat (125 °C + material bonus)

            def.InputConduitType = ConduitType.Liquid;
            def.OutputConduitType = ConduitType.Gas;
            def.UtilityInputOffset = new CellOffset(0, 0);  // Bottom-left flange
            def.UtilityOutputOffset = new CellOffset(1, 2); // Top-right pipe
            def.PermittedRotations = PermittedRotations.FlipH;

            def.LogicInputPorts = LogicOperationalController.CreateSingleInputPortList(new CellOffset(1, 0));
            def.ViewMode = OverlayModes.LiquidConduits.ID;
            def.AudioCategory = "HollowMetal";

            GeneratedBuildings.RegisterWithOverlay(OverlayScreen.LiquidVentIDs, DistillerRegistry.BuildingId);
            GeneratedBuildings.RegisterWithOverlay(OverlayScreen.GasVentIDs, DistillerRegistry.BuildingId);
            return def;
        }

        public override void ConfigureBuildingTemplate(GameObject go, Tag prefab_tag)
        {
            go.GetComponent<KPrefabID>().AddTag(RoomConstraints.ConstraintTags.IndustrialMachinery);

            // Solid residue drawer ONLY (max 300 kg operational cap; 350 kg physical cap so final chunk fits).
            // allowItemRemoval + ignoreSourcePriority lets auto-sweepers/duplicants pull straight into
            // Conveyor Loaders / Storage Bins even when both share the default priority (5).
            Storage solidStorage = go.AddOrGet<Storage>();
            solidStorage.capacityKg = 350f;
            solidStorage.showInUI = true;
            solidStorage.allowItemRemoval = true;
            solidStorage.ignoreSourcePriority = true;
            solidStorage.fetchCategory = Storage.FetchCategory.GeneralStorage;
            solidStorage.SetDefaultStoredItemModifiers(Storage.StandardSealedStorage);

            go.AddOrGet<DropAllWorkable>();
            go.AddOrGet<CopyBuildingSettings>();
            go.AddOrGet<Distiller>();
            Prioritizable.AddRef(go);
            go.GetComponent<KPrefabID>().prefabInitFn += (GameObject inst) =>
            {
                EntityCellVisualizer vis = inst.GetComponent<EntityCellVisualizer>();
                if (vis != null)
                {
                    vis.AddPort(EntityCellVisualizer.Ports.HeatSource, default);
                }
            };
        }

        public override void DoPostConfigureComplete(GameObject go)
        {
            go.AddOrGet<LogicOperationalController>();
            go.GetComponent<KPrefabID>().AddTag(GameTags.OverlayBehindConduits);

            if (go.TryGetComponent<ConduitDispenser>(out ConduitDispenser dispenser) && dispenser != null)
            {
                UnityEngine.Object.DestroyImmediate(dispenser);
            }

            if (go.TryGetComponent<RequireInputs>(out RequireInputs requireInputs) && requireInputs != null)
            {
                requireInputs.requireConduitHasMass = false;
                requireInputs.SetRequirements(power: true, conduit: false);
                requireInputs.visualizeRequirements = RequireInputs.Requirements.AllPower;
            }
        }
    }

    /// <summary>
    /// Black-box batch distiller:
    ///   - Stores up to 10 kg of liquid in a FIFO queue of chunks (head chunk capped at 1.0 kg).
    ///   - Heats ONLY chunk #0 at 4,064 kDTU/s (matching LiquidHeater: 4,000 + 64 kDTU/s) for 960 W.
    ///   - Supports both vanilla high/lowTempTransitions and all custom chemical decompositions
    ///     (H2SO3, H2SO4, ChlorineWater, HCl(aq), NaOH(aq)).
    ///   - Gas products exit the top gas conduit (1 kg/s packet limit); multi-gas decompositions flush
    ///     via a tiny pending gas queue before boiling the next chunk.
    ///   - Liquid products stay in the internal queue for continued distillation.
    ///   - Solid products drop into the 300 kg Storage drawer (duplicant &amp; auto-sweeper accessible).
    ///   - Syncs building temperature to the weighted average temperature of internal liquid; any heat
    ///     lost to/gained from the environment via sim.dll is deducted from/added to chunk #0.
    /// </summary>
    [SerializationConfig(MemberSerialization.OptIn)]
    public class Distiller : KMonoBehaviour, ISim200ms, IGameObjectEffectDescriptor, ISaveLoadable, ISingleSliderControl
    {
        public const float MaxLiquidMassKg = 10f;
        public const float ChunkSizeKg = 1f;
        public const float MaxSolidMassKg = 300f;
        public const float MinPowerW = 320f;
        public const float DefaultPowerW = 960f;
        public const float MaxPowerW = 4096f;
        public const float BaseHeatingRateKWs = 4064f; // Matches LiquidHeater at 960 W (4000 exhaust + 64 self)
        public const float HeatKWsPerWatt = BaseHeatingRateKWs / DefaultPowerW;
        public const float BoilPreHeatOffsetK = 5f; // Heat all chunks uniformly to (boil - 5 K)
        public const float BoilOverheatOffsetK = 30f; // Boil active chunk up to (boil + 30 K)
        private const string HeaterSourceName = "蒸馏加热";
        private const float GasConduitMaxMassKg = 1f;
        private const float GasBlockDebounceSec = 1.5f;
        private const float Eps = 1e-4f;
        private const float MinTempK = 1f;
        private const float MaxTempK = 10000f;

        [Serializable]
        public struct MatterPacket
        {
            public int ElementHash;
            public float MassKg;
            public float TemperatureK;
            public byte DiseaseIdx;
            public int DiseaseCount;
        }

        private enum DistillerState
        {
            Idle,
            Heating,
            GasBlocked,
            SolidFull,
            Off
        }

        private static StatusItem statusItem;

        [MyCmpReq] private Building building = null;
        [MyCmpReq] private Operational operational = null;
        [MyCmpReq] private PrimaryElement primaryElement = null;
        [MyCmpReq] private Storage solidStorage = null;
        [MyCmpGet] private EnergyConsumer energyConsumer = null;
        [MyCmpGet] private KSelectable selectable = null;
        [MyCmpGet] private KBatchedAnimController animController = null;

        [Serialize] private List<MatterPacket> liquidQueue = new List<MatterPacket>();
        [Serialize] private List<MatterPacket> pendingGasQueue = new List<MatterPacket>();
        [Serialize] private float targetPowerW = DefaultPowerW;

        public float CurrentPowerW => Mathf.Clamp(targetPowerW > 0f ? targetPowerW : DefaultPowerW, MinPowerW, MaxPowerW);
        public float CurrentHeatingRateKWs => CurrentPowerW * HeatKWsPerWatt;

        public bool TryGetCorrosiveInfo(out AcidCorrosion.CorrosiveAgent agent, out float availKg, out float tempK)
        {
            agent = default;
            availKg = 0f;
            tempK = primaryElement != null ? primaryElement.Temperature : 293.15f;
            if (liquidQueue == null || liquidQueue.Count == 0)
            {
                return false;
            }

            int h2so4Hash = (int)SulfurChemistryElements.SulfuricAcidHash;
            int hclHash = (int)ChlorAlkaliElements.HydrochloricAcidHash;
            int naohHash = (int)ChlorAlkaliElements.SodiumHydroxideSolutionHash;
            float h2so4Mass = 0f;
            float hclMass = 0f;
            float naohMass = 0f;
            for (int i = 0; i < liquidQueue.Count; i++)
            {
                MatterPacket pkt = liquidQueue[i];
                if (pkt.ElementHash == h2so4Hash) h2so4Mass += pkt.MassKg;
                else if (pkt.ElementHash == hclHash) hclMass += pkt.MassKg;
                else if (pkt.ElementHash == naohHash) naohMass += pkt.MassKg;
            }

            if (h2so4Mass > Eps)
            {
                agent = AcidCorrosion.CorrosiveAgent.SulfuricAcid;
                availKg = h2so4Mass;
                return true;
            }
            if (hclMass > Eps)
            {
                agent = AcidCorrosion.CorrosiveAgent.HydrochloricAcid;
                availKg = hclMass;
                return true;
            }
            if (naohMass > Eps)
            {
                agent = AcidCorrosion.CorrosiveAgent.SodiumHydroxideSolution;
                availKg = naohMass;
                return true;
            }
            return false;
        }

        public void ConsumeCorrosiveMass(AcidCorrosion.CorrosiveAgent agent, float amountKg)
        {
            if (liquidQueue == null || amountKg <= Eps)
            {
                return;
            }
            int targetHash = agent == AcidCorrosion.CorrosiveAgent.SulfuricAcid
                ? (int)SulfurChemistryElements.SulfuricAcidHash
                : agent == AcidCorrosion.CorrosiveAgent.HydrochloricAcid
                    ? (int)ChlorAlkaliElements.HydrochloricAcidHash
                    : (int)ChlorAlkaliElements.SodiumHydroxideSolutionHash;
            float left = amountKg;
            for (int i = liquidQueue.Count - 1; i >= 0 && left > Eps; i--)
            {
                MatterPacket pkt = liquidQueue[i];
                if (pkt.ElementHash != targetHash)
                {
                    continue;
                }
                float take = Mathf.Min(pkt.MassKg, left);
                pkt.MassKg -= take;
                left -= take;
                if (pkt.MassKg <= Eps)
                {
                    liquidQueue.RemoveAt(i);
                }
                else
                {
                    liquidQueue[i] = pkt;
                }
            }
            lastSyncedLiquidCap = -1f;
        }

        private static readonly System.Action<object, object> OnCopySettingsDelegate =
            (component, data) => ((Distiller)component).OnCopySettings(data);

        private enum AnimPhase
        {
            None,
            Off,
            Idle,
            Working
        }

        private int liquidInCell = -1;
        private int gasOutCell = -1;
        private DistillerState state = DistillerState.Idle;
        private AnimPhase animPhase = AnimPhase.None;
        private bool isHeatingActive;
        private float consolidateTimer;
        private float gasBlockedSeconds;
        private float lastSyncedLiquidCap = -1f;
        private HandleVector<int>.Handle structureTempHandle = HandleVector<int>.InvalidHandle;

        protected override void OnPrefabInit()
        {
            base.OnPrefabInit();
            EnsureStatusItem();
            Subscribe(-905833192, OnCopySettingsDelegate, this);
        }

        private void OnCopySettings(object data)
        {
            if (data is GameObject sourceGo && sourceGo.TryGetComponent<Distiller>(out Distiller other) && other != null)
            {
                SetPowerW(other.CurrentPowerW);
            }
        }

        public void SetPowerW(float watts)
        {
            targetPowerW = Mathf.Clamp(Mathf.Round(watts), MinPowerW, MaxPowerW);
            if (energyConsumer != null)
            {
                energyConsumer.BaseWattageRating = targetPowerW;
            }
        }

        public string SliderTitleKey => "STRINGS.UI.UISIDESCREENS.ONIUTILS_DISTILLER.TITLE";
        public string SliderUnits => STRINGS.UI.UNITSUFFIXES.ELECTRICAL.WATT;
        public int SliderDecimalPlaces(int index) => 0;
        public float GetSliderMin(int index) => MinPowerW;
        public float GetSliderMax(int index) => MaxPowerW;
        public float GetSliderValue(int index) => CurrentPowerW;
        public void SetSliderValue(float value, int index) => SetPowerW(value);
        public string GetSliderTooltipKey(int index) => "STRINGS.UI.UISIDESCREENS.ONIUTILS_DISTILLER.TOOLTIP";
        string ISliderControl.GetSliderTooltip(int index) =>
            string.Format(Strings.Get("STRINGS.UI.UISIDESCREENS.ONIUTILS_DISTILLER.TOOLTIP"),
                GameUtil.GetFormattedHeatEnergyRate(CurrentHeatingRateKWs * 1000f));

        protected override void OnSpawn()
        {
            base.OnSpawn();
            if (liquidQueue == null) liquidQueue = new List<MatterPacket>();
            if (pendingGasQueue == null) pendingGasQueue = new List<MatterPacket>();

            liquidInCell = building.GetUtilityInputCell();
            gasOutCell = building.GetUtilityOutputCell();

            if (solidStorage != null)
            {
                solidStorage.allowItemRemoval = true;
                solidStorage.ignoreSourcePriority = true;
                if (solidStorage.items != null)
                {
                    for (int i = 0; i < solidStorage.items.Count; i++)
                    {
                        GameObject item = solidStorage.items[i];
                        if (item != null)
                        {
                            item.RemoveTag(GameTags.StoredPrivate);
                        }
                    }
                }
            }

            if (TryGetComponent<ConduitConsumer>(out ConduitConsumer consumer) && consumer != null)
            {
                consumer.isConsuming = false;
            }

            if (TryGetComponent<RequireInputs>(out RequireInputs requireInputs) && requireInputs != null)
            {
                requireInputs.requireConduitHasMass = false;
                requireInputs.SetRequirements(power: true, conduit: false);
                requireInputs.visualizeRequirements = RequireInputs.Requirements.AllPower;
            }

            // Initialize saved power rating (handles saves created before the slider existed)
            if (targetPowerW <= 0f)
            {
                targetPowerW = DefaultPowerW;
            }
            SetPowerW(targetPowerW);

            // Register handle for native sim.dll thermal bath & Heat Source display
            structureTempHandle = GameComps.StructureTemperatures.GetHandle(gameObject);

            // Keep all stored chunks aligned to the building's native sim.dll temperature
            SyncAllChunksToTemp(primaryElement.Temperature);

            if (selectable != null && statusItem != null)
            {
                selectable.SetStatusItem(Db.Get().StatusItemCategories.Main, statusItem, this);
            }

            state = operational != null && !operational.IsOperational ? DistillerState.Off : DistillerState.Idle;
            UpdateAnimState(force: true);
        }

        public void Sim200ms(float dt)
        {
            if (building == null || operational == null || primaryElement == null || solidStorage == null)
            {
                return;
            }

            // 1. Pull incoming liquid from input conduit (equilibrates into building thermal bath).
            float ignoredBathTemp = primaryElement.Temperature;
            PullLiquidInput(ref ignoredBathTemp);

            // 2. Auto-consolidate matching liquids every 1 second (packing full 1 kg chunks).
            consolidateTimer += dt;
            if (consolidateTimer >= 1f)
            {
                consolidateTimer = 0f;
                ConsolidateLiquidQueue();
            }

            // 3. Always attempt to flush any pending gas (from multi-gas decompositions) to the gas pipe.
            bool gasWaiting = FlushPendingGas();

            // 4. Check solid drawer cap (300 kg) and operational state.
            bool solidFull = solidStorage.MassStored() >= MaxSolidMassKg - Eps;
            if (!operational.IsOperational)
            {
                state = DistillerState.Off;
                SetHeatingActive(false);
            }
            else if (solidFull)
            {
                state = DistillerState.SolidFull;
                SetHeatingActive(false);
            }
            else if (gasWaiting)
            {
                // Normal 1-second conduit pacing resets gasBlockedSeconds on each emission;
                // only report GasBlocked if no pipe is connected or nothing moved for > 1.5 s.
                gasBlockedSeconds += dt;
                state = (!HasGasOutputConduit() || gasBlockedSeconds >= GasBlockDebounceSec)
                    ? DistillerState.GasBlocked
                    : DistillerState.Heating;
                SetHeatingActive(false);
            }
            else if (liquidQueue.Count == 0)
            {
                state = DistillerState.Idle;
                SetHeatingActive(false);
            }
            else
            {
                // 5. Uniformly heat bath to (boil - 5 K), boil lowest-boiling-point chunk (<= boil + 30 K),
                //    then pull new liquid before applying any leftover heat uniformly.
                ProcessHeating(dt);
            }

            // 6. Keep sim.dll effective thermal mass equal to (C_building + C_liquid) / SHC_building
            //    so ALL ambient conduction, cooling, and heating strictly conserve DTUs (no free heat).
            SyncEffectiveMassIfNeeded(primaryElement.Temperature);
            // 7. Keep every chunk synchronized to the single uniform bath temperature owned by sim.dll.
            SyncAllChunksToTemp(primaryElement.Temperature);
            // 8. Drive KAnim independently from debounced DistillerState so 1s gas pipe pacing
            //    does not repeatedly restart working_pre.
            UpdateAnimState(force: false);
        }

        private void UpdateAnimState(bool force)
        {
            if (animController == null)
            {
                return;
            }

            AnimPhase target = state == DistillerState.Off
                ? AnimPhase.Off
                : (state == DistillerState.Heating ? AnimPhase.Working : AnimPhase.Idle);

            if (!force && target == animPhase)
            {
                return;
            }

            AnimPhase prev = animPhase;
            animPhase = target;

            switch (target)
            {
                case AnimPhase.Off:
                    animController.Play("off", KAnim.PlayMode.Once);
                    break;
                case AnimPhase.Working:
                    animController.Play("working_pre", KAnim.PlayMode.Once);
                    animController.Queue("working_loop", KAnim.PlayMode.Loop);
                    break;
                case AnimPhase.Idle:
                default:
                    if (!force && prev == AnimPhase.Working)
                    {
                        animController.Play("working_pst", KAnim.PlayMode.Once);
                        animController.Queue("on", KAnim.PlayMode.Once);
                    }
                    else
                    {
                        animController.Play("on", KAnim.PlayMode.Once);
                    }
                    break;
            }
        }

        private void SetHeatingActive(bool active)
        {
            isHeatingActive = active;
            operational.SetActive(active);
        }

        private float GetBuildingHeatCap()
        {
            if (building == null || primaryElement == null || primaryElement.Element == null)
            {
                return 30f;
            }
            return Mathf.Max(0.1f, building.Def.MassForTemperatureModification * Mathf.Max(0.001f, primaryElement.Element.specificHeatCapacity));
        }

        private float GetTotalLiquidHeatCap()
        {
            float total = 0f;
            for (int i = 0; i < liquidQueue.Count; i++)
            {
                MatterPacket pkt = liquidQueue[i];
                if (pkt.MassKg <= Eps) continue;
                Element elem = ElementLoader.FindElementByHash((SimHashes)pkt.ElementHash);
                float shc = elem != null ? Mathf.Max(0.001f, elem.specificHeatCapacity) : 1f;
                total += pkt.MassKg * shc;
            }
            return total;
        }

        private float GetCombinedHeatCap()
        {
            return GetBuildingHeatCap() + GetTotalLiquidHeatCap();
        }

        /// <summary>
        /// Updates sim.dll's effective building mass to (m_building + C_liquid / SHC_building) so
        /// sim.dll conducts heat using the EXACT combined heat capacity (C_building + C_liquid).
        /// </summary>
        public void OverrideSimEffectiveMass(ref StructureTemperaturePayload payload, float tempK)
        {
            if (!Sim.IsValidHandle(payload.simHandleCopy) || !payload.enabled || payload.bypass)
            {
                return;
            }
            if (building == null || primaryElement == null || primaryElement.Element == null)
            {
                return;
            }

            float shcBuild = Mathf.Max(0.001f, primaryElement.Element.specificHeatCapacity);
            float liquidCap = GetTotalLiquidHeatCap();
            float effMass = building.Def.MassForTemperatureModification + liquidCap / shcBuild;
            float overheatTemp = payload.overheatable != null ? payload.overheatable.OverheatTemperature : MaxTempK;

            SimMessages.ModifyBuildingHeatExchange(
                payload.simHandleCopy,
                payload.GetExtents(),
                effMass,
                Mathf.Clamp(tempK, MinTempK, MaxTempK),
                building.Def.ThermalConductivity,
                overheatTemp,
                payload.OperatingKilowatts,
                primaryElement.Element.idx);

            lastSyncedLiquidCap = liquidCap;
        }

        private void SyncEffectiveMassIfNeeded(float tempK, bool force = false)
        {
            float liquidCap = GetTotalLiquidHeatCap();
            if (!force && lastSyncedLiquidCap >= 0f && Mathf.Abs(liquidCap - lastSyncedLiquidCap) <= 0.01f)
            {
                return;
            }

            if (!structureTempHandle.IsValid())
            {
                structureTempHandle = GameComps.StructureTemperatures.GetHandle(gameObject);
            }
            if (!structureTempHandle.IsValid()) return;

            StructureTemperaturePayload payload = GameComps.StructureTemperatures.GetPayload(structureTempHandle);
            if (!Sim.IsValidHandle(payload.simHandleCopy))
            {
                return;
            }

            OverrideSimEffectiveMass(ref payload, tempK);
        }

        /// <summary>
        /// Injects exact energy (kDTU) directly into the native sim.dll thermal bath.
        /// Because sim.dll's effective mass already equals (C_building + C_liquid) / SHC_building,
        /// no scaling factor is needed and DTUs are strictly conserved across both heating and cooling.
        /// </summary>
        private void InjectBathEnergy(float energyKDTU, bool reportAsHeater, float dt, float extraLiquidCap = 0f, float overrideTempK = -1f)
        {
            if (Mathf.Abs(energyKDTU) <= 1e-6f) return;

            if (!structureTempHandle.IsValid())
            {
                structureTempHandle = GameComps.StructureTemperatures.GetHandle(gameObject);
            }
            if (!structureTempHandle.IsValid()) return;

            if (reportAsHeater)
            {
                GameComps.StructureTemperatures.ProduceEnergy(structureTempHandle, energyKDTU, HeaterSourceName, Mathf.Max(0.05f, dt));
            }
            else
            {
                StructureTemperaturePayload payload = GameComps.StructureTemperatures.GetPayload(structureTempHandle);
                if (Sim.IsValidHandle(payload.simHandleCopy))
                {
                    // Ensure sim.dll sees the new combined mass before applying incoming liquid energy.
                    if (extraLiquidCap > 0f)
                    {
                        float shcBuild = Mathf.Max(0.001f, primaryElement.Element.specificHeatCapacity);
                        float newLiquidCap = GetTotalLiquidHeatCap() + extraLiquidCap;
                        float effMass = building.Def.MassForTemperatureModification + newLiquidCap / shcBuild;
                        float overheatTemp = payload.overheatable != null ? payload.overheatable.OverheatTemperature : MaxTempK;
                        float refTemp = overrideTempK > 0f ? overrideTempK : primaryElement.Temperature;
                        SimMessages.ModifyBuildingHeatExchange(
                            payload.simHandleCopy,
                            payload.GetExtents(),
                            effMass,
                            Mathf.Clamp(refTemp, MinTempK, MaxTempK),
                            building.Def.ThermalConductivity,
                            overheatTemp,
                            payload.OperatingKilowatts,
                            primaryElement.Element.idx);
                        lastSyncedLiquidCap = newLiquidCap;
                    }
                    SimMessages.ModifyBuildingEnergy(payload.simHandleCopy, energyKDTU, MinTempK, MaxTempK);
                }
                else
                {
                    float cTotal = GetCombinedHeatCap() + extraLiquidCap;
                    float baseT = overrideTempK > 0f ? overrideTempK : primaryElement.Temperature;
                    float nextT = Mathf.Clamp(baseT + energyKDTU / Mathf.Max(0.1f, cTotal), MinTempK, MaxTempK);
                    primaryElement.Temperature = nextT;
                }
            }
        }

        private void SyncAllChunksToTemp(float tempK)
        {
            float clamped = Mathf.Clamp(tempK, MinTempK, MaxTempK);
            for (int i = 0; i < liquidQueue.Count; i++)
            {
                MatterPacket pkt = liquidQueue[i];
                pkt.TemperatureK = clamped;
                liquidQueue[i] = pkt;
            }
        }

        private float GetTotalLiquidMass()
        {
            float total = 0f;
            for (int i = 0; i < liquidQueue.Count; i++)
            {
                total += liquidQueue[i].MassKg;
            }
            return total;
        }

        private float GetAverageLiquidTempK()
        {
            float totalCap = 0f;
            float weighted = 0f;
            for (int i = 0; i < liquidQueue.Count; i++)
            {
                MatterPacket pkt = liquidQueue[i];
                if (pkt.MassKg <= Eps) continue;
                Element elem = ElementLoader.FindElementByHash((SimHashes)pkt.ElementHash);
                float shc = elem != null ? Mathf.Max(0.001f, elem.specificHeatCapacity) : 1f;
                float cap = pkt.MassKg * shc;
                totalCap += cap;
                weighted += cap * pkt.TemperatureK;
            }
            return totalCap > 1e-6f ? Mathf.Clamp(weighted / totalCap, MinTempK, MaxTempK) : primaryElement.Temperature;
        }

        private void PullLiquidInput(ref float localBathTemp)
        {
            if (!Grid.IsValidCell(liquidInCell))
            {
                return;
            }

            float free = MaxLiquidMassKg - GetTotalLiquidMass();
            if (free <= Eps)
            {
                return;
            }

            ConduitFlow flow = Conduit.GetFlowManager(ConduitType.Liquid);
            if (flow == null)
            {
                return;
            }

            ConduitFlow.ConduitContents contents = flow.GetContents(liquidInCell);
            if (contents.element == SimHashes.Vacuum || contents.mass <= 0f)
            {
                return;
            }

            // Clear trace microgram packets (0 < mass <= Eps) so they never permanently stall the input pipe.
            if (contents.mass <= Eps)
            {
                flow.RemoveElement(liquidInCell, contents.mass);
                return;
            }

            Element elem = ElementLoader.FindElementByHash(contents.element);
            if (elem == null || !elem.IsLiquid)
            {
                return;
            }

            float take = Mathf.Min(contents.mass, free);
            ConduitFlow.ConduitContents taken = flow.RemoveElement(liquidInCell, take);
            if (contents.mass - take > 0f && contents.mass - take <= Eps)
            {
                flow.RemoveElement(liquidInCell, contents.mass - take);
            }
            if (taken.mass <= Eps)
            {
                return;
            }

            EnqueueLiquid(new MatterPacket
            {
                ElementHash = (int)taken.element,
                MassKg = taken.mass,
                TemperatureK = Mathf.Clamp(taken.temperature, MinTempK, MaxTempK),
                DiseaseIdx = taken.diseaseIdx,
                DiseaseCount = taken.diseaseCount
            }, ref localBathTemp);
        }

        private void EnqueueLiquid(MatterPacket incoming, ref float localBathTemp)
        {
            if (incoming.MassKg <= Eps) return;

            Element elem = ElementLoader.FindElementByHash((SimHashes)incoming.ElementHash);
            float shc = elem != null ? Mathf.Max(0.001f, elem.specificHeatCapacity) : 1f;

            // Equilibrate incoming liquid's thermal energy directly into the uniform sim.dll bath.
            float incomingCap = incoming.MassKg * shc;
            float dQIn = incomingCap * (incoming.TemperatureK - localBathTemp);
            float cTotalAfter = GetCombinedHeatCap() + incomingCap;
            InjectBathEnergy(dQIn, reportAsHeater: false, 0.2f, extraLiquidCap: incomingCap, overrideTempK: localBathTemp);
            localBathTemp = Mathf.Clamp(localBathTemp + dQIn / Mathf.Max(0.1f, cTotalAfter), MinTempK, MaxTempK);
            incoming.TemperatureK = localBathTemp;

            // Merge into tail chunk if same element and under 1 kg to keep queue compact.
            if (liquidQueue.Count > 0)
            {
                int lastIdx = liquidQueue.Count - 1;
                MatterPacket tail = liquidQueue[lastIdx];
                if (tail.ElementHash == incoming.ElementHash && tail.MassKg < ChunkSizeKg - Eps)
                {
                    float space = ChunkSizeKg - tail.MassKg;
                    float merge = Mathf.Min(space, incoming.MassKg);
                    float newMass = tail.MassKg + merge;
                    tail.TemperatureK = (tail.MassKg * shc * tail.TemperatureK + merge * shc * incoming.TemperatureK) / (newMass * shc);
                    int addDisease = incoming.DiseaseCount > 0 ? Mathf.RoundToInt(incoming.DiseaseCount * (merge / incoming.MassKg)) : 0;
                    MergeDisease(ref tail.DiseaseIdx, ref tail.DiseaseCount, incoming.DiseaseIdx, addDisease);
                    tail.MassKg = newMass;
                    liquidQueue[lastIdx] = tail;

                    incoming.DiseaseCount = Math.Max(0, incoming.DiseaseCount - addDisease);
                    incoming.MassKg -= merge;
                }
            }

            while (incoming.MassKg > Eps)
            {
                float slice = Mathf.Min(ChunkSizeKg, incoming.MassKg);
                int sliceDisease = incoming.DiseaseCount > 0 ? Mathf.RoundToInt(incoming.DiseaseCount * (slice / incoming.MassKg)) : 0;
                liquidQueue.Add(new MatterPacket
                {
                    ElementHash = incoming.ElementHash,
                    MassKg = slice,
                    TemperatureK = incoming.TemperatureK,
                    DiseaseIdx = sliceDisease > 0 ? incoming.DiseaseIdx : byte.MaxValue,
                    DiseaseCount = sliceDisease
                });
                incoming.DiseaseCount = Math.Max(0, incoming.DiseaseCount - sliceDisease);
                incoming.MassKg -= slice;
            }
        }

        private int FindActiveChunkIndex()
        {
            if (liquidQueue.Count == 0) return -1;

            int bestIdx = 0;
            float bestBoilK = float.PositiveInfinity;
            for (int i = 0; i < liquidQueue.Count; i++)
            {
                MatterPacket pkt = liquidQueue[i];
                if (pkt.MassKg <= Eps) continue;
                SimHashes hash = (SimHashes)pkt.ElementHash;
                Element elem = ElementLoader.FindElementByHash(hash);
                float boilK = elem != null ? GetBoilingTriggerTempK(hash, elem) : float.PositiveInfinity;
                // Strict '<' preserves queue order (closest to liquidQueue[0]) on boiling-point ties.
                if (boilK < bestBoilK)
                {
                    bestBoilK = boilK;
                    bestIdx = i;
                }
            }
            return bestIdx;
        }

        private void ConsolidateLiquidQueue()
        {
            if (liquidQueue.Count <= 1) return;

            var order = new List<int>();
            var groups = new Dictionary<int, List<MatterPacket>>();
            for (int i = 0; i < liquidQueue.Count; i++)
            {
                MatterPacket pkt = liquidQueue[i];
                if (pkt.MassKg <= Eps) continue;
                if (!groups.TryGetValue(pkt.ElementHash, out List<MatterPacket> list))
                {
                    list = new List<MatterPacket>();
                    groups[pkt.ElementHash] = list;
                    order.Add(pkt.ElementHash);
                }
                list.Add(pkt);
            }

            // Pack each element group at its first-appearance slot, hottest chunks first into 1.0 kg portions,
            // so heating progress on a nearly-boiling chunk is never diluted by newly arrived cool liquid.
            var result = new List<MatterPacket>(liquidQueue.Count);
            for (int oi = 0; oi < order.Count; oi++)
            {
                int hash = order[oi];
                List<MatterPacket> list = groups[hash];
                list.Sort((a, b) => b.TemperatureK.CompareTo(a.TemperatureK));

                float curMass = 0f;
                float curEnergy = 0f;
                byte curDIdx = byte.MaxValue;
                int curDCount = 0;

                for (int i = 0; i < list.Count; i++)
                {
                    MatterPacket src = list[i];
                    while (src.MassKg > Eps)
                    {
                        float space = ChunkSizeKg - curMass;
                        float take = Mathf.Min(space, src.MassKg);
                        int takeD = src.DiseaseCount > 0 ? Mathf.RoundToInt(src.DiseaseCount * (take / src.MassKg)) : 0;

                        curMass += take;
                        curEnergy += take * src.TemperatureK;
                        MergeDisease(ref curDIdx, ref curDCount, src.DiseaseIdx, takeD);

                        src.MassKg -= take;
                        src.DiseaseCount = Math.Max(0, src.DiseaseCount - takeD);

                        if (curMass >= ChunkSizeKg - Eps)
                        {
                            result.Add(new MatterPacket
                            {
                                ElementHash = hash,
                                MassKg = curMass,
                                TemperatureK = Mathf.Clamp(curEnergy / curMass, MinTempK, MaxTempK),
                                DiseaseIdx = curDCount > 0 ? curDIdx : byte.MaxValue,
                                DiseaseCount = curDCount
                            });
                            curMass = 0f;
                            curEnergy = 0f;
                            curDIdx = byte.MaxValue;
                            curDCount = 0;
                        }
                    }
                }

                if (curMass > Eps)
                {
                    result.Add(new MatterPacket
                    {
                        ElementHash = hash,
                        MassKg = curMass,
                        TemperatureK = Mathf.Clamp(curEnergy / curMass, MinTempK, MaxTempK),
                        DiseaseIdx = curDCount > 0 ? curDIdx : byte.MaxValue,
                        DiseaseCount = curDCount
                    });
                }
            }

            liquidQueue = result;
        }

        private void EnsureChunkSplit(int idx)
        {
            if (idx < 0 || idx >= liquidQueue.Count) return;

            MatterPacket chunk = liquidQueue[idx];
            if (chunk.MassKg <= ChunkSizeKg + Eps)
            {
                return;
            }

            float extraMass = chunk.MassKg - ChunkSizeKg;
            int extraDisease = chunk.DiseaseCount > 0 ? Mathf.RoundToInt(chunk.DiseaseCount * (extraMass / chunk.MassKg)) : 0;

            chunk.MassKg = ChunkSizeKg;
            chunk.DiseaseCount = Math.Max(0, chunk.DiseaseCount - extraDisease);
            liquidQueue[idx] = chunk;

            liquidQueue.Insert(idx + 1, new MatterPacket
            {
                ElementHash = chunk.ElementHash,
                MassKg = extraMass,
                TemperatureK = chunk.TemperatureK,
                DiseaseIdx = extraDisease > 0 ? chunk.DiseaseIdx : byte.MaxValue,
                DiseaseCount = extraDisease
            });
        }

        /// <summary>Returns true if gas remains waiting to be emitted.</summary>
        private bool FlushPendingGas()
        {
            if (pendingGasQueue.Count == 0)
            {
                return false;
            }

            if (!Grid.IsValidCell(gasOutCell))
            {
                return true;
            }

            ConduitFlow flow = Conduit.GetFlowManager(ConduitType.Gas);
            if (flow == null || !flow.HasConduit(gasOutCell))
            {
                return true;
            }

            MatterPacket pkt = pendingGasQueue[0];
            ConduitFlow.ConduitContents existing = flow.GetContents(gasOutCell);
            if (existing.element != SimHashes.Vacuum && existing.element != (SimHashes)pkt.ElementHash)
            {
                return true;
            }

            float free = GasConduitMaxMassKg - existing.mass;
            if (free <= Eps)
            {
                return true;
            }

            float emitMass = Mathf.Min(pkt.MassKg, free);
            // Distiller gas output is always germ-free.
            float added = flow.AddElement(gasOutCell, (SimHashes)pkt.ElementHash, emitMass, pkt.TemperatureK, byte.MaxValue, 0);
            if (added <= Eps)
            {
                return true;
            }

            pkt.MassKg -= added;
            pkt.DiseaseIdx = byte.MaxValue;
            pkt.DiseaseCount = 0;
            gasBlockedSeconds = 0f;
            if (pkt.MassKg <= Eps)
            {
                pendingGasQueue.RemoveAt(0);
            }
            else
            {
                pendingGasQueue[0] = pkt;
            }

            return pendingGasQueue.Count > 0;
        }

        private void ProcessHeating(float dt)
        {
            float energyBudget = CurrentHeatingRateKWs * dt;
            float totalHeaterInjected = 0f;
            bool didHeat = false;
            bool blockedByGas = false;
            float bathTemp = Mathf.Clamp(primaryElement.Temperature, MinTempK, MaxTempK);

            for (int iter = 0; iter < 8 && liquidQueue.Count > 0 && pendingGasQueue.Count == 0 && energyBudget > 1e-4f; iter++)
            {
                if (solidStorage.MassStored() >= MaxSolidMassKg - Eps)
                {
                    state = DistillerState.SolidFull;
                    break;
                }

                int activeIdx = FindActiveChunkIndex();
                if (activeIdx < 0)
                {
                    break;
                }

                EnsureChunkSplit(activeIdx);
                MatterPacket head = liquidQueue[activeIdx];
                SimHashes hash = (SimHashes)head.ElementHash;
                Element elem = ElementLoader.FindElementByHash(hash);
                if (elem == null || head.MassKg <= Eps)
                {
                    liquidQueue.RemoveAt(activeIdx);
                    continue;
                }

                // Freezing safety check if ambient room chilled the bath below freezing point
                if (bathTemp <= elem.lowTemp && elem.lowTempTransition != null && elem.lowTempTransition != elem)
                {
                    liquidQueue.RemoveAt(activeIdx);
                    EmitPhaseChangeProducts(head, elem.lowTempTransition,
                        elem.lowTempTransitionOreID != SimHashes.Vacuum && elem.lowTempTransitionOreMassConversion > 0f
                            ? ElementLoader.FindElementByHash(elem.lowTempTransitionOreID) : null,
                        elem.lowTempTransitionOreMassConversion, bathTemp, head.DiseaseIdx, head.DiseaseCount);
                    continue;
                }

                float boilTempK = GetBoilingTriggerTempK(hash, elem);
                float preHeatTargetK = Mathf.Max(MinTempK, boilTempK - BoilPreHeatOffsetK);
                float maxBoilTempK = boilTempK + BoilOverheatOffsetK;
                bool willEmitGas = WillTransitionEmitGas(hash, elem);

                // Phase 1: Uniformly heat the entire bath (building + all chunks) up to (boil - 5 K).
                if (bathTemp < preHeatTargetK - 1e-3f)
                {
                    float combinedCap = GetCombinedHeatCap();
                    float needUniform = (preHeatTargetK - bathTemp) * combinedCap;
                    float spend = Mathf.Min(energyBudget, needUniform);

                    totalHeaterInjected += spend;
                    energyBudget -= spend;
                    bathTemp = Mathf.Min(preHeatTargetK, bathTemp + spend / Mathf.Max(0.1f, combinedCap));
                    didHeat = true;
                }

                if (bathTemp < preHeatTargetK - 1e-3f)
                {
                    break;
                }

                // Phase 2: Boil the lowest-boiling-point chunk (capped at boil + 30 K; all products same temp).
                if (willEmitGas && !CanAcceptAnyGasOutput())
                {
                    blockedByGas = true;
                    break;
                }

                float chunkShc = Mathf.Max(0.001f, elem.specificHeatCapacity);
                float chunkCap = head.MassKg * chunkShc;
                float maxChunkHeat = Mathf.Max(0f, (maxBoilTempK - bathTemp) * chunkCap);
                float chunkSpend = Mathf.Min(energyBudget, maxChunkHeat);

                energyBudget -= chunkSpend;
                didHeat = true;
                // Excess energy used to superheat the emitted chunk leaves with the vapor/products
                // (never double-counted into the remaining bath!).
                float emitTempK = Mathf.Clamp(bathTemp + chunkSpend / Mathf.Max(1e-4f, chunkCap), boilTempK, maxBoilTempK);
                head.TemperatureK = emitTempK;

                liquidQueue.RemoveAt(activeIdx);
                if (!TryEmitCustomDecomposition(head, hash))
                {
                    Element ore = (elem.highTempTransitionOreID != SimHashes.Vacuum && elem.highTempTransitionOreMassConversion > 0f)
                        ? ElementLoader.FindElementByHash(elem.highTempTransitionOreID)
                        : null;
                    EmitPhaseChangeProducts(head, elem.highTempTransition, ore, elem.highTempTransitionOreMassConversion,
                        emitTempK, head.DiseaseIdx, head.DiseaseCount);
                }

                FlushPendingGas();

                // Phase 3: For any leftover heat after boiling, flush queued heater energy & updated mass
                // cleanly in FIFO order before pulling new incoming liquid into the bath.
                if (energyBudget > 1e-4f)
                {
                    if (totalHeaterInjected > 1e-5f)
                    {
                        InjectBathEnergy(totalHeaterInjected, reportAsHeater: true, dt);
                        totalHeaterInjected = 0f;
                    }
                    SyncEffectiveMassIfNeeded(bathTemp, force: true);
                    PullLiquidInput(ref bathTemp);
                    SyncAllChunksToTemp(bathTemp);
                }

                if (pendingGasQueue.Count > 0)
                {
                    blockedByGas = true;
                    break;
                }
            }

            if (totalHeaterInjected > 1e-5f)
            {
                InjectBathEnergy(totalHeaterInjected, reportAsHeater: true, dt);
            }

            if (state == DistillerState.SolidFull)
            {
                SetHeatingActive(didHeat);
            }
            else if (blockedByGas)
            {
                if (!didHeat)
                {
                    gasBlockedSeconds += dt;
                }
                state = (!HasGasOutputConduit() || gasBlockedSeconds >= GasBlockDebounceSec)
                    ? DistillerState.GasBlocked
                    : DistillerState.Heating;
                SetHeatingActive(didHeat);
            }
            else if (didHeat)
            {
                gasBlockedSeconds = 0f;
                state = DistillerState.Heating;
                SetHeatingActive(true);
            }
            else
            {
                gasBlockedSeconds = 0f;
                state = DistillerState.Idle;
                SetHeatingActive(false);
            }
        }

        private bool HasGasOutputConduit()
        {
            if (!Grid.IsValidCell(gasOutCell)) return false;
            ConduitFlow flow = Conduit.GetFlowManager(ConduitType.Gas);
            return flow != null && flow.HasConduit(gasOutCell);
        }

        private bool CanAcceptAnyGasOutput()
        {
            if (pendingGasQueue.Count > 0 || !Grid.IsValidCell(gasOutCell))
            {
                return false;
            }
            ConduitFlow flow = Conduit.GetFlowManager(ConduitType.Gas);
            if (flow == null || !flow.HasConduit(gasOutCell))
            {
                return false;
            }
            ConduitFlow.ConduitContents existing = flow.GetContents(gasOutCell);
            return existing.element == SimHashes.Vacuum || existing.mass < GasConduitMaxMassKg - Eps;
        }

        private static float GetBoilingTriggerTempK(SimHashes hash, Element elem)
        {
            if (hash == SulfurChemistryElements.SulfurousAcidHash) return SulfurChemistryElements.H2SO3DecompTempK;
            if (hash == SulfurChemistryElements.SulfuricAcidHash) return SulfurChemistryElements.H2SO4DecompTempK;
            if (hash == ChlorAlkaliElements.ChlorineWaterHash) return ChlorAlkaliElements.ChlorineWaterDecompTempK;
            if (hash == ChlorAlkaliElements.HydrochloricAcidHash) return ChlorAlkaliElements.HClDecompTempK;
            if (hash == ChlorAlkaliElements.SodiumHydroxideSolutionHash) return ChlorAlkaliElements.NaOHSolutionBoilTempK;
            if (hash == CalciumCarbonateElements.SodiumCarbonateSolutionHash) return CalciumCarbonateElements.Na2CO3SolutionBoilTempK;
            if (hash == NitrogenChemistryElements.SuspendedDirtyWaterHash) return NitrogenChemistryElements.SuspendedDirtyWaterBoilTempK;
            if (hash == NitrogenChemistryElements.AmmoniaWaterHash) return NitrogenChemistryElements.AmmoniaWaterDecompTempK;
            return elem.highTemp;
        }

        private static bool WillTransitionEmitGas(SimHashes hash, Element elem)
        {
            if (hash == SulfurChemistryElements.SulfurousAcidHash
                || hash == SulfurChemistryElements.SulfuricAcidHash
                || hash == ChlorAlkaliElements.ChlorineWaterHash
                || hash == ChlorAlkaliElements.HydrochloricAcidHash
                || hash == ChlorAlkaliElements.SodiumHydroxideSolutionHash
                || hash == CalciumCarbonateElements.SodiumCarbonateSolutionHash
                || hash == NitrogenChemistryElements.SuspendedDirtyWaterHash
                || hash == NitrogenChemistryElements.AmmoniaWaterHash)
            {
                return true;
            }
            if (elem.highTempTransition != null && elem.highTempTransition.IsGas)
            {
                return true;
            }
            if (elem.highTempTransitionOreID != SimHashes.Vacuum && elem.highTempTransitionOreMassConversion > 0f)
            {
                Element ore = ElementLoader.FindElementByHash(elem.highTempTransitionOreID);
                if (ore != null && ore.IsGas) return true;
            }
            return false;
        }

        private bool TryEmitCustomDecomposition(MatterPacket pkt, SimHashes hash)
        {
            float m = pkt.MassKg;
            float t = pkt.TemperatureK;

            if (hash == SulfurChemistryElements.SulfurousAcidHash)
            {
                float steamMass = m * SulfurChemistryReactions.H2SO3SteamFrac;
                float so2Mass = m - steamMass;
                QueueGas(SimHashes.Steam, steamMass, t, byte.MaxValue, 0);
                QueueGas(SulfurChemistryElements.SulfurDioxideHash, so2Mass, t, byte.MaxValue, 0);
                return true;
            }
            if (hash == SulfurChemistryElements.SulfuricAcidHash)
            {
                float so3Mass = m * SulfurChemistryReactions.H2SO4DecompSO3Frac;
                float steamMass = m - so3Mass;
                QueueGas(SulfurChemistryElements.SulfurTrioxideHash, so3Mass, t, byte.MaxValue, 0);
                QueueGas(SimHashes.Steam, steamMass, t, byte.MaxValue, 0);
                return true;
            }
            if (hash == ChlorAlkaliElements.ChlorineWaterHash)
            {
                float cl2Mass = m * ChlorAlkaliReactions.ClWaterCl2Frac;
                float waterMass = m - cl2Mass;
                QueueGas(SimHashes.ChlorineGas, cl2Mass, t, byte.MaxValue, 0);
                InsertLiquidAtHead(SimHashes.Water, waterMass, t, byte.MaxValue, 0);
                return true;
            }
            if (hash == ChlorAlkaliElements.HydrochloricAcidHash)
            {
                float hclMass = m * ChlorAlkaliElements.HClSolutionMassFrac;
                float steamMass = m - hclMass;
                QueueGas(ChlorAlkaliElements.HydrogenChlorideHash, hclMass, t, byte.MaxValue, 0);
                QueueGas(SimHashes.Steam, steamMass, t, byte.MaxValue, 0);
                return true;
            }
            if (hash == ChlorAlkaliElements.SodiumHydroxideSolutionHash)
            {
                float naohMass = m * ChlorAlkaliElements.NaOHSolutionMassFrac;
                float steamMass = m - naohMass;
                QueueGas(SimHashes.Steam, steamMass, t, byte.MaxValue, 0);
                StoreSolid(ChlorAlkaliElements.SodiumHydroxideHash, naohMass, t, byte.MaxValue, 0);
                return true;
            }
            if (hash == CalciumCarbonateElements.SodiumCarbonateSolutionHash)
            {
                float na2co3Mass = m * CalciumCarbonateElements.Na2CO3SolutionMassFrac;
                float steamMass = m - na2co3Mass;
                QueueGas(SimHashes.Steam, steamMass, t, byte.MaxValue, 0);
                StoreSolid(CalciumCarbonateElements.SodiumCarbonateHash, na2co3Mass, t, byte.MaxValue, 0);
                return true;
            }
            if (hash == NitrogenChemistryElements.SuspendedDirtyWaterHash)
            {
                float steamMass = m * NitrogenChemistryElements.SuspendedDirtyWaterSteamFrac;
                float ureaMass = m * NitrogenChemistryElements.SuspendedDirtyWaterUreaFrac;
                float dirtMass = Mathf.Max(0f, m - steamMass - ureaMass);
                QueueGas(SimHashes.Steam, steamMass, t, byte.MaxValue, 0);
                StoreSolid(NitrogenChemistryElements.UreaHash, ureaMass, t, byte.MaxValue, 0);
                StoreSolid(SimHashes.Dirt, dirtMass, t, byte.MaxValue, 0);
                return true;
            }
            if (hash == NitrogenChemistryElements.AmmoniaWaterHash)
            {
                float nh3Mass = m * NitrogenChemistryElements.AmmoniaWaterMassFrac;
                float steamMass = m - nh3Mass;
                QueueGas(NitrogenChemistryElements.AmmoniaHash, nh3Mass, t, byte.MaxValue, 0);
                QueueGas(SimHashes.Steam, steamMass, t, byte.MaxValue, 0);
                return true;
            }
            return false;
        }

        private void EmitPhaseChangeProducts(MatterPacket src, Element primary, Element ore, float oreFrac,
            float outTempK, byte dIdx, int dCount)
        {
            if (primary == null)
            {
                return;
            }

            float clampedOreFrac = (ore != null && oreFrac > 0f) ? Mathf.Clamp01(oreFrac) : 0f;
            float oreMass = src.MassKg * clampedOreFrac;
            float primaryMass = src.MassKg - oreMass;

            int oreDisease = (dCount > 0 && src.MassKg > Eps) ? Mathf.RoundToInt(dCount * clampedOreFrac) : 0;
            int primaryDisease = Math.Max(0, dCount - oreDisease);

            EmitSingleProduct(primary, primaryMass, outTempK, primaryDisease > 0 ? dIdx : byte.MaxValue, primaryDisease);
            if (ore != null && oreMass > Eps)
            {
                EmitSingleProduct(ore, oreMass, outTempK, oreDisease > 0 ? dIdx : byte.MaxValue, oreDisease);
            }
        }

        private void EmitSingleProduct(Element elem, float massKg, float tempK, byte dIdx, int dCount)
        {
            if (elem == null || massKg <= Eps) return;

            if (elem.IsGas)
            {
                QueueGas(elem.id, massKg, tempK, dIdx, dCount);
            }
            else if (elem.IsLiquid)
            {
                InsertLiquidAtHead(elem.id, massKg, tempK, dIdx, dCount);
            }
            else if (elem.IsSolid)
            {
                StoreSolid(elem.id, massKg, tempK, dIdx, dCount);
            }
        }

        private void QueueGas(SimHashes hash, float massKg, float tempK, byte dIdx, int dCount)
        {
            if (massKg <= Eps) return;

            for (int i = 0; i < pendingGasQueue.Count; i++)
            {
                MatterPacket existing = pendingGasQueue[i];
                if (existing.ElementHash == (int)hash)
                {
                    float newMass = existing.MassKg + massKg;
                    existing.TemperatureK = (existing.MassKg * existing.TemperatureK + massKg * tempK) / newMass;
                    existing.DiseaseIdx = byte.MaxValue;
                    existing.DiseaseCount = 0;
                    existing.MassKg = newMass;
                    pendingGasQueue[i] = existing;
                    return;
                }
            }

            pendingGasQueue.Add(new MatterPacket
            {
                ElementHash = (int)hash,
                MassKg = massKg,
                TemperatureK = Mathf.Clamp(tempK, MinTempK, MaxTempK),
                DiseaseIdx = byte.MaxValue,
                DiseaseCount = 0
            });
        }

        private void InsertLiquidAtHead(SimHashes hash, float massKg, float tempK, byte dIdx, int dCount)
        {
            if (massKg <= Eps) return;
            liquidQueue.Insert(0, new MatterPacket
            {
                ElementHash = (int)hash,
                MassKg = massKg,
                TemperatureK = Mathf.Clamp(tempK, MinTempK, MaxTempK),
                DiseaseIdx = dCount > 0 ? dIdx : byte.MaxValue,
                DiseaseCount = dCount
            });
        }

        private void StoreSolid(SimHashes hash, float massKg, float tempK, byte dIdx, int dCount)
        {
            if (massKg <= Eps) return;
            solidStorage.AddOre(hash, massKg, Mathf.Clamp(tempK, MinTempK, MaxTempK), dIdx, dCount, keep_zero_mass: false, do_disease_transfer: false);
        }

        private static void MergeDisease(ref byte dstIdx, ref int dstCount, byte srcIdx, int srcCount)
        {
            if (srcCount <= 0 || srcIdx == byte.MaxValue) return;
            if (dstCount <= 0 || dstIdx == byte.MaxValue)
            {
                dstIdx = srcIdx;
                dstCount = srcCount;
                return;
            }
            if (dstIdx == srcIdx)
            {
                dstCount += srcCount;
            }
            else if (srcCount > dstCount)
            {
                dstIdx = srcIdx;
                dstCount = srcCount;
            }
        }

        public void CollectDescriptors(GameObject go, List<Descriptor> descriptors)
        {
            if (descriptors == null) return;
            descriptors.Add(new Descriptor(
                "加热功率：320–4,096 瓦（1,355–17,340 千焦/秒）",
                "可在侧栏滑动调整运行功率，供热速率按比例线性变化。"));
            descriptors.Add(new Descriptor(
                "固态残渣上限：300 千克",
                "支持复制人清空与自动清扫器搬运，存满后停止运行。"));
        }

        public List<Descriptor> GetDescriptors(GameObject go)
        {
            var list = new List<Descriptor>(2);
            CollectDescriptors(go, list);
            return list;
        }

        private static void EnsureStatusItem()
        {
            if (statusItem != null) return;

            statusItem = new StatusItem(
                "OniUtils_DistillerStatus",
                "BUILDING",
                "",
                StatusItem.IconType.Info,
                NotificationType.Neutral,
                allow_multiples: false,
                OverlayModes.None.ID);

            statusItem.resolveStringCallback = (str, data) =>
            {
                Distiller d = data as Distiller;
                if (d == null) return str;

                switch (d.state)
                {
                    case DistillerState.Off:
                        return "已停用";
                    case DistillerState.SolidFull:
                        return "固态残渣已满（≥300 千克）";
                    case DistillerState.GasBlocked:
                        return "气体输出堵塞";
                    case DistillerState.Heating:
                        {
                            if (d.pendingGasQueue.Count > 0)
                            {
                                Element gel = ElementLoader.FindElementByHash((SimHashes)d.pendingGasQueue[0].ElementHash);
                                return $"正在蒸馏（排放 {(gel != null ? gel.name : "气体")}）";
                            }
                            int idx = d.FindActiveChunkIndex();
                            if (idx >= 0 && idx < d.liquidQueue.Count)
                            {
                                Element el = ElementLoader.FindElementByHash((SimHashes)d.liquidQueue[idx].ElementHash);
                                string name = el != null ? el.name : "?";
                                return $"正在蒸馏：{name}（{GameUtil.GetFormattedTemperature(d.liquidQueue[idx].TemperatureK)}）";
                            }
                            return "正在蒸馏";
                        }
                    default:
                        return d.liquidQueue.Count > 0 ? "待机中" : "等待液体输入";
                }
            };

            statusItem.resolveTooltipCallback = (str, data) =>
            {
                Distiller d = data as Distiller;
                if (d == null) return str;

                float totalMass = d.GetTotalLiquidMass();
                string avgTempStr = totalMass > Eps ? GameUtil.GetFormattedTemperature(d.GetAverageLiquidTempK()) : "—";
                string headInfo = "无";
                int activeIdx = d.FindActiveChunkIndex();
                if (activeIdx >= 0 && activeIdx < d.liquidQueue.Count)
                {
                    MatterPacket h = d.liquidQueue[activeIdx];
                    Element el = ElementLoader.FindElementByHash((SimHashes)h.ElementHash);
                    if (el != null)
                    {
                        float trig = GetBoilingTriggerTempK((SimHashes)h.ElementHash, el);
                        headInfo = $"#{activeIdx + 1} {el.name} {h.MassKg:F2} 千克 | 当前 {GameUtil.GetFormattedTemperature(h.TemperatureK)} / 目标 {GameUtil.GetFormattedTemperature(trig)}";
                    }
                }

                string pendingGasInfo = "无";
                if (d.pendingGasQueue.Count > 0)
                {
                    float gSum = 0f;
                    for (int i = 0; i < d.pendingGasQueue.Count; i++) gSum += d.pendingGasQueue[i].MassKg;
                    Element gel = ElementLoader.FindElementByHash((SimHashes)d.pendingGasQueue[0].ElementHash);
                    pendingGasInfo = $"{(gel != null ? gel.name : "?")} 等 {gSum:F2} 千克";
                }

                string queueLine = "";
                if (d.liquidQueue.Count > 0)
                {
                    var sb = new System.Text.StringBuilder();
                    for (int i = 0; i < d.liquidQueue.Count; i++)
                    {
                        if (i > 0) sb.Append("、");
                        MatterPacket p = d.liquidQueue[i];
                        Element pel = ElementLoader.FindElementByHash((SimHashes)p.ElementHash);
                        string pName = pel != null ? pel.name : "?";
                        if (i == activeIdx) sb.Append('[');
                        sb.Append(pName).Append(' ').Append(p.MassKg.ToString("0.##"));
                        if (i == activeIdx) sb.Append(']');
                    }
                    queueLine = $"\n微元队列：{sb}";
                }

                return $"功率设置：{d.CurrentPowerW:F0} 瓦（{GameUtil.GetFormattedHeatEnergyRate(d.CurrentHeatingRateKWs * 1000f)}）\n"
                    + $"当前加热微元：{headInfo}\n"
                    + $"内部液量：{totalMass:F2} / {MaxLiquidMassKg:F0} 千克（{d.liquidQueue.Count} 份，均温 {avgTempStr}）{queueLine}\n"
                    + $"待排气体：{pendingGasInfo}\n"
                    + $"固态残渣：{d.solidStorage.MassStored():F1} / {MaxSolidMassKg:F0} 千克";
            };
        }
    }

    [HarmonyPatch(typeof(GeneratedBuildings), nameof(GeneratedBuildings.LoadGeneratedBuildings))]
    public static class GeneratedBuildings_LoadGeneratedBuildings_DistillerPatch
    {
        public static void Postfix()
        {
            DistillerRegistry.RegisterInBuildMenu();
        }
    }

    [HarmonyPatch(typeof(Database.Techs), nameof(Database.Techs.Init))]
    public static class Techs_Init_DistillerPatch
    {
        public static void Postfix(Database.Techs __instance)
        {
            DistillerRegistry.RegisterInTechTree(__instance);
        }
    }

    [HarmonyPatch(typeof(StructureTemperatureComponents), "UpdateSimState")]
    public static class StructureTemperatureComponents_UpdateSimState_DistillerPatch
    {
        public static void Postfix(ref StructureTemperaturePayload payload)
        {
            if (payload.primaryElement != null
                && payload.primaryElement.TryGetComponent<Distiller>(out Distiller distiller)
                && distiller != null)
            {
                distiller.OverrideSimEffectiveMass(ref payload, payload.primaryElement.InternalTemperature);
            }
        }
    }
}
