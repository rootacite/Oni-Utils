using System;
using System.Collections.Generic;
using HarmonyLib;
using KSerialization;
using TUNING;
using UnityEngine;

namespace OniUtils
{
    public static class CrucibleRegistry
    {
        public const string BuildingId = "OniUtils_Crucible";
        public const string AnimName = "oniutils_crucible_kanim";

        public static void RegisterStrings()
        {
            string prefix = "STRINGS.BUILDINGS.PREFABS." + BuildingId.ToUpperInvariant();
            Strings.Add(prefix + ".NAME", STRINGS.UI.FormatAsLink("坩埚", BuildingId.ToUpperInvariant()));
            Strings.Add(
                prefix + ".DESC",
                "只要温度够高，什么都能倒进管子里。");
            Strings.Add(
                prefix + ".EFFECT",
                "将经由" + STRINGS.UI.FormatAsLink("运输轨道", "SOLIDCONVEYING") + "送入的固体加热至熔融，经"
                + STRINGS.UI.FormatAsLink("液体管道", "LIQUIDPIPING") + "排出。\n\n"
                + "直接气化的物质会逸散到环境中。");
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

            ModUtil.AddBuildingToPlanScreen(category, BuildingId, "organic", CondenserRegistry.BuildingId, ModUtil.BuildingOrdering.After);
            BUILDINGS.PLANSUBCATEGORYSORTING[BuildingId] = "organic";
        }

        public static void RegisterInTechTree(Database.Techs techs)
        {
            if (techs == null)
            {
                return;
            }

            Tech tech = techs.TryGet("Smelting");
            if (tech != null && !tech.unlockedItemIDs.Contains(BuildingId))
            {
                tech.unlockedItemIDs.Add(BuildingId);
            }
        }
    }

    public sealed class CrucibleConfig : IBuildingConfig
    {
        public override BuildingDef CreateBuildingDef()
        {
            string anim = Assets.GetAnim(CrucibleRegistry.AnimName) != null
                ? CrucibleRegistry.AnimName
                : "kiln_kanim";

            BuildingDef def = BuildingTemplates.CreateBuildingDef(
                CrucibleRegistry.BuildingId,
                3,
                3,
                anim,
                100,
                30f,
                BUILDINGS.CONSTRUCTION_MASS_KG.TIER4,
                MATERIALS.RAW_MINERALS,
                2400f,
                BuildLocationRule.OnFloor,
                BUILDINGS.DECOR.PENALTY.TIER1,
                NOISE_POLLUTION.NOISY.TIER2);

            def.RequiresPowerInput = true;
            def.EnergyConsumptionWhenActive = 800f;
            def.ExhaustKilowattsWhenActive = 2f;
            def.SelfHeatKilowattsWhenActive = 2f;
            def.ThermalConductivity = 1f;
            def.Overheatable = false;
            def.Floodable = false;

            def.PowerInputOffset = new CellOffset(0, 0);
            def.InputConduitType = ConduitType.Solid;
            def.OutputConduitType = ConduitType.Liquid;
            def.UtilityInputOffset = new CellOffset(0, 2); // Top-center hopper
            def.UtilityOutputOffset = new CellOffset(-1, 0); // Bottom-left liquid output
            def.PermittedRotations = PermittedRotations.FlipH;

            def.LogicInputPorts = LogicOperationalController.CreateSingleInputPortList(new CellOffset(1, 0));
            def.ViewMode = OverlayModes.SolidConveyor.ID;
            def.AudioCategory = "HollowMetal";

            GeneratedBuildings.RegisterWithOverlay(OverlayScreen.SolidConveyorIDs, CrucibleRegistry.BuildingId);
            GeneratedBuildings.RegisterWithOverlay(OverlayScreen.LiquidVentIDs, CrucibleRegistry.BuildingId);
            return def;
        }

