using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace OniUtils
{
    /// <summary>
    /// Handles:
    ///   1. Sulfur Dioxide eye/skin irritation (same rate as ChlorineGas in GasLiquidExposureMonitor).
    ///   2. Sulfuric Acid immersion damage on unprotected Duplicants (15 HP/s, blocked by airtight suit).
    ///   3. Submerged Gas Vent / High-Pressure Gas Vent absorption:
    ///      - SO2 vented into Water -> SulfurousAcid (when mixed temp &lt; 100 °C)
    ///      - O2 vented into SulfurousAcid -> SulfuricAcid
    ///      Excess liquid merges into connected pool via bounded BFS; if no room exists, vent overpressures.
    /// </summary>
    public static class SulfurChemistryHazards
    {
        public const string AcidDamageStatusId = "OniUtils_AcidCorrosion";
        public const string AcidDeathId = "OniUtils_AcidCorrosion";
        public const float AcidDamagePerSecond = 15f; // ~6.7s to lethal vs Magma's ~2 HP/s
        private const float MinMassKg = 0.0005f;
        private const int MaxMergeBfsCells = 64;

        public static StatusItem AcidCorrosionStatusItem;
        public static Death AcidCorrosionDeath;

        private static readonly int[] BfsDX = { 0, 1, -1, 0 };
        private static readonly int[] BfsDY = { 1, 0, 0, -1 };

        // Reusable BFS buffers to avoid GC pressure
        private static readonly Queue<int> bfsQueue = new Queue<int>(64);
        private static readonly HashSet<int> bfsVisited = new HashSet<int>();
        private static readonly List<int> mergeTargets = new List<int>(16);

        private static float shcSO2 = 0.622f;
        private static float shcWater = 4.179f;
        private static float shcDirtyWater = 4.179f;
        private static float shcH2SO3 = 1.40f;
        private static float shcO2 = 1.005f;
        private static float shcNH3 = 2.175f;
        private static float shcHClGas = 0.799f;
        private static bool shcReady;

        public static void RegisterStrings()
        {
            Strings.Add("STRINGS.DUPLICANTS.STATUSITEMS.ONIUTILS_ACIDCORROSION.NAME", "强酸腐蚀");
            Strings.Add("STRINGS.DUPLICANTS.STATUSITEMS.ONIUTILS_ACIDCORROSION.TOOLTIP",
                "这名复制人正在受到<b>硫酸</b>腐蚀！\n穿戴气压服或铅服可免疫。");

            Strings.Add("STRINGS.DUPLICANTS.DEATHS.ONIUTILS_ACIDCORROSION.NAME", "被硫酸腐蚀");
            Strings.Add("STRINGS.DUPLICANTS.DEATHS.ONIUTILS_ACIDCORROSION.DESCRIPTION",
                "{Target}在硫酸中溶解了。");
        }

        public static void Reset()
        {
            shcReady = false;
        }

        private static void EnsureShc()
        {
            if (shcReady) return;
            Element so2 = ElementLoader.FindElementByHash(SulfurChemistryElements.SulfurDioxideHash);
            Element water = ElementLoader.FindElementByHash(SimHashes.Water);
            Element dirtyWater = ElementLoader.FindElementByHash(SimHashes.DirtyWater);
            Element h2so3 = ElementLoader.FindElementByHash(SulfurChemistryElements.SulfurousAcidHash);
            Element o2 = ElementLoader.FindElementByHash(SimHashes.Oxygen);
            Element nh3 = ElementLoader.FindElementByHash(NitrogenChemistryElements.AmmoniaHash);
            Element hclGas = ElementLoader.FindElementByHash(ChlorAlkaliElements.HydrogenChlorideHash);
            if (so2 != null) shcSO2 = so2.specificHeatCapacity;
            if (water != null) shcWater = water.specificHeatCapacity;
            if (dirtyWater != null) shcDirtyWater = dirtyWater.specificHeatCapacity;
            if (h2so3 != null) shcH2SO3 = h2so3.specificHeatCapacity;
            if (o2 != null) shcO2 = o2.specificHeatCapacity;
            if (nh3 != null) shcNH3 = nh3.specificHeatCapacity;
            if (hclGas != null) shcHClGas = hclGas.specificHeatCapacity;
            shcReady = true;
        }

        public static void EnsureDbEntries()
        {
            Db db = Db.Get();
            if (db == null) return;

            if (AcidCorrosionStatusItem == null)
            {
                AcidCorrosionStatusItem = new StatusItem(
                    AcidDamageStatusId,
                    "DUPLICANTS",
                    "",
                    StatusItem.IconType.Exclamation,
                    NotificationType.Bad,
                    allow_multiples: false,
                    OverlayModes.None.ID);
            }

            if (AcidCorrosionDeath == null && db.Deaths != null)
            {
                AcidCorrosionDeath = db.Deaths.TryGet(AcidDeathId);
                if (AcidCorrosionDeath == null)
                {
                    AcidCorrosionDeath = new Death(
                        AcidDeathId,
                        db.Deaths,
                        Strings.Get("STRINGS.DUPLICANTS.DEATHS.ONIUTILS_ACIDCORROSION.NAME"),
                        Strings.Get("STRINGS.DUPLICANTS.DEATHS.ONIUTILS_ACIDCORROSION.DESCRIPTION"),
                        "dead_on_back",
                        "dead_on_back");
                }
                RegisterResourceInDbTable(db, AcidCorrosionDeath);
            }
        }

        // Db.Initialize calls CollectResources(Root, ResourceTable) before Postfix patches run,
        // so custom Death resources must also be appended to ResourceTable for save deserialization.
        public static void RegisterResourceInDbTable(Db db, Resource resource)
        {
            if (db == null || resource == null || resource.Guid == null || db.ResourceTable == null)
            {
                return;
            }
            for (int i = 0; i < db.ResourceTable.Count; i++)
            {
                Resource existing = db.ResourceTable[i];
                if (existing != null && existing.Guid == resource.Guid)
                {
                    return;
                }
            }
            db.ResourceTable.Add(resource);
        }

        public static bool CanAbsorbIntoLiquid(
            int ventCell,
            SimHashes gasHash,
            float gasMass,
            float gasTemp,
            out SimHashes productHash,
            out float absorbGasMass,
            out float usedLiquidMass,
            out float remainingLiquidMass,
            out float mixedTemp,
            out SimHashes liquidHash,
            out float dirtMass)
        {
            productHash = SimHashes.Vacuum;
            absorbGasMass = 0f;
            usedLiquidMass = 0f;
            remainingLiquidMass = 0f;
            mixedTemp = gasTemp;
            liquidHash = SimHashes.Vacuum;
            dirtMass = 0f;

            if (!ChemistryTickLock.IsReady() || !SulfurChemistryElements.EnsureIndices() || !Grid.IsValidCell(ventCell) || Grid.Solid[ventCell]
                || SemiPermeableTileManager.IsSemiPermeableTile(ventCell))
            {
                return false;
            }
            EnsureShc();

            ushort cellElemIdx = Grid.ElementIdx[ventCell];
            float cellMass = Grid.Mass[ventCell];
            float cellTemp = Grid.Temperature[ventCell];
            if (cellMass < MinMassKg)
            {
                return false;
            }

            bool isWater = cellElemIdx == SulfurChemistryElements.WaterIdx;
            bool isDirty = cellElemIdx == SulfurChemistryElements.DirtyWaterIdx;
            float liqShc = isDirty ? shcDirtyWater : shcWater;
            float effWater = isDirty ? cellMass * SulfurChemistryReactions.DirtyWaterWaterFrac : cellMass;
            SimHashes baseLiqHash = isDirty ? SimHashes.DirtyWater : SimHashes.Water;

            if (gasHash == SulfurChemistryElements.SulfurDioxideHash && (isWater || isDirty))
            {
                float maxAbsorb = effWater * SulfurChemistryReactions.SO2PerWater;
                absorbGasMass = gasMass > 0f ? Mathf.Min(gasMass, maxAbsorb) : Mathf.Min(1f, maxAbsorb);
                if (absorbGasMass < MinMassKg)
                {
                    return false;
                }

                mixedTemp = SulfurChemistryReactions.CalculateMixedTemperature(cellMass, liqShc, cellTemp, absorbGasMass, shcSO2, gasTemp);
                if (mixedTemp >= SulfurChemistryElements.H2SO3DecompTempK)
                {
                    return false;
                }

                float usedWater = absorbGasMass * SulfurChemistryReactions.WaterPerSO2;
                float usedLiq = isDirty ? usedWater / SulfurChemistryReactions.DirtyWaterWaterFrac : usedWater;
                usedLiquidMass = usedWater;
                remainingLiquidMass = cellMass - usedLiq;
                dirtMass = isDirty ? usedLiq * SulfurChemistryReactions.DirtyWaterDryMatterFrac : 0f;
                productHash = SulfurChemistryElements.SulfurousAcidHash;
                liquidHash = baseLiqHash;
                return true;
            }

            if (gasHash == SulfurChemistryElements.SulfurTrioxideHash && (isWater || isDirty)
                && SulfurChemistryReactions.GetSO3HydrationParams(SulfurChemistryElements.SulfurTrioxideHash, out float shcSO3, out float so3HeatKDTUPerKg))
            {
                float maxAbsorb = effWater * SulfurChemistryReactions.SO3PerWater;
                absorbGasMass = gasMass > 0f ? Mathf.Min(gasMass, maxAbsorb) : Mathf.Min(1f, maxAbsorb);
                if (absorbGasMass < MinMassKg)
                {
                    return false;
                }

                float usedWater = absorbGasMass * SulfurChemistryReactions.WaterPerSO3;
                float usedLiq = isDirty ? usedWater / SulfurChemistryReactions.DirtyWaterWaterFrac : usedWater;
                float remLiq = cellMass - usedLiq;
                float remEffWater = isDirty ? remLiq * SulfurChemistryReactions.DirtyWaterWaterFrac : remLiq;
                if (!SulfurChemistryReactions.TryComputeSO3HydrationTemp(
                    absorbGasMass, shcSO3, gasTemp, so3HeatKDTUPerKg, usedWater, remEffWater, cellTemp, out mixedTemp))
                {
                    return false;
                }

                usedLiquidMass = usedWater;
                remainingLiquidMass = remLiq;
                dirtMass = isDirty ? usedLiq * SulfurChemistryReactions.DirtyWaterDryMatterFrac : 0f;
                productHash = SulfurChemistryElements.SulfuricAcidHash;
                liquidHash = baseLiqHash;
                return true;
            }

            if (gasHash == ChlorAlkaliElements.HydrogenChlorideHash && (isWater || isDirty))
            {
                float maxAbsorb = effWater * ChlorAlkaliReactions.HClPerWater;
                absorbGasMass = gasMass > 0f ? Mathf.Min(gasMass, maxAbsorb) : Mathf.Min(1f, maxAbsorb);
                if (absorbGasMass < MinMassKg)
                {
                    return false;
                }

                mixedTemp = SulfurChemistryReactions.CalculateMixedTemperature(cellMass, liqShc, cellTemp, absorbGasMass, shcHClGas, gasTemp);
                if (mixedTemp >= ChlorAlkaliElements.HClDecompTempK)
                {
                    return false;
                }

                float usedWater = absorbGasMass * ChlorAlkaliReactions.WaterPerHCl;
                float usedLiq = isDirty ? usedWater / SulfurChemistryReactions.DirtyWaterWaterFrac : usedWater;
                usedLiquidMass = usedWater;
                remainingLiquidMass = cellMass - usedLiq;
                dirtMass = isDirty ? usedLiq * SulfurChemistryReactions.DirtyWaterDryMatterFrac : 0f;
                productHash = ChlorAlkaliElements.HydrochloricAcidHash;
                liquidHash = baseLiqHash;
                return true;
            }

            if (gasHash == SimHashes.Oxygen && cellElemIdx == SulfurChemistryElements.SulfurousAcidIdx)
            {
                float maxAbsorb = cellMass * SulfurChemistryReactions.O2PerH2SO3;
                absorbGasMass = gasMass > 0f ? Mathf.Min(gasMass, maxAbsorb) : Mathf.Min(1f, maxAbsorb);
                if (absorbGasMass < MinMassKg)
                {
                    return false;
                }

                mixedTemp = SulfurChemistryReactions.CalculateMixedTemperature(cellMass, shcH2SO3, cellTemp, absorbGasMass, shcO2, gasTemp);
                usedLiquidMass = absorbGasMass * SulfurChemistryReactions.H2SO3PerO2;
                remainingLiquidMass = cellMass - usedLiquidMass;
                productHash = SulfurChemistryElements.SulfuricAcidHash;
                liquidHash = SulfurChemistryElements.SulfurousAcidHash;
                return true;
            }

            if (NitrogenChemistryElements.EnsureIndices()
                && gasHash == NitrogenChemistryElements.AmmoniaHash
                && (isWater || isDirty))
            {
                float maxAbsorb = effWater * NitrogenChemistryReactions.NH3PerWater;
                absorbGasMass = gasMass > 0f ? Mathf.Min(gasMass, maxAbsorb) : Mathf.Min(1f, maxAbsorb);
                if (absorbGasMass < MinMassKg)
                {
                    return false;
                }

                mixedTemp = SulfurChemistryReactions.CalculateMixedTemperature(cellMass, liqShc, cellTemp, absorbGasMass, shcNH3, gasTemp);
                if (mixedTemp >= NitrogenChemistryElements.AmmoniaWaterDecompTempK)
                {
                    return false;
                }

                float usedWater = absorbGasMass * NitrogenChemistryReactions.WaterPerNH3;
                float usedLiq = isDirty ? usedWater / SulfurChemistryReactions.DirtyWaterWaterFrac : usedWater;
                usedLiquidMass = usedWater;
                remainingLiquidMass = cellMass - usedLiq;
                dirtMass = isDirty ? usedLiq * SulfurChemistryReactions.DirtyWaterDryMatterFrac : 0f;
                productHash = NitrogenChemistryElements.AmmoniaWaterHash;
                liquidHash = baseLiqHash;
                return true;
            }

            return false;
        }

        /// <summary>
        /// Checks whether remaining liquid mass can be merged into surrounding cells of the same liquid
        /// (or adjacent Vacuum/Gas surface pockets reached via a bounded BFS through that liquid).
        /// When applyMerge is true, actually transfers the mass and returns true if all remaining mass fit.
        /// </summary>
        public static bool TryMergeLiquidOut(int originCell, SimHashes liquidHash, float remainingMass, float liquidTemp, bool applyMerge)
        {
            if (remainingMass <= MinMassKg)
            {
                return true;
            }

            Element liquidElem = ElementLoader.FindElementByHash(liquidHash);
            if (liquidElem == null)
            {
                return false;
            }
            ushort liquidIdx = liquidElem.idx;
            ushort vacIdx = SulfurChemistryElements.VacuumIdx;
            float maxMass = liquidElem.maxMass;

            int width = Grid.WidthInCells;
            int height = Grid.HeightInCells;

            bfsQueue.Clear();
            bfsVisited.Clear();
            mergeTargets.Clear();

            bfsVisited.Add(originCell);
            bfsQueue.Enqueue(originCell);

            float availableCap = 0f;
            int visitedCount = 0;

            while (bfsQueue.Count > 0 && visitedCount < MaxMergeBfsCells && availableCap < remainingMass)
            {
                int cur = bfsQueue.Dequeue();
                visitedCount++;
                int cx = cur % width;
                int cy = cur / width;

                for (int d = 0; d < 4; d++)
                {
                    int nx = cx + BfsDX[d];
                    int ny = cy + BfsDY[d];
                    if (nx < 0 || ny < 0 || nx >= width || ny >= height)
                    {
                        continue;
                    }
                    int nCell = ny * width + nx;
                    if (!bfsVisited.Add(nCell) || Grid.Solid[nCell] || ChemistryTickLock.IsCellLocked(nCell))
                    {
                        continue;
                    }

                    ushort nIdx = Grid.ElementIdx[nCell];
                    if (nIdx == liquidIdx)
                    {
                        float cap = Mathf.Max(0f, maxMass - (Grid.Mass[nCell] + ChemistryTickLock.GetPendingLiquidAdd(nCell)));
                        if (cap > MinMassKg)
                        {
                            availableCap += cap;
                            mergeTargets.Add(nCell);
                        }
                        bfsQueue.Enqueue(nCell);
                    }
                    else if (nIdx == vacIdx || (Grid.Element[nCell] != null && Grid.Element[nCell].IsGas))
                    {
                        // Surface pocket adjacent to the liquid pool: can accept displaced liquid up to maxMass.
                        availableCap += maxMass;
                        mergeTargets.Add(nCell);
                    }
                }
            }

            if (availableCap < remainingMass - MinMassKg)
            {
                return false;
            }

            if (!applyMerge)
            {
                return true;
            }

            float left = remainingMass;
            byte srcDiseaseIdx = Grid.DiseaseIdx[originCell];
            int srcDiseaseCount = Grid.DiseaseCount[originCell];
            float srcMassTotal = Mathf.Max(remainingMass, Grid.Mass[originCell]);

            for (int i = 0; i < mergeTargets.Count && left > MinMassKg; i++)
            {
                int target = mergeTargets[i];
                ushort tIdx = Grid.ElementIdx[target];
                float cap = tIdx == liquidIdx
                    ? Mathf.Max(0f, maxMass - (Grid.Mass[target] + ChemistryTickLock.GetPendingLiquidAdd(target)))
                    : maxMass;
                if (cap <= MinMassKg)
                {
                    continue;
                }

                float move = Mathf.Min(left, cap);
                int movedDisease = srcDiseaseCount > 0 ? Mathf.RoundToInt(srcDiseaseCount * (move / srcMassTotal)) : 0;

                if (tIdx == liquidIdx || tIdx == vacIdx)
                {
                    SimMessages.AddRemoveSubstance(target, liquidHash, CellEventLogger.Instance.ExhaustSimUpdate,
                        move, liquidTemp, srcDiseaseIdx, movedDisease);
                    ChemistryTickLock.RecordPendingLiquidAdd(target, move);
                }
                else
                {
                    // Displace gas cell with liquid
                    SimMessages.ReplaceAndDisplaceElement(target, liquidHash, CellEventLogger.Instance.ReceiveElementChanged,
                        move, liquidTemp, srcDiseaseIdx, movedDisease);
                    ChemistryTickLock.LockCell(target);
                }
                left -= move;
            }

            return left <= MinMassKg;
        }

        public static SimHashes PeekVentGasElement(Vent vent, out float peekMass, out float peekTemp)
        {
            peekMass = 0f;
            peekTemp = 293.15f;
            if (vent == null)
            {
                return SimHashes.Vacuum;
            }

            Storage storage = vent.GetComponent<Storage>();
            if (storage != null && storage.items != null)
            {
                for (int i = 0; i < storage.items.Count; i++)
                {
                    GameObject item = storage.items[i];
                    if (item == null) continue;
                    PrimaryElement pe = item.GetComponent<PrimaryElement>();
                    if (pe != null && pe.Mass > MinMassKg && pe.Element != null && pe.Element.IsGas)
                    {
                        peekMass = pe.Mass;
                        peekTemp = pe.Temperature;
                        return pe.ElementID;
                    }
                }
            }

            // Also peek connected gas conduit input cell so Vent.GetEndPointState stays Ready
            // and allows ConduitConsumer to pull the reacting gas into storage.
            Building building = vent.GetComponent<Building>();
            if (building != null && Game.Instance != null && Game.Instance.gasConduitFlow != null)
            {
                int inputCell = building.GetUtilityInputCell();
                if (Grid.IsValidCell(inputCell))
                {
                    ConduitFlow.ConduitContents contents = Game.Instance.gasConduitFlow.GetContents(inputCell);
                    if (contents.mass > MinMassKg)
                    {
                        peekMass = contents.mass;
                        peekTemp = contents.temperature;
                        return contents.element;
                    }
                }
            }

            return SimHashes.Vacuum;
        }
    }

    /// <summary>
    /// Attaches to every standard Duplicant to apply fast Sulfuric Acid corrosion damage.
    /// Airtight suits (atmosuit / leadsuit) and transit tubes grant full immunity.
    /// </summary>
    public class SulfuricAcidDamageMonitor : KMonoBehaviour, ISim200ms
    {
        [MyCmpGet]
        private Health health = null;

        [MyCmpGet]
        private KPrefabID prefabId = null;

        [MyCmpGet]
        private SuitEquipper suitEquipper = null;

        [MyCmpGet]
        private KSelectable selectable = null;

        private bool isCorroding;

        private readonly List<int> acidCells = new List<int>(9);

        // 3x3 offsets around rootCell, ordered center -> upper body -> orthogonal -> diagonal.
        private static readonly CellOffset[] AcidSearchOffsets = new CellOffset[]
        {
            new CellOffset(0, 0),
            new CellOffset(0, 1),
            new CellOffset(-1, 0),
            new CellOffset(1, 0),
            new CellOffset(0, -1),
            new CellOffset(-1, 1),
            new CellOffset(1, 1),
            new CellOffset(-1, -1),
            new CellOffset(1, -1),
        };

        public void Sim200ms(float dt)
        {
            if (health == null || health.IsDefeated() || !SulfurChemistryElements.EnsureIndices())
            {
                SetCorroding(false);
                return;
            }

            if (prefabId != null && prefabId.HasTag(GameTags.InTransitTube))
            {
                SetCorroding(false);
                return;
            }

            if (prefabId != null && prefabId.HasTag(GameTags.HasSuitTank) && suitEquipper != null && suitEquipper.IsWearingAirtightSuit() != null)
            {
                SetCorroding(false);
                return;
            }

            float availMass = CollectSulfuricAcidCells(acidCells);
            bool inAcid = availMass > 0.1f;
            SetCorroding(inAcid);
            if (!inAcid || health.State == Health.HealthState.Invincible)
            {
                return;
            }

            // 1 HP damage consumes 1 kg SulfuricAcid.
            float desiredDmg = SulfurChemistryHazards.AcidDamagePerSecond * dt;
            float actualDmg = Mathf.Min(desiredDmg, Mathf.Min(availMass, health.hitPoints));
            if (actualDmg <= 0.0001f)
            {
                return;
            }

            float remConsume = actualDmg;
            ushort acidIdx = SulfurChemistryElements.SulfuricAcidIdx;
            for (int i = 0; i < acidCells.Count && remConsume > 0.0001f; i++)
            {
                int c = acidCells[i];
                if (Grid.ElementIdx[c] != acidIdx) continue;
                float take = Mathf.Min(remConsume, Grid.Mass[c]);
                if (take <= 0.0001f) continue;
                SimMessages.ConsumeMass(c, SulfurChemistryElements.SulfuricAcidHash, take, 1);
                remConsume -= take;
            }

            DeathCauseFix.Push(DeathCauseFix.CauseKind.AcidCorrosion, out DeathCauseFix.CauseKind prev);
            try
            {
                health.Damage(actualDmg);
            }
            finally
            {
                DeathCauseFix.Pop(prev);
            }
        }

        private float CollectSulfuricAcidCells(List<int> outCells)
        {
            outCells.Clear();
            int rootCell = Grid.PosToCell(gameObject);
            if (!Grid.IsValidCell(rootCell))
            {
                return 0f;
            }

            float total = 0f;
            ushort acidIdx = SulfurChemistryElements.SulfuricAcidIdx;
            for (int i = 0; i < AcidSearchOffsets.Length; i++)
            {
                int c = Grid.OffsetCell(rootCell, AcidSearchOffsets[i]);
                if (Grid.IsValidCell(c) && Grid.ElementIdx[c] == acidIdx && Grid.Mass[c] > 0.1f)
                {
                    outCells.Add(c);
                    total += Grid.Mass[c];
                }
            }
            return total;
        }

        private void SetCorroding(bool value)
        {
            if (isCorroding == value)
            {
                return;
            }
            isCorroding = value;
            SulfurChemistryHazards.EnsureDbEntries();
            if (selectable != null && SulfurChemistryHazards.AcidCorrosionStatusItem != null)
            {
                selectable.ToggleStatusItem(SulfurChemistryHazards.AcidCorrosionStatusItem, value);
            }
        }
    }

    [HarmonyPatch(typeof(Db), nameof(Db.Initialize))]
    public static class Db_Initialize_SulfurHazards_Patch
    {
        public static void Postfix()
        {
            SulfurChemistryHazards.EnsureDbEntries();
        }
    }

    [HarmonyPatch(typeof(MinionConfig), nameof(MinionConfig.CreatePrefab))]
    public static class MinionConfig_CreatePrefab_SulfuricAcid_Patch
    {
        public static void Postfix(GameObject __result)
        {
            if (__result != null)
            {
                __result.AddOrGet<SulfuricAcidDamageMonitor>();
            }
        }
    }

    [HarmonyPatch(typeof(GasLiquidExposureMonitor), "InitializeCustomRates")]
    public static class GasLiquidExposureMonitor_InitializeCustomRates_SO2_Patch
    {
        public static void Postfix()
        {
            Dictionary<SimHashes, float> rates =
                Traverse.Create(typeof(GasLiquidExposureMonitor)).Field("customExposureRates").GetValue<Dictionary<SimHashes, float>>();
            if (rates == null)
            {
                return;
            }

            // SO2 / SO3 gas irritate at the exact same rate as ChlorineGas (1f)
            rates[SulfurChemistryElements.SulfurDioxideHash] = 1f;
            rates[SulfurChemistryElements.SulfurTrioxideHash] = 1f;
            // Weak/strong acids and fuming liquid SO3 irritate like corrosive liquids (3f)
            rates[SulfurChemistryElements.LiquidSulfurTrioxideHash] = 3f;
            rates[SulfurChemistryElements.SulfurousAcidHash] = 3f;
            rates[SulfurChemistryElements.SulfuricAcidHash] = 3f;
        }
    }

    [HarmonyPatch(typeof(Vent), nameof(Vent.GetEndPointState))]
    public static class Vent_GetEndPointState_SulfurChem_Patch
    {
        public static void Postfix(Vent __instance, ref Vent.State __result)
        {
            if (__result != Vent.State.OverPressure || __instance == null)
            {
                return;
            }
            if (__instance.endpointType != Endpoint.Sink || __instance.conduitType != ConduitType.Gas)
            {
                return;
            }

            int cell = Grid.PosToCell(__instance.transform.GetPosition());
            if (!Grid.IsValidCell(cell) || Grid.Solid[cell])
            {
                return;
            }

            SimHashes gasHash = SulfurChemistryHazards.PeekVentGasElement(__instance, out float peekMass, out float peekTemp);
            if (gasHash == SimHashes.Vacuum)
            {
                return;
            }

            if (!SulfurChemistryHazards.CanAbsorbIntoLiquid(
                cell, gasHash, peekMass, peekTemp,
                out _, out float absorbMass, out _, out float remLiquidMass, out _, out SimHashes liquidHash, out _))
            {
                return;
            }

            // If leftover liquid would remain, verify it can merge into the surrounding pool before suppressing overpressure.
            if (remLiquidMass > 0.0005f && !SulfurChemistryHazards.TryMergeLiquidOut(cell, liquidHash, remLiquidMass, Grid.Temperature[cell], applyMerge: false))
            {
                return;
            }

            if (absorbMass > 0.0005f)
            {
                __result = Vent.State.Ready;
            }
        }
    }

    [HarmonyPatch(typeof(Exhaust), "EmitGas")]
    public static class Exhaust_EmitGas_SulfurChem_Patch
    {
        public static bool Prefix(Exhaust __instance, int cell)
        {
            if (__instance == null || !SulfurChemistryElements.EnsureIndices())
            {
                return true;
            }

            Storage storage = __instance.GetComponent<Storage>();
            Vent vent = __instance.GetComponent<Vent>();
            if (storage == null || storage.items == null || storage.items.Count == 0)
            {
                return true;
            }

            PrimaryElement gasPE = null;
            for (int i = 0; i < storage.items.Count; i++)
            {
                GameObject item = storage.items[i];
                if (item == null) continue;
                PrimaryElement pe = item.GetComponent<PrimaryElement>();
                if (pe != null && pe.Mass > 0.0005f && pe.Element != null && pe.Element.IsGas)
                {
                    gasPE = pe;
                    break;
                }
            }

            if (gasPE == null)
            {
                return true;
            }

            if (!SulfurChemistryHazards.CanAbsorbIntoLiquid(
                cell, gasPE.ElementID, gasPE.Mass, gasPE.Temperature,
                out SimHashes productHash, out float absorbGas, out float usedLiquid,
                out float remainingLiquid, out float mixedTemp, out SimHashes liquidHash, out float dirtMass))
            {
                return true;
            }

            if (ChemistryTickLock.IsCellLocked(cell) || ChemistryTickLock.HasPendingLiquid(cell))
            {
                return false;
            }

            // Try merging excess liquid out into surrounding pool.
            // If it cannot merge and liquid definitely remains, do NOT emit (let vent overpressure).
            if (remainingLiquid > 0.0005f && !SulfurChemistryHazards.TryMergeLiquidOut(cell, liquidHash, remainingLiquid, Grid.Temperature[cell], applyMerge: true))
            {
                return false;
            }

            float productMass = usedLiquid + absorbGas;
            byte cellDiseaseIdx = Grid.DiseaseIdx[cell];
            int cellDiseaseCount = Grid.DiseaseCount[cell];
            float cellMassTotal = Mathf.Max(0.001f, Grid.Mass[cell]);
            int keptDisease = remainingLiquid > 0.0005f
                ? Mathf.RoundToInt(cellDiseaseCount * (usedLiquid / cellMassTotal))
                : cellDiseaseCount;

            SimMessages.ReplaceElement(cell, productHash, CellEventLogger.Instance.ReceiveElementChanged,
                productMass, mixedTemp, cellDiseaseIdx, keptDisease);
            if (dirtMass > 0.0005f)
            {
                Element dirt = ElementLoader.FindElementByHash(SimHashes.Dirt);
                if (dirt != null && dirt.substance != null)
                {
                    dirt.substance.SpawnResource(Grid.CellToPosCCC(cell, Grid.SceneLayer.Ore), dirtMass, mixedTemp, byte.MaxValue, 0);
                }
            }
            ChemistryTickLock.LockCell(cell);

            if (vent != null)
            {
                vent.UpdateVentedMass(gasPE.ElementID, absorbGas);
            }

            float leftoverGas = gasPE.Mass - absorbGas;
            gasPE.KeepZeroMassObject = true;
            if (leftoverGas <= 0.0005f)
            {
                gasPE.Mass = 0f;
                gasPE.ModifyDiseaseCount(int.MinValue, "Exhaust.SulfurChemAbsorb");
            }
            else
            {
                // Keep unabsorbed gas in storage so normal overpressure applies to the remainder.
                gasPE.Mass = leftoverGas;
            }

            Traverse.Create(__instance).Field("recentlyExhausted").SetValue(true);
            return false;
        }
    }

    [HarmonyPatch(typeof(Db), nameof(Db.Initialize))]
    public static class Db_Initialize_SulfurChemistryHazards_Patch
    {
        public static void Postfix()
        {
            SulfurChemistryHazards.EnsureDbEntries();
        }
    }
}
