using System;
using System.Collections.Generic;
using HarmonyLib;
using KSerialization;
using TUNING;
using UnityEngine;

namespace OniUtils
{
    public static class CondenserRegistry
    {
        public const string BuildingId = "OniUtils_Condenser";
        public const string AnimName = "oniutils_condenser_kanim";

        public static void RegisterStrings()
        {
            string prefix = "STRINGS.BUILDINGS.PREFABS." + BuildingId.ToUpperInvariant();
            Strings.Add(prefix + ".NAME", STRINGS.UI.FormatAsLink("冷凝器", BuildingId.ToUpperInvariant()));
            Strings.Add(
                prefix + ".DESC",
                "把飘来飘去的东西重新摁回管子里。");
            Strings.Add(
                prefix + ".EFFECT",
                "借助管道中的冷却液将输入的气体冷却至液态。\n\n"
                + "无需电力。");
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

            ModUtil.AddBuildingToPlanScreen(category, BuildingId, "organic", DistillerRegistry.BuildingId, ModUtil.BuildingOrdering.After);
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

    public sealed class CondenserConfig : IBuildingConfig
    {
        public static readonly ConduitPortInfo GasInputPort = new ConduitPortInfo(ConduitType.Gas, new CellOffset(-1, 1));
        public static readonly ConduitPortInfo ProductOutputPort = new ConduitPortInfo(ConduitType.Liquid, new CellOffset(1, 1));

        public override BuildingDef CreateBuildingDef()
        {
            string anim = Assets.GetAnim(CondenserRegistry.AnimName) != null
                ? CondenserRegistry.AnimName
                : "liquidconditioner_kanim";

            BuildingDef def = BuildingTemplates.CreateBuildingDef(
                CondenserRegistry.BuildingId,
                3,
                2,
                anim,
                100,
                30f,
                BUILDINGS.CONSTRUCTION_MASS_KG.TIER4,
                MATERIALS.REFINED_METALS,
                1600f,
                BuildLocationRule.OnFloor,
                BUILDINGS.DECOR.PENALTY.TIER1,
                NOISE_POLLUTION.NOISY.TIER1);

            def.RequiresPowerInput = false;
            def.ExhaustKilowattsWhenActive = 0f;
            def.SelfHeatKilowattsWhenActive = 0f;
            def.Floodable = false;
            // Built-in +350 °C overheat buffer (75 °C + 350 °C = 425 °C + material bonus).
            def.Overheatable = true;
            def.OverheatTemperature = 348.15f + 350f;

            // Bottom row: Coolant Liquid In (-1, 0) -> Coolant Liquid Out (1, 0)
            def.InputConduitType = ConduitType.Liquid;
            def.OutputConduitType = ConduitType.Liquid;
            def.UtilityInputOffset = new CellOffset(-1, 0);
            def.UtilityOutputOffset = new CellOffset(1, 0);
            def.PermittedRotations = PermittedRotations.FlipH;

            def.LogicInputPorts = LogicOperationalController.CreateSingleInputPortList(new CellOffset(0, 0));
            def.ViewMode = OverlayModes.LiquidConduits.ID;
            def.AudioCategory = "HollowMetal";

            GeneratedBuildings.RegisterWithOverlay(OverlayScreen.LiquidVentIDs, CondenserRegistry.BuildingId);
            GeneratedBuildings.RegisterWithOverlay(OverlayScreen.GasVentIDs, CondenserRegistry.BuildingId);
            return def;
        }

        private static void AttachSecondaryPorts(GameObject go)
        {
            ConduitSecondaryInput gasIn = go.AddComponent<ConduitSecondaryInput>();
            gasIn.portInfo = GasInputPort;

            ConduitSecondaryOutput prodOut = go.AddComponent<ConduitSecondaryOutput>();
            prodOut.portInfo = ProductOutputPort;
        }

        public override void DoPostConfigurePreview(BuildingDef def, GameObject go)
        {
            base.DoPostConfigurePreview(def, go);
            AttachSecondaryPorts(go);
        }

        public override void DoPostConfigureUnderConstruction(GameObject go)
        {
            base.DoPostConfigureUnderConstruction(go);
            AttachSecondaryPorts(go);
        }

        public override void ConfigureBuildingTemplate(GameObject go, Tag prefab_tag)
        {
            go.GetComponent<KPrefabID>().AddTag(RoomConstraints.ConstraintTags.IndustrialMachinery);
            go.AddOrGet<Condenser>();
            Prioritizable.AddRef(go);
        }

        public override void DoPostConfigureComplete(GameObject go)
        {
            go.AddOrGet<LogicOperationalController>();
            go.GetComponent<KPrefabID>().AddTag(GameTags.OverlayBehindConduits);
            AttachSecondaryPorts(go);

            // Destroy auto-added ConduitDispenser; disable auto-added ConduitConsumer (we drive all
            // 4 conduit ports directly via ConduitFlow, so leaving ConduitConsumer active hits null storage).
            if (go.TryGetComponent<ConduitDispenser>(out ConduitDispenser dispenser) && dispenser != null)
            {
                UnityEngine.Object.DestroyImmediate(dispenser);
            }
            if (go.TryGetComponent<ConduitConsumer>(out ConduitConsumer consumer) && consumer != null)
            {
                consumer.isConsuming = false;
            }
            if (go.TryGetComponent<RequireInputs>(out RequireInputs requireInputs) && requireInputs != null)
            {
                requireInputs.requireConduitHasMass = false;
                requireInputs.SetRequirements(power: false, conduit: false);
                requireInputs.visualizeRequirements = RequireInputs.Requirements.None;
            }
        }
    }

    /// <summary>
    /// Passive 4-port gas condenser:
    ///   - Bottom-left / bottom-right: Coolant Liquid In / Out (accepts any liquid, max 100 kg internal buffer,
    ///     throughput 10 kg/s in &amp; out so the coolant line never stalls once buffer reaches 100 kg).
    ///   - Top-left: Gas In (buffers up to 1 kg of a single gas).
    ///   - Top-right: Product Liquid Out (condenses internal gas to liquid at (lowTemp - 10 K) whenever
    ///     transferring ALL required cooling heat to the buffered coolant still leaves coolant &lt; (lowTemp - 10 K)).
    ///   - Does not prevent coolant boiling; overheated coolant flashes/bursts pipes natively via sim.dll.
    /// </summary>
    [SerializationConfig(MemberSerialization.OptIn)]
    public class Condenser : KMonoBehaviour, IGameObjectEffectDescriptor, ISaveLoadable
    {
        public const float MaxCoolantMassKg = 100f;
        public const float CoolantFlowRateKg = 10f;
        public const float MaxGasMassKg = 1f;
        public const float SubcoolOffsetK = 10f;
        private const float Eps = 1e-4f;
        private const float MinTempK = 1f;
        private const float IdleDebounceSec = 1.5f;

        private enum AnimPhase
        {
            None,
            Off,
            Idle,
            Working
        }

        private enum CondenserState
        {
            Idle,
            Condensing,
            WaitingGas,
            WaitingCoolant,
            CoolantTooWarm,
            ProductBlocked,
            Off
        }

        private static StatusItem statusItem;

        [MyCmpReq] private Building building = null;
        [MyCmpReq] private Operational operational = null;
        [MyCmpGet] private KSelectable selectable = null;
        [MyCmpGet] private KBatchedAnimController animController = null;

        [Serialize] private int coolantHash = (int)SimHashes.Vacuum;
        [Serialize] private float coolantMassKg;
        [Serialize] private float coolantTempK = 293.15f;
        [Serialize] private byte coolantDiseaseIdx = byte.MaxValue;
        [Serialize] private int coolantDiseaseCount;

        [Serialize] private int gasHash = (int)SimHashes.Vacuum;
        [Serialize] private float gasMassKg;
        [Serialize] private float gasTempK = 293.15f;
        [Serialize] private byte gasDiseaseIdx = byte.MaxValue;
        [Serialize] private int gasDiseaseCount;

        private int coolantInCell = -1;
        private int coolantOutCell = -1;

        public bool TryGetCorrosiveCoolantInfo(out AcidCorrosion.CorrosiveAgent agent, out float availKg, out float tempK)
        {
            agent = default;
            availKg = 0f;
            tempK = coolantTempK;
            if (coolantMassKg <= Eps)
            {
                return false;
            }
            if (coolantHash == (int)SulfurChemistryElements.SulfuricAcidHash)
            {
                agent = AcidCorrosion.CorrosiveAgent.SulfuricAcid;
                availKg = coolantMassKg;
                return true;
            }
            if (coolantHash == (int)ChlorAlkaliElements.HydrochloricAcidHash)
            {
                agent = AcidCorrosion.CorrosiveAgent.HydrochloricAcid;
                availKg = coolantMassKg;
                return true;
            }
            if (coolantHash == (int)ChlorAlkaliElements.SodiumHydroxideSolutionHash)
            {
                agent = AcidCorrosion.CorrosiveAgent.SodiumHydroxideSolution;
                availKg = coolantMassKg;
                return true;
            }
            return false;
        }

        public void ConsumeAcidCoolant(float amountKg)
        {
            if (coolantMassKg <= Eps || amountKg <= Eps)
            {
                return;
            }
            float take = Mathf.Min(coolantMassKg, amountKg);
            float ratio = take / coolantMassKg;
            coolantMassKg -= take;
            coolantDiseaseCount = Mathf.Max(0, Mathf.RoundToInt(coolantDiseaseCount * (1f - ratio)));
            if (coolantMassKg <= Eps)
            {
                coolantMassKg = 0f;
                coolantHash = (int)SimHashes.Vacuum;
                coolantDiseaseIdx = byte.MaxValue;
                coolantDiseaseCount = 0;
            }
        }
        private int gasInCell = -1;
        private int productOutCell = -1;

        private FlowUtilityNetwork.NetworkItem gasInNetworkItem;
        private FlowUtilityNetwork.NetworkItem productOutNetworkItem;
        private bool updaterRegistered;
        private CondenserState state = CondenserState.Idle;
        private AnimPhase animPhase = AnimPhase.None;
        private float idleHoldSeconds;
        private float lastReleaseHeatKDTU;
        private float lastPredictedCoolantTempK;
        private float lastTargetTempK;

        protected override void OnPrefabInit()
        {
            base.OnPrefabInit();
            EnsureStatusItem();
        }

        protected override void OnSpawn()
        {
            base.OnSpawn();
            coolantInCell = building.GetUtilityInputCell();
            coolantOutCell = building.GetUtilityOutputCell();

            int origin = Grid.PosToCell(transform.GetPosition());
            gasInCell = Grid.OffsetCell(origin, building.GetRotatedOffset(CondenserConfig.GasInputPort.offset));
            productOutCell = Grid.OffsetCell(origin, building.GetRotatedOffset(CondenserConfig.ProductOutputPort.offset));

            gasInNetworkItem = new FlowUtilityNetwork.NetworkItem(ConduitType.Gas, Endpoint.Sink, gasInCell, gameObject);
            Conduit.GetNetworkManager(ConduitType.Gas).AddToNetworks(gasInCell, gasInNetworkItem, is_endpoint: true);

            productOutNetworkItem = new FlowUtilityNetwork.NetworkItem(ConduitType.Liquid, Endpoint.Source, productOutCell, gameObject);
            Conduit.GetNetworkManager(ConduitType.Liquid).AddToNetworks(productOutCell, productOutNetworkItem, is_endpoint: true);

            if (TryGetComponent<ConduitConsumer>(out ConduitConsumer consumer) && consumer != null)
            {
                consumer.isConsuming = false;
            }
            if (TryGetComponent<ConduitDispenser>(out ConduitDispenser dispenser) && dispenser != null)
            {
                dispenser.enabled = false;
            }
            if (TryGetComponent<RequireInputs>(out RequireInputs requireInputs) && requireInputs != null)
            {
                requireInputs.requireConduitHasMass = false;
                requireInputs.SetRequirements(power: false, conduit: false);
                requireInputs.visualizeRequirements = RequireInputs.Requirements.None;
            }

            ConduitFlow liquidFlow = Conduit.GetFlowManager(ConduitType.Liquid);
            if (liquidFlow != null)
            {
                liquidFlow.AddConduitUpdater(OnConduitTick);
                updaterRegistered = true;
            }

            if (selectable != null && statusItem != null)
            {
                selectable.SetStatusItem(Db.Get().StatusItemCategories.Main, statusItem, this);
            }

            state = operational != null && !operational.IsOperational ? CondenserState.Off : CondenserState.Idle;
            UpdateAnimState(0f, force: true);
        }

        protected override void OnCleanUp()
        {
            if (updaterRegistered)
            {
                ConduitFlow liquidFlow = Conduit.GetFlowManager(ConduitType.Liquid);
                if (liquidFlow != null)
                {
                    liquidFlow.RemoveConduitUpdater(OnConduitTick);
                }
                updaterRegistered = false;
            }

            if (gasInNetworkItem != null)
            {
                Conduit.GetNetworkManager(ConduitType.Gas).RemoveFromNetworks(gasInNetworkItem.Cell, gasInNetworkItem, is_endpoint: true);
                gasInNetworkItem = null;
            }

            if (productOutNetworkItem != null)
            {
                Conduit.GetNetworkManager(ConduitType.Liquid).RemoveFromNetworks(productOutNetworkItem.Cell, productOutNetworkItem, is_endpoint: true);
                productOutNetworkItem = null;
            }

            base.OnCleanUp();
        }

        private void OnConduitTick(float dt)
        {
            if (building == null)
            {
                return;
            }

            ConduitFlow liquidFlow = Conduit.GetFlowManager(ConduitType.Liquid);
            ConduitFlow gasFlow = Conduit.GetFlowManager(ConduitType.Gas);
            if (liquidFlow == null || gasFlow == null)
            {
                return;
            }

            // 1. Always circulate coolant (up to 10 kg/s in, 10 kg/s out, dynamic hold up to 100 kg).
            UpdateCoolantLoop(liquidFlow);

            // 2. Always accept up to 1 kg of gas into internal buffer.
            PullGasInput(gasFlow);

            // 3. Attempt condensation when operational (or automation green).
            if (operational != null && !operational.IsOperational)
            {
                state = CondenserState.Off;
                UpdateAnimState(dt, force: false);
                return;
            }

            TryCondenseGas(liquidFlow);
            UpdateAnimState(dt, force: false);
        }

        private void UpdateAnimState(float dt, bool force)
        {
            if (animController == null)
            {
                return;
            }

            AnimPhase target;
            if (state == CondenserState.Off)
            {
                idleHoldSeconds = 0f;
                target = AnimPhase.Off;
            }
            else if (state == CondenserState.Condensing)
            {
                idleHoldSeconds = 0f;
                target = AnimPhase.Working;
            }
            else if (!force && animPhase == AnimPhase.Working)
            {
                // Debounce brief conduit delivery gaps so working_pre does not keep restarting
                idleHoldSeconds += dt;
                target = idleHoldSeconds < IdleDebounceSec ? AnimPhase.Working : AnimPhase.Idle;
            }
            else
            {
                target = AnimPhase.Idle;
            }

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

        private void UpdateCoolantLoop(ConduitFlow liquidFlow)
        {
            // Determine how much space exists on the coolant output pipe right now.
            float freeOut = 0f;
            bool canEmitCoolant = false;
            if (Grid.IsValidCell(coolantOutCell) && liquidFlow.HasConduit(coolantOutCell))
            {
                ConduitFlow.ConduitContents outContents = liquidFlow.GetContents(coolantOutCell);
                if (outContents.element == SimHashes.Vacuum)
                {
                    freeOut = CoolantFlowRateKg;
                    canEmitCoolant = true;
                }
                else if (coolantMassKg > Eps && outContents.element == (SimHashes)coolantHash)
                {
                    freeOut = Mathf.Max(0f, CoolantFlowRateKg - outContents.mass);
                    canEmitCoolant = freeOut > Eps;
                }
            }

            ConduitFlow.ConduitContents inContents = Grid.IsValidCell(coolantInCell)
                ? liquidFlow.GetContents(coolantInCell)
                : ConduitFlow.ConduitContents.Empty;

            if (inContents.element != SimHashes.Vacuum && inContents.mass > 0f && inContents.mass <= Eps && Grid.IsValidCell(coolantInCell))
            {
                liquidFlow.RemoveElement(coolantInCell, inContents.mass);
                inContents = ConduitFlow.ConduitContents.Empty;
            }

            bool hasIncoming = inContents.element != SimHashes.Vacuum && inContents.mass > Eps;
            Element inElem = hasIncoming ? ElementLoader.FindElementByHash(inContents.element) : null;
            bool incomingValid = inElem != null && inElem.IsLiquid;

            // If a DIFFERENT coolant arrives while old coolant is buffered, flush old coolant out first.
            if (incomingValid && coolantMassKg > Eps && (int)inContents.element != coolantHash)
            {
                if (canEmitCoolant)
                {
                    EmitCoolant(liquidFlow, Mathf.Min(coolantMassKg, freeOut));
                }
                return;
            }

            // Pull incoming coolant into buffer; allow temporary headroom up to 110 kg during the tick
            // so a steady 10 kg/s stream ALWAYS enters and exits without stalling once at 100 kg.
            if (incomingValid)
            {
                float maxIntake = Mathf.Max(0f, (MaxCoolantMassKg + CoolantFlowRateKg) - coolantMassKg);
                if (maxIntake > Eps)
                {
                    float want = Mathf.Min(inContents.mass, maxIntake);
                    ConduitFlow.ConduitContents taken = liquidFlow.RemoveElement(coolantInCell, want);
                    if (inContents.mass - want > 0f && inContents.mass - want <= Eps)
                    {
                        liquidFlow.RemoveElement(coolantInCell, inContents.mass - want);
                    }
                    if (taken.mass > Eps)
                    {
                        AddCoolant(taken.element, taken.mass, taken.temperature, taken.diseaseIdx, taken.diseaseCount);
                    }
                }
            }

            // Release excess above 100 kg (keeps 100 kg dynamically buffered while passing 10 kg/s straight through).
            if (canEmitCoolant && coolantMassKg > MaxCoolantMassKg + Eps)
            {
                float excess = coolantMassKg - MaxCoolantMassKg;
                EmitCoolant(liquidFlow, Mathf.Min(excess, freeOut));
            }
        }

        private void AddCoolant(SimHashes hash, float mass, float tempK, byte dIdx, int dCount)
        {
            if (mass <= Eps) return;

            if (coolantMassKg <= Eps || coolantHash == (int)SimHashes.Vacuum)
            {
                coolantHash = (int)hash;
                coolantMassKg = mass;
                coolantTempK = Mathf.Max(MinTempK, tempK);
                coolantDiseaseIdx = dCount > 0 ? dIdx : byte.MaxValue;
                coolantDiseaseCount = dCount;
                return;
            }

            float newMass = coolantMassKg + mass;
            coolantTempK = (coolantMassKg * coolantTempK + mass * Mathf.Max(MinTempK, tempK)) / newMass;
            MergeDisease(ref coolantDiseaseIdx, ref coolantDiseaseCount, dIdx, dCount);
            coolantMassKg = newMass;
        }

        private void EmitCoolant(ConduitFlow liquidFlow, float wantMass)
        {
            if (coolantMassKg <= Eps || wantMass <= Eps) return;

            float emitMass = Mathf.Min(coolantMassKg, wantMass);
            int emitDisease = coolantDiseaseCount > 0 ? Mathf.RoundToInt(coolantDiseaseCount * (emitMass / coolantMassKg)) : 0;
            float added = liquidFlow.AddElement(coolantOutCell, (SimHashes)coolantHash, emitMass, coolantTempK, coolantDiseaseIdx, emitDisease);
            if (added <= Eps) return;

            coolantMassKg -= added;
            coolantDiseaseCount = Math.Max(0, coolantDiseaseCount - emitDisease);
            if (coolantMassKg <= Eps)
            {
                coolantMassKg = 0f;
                coolantHash = (int)SimHashes.Vacuum;
                coolantDiseaseIdx = byte.MaxValue;
                coolantDiseaseCount = 0;
            }
        }

        private void PullGasInput(ConduitFlow gasFlow)
        {
            if (!Grid.IsValidCell(gasInCell)) return;

            float free = MaxGasMassKg - gasMassKg;
            if (free <= Eps) return;

            ConduitFlow.ConduitContents inContents = gasFlow.GetContents(gasInCell);
            if (inContents.element == SimHashes.Vacuum || inContents.mass <= 0f) return;
            if (inContents.mass <= Eps)
            {
                gasFlow.RemoveElement(gasInCell, inContents.mass);
                return;
            }

            Element elem = ElementLoader.FindElementByHash(inContents.element);
            if (elem == null || !elem.IsGas) return;

            if (gasMassKg > Eps && (int)inContents.element != gasHash)
            {
                return;
            }

            float take = Mathf.Min(inContents.mass, free);
            ConduitFlow.ConduitContents taken = gasFlow.RemoveElement(gasInCell, take);
            if (inContents.mass - take > 0f && inContents.mass - take <= Eps)
            {
                gasFlow.RemoveElement(gasInCell, inContents.mass - take);
            }
            if (taken.mass <= Eps) return;

            if (gasMassKg <= Eps)
            {
                gasHash = (int)taken.element;
                gasMassKg = taken.mass;
                gasTempK = Mathf.Max(MinTempK, taken.temperature);
                gasDiseaseIdx = taken.diseaseCount > 0 ? taken.diseaseIdx : byte.MaxValue;
                gasDiseaseCount = taken.diseaseCount;
            }
            else
            {
                float newMass = gasMassKg + taken.mass;
                gasTempK = (gasMassKg * gasTempK + taken.mass * Mathf.Max(MinTempK, taken.temperature)) / newMass;
                MergeDisease(ref gasDiseaseIdx, ref gasDiseaseCount, taken.diseaseIdx, taken.diseaseCount);
                gasMassKg = newMass;
            }
        }

        private void TryCondenseGas(ConduitFlow liquidFlow)
        {
            lastReleaseHeatKDTU = 0f;
            lastPredictedCoolantTempK = coolantTempK;
            lastTargetTempK = 0f;

            if (gasMassKg <= Eps || gasHash == (int)SimHashes.Vacuum)
            {
                state = CondenserState.WaitingGas;
                return;
            }

            Element gasElem = ElementLoader.FindElementByHash((SimHashes)gasHash);
            Element liquidProduct = gasElem != null ? gasElem.lowTempTransition : null;
            if (gasElem == null || liquidProduct == null || !liquidProduct.IsLiquid)
            {
                state = CondenserState.Idle;
                return;
            }

            float targetTempK = Mathf.Max(MinTempK, gasElem.lowTemp - SubcoolOffsetK);
            lastTargetTempK = targetTempK;

            float releaseHeatKDTU = gasTempK > targetTempK
                ? gasMassKg * Mathf.Max(0.001f, gasElem.specificHeatCapacity) * (gasTempK - targetTempK)
                : 0f;
            lastReleaseHeatKDTU = releaseHeatKDTU;

            if (coolantMassKg <= Eps || coolantHash == (int)SimHashes.Vacuum)
            {
                state = CondenserState.WaitingCoolant;
                return;
            }

            Element coolantElem = ElementLoader.FindElementByHash((SimHashes)coolantHash);
            if (coolantElem == null)
            {
                state = CondenserState.WaitingCoolant;
                return;
            }

            float coolantCap = coolantMassKg * Mathf.Max(0.001f, coolantElem.specificHeatCapacity);
            float predictedCoolantTempK = coolantTempK + releaseHeatKDTU / coolantCap;
            lastPredictedCoolantTempK = predictedCoolantTempK;

            // Core rule: transferring ALL cooling heat into the buffered coolant must leave coolant < (boilingPoint - 10 K).
            if (predictedCoolantTempK >= targetTempK)
            {
                state = CondenserState.CoolantTooWarm;
                return;
            }

            // Ensure product output liquid pipe can hold the condensed liquid.
            if (!Grid.IsValidCell(productOutCell) || !liquidFlow.HasConduit(productOutCell))
            {
                state = CondenserState.ProductBlocked;
                return;
            }

            ConduitFlow.ConduitContents outContents = liquidFlow.GetContents(productOutCell);
            if (outContents.element != SimHashes.Vacuum && outContents.element != liquidProduct.id)
            {
                state = CondenserState.ProductBlocked;
                return;
            }

            if (CoolantFlowRateKg - outContents.mass < gasMassKg - Eps)
            {
                state = CondenserState.ProductBlocked;
                return;
            }

            float added = liquidFlow.AddElement(productOutCell, liquidProduct.id, gasMassKg, targetTempK, gasDiseaseIdx, gasDiseaseCount);
            if (added <= Eps)
            {
                state = CondenserState.ProductBlocked;
                return;
            }

            // Exact heat transfer (do NOT clamp coolant boiling — native sim.dll handles boiling/burst pipes).
            float frac = Mathf.Clamp01(added / gasMassKg);
            coolantTempK += (releaseHeatKDTU * frac) / coolantCap;
            gasMassKg -= added;
            gasDiseaseCount = Math.Max(0, Mathf.RoundToInt(gasDiseaseCount * (1f - frac)));
            if (gasMassKg <= Eps)
            {
                gasMassKg = 0f;
                gasHash = (int)SimHashes.Vacuum;
                gasDiseaseIdx = byte.MaxValue;
                gasDiseaseCount = 0;
            }

            state = CondenserState.Condensing;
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
                "冷却剂缓冲：100千克",
                "接受任意液体，管道保持 10 千克/秒通行。"));
            descriptors.Add(new Descriptor(
                "气体缓冲：1千克",
                "冷凝目标为沸点 − 10 K。"));
        }

        public List<Descriptor> GetDescriptors(GameObject go)
        {
            var list = new List<Descriptor>(3);
            CollectDescriptors(go, list);
            return list;
        }

        private static void EnsureStatusItem()
        {
            if (statusItem != null) return;

            statusItem = new StatusItem(
                "OniUtils_CondenserStatus",
                "BUILDING",
                "",
                StatusItem.IconType.Info,
                NotificationType.Neutral,
                allow_multiples: false,
                OverlayModes.None.ID);

            statusItem.resolveStringCallback = (str, data) =>
            {
                Condenser c = data as Condenser;
                if (c == null) return str;

                switch (c.state)
                {
                    case CondenserState.Off:
                        return "已停用";
                    case CondenserState.Condensing:
                        return "正在冷凝";
                    case CondenserState.WaitingGas:
                        return "等待气体输入";
                    case CondenserState.WaitingCoolant:
                        return "等待冷却液";
                    case CondenserState.CoolantTooWarm:
                        return "冷却液温度过高";
                    case CondenserState.ProductBlocked:
                        return "产物输出管道堵塞";
                    default:
                        return "待机中";
                }
            };

            statusItem.resolveTooltipCallback = (str, data) =>
            {
                Condenser c = data as Condenser;
                if (c == null) return str;

                string gasStr = "无";
                if (c.gasMassKg > Eps)
                {
                    Element gel = ElementLoader.FindElementByHash((SimHashes)c.gasHash);
                    string gName = gel != null ? gel.name : "?";
                    gasStr = $"{gName} {c.gasMassKg:F2} / {MaxGasMassKg:F0} 千克 @ {GameUtil.GetFormattedTemperature(c.gasTempK)}";
                }

                string coolantStr = "无";
                if (c.coolantMassKg > Eps)
                {
                    Element cel = ElementLoader.FindElementByHash((SimHashes)c.coolantHash);
                    string cName = cel != null ? cel.name : "?";
                    coolantStr = $"{cName} {c.coolantMassKg:F1} / {MaxCoolantMassKg:F0} 千克 @ {GameUtil.GetFormattedTemperature(c.coolantTempK)}";
                }

                string heatLine = c.lastTargetTempK > 0f
                    ? $"\n目标液化温度：{GameUtil.GetFormattedTemperature(c.lastTargetTempK)}"
                      + $"\n需转移热量：{c.lastReleaseHeatKDTU:F1} 千焦"
                      + $"\n吸热后冷却液预计：{GameUtil.GetFormattedTemperature(c.lastPredictedCoolantTempK)}"
                    : "";

                return $"内部气体：{gasStr}\n内部冷却液：{coolantStr}{heatLine}";
            };
        }
    }

    [HarmonyPatch(typeof(GeneratedBuildings), nameof(GeneratedBuildings.LoadGeneratedBuildings))]
    public static class GeneratedBuildings_LoadGeneratedBuildings_CondenserPatch
    {
        public static void Postfix()
        {
            CondenserRegistry.RegisterInBuildMenu();
        }
    }

    [HarmonyPatch(typeof(Database.Techs), nameof(Database.Techs.Init))]
    public static class Techs_Init_CondenserPatch
    {
        public static void Postfix(Database.Techs __instance)
        {
            CondenserRegistry.RegisterInTechTree(__instance);
        }
    }
}