        public override void ConfigureBuildingTemplate(GameObject go, Tag prefab_tag)
        {
            go.GetComponent<KPrefabID>().AddTag(RoomConstraints.ConstraintTags.IndustrialMachinery);

            // Conveyor-only intake (no ManualDeliveryKG, no duplicant item removal).
            Storage inputStorage = go.AddOrGet<Storage>();
            inputStorage.capacityKg = 20f;
            inputStorage.showInUI = true;
            inputStorage.allowItemRemoval = false;
            inputStorage.fetchCategory = Storage.FetchCategory.Building;
            inputStorage.SetDefaultStoredItemModifiers(Storage.StandardInsulatedStorage);

            SolidConduitConsumer conduitConsumer = go.AddOrGet<SolidConduitConsumer>();
            conduitConsumer.capacityTag = GameTags.Any;
            conduitConsumer.capacityKG = 20f;
            conduitConsumer.alwaysConsume = false;
            conduitConsumer.storage = inputStorage;

            go.AddOrGet<Crucible>();
            Prioritizable.AddRef(go);
        }

        public override void DoPostConfigureComplete(GameObject go)
        {
            go.AddOrGet<LogicOperationalController>();
            go.GetComponent<KPrefabID>().AddTag(GameTags.OverlayBehindConduits);

            // Destroy auto-added ConduitDispenser; Crucible drives liquid conduit output directly via ConduitFlow.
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
    /// 3x3 electric crucible (800 W, ~3,387 kDTU/s):
    ///   - Accepts solids strictly from a top-center Solid Conduit (no manual duplicant delivery).
    ///   - Heats each stored solid to (melting/transition temperature + 18 K).
    ///   - Liquid transition outputs are pumped out via the bottom-left Liquid Conduit (halts heating when blocked).
    ///   - Gas/sublimation outputs vent directly into the ambient world at the crucible top.
    ///   - Supports custom solid thermal decompositions (Lime, CalciumHydroxide, AmmoniumChloride).
    /// </summary>
    [SerializationConfig(MemberSerialization.OptIn)]
    public class Crucible : KMonoBehaviour, ISim200ms, IGameObjectEffectDescriptor, ISaveLoadable
    {
        public const float PowerWatts = 800f;
        // Matches LiquidHeater / Distiller ratio: 4,064 kDTU/s per 960 W -> 3,386.67 kDTU/s at 800 W.
        public const float HeatingRateKWs = 4064f * (PowerWatts / 960f);
        public const float TempOffsetK = 18f;
        private const float LiquidConduitMaxMassKg = 10f;
        private const float OutputBlockDebounceSec = 1.5f;
        private const float Eps = 1e-4f;
        private const float MinTempK = 1f;
        private const float MaxTempK = 9999f;
        private const float IdleDebounceSec = 1.5f;

        [Serializable]
        private struct MatterPacket
        {
            public int ElementHash;
            public float MassKg;
            public float TemperatureK;
            public byte DiseaseIdx;
            public int DiseaseCount;
        }

        private enum AnimPhase
        {
            None,
            Off,
            Idle,
            Working
        }

        private enum CrucibleState
        {
            Off,
            Idle,
            Heating,
            OutputBlocked,
            CannotMelt
        }

        private struct CrucibleTransition
        {
            public float TriggerTempK;
            public float TargetTempK;
            public Element Primary;
            public float PrimaryFrac;
            public Element Secondary;
            public float SecondaryFrac;
        }

        private static StatusItem statusItem;

        [MyCmpReq] private Building building = null;
        [MyCmpReq] private Operational operational = null;
        [MyCmpReq] private Storage inputStorage = null;
        [MyCmpGet] private KSelectable selectable = null;
        [MyCmpGet] private KBatchedAnimController animController = null;

        [Serialize] private List<MatterPacket> pendingLiquidQueue = new List<MatterPacket>();

        private int liquidOutCell = -1;
        private float outputBlockedSeconds;
        private CrucibleState state = CrucibleState.Idle;
        private AnimPhase animPhase = AnimPhase.None;
        private float idleHoldSeconds;

        private string currentItemName = "";
        private float currentItemMassKg;
        private float currentItemTempK;
        private float currentTargetTempK;
        private string currentOutcomeLabel = "";

        protected override void OnPrefabInit()
        {
            base.OnPrefabInit();
            EnsureStatusItem();
        }

        protected override void OnSpawn()
        {
            base.OnSpawn();
            if (pendingLiquidQueue == null)
            {
                pendingLiquidQueue = new List<MatterPacket>();
            }
            liquidOutCell = building != null ? building.GetUtilityOutputCell() : -1;

            if (TryGetComponent<ConduitDispenser>(out ConduitDispenser dispenser) && dispenser != null)
            {
                dispenser.enabled = false;
            }

            if (selectable != null && statusItem != null)
            {
                selectable.SetStatusItem(Db.Get().StatusItemCategories.Main, statusItem, this);
            }
            state = operational != null && operational.IsOperational ? CrucibleState.Idle : CrucibleState.Off;
            UpdateAnimState(force: true);
        }

        public void Sim200ms(float dt)
        {
            if (operational == null || inputStorage == null)
            {
                return;
            }

            // Always attempt to flush any buffered molten liquid out through the liquid pipe first.
            bool outputWaiting = FlushPendingLiquid();

            if (!operational.IsOperational)
            {
                state = CrucibleState.Off;
                idleHoldSeconds = 0f;
                operational.SetActive(false);
                ClearDisplayInfo();
                UpdateAnimState(force: false);
                return;
            }

            if (outputWaiting)
            {
                outputBlockedSeconds += dt;
                PopulatePendingLiquidDisplayInfo();
                bool showBlocked = !HasLiquidOutputConduit() || outputBlockedSeconds >= OutputBlockDebounceSec;
                state = showBlocked ? CrucibleState.OutputBlocked : CrucibleState.Heating;
                if (showBlocked)
                {
                    idleHoldSeconds = 0f;
                }
                operational.SetActive(false);
                UpdateAnimState(force: false);
                return;
            }

            float budget = HeatingRateKWs * Mathf.Max(0f, dt);
            bool didHeat = false;
            bool cannotMelt = false;
            bool blockedByOutput = false;
            ClearDisplayInfo();

            for (int step = 0; step < 8; step++)
            {
                GameObject item = FindNextItem();
                if (item == null)
                {
                    break;
                }

                if (!item.TryGetComponent<PrimaryElement>(out PrimaryElement pe) || pe == null || pe.Mass <= 0f)
                {
                    inputStorage.Remove(item, do_disease_transfer: false);
                    Util.KDestroyGameObject(item);
                    continue;
                }

                // Clear trace microgram dust so it can never stall conveyor intake.
                if (pe.Mass <= Eps)
                {
                    inputStorage.Remove(item, do_disease_transfer: false);
                    Util.KDestroyGameObject(item);
                    continue;
                }

                Element elem = pe.Element;
                if (elem == null || !TryGetTransition(pe.ElementID, elem, out CrucibleTransition tr))
                {
                    cannotMelt = true;
                    currentItemName = elem != null ? elem.name : item.GetProperName();
                    currentItemMassKg = pe.Mass;
                    currentItemTempK = pe.Temperature;
                    currentTargetTempK = 0f;
                    currentOutcomeLabel = "无法熔融或气化";
                    break;
                }

                float shc = Mathf.Max(0.001f, elem.specificHeatCapacity);
                float mass = pe.Mass;
                float curTemp = Mathf.Clamp(pe.Temperature, MinTempK, MaxTempK);
                float targetTemp = Mathf.Clamp(tr.TargetTempK, MinTempK, MaxTempK);
                float needKDTU = Mathf.Max(0f, (targetTemp - curTemp) * mass * shc);

                currentItemName = elem.name;
                currentItemMassKg = mass;
                currentItemTempK = curTemp;
                currentTargetTempK = targetTemp;
                currentOutcomeLabel = DescribeOutcome(tr);

                if (WillTransitionEmitLiquid(tr) && !CanAcceptLiquidProducts(tr))
                {
                    blockedByOutput = true;
                    break;
                }

                if (needKDTU <= budget + 1e-4f)
                {
                    budget = Mathf.Max(0f, budget - needKDTU);
                    didHeat = true;
                    float outTemp = Mathf.Max(curTemp, targetTemp);
                    byte dIdx = pe.DiseaseIdx;
                    int dCount = pe.DiseaseCount;

                    inputStorage.Remove(item, do_disease_transfer: false);
                    Util.KDestroyGameObject(item);

                    EmitProducts(tr, mass, outTemp, dIdx, dCount);
                    if (FlushPendingLiquid())
                    {
                        blockedByOutput = true;
                        PopulatePendingLiquidDisplayInfo();
                        break;
                    }
                    continue;
                }

                if (budget > 1e-5f)
                {
                    float nextTemp = Mathf.Clamp(curTemp + budget / Mathf.Max(1e-5f, mass * shc), MinTempK, targetTemp);
                    pe.Temperature = nextTemp;
                    currentItemTempK = nextTemp;
                    didHeat = true;
                    budget = 0f;
                }
                break;
            }

            if (blockedByOutput && !didHeat)
            {
                outputBlockedSeconds += dt;
                bool showBlocked = !HasLiquidOutputConduit() || outputBlockedSeconds >= OutputBlockDebounceSec;
                state = showBlocked ? CrucibleState.OutputBlocked : CrucibleState.Heating;
                if (showBlocked)
                {
                    idleHoldSeconds = 0f;
                }
                operational.SetActive(false);
            }
            else if (didHeat)
            {
                if (!blockedByOutput)
                {
                    outputBlockedSeconds = 0f;
                }
                state = CrucibleState.Heating;
                idleHoldSeconds = IdleDebounceSec;
                operational.SetActive(true);
            }
            else if (cannotMelt)
            {
                outputBlockedSeconds = 0f;
                state = CrucibleState.CannotMelt;
                idleHoldSeconds = 0f;
                operational.SetActive(false);
            }
            else
            {
                outputBlockedSeconds = 0f;
                state = CrucibleState.Idle;
                idleHoldSeconds = Mathf.Max(0f, idleHoldSeconds - dt);
                operational.SetActive(false);
            }

            UpdateAnimState(force: false);
        }

        private GameObject FindNextItem()
        {
            List<GameObject> items = inputStorage.items;
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i] != null)
                {
                    return items[i];
                }
            }
            return null;
        }

