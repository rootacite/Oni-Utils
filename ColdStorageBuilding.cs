using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using KSerialization;
using TUNING;
using UnityEngine;

namespace OniUtils
{
    public static class ColdStorageRegistry
    {
        public const string BuildingId = "OniUtils_ColdStorage";
        public const string AnimName = "oniutils_coldstorage_kanim";

        public static void RegisterStrings()
        {
            string prefix = "STRINGS.BUILDINGS.PREFABS." + BuildingId.ToUpperInvariant();
            Strings.Add(prefix + ".NAME", STRINGS.UI.FormatAsLink("冷库", BuildingId.ToUpperInvariant()));
            Strings.Add(
                prefix + ".DESC",
                "比看上去更能装，也更能冻。");
            Strings.Add(
                prefix + ".EFFECT",
                "利用循环的冷却液为库内物料降温，并可存放固体、食物及瓶装液气。\n\n"
                + "通入气体可维持库内保鲜环境；复制人存取时舱门会短暂开启。");
            if (!Strings.TryGet("STRINGS.MISC.TAGS.SUPERINSULATOR", out _))
            {
                Strings.Add("STRINGS.MISC.TAGS.SUPERINSULATOR", STRINGS.UI.FormatAsLink("隔热质", "SUPERINSULATOR"));
            }
        }

        public static void RegisterInBuildMenu()
        {
            HashedString category = new HashedString("Base");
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
                    BUILDINGS.PLANSUBCATEGORYSORTING[BuildingId] = "storage";
                    return;
                }
            }