        private void ClearDisplayInfo()
        {
            currentItemName = "";
            currentItemMassKg = 0f;
            currentItemTempK = 0f;
            currentTargetTempK = 0f;
            currentOutcomeLabel = "";
        }

        private static bool TryGetTransition(SimHashes hash, Element elem, out CrucibleTransition tr)
        {
            tr = default;

            // Custom solid thermal decompositions matching the rest of Oni-Utils
            if (hash == SimHashes.Lime)
            {
                Element cao = ElementLoader.FindElementByHash(CalciumCarbonateElements.CalciumOxideHash);
                Element co2 = ElementLoader.FindElementByHash(SimHashes.CarbonDioxide);
                if (cao != null && co2 != null)
                {
                    float fCao = CalciumCarbonateReactions.CaOPerCaCO3;
                    tr = new CrucibleTransition
                    {
                        TriggerTempK = CalciumCarbonateElements.CaCO3DecompTempK,
                        TargetTempK = CalciumCarbonateElements.CaCO3DecompTempK + TempOffsetK,
                        Primary = cao,
                        PrimaryFrac = fCao,
                        Secondary = co2,
                        SecondaryFrac = Mathf.Max(0f, 1f - fCao)
                    };
                    return true;
                }
            }
            else if (hash == CalciumCarbonateElements.CalciumHydroxideHash)
            {
                Element cao = ElementLoader.FindElementByHash(CalciumCarbonateElements.CalciumOxideHash);
                Element steam = ElementLoader.FindElementByHash(SimHashes.Steam);
                if (cao != null && steam != null)
                {
                    float fCao = CalciumCarbonateReactions.CaOPerCaOH2;
                    tr = new CrucibleTransition
                    {
                        TriggerTempK = CalciumCarbonateElements.CaOH2DecompTempK,
                        TargetTempK = CalciumCarbonateElements.CaOH2DecompTempK + TempOffsetK,
                        Primary = cao,
                        PrimaryFrac = fCao,
                        Secondary = steam,
                        SecondaryFrac = Mathf.Max(0f, 1f - fCao)
                    };
                    return true;
                }
            }
            else if (hash == NitrogenChemistryElements.AmmoniumChlorideHash)
            {
                Element hcl = ElementLoader.FindElementByHash(ChlorAlkaliElements.HydrogenChlorideHash);
                Element nh3 = ElementLoader.FindElementByHash(NitrogenChemistryElements.AmmoniaHash);
                if (hcl != null && nh3 != null)
                {
                    float fHcl = NitrogenChemistryReactions.HClFracInNH4Cl;
                    tr = new CrucibleTransition
                    {
                        TriggerTempK = NitrogenChemistryElements.NH4ClDecompTempK,
                        TargetTempK = NitrogenChemistryElements.NH4ClDecompTempK + TempOffsetK,
                        Primary = hcl,
                        PrimaryFrac = fHcl,
                        Secondary = nh3,
                        SecondaryFrac = Mathf.Max(0f, 1f - fHcl)
                    };
                    return true;
                }
            }

            if (elem.highTempTransition == null || elem.highTempTransition == elem)
            {
                return false;
            }

            Element ore = (elem.highTempTransitionOreID != SimHashes.Vacuum && elem.highTempTransitionOreMassConversion > 0f)
                ? ElementLoader.FindElementByHash(elem.highTempTransitionOreID)
                : null;
            float oreFrac = ore != null ? Mathf.Clamp01(elem.highTempTransitionOreMassConversion) : 0f;

            tr = new CrucibleTransition
            {
                TriggerTempK = elem.highTemp,
                TargetTempK = elem.highTemp + TempOffsetK,
                Primary = elem.highTempTransition,
                PrimaryFrac = 1f - oreFrac,
                Secondary = ore,
                SecondaryFrac = oreFrac
            };
            return true;
        }

        private static string DescribeOutcome(CrucibleTransition tr)
        {
            string p = FormatProduct(tr.Primary);
            if (tr.Secondary != null && tr.SecondaryFrac > Eps)
            {
                return p + " + " + FormatProduct(tr.Secondary);
            }
            return p;
        }

        private static string FormatProduct(Element e)
        {
            if (e == null) return "?";
            if (e.IsLiquid) return e.name + "（管道输出）";
            if (e.IsGas) return e.name + "（逸散）";
            return e.name;
        }

        private static bool WillTransitionEmitLiquid(CrucibleTransition tr)
        {
            if (tr.Primary != null && tr.Primary.IsLiquid)
            {
                return true;
            }
            return tr.Secondary != null && tr.SecondaryFrac > Eps && tr.Secondary.IsLiquid;
        }

        private bool HasLiquidOutputConduit()
        {
            if (!Grid.IsValidCell(liquidOutCell)) return false;
            ConduitFlow flow = Conduit.GetFlowManager(ConduitType.Liquid);
            return flow != null && flow.HasConduit(liquidOutCell);
        }

        private bool CanAcceptLiquidProducts(CrucibleTransition tr)
        {
            if (!Grid.IsValidCell(liquidOutCell)) return false;
            ConduitFlow flow = Conduit.GetFlowManager(ConduitType.Liquid);
            if (flow == null || !flow.HasConduit(liquidOutCell)) return false;

            ConduitFlow.ConduitContents existing = flow.GetContents(liquidOutCell);
            if (existing.element == SimHashes.Vacuum)
            {
                return true;
            }
            if (existing.mass >= LiquidConduitMaxMassKg - Eps)
            {
                return false;
            }
            if (tr.Primary != null && tr.Primary.IsLiquid && existing.element == tr.Primary.id)
            {
                return true;
            }
            if (tr.Secondary != null && tr.SecondaryFrac > Eps && tr.Secondary.IsLiquid && existing.element == tr.Secondary.id)
            {
                return true;
            }
            return false;
        }