            ModUtil.AddBuildingToPlanScreen(category, BuildingId, "storage", "StorageLockerSmart", ModUtil.BuildingOrdering.After);
            BUILDINGS.PLANSUBCATEGORYSORTING[BuildingId] = "storage";
        }

        public static void RegisterInTechTree(Database.Techs techs)
        {
            if (techs == null)
            {
                return;
            }

            Tech tech = techs.TryGet("RenewableEnergy");
            if (tech != null && !tech.unlockedItemIDs.Contains(BuildingId))
            {
                tech.unlockedItemIDs.Add(BuildingId);
            }
        }
    }

    public sealed class ColdStorageConfig : IBuildingConfig
    {
        public static readonly ConduitPortInfo GasInputPort = new ConduitPortInfo(ConduitType.Gas, new CellOffset(0, 2));

        public override BuildingDef CreateBuildingDef()
        {
            string anim = Assets.GetAnim(ColdStorageRegistry.AnimName) != null
                ? ColdStorageRegistry.AnimName
                : "storagelocker_kanim";

            BuildingDef def = BuildingTemplates.CreateBuildingDef(
                ColdStorageRegistry.BuildingId,
                3,
                3,
                anim,
                100,
                30f,
                new float[] { 400f, 200f, 200f },
                new string[] { "Steel", "Ceramic&SuperInsulator", "Plastic" },
                1600f,
                BuildLocationRule.OnFloor,
                BUILDINGS.DECOR.PENALTY.TIER1,
                NOISE_POLLUTION.NONE);

            def.RequiresPowerInput = false;
            def.ExhaustKilowattsWhenActive = 0f;
            def.SelfHeatKilowattsWhenActive = 0f;
            def.Floodable = false;
            def.Overheatable = false;

            // Bottom row: Coolant Liquid In (-1, 0) -> Coolant Liquid Out (1, 0); Top center: optional Gas In (0, 2)
            def.InputConduitType = ConduitType.Liquid;
            def.OutputConduitType = ConduitType.Liquid;
            def.UtilityInputOffset = new CellOffset(-1, 0);
            def.UtilityOutputOffset = new CellOffset(1, 0);
            def.PermittedRotations = PermittedRotations.FlipH;

            def.ViewMode = OverlayModes.LiquidConduits.ID;
            def.AudioCategory = "Metal";

            GeneratedBuildings.RegisterWithOverlay(OverlayScreen.LiquidVentIDs, ColdStorageRegistry.BuildingId);
            GeneratedBuildings.RegisterWithOverlay(OverlayScreen.GasVentIDs, ColdStorageRegistry.BuildingId);
            return def;
        }

        private static void AttachSecondaryPorts(GameObject go)
        {
            ConduitSecondaryInput gasIn = go.AddComponent<ConduitSecondaryInput>();
            gasIn.portInfo = GasInputPort;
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
            Prioritizable.AddRef(go);

            Storage storage = go.AddOrGet<Storage>();
            storage.capacityKg = 50000f;
            storage.showInUI = true;
            storage.allowItemRemoval = true;
            storage.ignoreSourcePriority = false;
            storage.showDescriptor = true;
            storage.storageFilters = STORAGEFILTERS.STORAGE_LOCKERS_STANDARD
                .Union(STORAGEFILTERS.FOOD)
                .Union(STORAGEFILTERS.LIQUIDS)
                .Union(STORAGEFILTERS.GASES)
                .ToList();
            storage.storageFullMargin = STORAGE.STORAGE_LOCKER_FILLED_MARGIN;
            storage.fetchCategory = Storage.FetchCategory.GeneralStorage;
            storage.showCapacityStatusItem = true;
            storage.showCapacityAsMainStatus = false;
            storage.SetDefaultStoredItemModifiers(Storage.StandardInsulatedStorage);

            go.AddOrGet<CopyBuildingSettings>().copyGroupTag = GameTags.StorageLocker;
            go.AddOrGet<StorageLocker>();
            go.AddOrGet<UserNameable>();
            go.AddOrGet<ColdStorage>();
            go.AddOrGetDef<RocketUsageRestriction.Def>();
        }

        public override void DoPostConfigureComplete(GameObject go)
        {
            go.GetComponent<KPrefabID>().AddTag(GameTags.OverlayBehindConduits);
            AttachSecondaryPorts(go);

            // Drive all 3 conduit ports manually via ConduitFlow so coolant/gas never mix into storage.items.
            if (go.TryGetComponent<ConduitDispenser>(out ConduitDispenser dispenser) && dispenser != null)
            {
                UnityEngine.Object.DestroyImmediate(dispenser);
            }
            if (go.TryGetComponent<ConduitConsumer>(out ConduitConsumer consumer) && consumer != null)
            {
                consumer.isConsuming = false;
                consumer.isOn = false;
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
    /// 3x3 passive thermal vault (50 t capacity):
    ///   - Bottom-left / bottom-right: Required Liquid Coolant In / Out (max 200 kg buffer; new liquid displaces
    ///     existing coolant out, blocking input if output cannot accept it).
    ///   - Top-center: Optional Gas In (max 5 kg buffer).
    ///   - Every 0.2 s, strictly conserves DTUs by thermally equilibrating coolant + gas + stored items.
    ///   - While gas buffer is non-empty, stored rottables see that gas's atmosphere quality and temperature
    ///     (ignoring the ambient room); when empty, vanilla ambient-room behavior applies.
    ///   - Duplicant deposits open the vault doors for 3 s, venting internal gas at 500 g/s.
    ///   - Auto-sweeper deposits and pickups keep doors sealed and trigger a brief twitch animation.
    /// </summary>
    [SerializationConfig(MemberSerialization.OptIn)]
    public class ColdStorage : KMonoBehaviour, ISim200ms, IGameObjectEffectDescriptor, ISaveLoadable
    {
        public const float MaxCoolantMassKg = 200f;
        public const float CoolantFlowRateKg = 10f;
        public const float MaxGasMassKg = 5f;
        public const float GasVentRateKgPerSec = 0.5f; // 500 g/s while open
        public const float MaxExternalGasPressureKg = 5.0f; // Overpressure cap to prevent infinite high-pressure storage exploits
        public const float DoorOpenDurationSec = 3.0f;
        private const float PhaseTransitionMarginK = 3f; // Matches vanilla sim.dll 3 K hysteresis
        private const float Eps = 1e-4f;
        private const float MinTempK = 1f;
        private const float MaxTempK = 9999f;

        private static StatusItem statusItem;

        [MyCmpReq] private Building building = null;
        [MyCmpReq] private Storage storage = null;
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

        [Serialize] private float doorOpenTimer;
        [Serialize] private bool isDoorOpen;

        private int liquidInCell = -1;
        private int liquidOutCell = -1;
        private int gasInCell = -1;
        private FlowUtilityNetwork.NetworkItem gasInNetworkItem;
        private bool updaterRegistered;
        private bool prevHasGas;
        private float twitchCooldown;

        public bool HasInternalGas => gasMassKg > Eps && gasHash != (int)SimHashes.Vacuum;
        public SimHashes GasHash => (SimHashes)gasHash;
        public float GasTempK => gasTempK;
        public bool IsDoorOpen => isDoorOpen;

        protected override void OnPrefabInit()
        {
            base.OnPrefabInit();
            EnsureStatusItem();
        }

        protected override void OnSpawn()
        {
            base.OnSpawn();
            liquidInCell = building.GetUtilityInputCell();
            liquidOutCell = building.GetUtilityOutputCell();

            int origin = building.NaturalBuildingCell();
            gasInCell = Grid.OffsetCell(origin, building.GetRotatedOffset(ColdStorageConfig.GasInputPort.offset));

            RegisterGasNetworkPort();

            // ConduitConsumer.isConsuming is [NonSerialized] and resets to true on every instantiated building;
            // disable it explicitly on spawn so coolant never bypasses our 200 kg buffer into storage.items.
            if (TryGetComponent<ConduitConsumer>(out ConduitConsumer consumer) && consumer != null)
            {
                consumer.isConsuming = false;
                consumer.isOn = false;
            }
            if (TryGetComponent<ConduitDispenser>(out ConduitDispenser dispenser) && dispenser != null)
            {
                dispenser.enabled = false;
            }

            ConduitFlow liqFlow = Conduit.GetFlowManager(ConduitType.Liquid);
            if (liqFlow != null && !updaterRegistered)
            {
                liqFlow.AddConduitUpdater(ConduitUpdate, ConduitFlowPriority.Default);
                updaterRegistered = true;
            }

            if (selectable != null && statusItem != null)
            {
                selectable.SetStatusItem(Db.Get().StatusItemCategories.Main, statusItem, this);
            }

            prevHasGas = HasInternalGas;
            if (animController != null)
            {
                animController.Play(isDoorOpen ? "open" : "closed", KAnim.PlayMode.Once);
            }
        }

        protected override void OnCleanUp()
        {
            ConduitFlow liqFlow = Conduit.GetFlowManager(ConduitType.Liquid);
            if (liqFlow != null && updaterRegistered)
            {
                liqFlow.RemoveConduitUpdater(ConduitUpdate);
                updaterRegistered = false;
            }
            UnregisterGasNetworkPort();
            base.OnCleanUp();
        }

        private void RegisterGasNetworkPort()
        {
            if (!Grid.IsValidCell(gasInCell)) return;
            IUtilityNetworkMgr mgr = Conduit.GetNetworkManager(ConduitType.Gas);
            if (mgr == null) return;
            gasInNetworkItem = new FlowUtilityNetwork.NetworkItem(ConduitType.Gas, Endpoint.Sink, gasInCell, gameObject);
            mgr.AddToNetworks(gasInCell, gasInNetworkItem, true);
        }

        private void UnregisterGasNetworkPort()
        {
            if (gasInNetworkItem == null || !Grid.IsValidCell(gasInCell)) return;
            IUtilityNetworkMgr mgr = Conduit.GetNetworkManager(ConduitType.Gas);
            mgr?.RemoveFromNetworks(gasInCell, gasInNetworkItem, true);
            gasInNetworkItem = null;
        }

        private bool HasLiquidInputConduit()
        {
            if (!Grid.IsValidCell(liquidInCell)) return false;
            ConduitFlow flow = Conduit.GetFlowManager(ConduitType.Liquid);
            return flow != null && flow.HasConduit(liquidInCell);
        }

        private bool HasLiquidOutputConduit()
        {
            if (!Grid.IsValidCell(liquidOutCell)) return false;
            ConduitFlow flow = Conduit.GetFlowManager(ConduitType.Liquid);
            return flow != null && flow.HasConduit(liquidOutCell);
        }

        private void ConduitUpdate(float dt)
        {
            UpdateCoolantFlow();
            UpdateGasInputFlow();
        }

        private void UpdateCoolantFlow()
        {
            ConduitFlow liqFlow = Conduit.GetFlowManager(ConduitType.Liquid);
            if (liqFlow == null) return;

            bool hasIn = Grid.IsValidCell(liquidInCell) && liqFlow.HasConduit(liquidInCell);
            bool hasOut = Grid.IsValidCell(liquidOutCell) && liqFlow.HasConduit(liquidOutCell);

            // Clear trace microgram packet on input pipe so it never stalls coolant flow.
            ConduitFlow.ConduitContents inContents = hasIn ? liqFlow.GetContents(liquidInCell) : ConduitFlow.ConduitContents.Empty;
            if (hasIn && inContents.element != SimHashes.Vacuum && inContents.mass > 0f && inContents.mass <= Eps)
            {
                liqFlow.RemoveElement(liquidInCell, inContents.mass);
                inContents = ConduitFlow.ConduitContents.Empty;
            }

            bool hasIncomingValid = false;
            bool isSwappingElement = false;
            if (hasIn && inContents.element != SimHashes.Vacuum && inContents.mass > Eps)
            {
                Element inElem = ElementLoader.FindElementByHash(inContents.element);
                if (inElem != null && inElem.IsLiquid)
                {
                    hasIncomingValid = true;
                    isSwappingElement = coolantMassKg > Eps && (int)inContents.element != coolantHash;
                }
            }

            // Push existing coolant out when:
            //   1. A different coolant arrives (flush old coolant before accepting the new one);
            //   2. Buffer is over MaxCoolantMassKg (e.g. legacy save migration from 500 kg -> 200 kg);
            //   3. Incoming matching liquid would exceed MaxCoolantMassKg (displacement: push only what is needed,
            //      and if output is blocked, intake stops cleanly at MaxCoolantMassKg).
            if (hasOut && coolantMassKg > Eps && coolantHash != (int)SimHashes.Vacuum)
            {
                float needPush = 0f;
                if (isSwappingElement)
                {
                    needPush = coolantMassKg;
                }
                else
                {
                    if (coolantMassKg > MaxCoolantMassKg + Eps)
                    {
                        needPush = coolantMassKg - MaxCoolantMassKg;
                    }
                    if (hasIncomingValid)
                    {
                        float overflow = (coolantMassKg + inContents.mass) - MaxCoolantMassKg;
                        if (overflow > needPush)
                        {
                            needPush = overflow;
                        }
                    }
                }

                if (needPush > Eps)
                {
                    ConduitFlow.ConduitContents outExisting = liqFlow.GetContents(liquidOutCell);
                    if (outExisting.element == SimHashes.Vacuum || outExisting.element == (SimHashes)coolantHash)
                    {
                        float outFree = Mathf.Max(0f, CoolantFlowRateKg - outExisting.mass);
                        float sendMass = Mathf.Min(Mathf.Min(coolantMassKg, needPush), outFree);
                        if (sendMass > Eps)
                        {
                            float ratio = sendMass / coolantMassKg;
                            int sendDisease = coolantDiseaseCount > 0 ? Mathf.RoundToInt(coolantDiseaseCount * ratio) : 0;
                            float added = liqFlow.AddElement(
                                liquidOutCell,
                                (SimHashes)coolantHash,
                                sendMass,
                                coolantTempK,
                                sendDisease > 0 ? coolantDiseaseIdx : byte.MaxValue,
                                sendDisease);
                            if (added > Eps)
                            {
                                float actualRatio = Mathf.Clamp01(added / coolantMassKg);
                                int remDisease = coolantDiseaseCount > 0 ? Mathf.RoundToInt(coolantDiseaseCount * actualRatio) : 0;
                                coolantMassKg -= added;
                                coolantDiseaseCount = Math.Max(0, coolantDiseaseCount - remDisease);
                                if (coolantMassKg <= Eps)
                                {
                                    coolantMassKg = 0f;
                                    coolantHash = (int)SimHashes.Vacuum;
                                    coolantDiseaseIdx = byte.MaxValue;
                                    coolantDiseaseCount = 0;
                                }
                            }
                        }
                    }
                }
            }

            if (!hasIncomingValid)
            {
                return;
            }

            if (coolantMassKg > Eps && (int)inContents.element != coolantHash)
            {
                return;
            }

            float free = Mathf.Max(0f, MaxCoolantMassKg - coolantMassKg);
            if (free <= Eps)
            {
                return;
            }

            float take = Mathf.Min(inContents.mass, free);
            ConduitFlow.ConduitContents taken = liqFlow.RemoveElement(liquidInCell, take);
            if (inContents.mass - take > 0f && inContents.mass - take <= Eps)
            {
                liqFlow.RemoveElement(liquidInCell, inContents.mass - take);
            }
            if (taken.mass <= Eps)
            {
                return;
            }

            if (coolantMassKg <= Eps)
            {
                coolantHash = (int)taken.element;
                coolantMassKg = taken.mass;
                coolantTempK = Mathf.Clamp(taken.temperature, MinTempK, MaxTempK);
                coolantDiseaseIdx = taken.diseaseCount > 0 ? taken.diseaseIdx : byte.MaxValue;
                coolantDiseaseCount = taken.diseaseCount;
            }
            else
            {
                float newMass = coolantMassKg + taken.mass;
                coolantTempK = Mathf.Clamp(
                    (coolantMassKg * coolantTempK + taken.mass * taken.temperature) / newMass,
                    MinTempK,
                    MaxTempK);
                MergeDisease(ref coolantDiseaseIdx, ref coolantDiseaseCount, taken.diseaseIdx, taken.diseaseCount);
                coolantMassKg = newMass;
            }
        }

        private void UpdateGasInputFlow()
        {
            if (!Grid.IsValidCell(gasInCell)) return;
            ConduitFlow gasFlow = Conduit.GetFlowManager(ConduitType.Gas);
            if (gasFlow == null || !gasFlow.HasConduit(gasInCell)) return;

            ConduitFlow.ConduitContents contents = gasFlow.GetContents(gasInCell);
            if (contents.element == SimHashes.Vacuum || contents.mass <= 0f)
            {
                return;
            }

            if (contents.mass <= Eps)
            {
                gasFlow.RemoveElement(gasInCell, contents.mass);
                return;
            }

            Element elem = ElementLoader.FindElementByHash(contents.element);
            if (elem == null || !elem.IsGas)
            {
                return;
            }

            if (gasMassKg > Eps && (int)contents.element != gasHash)
            {
                return;
            }

            float free = Mathf.Max(0f, MaxGasMassKg - gasMassKg);
            if (free <= Eps)
            {
                return;
            }

            float take = Mathf.Min(contents.mass, free);
            ConduitFlow.ConduitContents taken = gasFlow.RemoveElement(gasInCell, take);
            if (contents.mass - take > 0f && contents.mass - take <= Eps)
            {
                gasFlow.RemoveElement(gasInCell, contents.mass - take);
            }
            if (taken.mass <= Eps)
            {
                return;
            }

            if (gasMassKg <= Eps)
            {
                gasHash = (int)taken.element;
                gasMassKg = taken.mass;
                gasTempK = Mathf.Clamp(taken.temperature, MinTempK, MaxTempK);
                gasDiseaseIdx = taken.diseaseCount > 0 ? taken.diseaseIdx : byte.MaxValue;
                gasDiseaseCount = taken.diseaseCount;
            }
            else
            {
                float newMass = gasMassKg + taken.mass;
                gasTempK = Mathf.Clamp(
                    (gasMassKg * gasTempK + taken.mass * taken.temperature) / newMass,
                    MinTempK,
                    MaxTempK);
                MergeDisease(ref gasDiseaseIdx, ref gasDiseaseCount, taken.diseaseIdx, taken.diseaseCount);
                gasMassKg = newMass;
            }
        }

        public void Sim200ms(float dt)
        {
            if (twitchCooldown > 0f)
            {
                twitchCooldown = Mathf.Max(0f, twitchCooldown - dt);
            }

            // 1. Door countdown & gas leakage (500 g/s while open)
            if (isDoorOpen)
            {
                VentGasWhileOpen(dt);
                doorOpenTimer -= dt;
                if (doorOpenTimer <= 0f)
                {
                    doorOpenTimer = 0f;
                    SetDoorOpen(false);
                }
            }

            // 2. High-efficiency thermal equilibration across coolant + internal gas + all stored items
            EquilibrateTemperatures();

            // 3. Allow pure element items inside the vault to undergo native phase transitions (3 K hysteresis)
            ProcessStoredPhaseTransitions();

            // 4. Immediately refresh rottable modifiers if internal gas presence changed
            bool hasGasNow = HasInternalGas;
            if (hasGasNow != prevHasGas)
            {
                prevHasGas = hasGasNow;
                RefreshStoredRottables();
            }
        }

        private void VentGasWhileOpen(float dt)
        {
            if (!HasInternalGas || dt <= 0f) return;

            Element gasElem = ElementLoader.FindElementByHash((SimHashes)gasHash);
            if (gasElem == null)
            {
                gasMassKg = 0f;
                gasHash = (int)SimHashes.Vacuum;
                gasDiseaseIdx = byte.MaxValue;
                gasDiseaseCount = 0;
                return;
            }

            if (!TryGetGasEmitCell(out int emitCell, out float roomKg))
            {
                return;
            }

            float ventMass = Mathf.Min(gasMassKg, Mathf.Min(GasVentRateKgPerSec * dt, roomKg));
            if (ventMass <= Eps) return;

            float ratio = ventMass / gasMassKg;
            int ventDisease = gasDiseaseCount > 0 ? Mathf.RoundToInt(gasDiseaseCount * ratio) : 0;

            SimMessages.AddRemoveSubstance(
                emitCell,
                gasElem.idx,
                CellEventLogger.Instance.ExhaustSimUpdate,
                ventMass,
                Mathf.Clamp(gasTempK, MinTempK, MaxTempK),
                ventDisease > 0 ? gasDiseaseIdx : byte.MaxValue,
                ventDisease,
                true,
                -1);

            gasMassKg -= ventMass;
            gasDiseaseCount = Math.Max(0, gasDiseaseCount - ventDisease);
            if (gasMassKg <= Eps)
            {
                gasMassKg = 0f;
                gasHash = (int)SimHashes.Vacuum;
                gasDiseaseIdx = byte.MaxValue;
                gasDiseaseCount = 0;
            }
        }

        private void EquilibrateTemperatures()
        {
            bool hasCoolant = coolantMassKg > Eps && coolantHash != (int)SimHashes.Vacuum;
            bool hasGas = HasInternalGas;
            if (!hasCoolant && !hasGas)
            {
                return;
            }

            float totalCap = 0f;
            float weightedTemp = 0f;

            if (hasCoolant)
            {
                Element cElem = ElementLoader.FindElementByHash((SimHashes)coolantHash);
                if (cElem != null)
                {
                    float cCap = coolantMassKg * Mathf.Max(0.001f, cElem.specificHeatCapacity);
                    totalCap += cCap;
                    weightedTemp += cCap * Mathf.Clamp(coolantTempK, MinTempK, MaxTempK);
                }
            }

            if (hasGas)
            {
                Element gElem = ElementLoader.FindElementByHash((SimHashes)gasHash);
                if (gElem != null)
                {
                    float gCap = gasMassKg * Mathf.Max(0.001f, gElem.specificHeatCapacity);
                    totalCap += gCap;
                    weightedTemp += gCap * Mathf.Clamp(gasTempK, MinTempK, MaxTempK);
                }
            }

            List<GameObject> items = storage != null ? storage.items : null;
            if (items != null)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    GameObject item = items[i];
                    if (item == null || !item.TryGetComponent<PrimaryElement>(out PrimaryElement pe) || pe == null || pe.Mass <= Eps || pe.Element == null)
                    {
                        continue;
                    }
                    float iCap = pe.Mass * Mathf.Max(0.001f, pe.Element.specificHeatCapacity);
                    totalCap += iCap;
                    weightedTemp += iCap * Mathf.Clamp(pe.Temperature, MinTempK, MaxTempK);
                }
            }

            if (totalCap <= 1e-6f)
            {
                return;
            }

            float eqTemp = Mathf.Clamp(weightedTemp / totalCap, MinTempK, MaxTempK);
            if (hasCoolant)
            {
                coolantTempK = eqTemp;
            }
            if (hasGas)
            {
                gasTempK = eqTemp;
            }
            if (items != null)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    GameObject item = items[i];
                    if (item == null || !item.TryGetComponent<PrimaryElement>(out PrimaryElement pe) || pe == null || pe.Mass <= Eps || pe.Element == null)
                    {
                        continue;
                    }
                    if (Mathf.Abs(pe.Temperature - eqTemp) > 1e-3f)
                    {
                        pe.Temperature = eqTemp;
                    }
                }
            }
        }

        private struct PendingPhaseTransition
        {
            public GameObject Item;
            public Element Target;
            public Element Ore;
            public float OreFrac;
        }

        private readonly List<PendingPhaseTransition> pendingTransitions = new List<PendingPhaseTransition>();

        private void ProcessStoredPhaseTransitions()
        {
            List<GameObject> items = storage != null ? storage.items : null;
            if (items == null || items.Count == 0)
            {
                return;
            }

            pendingTransitions.Clear();

            for (int i = 0; i < items.Count; i++)
            {
                GameObject item = items[i];
                if (item == null
                    || !item.TryGetComponent<PrimaryElement>(out PrimaryElement pe) || pe == null
                    || !item.TryGetComponent<KPrefabID>(out KPrefabID kpid) || kpid == null)
                {
                    continue;
                }

                if (pe.Mass <= Eps)
                {
                    continue;
                }

                Element elem = pe.Element;
                // Only transition pure element debris/bottles/canisters (skip food, suits, eggs, seeds, etc.).
                if (elem == null || elem.id == SimHashes.Vacuum || kpid.PrefabTag != elem.tag)
                {
                    continue;
                }

                float tempK = pe.Temperature;
                Element target = null;
                SimHashes oreId = SimHashes.Vacuum;
                float oreFrac = 0f;

                if (elem.lowTempTransition != null
                    && elem.lowTempTransition != elem
                    && elem.lowTempTransition.id != SimHashes.Vacuum
                    && tempK <= elem.lowTemp - PhaseTransitionMarginK)
                {
                    target = elem.lowTempTransition;
                    oreId = elem.lowTempTransitionOreID;
                    oreFrac = elem.lowTempTransitionOreMassConversion;
                }
                else if (elem.highTempTransition != null
                    && elem.highTempTransition != elem
                    && elem.highTempTransition.id != SimHashes.Vacuum
                    && tempK >= elem.highTemp + PhaseTransitionMarginK)
                {
                    target = elem.highTempTransition;
                    oreId = elem.highTempTransitionOreID;
                    oreFrac = elem.highTempTransitionOreMassConversion;
                }

                if (target == null)
                {
                    continue;
                }

                Element ore = (oreId != SimHashes.Vacuum && oreFrac > 0f)
                    ? ElementLoader.FindElementByHash(oreId)
                    : null;

                pendingTransitions.Add(new PendingPhaseTransition
                {
                    Item = item,
                    Target = target,
                    Ore = ore,
                    OreFrac = ore != null ? Mathf.Clamp01(oreFrac) : 0f
                });
            }

            if (pendingTransitions.Count == 0)
            {
                return;
            }

            for (int i = 0; i < pendingTransitions.Count; i++)
            {
                PendingPhaseTransition tr = pendingTransitions[i];
                GameObject item = tr.Item;
                if (item == null || !items.Contains(item))
                {
                    continue;
                }
                if (!item.TryGetComponent<PrimaryElement>(out PrimaryElement pe) || pe == null || pe.Mass <= Eps)
                {
                    continue;
                }

                float totalMass = pe.Mass;
                float tempK = Mathf.Clamp(pe.Temperature, MinTempK, MaxTempK);
                byte dIdx = pe.DiseaseIdx;
                int dCount = pe.DiseaseCount;

                storage.Remove(item, do_disease_transfer: false);
                Util.KDestroyGameObject(item);

                float oreMass = (tr.Ore != null && tr.OreFrac > 0f) ? totalMass * tr.OreFrac : 0f;
                float primaryMass = Mathf.Max(0f, totalMass - oreMass);
                int oreDisease = (dCount > 0 && oreMass > Eps) ? Mathf.RoundToInt(dCount * tr.OreFrac) : 0;
                int primaryDisease = Math.Max(0, dCount - oreDisease);

                AddPhaseProduct(tr.Target, primaryMass, tempK, primaryDisease > 0 ? dIdx : byte.MaxValue, primaryDisease);
                if (tr.Ore != null && oreMass > Eps)
                {
                    AddPhaseProduct(tr.Ore, oreMass, tempK, oreDisease > 0 ? dIdx : byte.MaxValue, oreDisease);
                }
            }

            pendingTransitions.Clear();
        }

        private void AddPhaseProduct(Element elem, float massKg, float tempK, byte dIdx, int dCount)
        {
            if (elem == null || massKg <= Eps || storage == null)
            {
                return;
            }

            if (elem.IsSolid)
            {
                storage.AddOre(elem.id, massKg, tempK, dIdx, dCount, keep_zero_mass: false, do_disease_transfer: false);
            }
            else if (elem.IsLiquid)
            {
                storage.AddLiquid(elem.id, massKg, tempK, dIdx, dCount, keep_zero_mass: false, do_disease_transfer: false);
            }
            else if (elem.IsGas)
            {
                storage.AddGasChunk(elem.id, massKg, tempK, dIdx, dCount, keep_zero_mass: false, do_disease_transfer: false);
            }
        }

        private void RefreshStoredRottables()
        {
            if (storage == null || storage.items == null) return;
            for (int i = 0; i < storage.items.Count; i++)
            {
                GameObject item = storage.items[i];
                if (item == null) continue;
                Rottable.Instance smi = item.GetSMI<Rottable.Instance>();
                smi?.RefreshModifiers(0f);
            }
        }

        public void OnDuplicantInteract()
        {
            doorOpenTimer = DoorOpenDurationSec;
            if (!isDoorOpen)
            {
                SetDoorOpen(true);
            }
        }

        public void OnSweeperInteract()
        {
            if (animController == null || twitchCooldown > 0f)
            {
                return;
            }

            twitchCooldown = 0.25f;
            if (isDoorOpen)
            {
                animController.Play("twitch_open", KAnim.PlayMode.Once);
                animController.Queue("open", KAnim.PlayMode.Once);
            }
            else
            {
                animController.Play("twitch_closed", KAnim.PlayMode.Once);
                animController.Queue("closed", KAnim.PlayMode.Once);
            }
        }

        private void SetDoorOpen(bool open)
        {
            if (isDoorOpen == open) return;
            isDoorOpen = open;
            if (animController == null) return;

            if (open)
            {
                animController.Play("opening", KAnim.PlayMode.Once);
                animController.Queue("open", KAnim.PlayMode.Once);
            }
            else
            {
                animController.Play("closing", KAnim.PlayMode.Once);
                animController.Queue("closed", KAnim.PlayMode.Once);
            }
        }

        private bool TryGetGasEmitCell(out int emitCell, out float roomKg)
        {
            emitCell = -1;
            roomKg = 0f;
            int origin = building != null ? building.NaturalBuildingCell() : Grid.PosToCell(transform.GetPosition());
            CellOffset[] candidates =
            {
                new CellOffset(0, 1),
                new CellOffset(-1, 1),
                new CellOffset(1, 1),
                new CellOffset(0, 2),
                new CellOffset(0, 0),
                new CellOffset(-1, 0),
                new CellOffset(1, 0),
            };
            for (int i = 0; i < candidates.Length; i++)
            {
                int cell = Grid.OffsetCell(origin, building != null ? building.GetRotatedOffset(candidates[i]) : candidates[i]);
                if (!Grid.IsValidCell(cell) || Grid.Solid[cell] || Grid.IsLiquid(cell))
                {
                    continue;
                }
                float space = MaxExternalGasPressureKg - Grid.Mass[cell];
                if (space > Eps)
                {
                    emitCell = cell;
                    roomKg = space;
                    return true;
                }
            }
            return false;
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
                "冷却剂缓冲：200千克",
                "满额后由新液体顶出原有冷却剂，输出堵塞时阻塞输入。"));
            descriptors.Add(new Descriptor(
                "气调容量：5千克",
                "库内有气体时按该气体判定保鲜；开门时以 500 克/秒向外逸散。"));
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
                "OniUtils_ColdStorageStatus",
                "BUILDING",
                "",
                StatusItem.IconType.Info,
                NotificationType.Neutral,
                allow_multiples: false,
                OverlayModes.None.ID);

            statusItem.resolveStringCallback = (str, data) =>
            {
                ColdStorage cs = data as ColdStorage;
                if (cs == null) return str;

                bool hasIn = cs.HasLiquidInputConduit();
                bool hasOut = cs.HasLiquidOutputConduit();
                if (!hasIn && !hasOut) return "缺少液体输入/输出管道";
                if (!hasIn) return "缺少液体输入管道";
                if (!hasOut) return "缺少液体输出管道";
                if (cs.isDoorOpen) return $"门已打开（{cs.doorOpenTimer:F1} 秒后关闭）";
                if (cs.coolantMassKg > Eps)
                {
                    Element el = ElementLoader.FindElementByHash((SimHashes)cs.coolantHash);
                    return $"冷却中：{el?.name ?? "冷却剂"}（{GameUtil.GetFormattedTemperature(cs.coolantTempK)}）";
                }
                return "等待冷却剂";
            };

            statusItem.resolveTooltipCallback = (str, data) =>
            {
                ColdStorage cs = data as ColdStorage;
                if (cs == null) return str;

                string coolantLine = "无";
                if (cs.coolantMassKg > Eps)
                {
                    Element el = ElementLoader.FindElementByHash((SimHashes)cs.coolantHash);
                    coolantLine = $"{el?.name ?? "?"} {cs.coolantMassKg:F1} / {MaxCoolantMassKg:F0} 千克（{GameUtil.GetFormattedTemperature(cs.coolantTempK)}）";
                }

                string gasLine = "无（使用外部环境）";
                if (cs.HasInternalGas)
                {
                    Element gl = ElementLoader.FindElementByHash((SimHashes)cs.gasHash);
                    gasLine = $"{gl?.name ?? "?"} {cs.gasMassKg:F2} / {MaxGasMassKg:F0} 千克（{GameUtil.GetFormattedTemperature(cs.gasTempK)}）";
                }

                string doorLine = cs.isDoorOpen
                    ? $"已打开（{cs.doorOpenTimer:F1} 秒后关闭，气体以 500 克/秒逸散）"
                    : "已关闭（密封）";

                return $"舱门状态：{doorLine}\n"
                    + $"冷却剂：{coolantLine}\n"
                    + $"库内气体：{gasLine}\n"
                    + $"存储质量：{cs.storage.MassStored():F1} / {cs.storage.capacityKg:F0} 千克";
            };
        }
    }

    public static class ColdStoragePatches
    {
        private static readonly ConditionalWeakTable<FetchAreaChore.StatesInstance, ColdStorage> FetchSources =
            new ConditionalWeakTable<FetchAreaChore.StatesInstance, ColdStorage>();

        public static void Reset()
        {
            // ConditionalWeakTable releases entries automatically once chore instances are collected.
        }

        internal static bool IsSweeper(FetchAreaChore.StatesInstance smi)
        {
            if (smi == null) return false;
            GameObject fetcher = smi.sm.fetcher.Get(smi);
            return fetcher != null && fetcher.GetComponent<SolidTransferArm>() != null;
        }

        internal static bool IsDuplicant(FetchAreaChore.StatesInstance smi)
        {
            if (smi == null) return false;
            GameObject fetcher = smi.sm.fetcher.Get(smi);
            return fetcher != null && fetcher.GetComponent<MinionIdentity>() != null;
        }

        internal static void RecordFetchSource(FetchAreaChore.StatesInstance smi, Pickupable target)
        {
            if (smi == null) return;
            FetchSources.Remove(smi);
            if ((IsSweeper(smi) || IsDuplicant(smi))
                && target != null
                && target.storage != null
                && target.storage.TryGetComponent<ColdStorage>(out ColdStorage cs)
                && cs != null)
            {
                FetchSources.Add(smi, cs);
            }
        }

        internal static void OnPickupStart(FetchAreaChore.StatesInstance smi)
        {
            if (smi == null) return;
            ColdStorage cs = null;
            if (!FetchSources.TryGetValue(smi, out cs) || cs == null)
            {
                Pickupable target = smi.sm.fetchTarget.Get<Pickupable>(smi);
                if (target != null && target.storage != null)
                {
                    target.storage.TryGetComponent<ColdStorage>(out cs);
                    if (cs != null)
                    {
                        FetchSources.Remove(smi);
                        FetchSources.Add(smi, cs);
                    }
                }
            }
            if (cs == null) return;

            if (IsSweeper(smi))
            {
                cs.OnSweeperInteract();
            }
            else if (IsDuplicant(smi))
            {
                cs.OnDuplicantInteract();
            }
        }

        internal static void OnFetchComplete(FetchAreaChore.StatesInstance smi)
        {
            if (smi == null) return;
            if (FetchSources.TryGetValue(smi, out ColdStorage cs))
            {
                FetchSources.Remove(smi);
                if (cs == null) return;
                if (IsSweeper(smi))
                {
                    cs.OnSweeperInteract();
                }
                else if (IsDuplicant(smi))
                {
                    cs.OnDuplicantInteract();
                }
            }
        }

        internal static void OnDeliverStart(FetchAreaChore.StatesInstance smi)
        {
            if (smi == null) return;
            Storage dest = smi.sm.deliveryDestination.Get<Storage>(smi);
            if (dest == null || !dest.TryGetComponent<ColdStorage>(out ColdStorage cs) || cs == null)
            {
                return;
            }
            if (IsSweeper(smi))
            {
                cs.OnSweeperInteract();
            }
            else if (IsDuplicant(smi))
            {
                cs.OnDuplicantInteract();
            }
        }

        internal static void OnWorkerInteract(Storage st, WorkerBase worker)
        {
            if (st == null || worker == null) return;
            if (!st.TryGetComponent<ColdStorage>(out ColdStorage cs) || cs == null) return;

            if (worker.GetComponent<SolidTransferArm>() != null)
            {
                cs.OnSweeperInteract();
            }
            else if (worker.GetComponent<MinionIdentity>() != null)
            {
                cs.OnDuplicantInteract();
            }
        }

        internal static void OnWorkerInteract(Workable workable, WorkerBase worker)
        {
            if (workable == null || worker == null) return;

            Storage st = null;
            if (worker.GetStartWorkInfo() is Pickupable.PickupableStartWorkInfo pinfo && pinfo.originalPickupable != null)
            {
                st = pinfo.originalPickupable.storage;
            }
            if (st == null && workable is Pickupable p)
            {
                st = p.storage;
            }
            if (st == null && workable is Storage directStorage)
            {
                st = directStorage;
            }

            if (st != null)
            {
                OnWorkerInteract(st, worker);
            }
        }

        internal static void ClearFetchSource(FetchAreaChore.StatesInstance smi)
        {
            if (smi == null) return;
            FetchSources.Remove(smi);
        }

        internal static bool TryGetColdStorageWithGas(IRottable rottable, out ColdStorage cs)
        {
            cs = null;
            if (rottable == null || rottable.gameObject == null) return false;
            if (!rottable.gameObject.TryGetComponent<Pickupable>(out Pickupable pickup) || pickup == null) return false;
            Storage st = pickup.storage;
            if (st == null || !st.TryGetComponent<ColdStorage>(out cs) || cs == null) return false;
            return cs.HasInternalGas;
        }
    }

    [HarmonyPatch(typeof(GeneratedBuildings), nameof(GeneratedBuildings.LoadGeneratedBuildings))]
    public static class GeneratedBuildings_LoadGeneratedBuildings_ColdStoragePatch
    {
        public static void Postfix()
        {
            ColdStorageRegistry.RegisterInBuildMenu();
        }
    }

    [HarmonyPatch(typeof(Database.Techs), nameof(Database.Techs.Init))]
    public static class Techs_Init_ColdStoragePatch
    {
        public static void Postfix(Database.Techs __instance)
        {
            ColdStorageRegistry.RegisterInTechTree(__instance);
        }
    }

    // Trigger door open (for Duplicants) or twitch (for Auto-Sweepers) the exact frame work starts
    // on either ColdStorage.storage (depositing) or any Pickupable stored inside it (taking out —
    // covers FetchChore, EatChore, MoveTo, Equip, Supply, etc.).
    [HarmonyPatch(typeof(Workable), nameof(Workable.StartWork))]
    public static class Workable_StartWork_ColdStoragePatch
    {
        public static void Prefix(Workable __instance, WorkerBase worker_to_start)
        {
            ColdStoragePatches.OnWorkerInteract(__instance, worker_to_start);
        }
    }

    // Refresh the 3 s open countdown (or twitch) as a pickup finishes, before Take() clears p.storage.
    [HarmonyPatch(typeof(Pickupable), "OnCompleteWork")]
    public static class Pickupable_OnCompleteWork_ColdStoragePatch
    {
        public static void Prefix(Pickupable __instance, WorkerBase worker)
        {
            if (__instance != null && __instance.storage != null)
            {
                ColdStoragePatches.OnWorkerInteract(__instance.storage, worker);
            }
        }
    }

    [HarmonyPatch(typeof(FetchAreaChore.StatesInstance), nameof(FetchAreaChore.StatesInstance.DeliverComplete))]
    public static class FetchAreaChore_DeliverComplete_ColdStoragePatch
    {
        public static void Prefix(FetchAreaChore.StatesInstance __instance)
        {
            if (__instance == null) return;
            Storage dest = __instance.sm.deliveryDestination.Get<Storage>(__instance);
            if (dest == null || !dest.TryGetComponent<ColdStorage>(out ColdStorage cs) || cs == null)
            {
                return;
            }

            if (ColdStoragePatches.IsSweeper(__instance))
            {
                cs.OnSweeperInteract();
            }
            else if (ColdStoragePatches.IsDuplicant(__instance))
            {
                cs.OnDuplicantInteract();
            }
        }
    }

    [HarmonyPatch(typeof(FetchAreaChore.StatesInstance), nameof(FetchAreaChore.StatesInstance.SetFetchTarget))]
    public static class FetchAreaChore_SetFetchTarget_ColdStoragePatch
    {
        public static void Prefix(FetchAreaChore.StatesInstance __instance, Pickupable fetching)
        {
            ColdStoragePatches.RecordFetchSource(__instance, fetching);
        }
    }

    [HarmonyPatch(typeof(FetchAreaChore.StatesInstance), nameof(FetchAreaChore.StatesInstance.FetchComplete))]
    public static class FetchAreaChore_FetchComplete_ColdStoragePatch
    {
        public static void Prefix(FetchAreaChore.StatesInstance __instance)
        {
            ColdStoragePatches.OnFetchComplete(__instance);
        }
    }

    [HarmonyPatch(typeof(FetchAreaChore.StatesInstance), nameof(FetchAreaChore.StatesInstance.FetchFail))]
    public static class FetchAreaChore_FetchFail_ColdStoragePatch
    {
        public static void Prefix(FetchAreaChore.StatesInstance __instance)
        {
            ColdStoragePatches.ClearFetchSource(__instance);
        }
    }

    [HarmonyPatch(typeof(Rottable), nameof(Rottable.AtmosphereQuality))]
    public static class Rottable_AtmosphereQuality_ColdStoragePatch
    {
        public static bool Prefix(IRottable rottable, ref Rottable.RotAtmosphereQuality __result)
        {
            if (!ColdStoragePatches.TryGetColdStorageWithGas(rottable, out ColdStorage cs))
            {
                return true;
            }

            if (!Rottable.AtmosphereModifier.TryGetValue((int)cs.GasHash, out Rottable.RotAtmosphereQuality q))
            {
                q = Rottable.RotAtmosphereQuality.Normal;
            }
            __result = q;
            return false;
        }
    }

    [HarmonyPatch(typeof(Rottable), nameof(Rottable.RefrigerationLevel))]
    public static class Rottable_RefrigerationLevel_ColdStoragePatch
    {
        public static bool Prefix(IRottable rottable, ref Rottable.RotRefrigerationLevel __result)
        {
            if (!ColdStoragePatches.TryGetColdStorageWithGas(rottable, out ColdStorage cs))
            {
                return true;
            }

            PrimaryElement pe = rottable.gameObject.GetComponent<PrimaryElement>();
            float tempK = pe != null ? Mathf.Min(cs.GasTempK, pe.Temperature) : cs.GasTempK;
            if (tempK < rottable.PreserveTemperature)
            {
                __result = Rottable.RotRefrigerationLevel.Frozen;
            }
            else if (tempK < rottable.RotTemperature)
            {
                __result = Rottable.RotRefrigerationLevel.Refrigerated;
            }
            else
            {
                __result = Rottable.RotRefrigerationLevel.Normal;
            }
            return false;
        }
    }
}