        private void QueueLiquid(SimHashes hash, float massKg, float tempK, byte dIdx, int dCount)
        {
            if (massKg <= Eps) return;
            float clampedTemp = Mathf.Clamp(tempK, MinTempK, MaxTempK);

            for (int i = 0; i < pendingLiquidQueue.Count; i++)
            {
                MatterPacket existing = pendingLiquidQueue[i];
                if (existing.ElementHash == (int)hash)
                {
                    float newMass = existing.MassKg + massKg;
                    existing.TemperatureK = (existing.MassKg * existing.TemperatureK + massKg * clampedTemp) / newMass;
                    MergeDisease(ref existing.DiseaseIdx, ref existing.DiseaseCount, dIdx, dCount);
                    existing.MassKg = newMass;
                    pendingLiquidQueue[i] = existing;
                    return;
                }
            }

            pendingLiquidQueue.Add(new MatterPacket
            {
                ElementHash = (int)hash,
                MassKg = massKg,
                TemperatureK = clampedTemp,
                DiseaseIdx = dCount > 0 ? dIdx : byte.MaxValue,
                DiseaseCount = dCount
            });
        }

        /// <summary>
        /// Attempts to push buffered molten liquid out through the liquid output conduit.
        /// Returns true if any liquid remains waiting in the buffer.
        /// </summary>
        private bool FlushPendingLiquid()
        {
            if (pendingLiquidQueue == null || pendingLiquidQueue.Count == 0)
            {
                return false;
            }

            ConduitFlow flow = Conduit.GetFlowManager(ConduitType.Liquid);
            if (flow == null || !Grid.IsValidCell(liquidOutCell) || !flow.HasConduit(liquidOutCell))
            {
                return true;
            }

            while (pendingLiquidQueue.Count > 0)
            {
                MatterPacket pkt = pendingLiquidQueue[0];
                if (pkt.MassKg <= Eps)
                {
                    pendingLiquidQueue.RemoveAt(0);
                    continue;
                }

                ConduitFlow.ConduitContents existing = flow.GetContents(liquidOutCell);
                if (existing.element != SimHashes.Vacuum && existing.element != (SimHashes)pkt.ElementHash)
                {
                    break;
                }

                float freeSpace = existing.element == SimHashes.Vacuum
                    ? LiquidConduitMaxMassKg
                    : Mathf.Max(0f, LiquidConduitMaxMassKg - existing.mass);
                if (freeSpace <= Eps)
                {
                    break;
                }

                float sendMass = Mathf.Min(pkt.MassKg, freeSpace);
                int sendDisease = pkt.DiseaseCount > 0
                    ? Mathf.RoundToInt(pkt.DiseaseCount * (sendMass / pkt.MassKg))
                    : 0;

                float added = flow.AddElement(
                    liquidOutCell,
                    (SimHashes)pkt.ElementHash,
                    sendMass,
                    Mathf.Clamp(pkt.TemperatureK, MinTempK, MaxTempK),
                    sendDisease > 0 ? pkt.DiseaseIdx : byte.MaxValue,
                    sendDisease);
                if (added <= Eps)
                {
                    break;
                }

                outputBlockedSeconds = 0f;
                int actualDisease = pkt.DiseaseCount > 0
                    ? Mathf.Min(pkt.DiseaseCount, Mathf.RoundToInt(pkt.DiseaseCount * (added / pkt.MassKg)))
                    : 0;
                pkt.MassKg -= added;
                pkt.DiseaseCount = Math.Max(0, pkt.DiseaseCount - actualDisease);
                if (pkt.MassKg <= Eps)
                {
                    pendingLiquidQueue.RemoveAt(0);
                }
                else
                {
                    pendingLiquidQueue[0] = pkt;
                    break;
                }
            }

            return pendingLiquidQueue.Count > 0;
        }

        private void PopulatePendingLiquidDisplayInfo()
        {
            if (pendingLiquidQueue == null || pendingLiquidQueue.Count == 0)
            {
                return;
            }
            MatterPacket pkt = pendingLiquidQueue[0];
            Element elem = ElementLoader.FindElementByHash((SimHashes)pkt.ElementHash);
            currentItemName = elem != null ? elem.name : ((SimHashes)pkt.ElementHash).ToString();
            currentItemMassKg = pkt.MassKg;
            currentItemTempK = pkt.TemperatureK;
            currentTargetTempK = pkt.TemperatureK;
            currentOutcomeLabel = currentItemName + "（等待管道排出）";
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

        private void EmitProducts(CrucibleTransition tr, float totalMass, float outTempK, byte dIdx, int dCount)
        {
            float secondaryMass = (tr.Secondary != null && tr.SecondaryFrac > 0f) ? totalMass * tr.SecondaryFrac : 0f;
            float primaryMass = Mathf.Max(0f, totalMass - secondaryMass);
            int secondaryDisease = (dCount > 0 && secondaryMass > Eps) ? Mathf.RoundToInt(dCount * tr.SecondaryFrac) : 0;
            int primaryDisease = Math.Max(0, dCount - secondaryDisease);

            EmitOneProduct(tr.Primary, primaryMass, outTempK, primaryDisease > 0 ? dIdx : byte.MaxValue, primaryDisease);
            if (tr.Secondary != null && secondaryMass > Eps)
            {
                EmitOneProduct(tr.Secondary, secondaryMass, outTempK, secondaryDisease > 0 ? dIdx : byte.MaxValue, secondaryDisease);
            }
        }

        private void EmitOneProduct(Element elem, float massKg, float tempK, byte dIdx, int dCount)
        {
            if (elem == null || massKg <= Eps)
            {
                return;
            }

            float clampedTemp = Mathf.Clamp(tempK, MinTempK, MaxTempK);

            if (elem.IsLiquid)
            {
                QueueLiquid(elem.id, massKg, clampedTemp, dIdx, dCount);
            }
            else if (elem.IsGas)
            {
                // Cannot melt into liquid (sublimates / decomposes into gas): vent directly into the environment.
                int emitCell = GetGasEmitCell();
                SimMessages.AddRemoveSubstance(
                    emitCell,
                    elem.idx,
                    CellEventLogger.Instance.ElementConsumerSimUpdate,
                    massKg,
                    clampedTemp,
                    dIdx,
                    dCount,
                    true,
                    -1);
            }
            else if (elem.IsSolid)
            {
                bool canKeepHeating = elem.highTempTransition != null && elem.highTempTransition != elem;
                if (canKeepHeating)
                {
                    inputStorage.AddOre(elem.id, massKg, clampedTemp, dIdx, dCount, keep_zero_mass: false, do_disease_transfer: false);
                }
                else
                {
                    Vector3 dropPos = Grid.CellToPosCCC(GetDropCell(), Grid.SceneLayer.Ore);
                    elem.substance.SpawnResource(dropPos, massKg, clampedTemp, dIdx, dCount, prevent_merge: false, forceTemperature: true);
                }
            }
        }

        private int GetDropCell()
        {
            return building != null ? building.NaturalBuildingCell() : Grid.PosToCell(transform.GetPosition());
        }

        private int GetGasEmitCell()
        {
            int origin = GetDropCell();
            CellOffset[] candidates =
            {
                new CellOffset(0, 2),
                new CellOffset(0, 1),
                new CellOffset(0, 0),
                new CellOffset(-1, 2),
                new CellOffset(1, 2),
                new CellOffset(-1, 1),
                new CellOffset(1, 1),
                new CellOffset(-1, 0),
                new CellOffset(1, 0),
            };
            for (int i = 0; i < candidates.Length; i++)
            {
                int cell = Grid.OffsetCell(origin, building != null ? building.GetRotatedOffset(candidates[i]) : candidates[i]);
                if (Grid.IsValidCell(cell) && !Grid.Solid[cell])
                {
                    return cell;
                }
            }
            return origin;
        }

        private void UpdateAnimState(bool force)
        {
            if (animController == null)
            {
                return;
            }

            AnimPhase target;
            if (state == CrucibleState.Off)
            {
                target = AnimPhase.Off;
            }
            else if (state == CrucibleState.Heating || (state == CrucibleState.Idle && idleHoldSeconds > 0f))
            {
                target = AnimPhase.Working;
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

        public void CollectDescriptors(GameObject go, List<Descriptor> descriptors)
        {
            if (descriptors == null) return;
            descriptors.Add(new Descriptor(
                $"供热速率：{GameUtil.GetFormattedHeatEnergyRate(HeatingRateKWs * 1000f)}",
                "将固体加热至熔融或分解温度 + 18 K。"));
            descriptors.Add(new Descriptor(
                "仅限轨道输入",
                "不接受复制人手动装料。"));
            descriptors.Add(new Descriptor(
                "堵塞停机",
                "液体输出管道未连接或堵塞时停止加热。"));
        }

        public List<Descriptor> GetDescriptors(GameObject go)
        {
            var list = new List<Descriptor>(3);
            CollectDescriptors(go, list);
            return list;
        }

        private static void EnsureStatusItem()
        {
            if (statusItem != null)
            {
                return;
            }

            statusItem = new StatusItem(
                "OniUtils_CrucibleStatus",
                "BUILDING",
                "",
                StatusItem.IconType.Info,
                NotificationType.Neutral,
                allow_multiples: false,
                OverlayModes.None.ID);

            statusItem.resolveStringCallback = (str, data) =>
            {
                Crucible c = data as Crucible;
                if (c == null) return str;

                switch (c.state)
                {
                    case CrucibleState.Off:
                        return "已停用";
                    case CrucibleState.OutputBlocked:
                        return !c.HasLiquidOutputConduit() ? "未连接液体输出管道" : "液体输出堵塞";
                    case CrucibleState.CannotMelt:
                        return $"无法熔融：{c.currentItemName}";
                    case CrucibleState.Heating:
                        return $"正在熔融：{c.currentItemName}（{GameUtil.GetFormattedTemperature(c.currentItemTempK)}）";
                    default:
                        return "等待固体输入";
                }
            };

            statusItem.resolveTooltipCallback = (str, data) =>
            {
                Crucible c = data as Crucible;
                if (c == null) return str;

                string rate = GameUtil.GetFormattedHeatEnergyRate(HeatingRateKWs * 1000f);
                if (c.state == CrucibleState.OutputBlocked)
                {
                    string reason = !c.HasLiquidOutputConduit()
                        ? "未连接液体输出管道，已停止加热。"
                        : "液体输出管道堵塞，已停止加热。";
                    if (!string.IsNullOrEmpty(c.currentItemName))
                    {
                        return $"供热速率：{rate}\n{reason}\n滞留物料：{c.currentItemName}（{c.currentItemMassKg:F2} 千克，{GameUtil.GetFormattedTemperature(c.currentItemTempK)}）";
                    }
                    return $"供热速率：{rate}\n{reason}";
                }
                if (string.IsNullOrEmpty(c.currentItemName))
                {
                    return $"供热速率：{rate}\n当前物料：无";
                }
                if (c.state == CrucibleState.CannotMelt)
                {
                    return $"供热速率：{rate}\n当前物料：{c.currentItemName}（{c.currentItemMassKg:F2} 千克）\n该物质无法熔融或气化。";
                }
                return $"供热速率：{rate}\n"
                    + $"当前物料：{c.currentItemName}（{c.currentItemMassKg:F2} 千克）\n"
                    + $"温度：{GameUtil.GetFormattedTemperature(c.currentItemTempK)} / 目标 {GameUtil.GetFormattedTemperature(c.currentTargetTempK)}\n"
                    + $"产物：{c.currentOutcomeLabel}";
            };
        }
    }

    [HarmonyPatch(typeof(GeneratedBuildings), nameof(GeneratedBuildings.LoadGeneratedBuildings))]
    public static class GeneratedBuildings_LoadGeneratedBuildings_CruciblePatch
    {
        public static void Postfix()
        {
            CrucibleRegistry.RegisterInBuildMenu();
        }
    }

    [HarmonyPatch(typeof(Database.Techs), nameof(Database.Techs.Init))]
    public static class Techs_Init_CruciblePatch
    {
        public static void Postfix(Database.Techs __instance)
        {
            CrucibleRegistry.RegisterInTechTree(__instance);
        }
    }
}
