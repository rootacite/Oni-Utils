using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace OniUtils
{
    /// <summary>
    /// 1-game-second simulation pass for strong acids (H2SO4, HCl 20.2% aq) and
    /// strong alkali (NaOH 25.26% aq on amphoteric Al / Zn) corroding surrounding metals:
    ///   - Natural metal tiles (orthogonal neighbors)
    ///   - Built metal tiles / mesh tiles (self + orthogonal neighbors)
    ///   - Closed metal doors bordering a corrosive tile
    ///   - Immersed metal buildings (zero exemptions)
    ///   - Metal debris (self + orthogonal neighbors)
    ///
    /// Damage rate: 4 HP/s for buildings (scaled to material mass by dmg / MaxHitPoints),
    /// and 4%/s for natural metal tiles &amp; metal debris (matching 100-HP tiles at 4 HP/s).
    /// Reagent consumption and Hydrogen emission follow real stoichiometry
    /// (metal salts / aluminates / zincates are omitted to avoid element/reaction explosion).
    ///   - 2 Al + 2 NaOH + 2 H2O -> 2 NaAlO2 + 3 H2  (1 mol NaOH / mol Al, 1.5 mol H2 / mol Al)
    ///   - Zn   + 2 NaOH + 2 H2O -> Na2[Zn(OH)4] + H2 (2 mol NaOH / mol Zn, 1 mol H2 / mol Zn)
    /// NOTE: Nitric Acid (HNO3, oxidizing acid emitting NO2) is planned separately as a future TODO.
    /// </summary>
    public static class AcidCorrosion
    {
        public enum CorrosiveAgent
        {
            SulfuricAcid,
            HydrochloricAcid,
            SodiumHydroxideSolution
        }

        public struct MetalCorrosionSpec
        {
            public int OxidationState;
            public float MolarMass;
            public bool CorrodedByH2SO4;
            public bool CorrodedByHCl;
            public bool CorrodedByNaOH;
            public float H2PerKgMetal;
            public float H2SO4PerKgMetal;
            public float HClAqPerKgMetal;
            public float NaOHAqPerKgMetal;

            public MetalCorrosionSpec(
                int oxidationState,
                float molarMass,
                bool corrodedByH2SO4,
                bool corrodedByHCl,
                float naohMolPerMolMetal = 0f)
            {
                OxidationState = oxidationState;
                MolarMass = molarMass;
                CorrodedByH2SO4 = corrodedByH2SO4;
                CorrodedByHCl = corrodedByHCl;
                CorrodedByNaOH = naohMolPerMolMetal > 0f;
                H2PerKgMetal = (oxidationState * MolarMassH) / molarMass;
                H2SO4PerKgMetal = (oxidationState * 0.5f * SulfurChemistryElements.MolarMassH2SO4) / molarMass;
                HClAqPerKgMetal = (oxidationState * ChlorAlkaliElements.MolarMassHCl)
                    / (molarMass * ChlorAlkaliElements.HClSolutionMassFrac);
                NaOHAqPerKgMetal = naohMolPerMolMetal > 0f
                    ? (naohMolPerMolMetal * ChlorAlkaliElements.MolarMassNaOH)
                        / (molarMass * ChlorAlkaliElements.NaOHSolutionMassFrac)
                    : 0f;
            }

            public float GetAgentPerKg(CorrosiveAgent agent)
            {
                switch (agent)
                {
                    case CorrosiveAgent.SulfuricAcid:
                        return H2SO4PerKgMetal;
                    case CorrosiveAgent.HydrochloricAcid:
                        return HClAqPerKgMetal;
                    case CorrosiveAgent.SodiumHydroxideSolution:
                        return NaOHAqPerKgMetal;
                    default:
                        return 0f;
                }
            }
        }

        private const float MolarMassH = 1.00794f; // MolarMassH2 / 2 (H2 = 2.01588 g/mol)
        private const float TickIntervalSec = 1.0f;
        private const float MinAcidMassKg = 0.0005f;
        private const float MinEmitH2Kg = 0.00001f;
        private const float DebrisMinCorrodeKg = 0.05f;
        private const float BuildingDamagePerSec = 4f;
        private const float NaturalCorrodeFracPerSec = 0.04f;
        private const float DebrisCorrodeFracPerSec = 0.04f;

        private static readonly int[] NeighborDX = { 0, 1, -1, 0 };
        private static readonly int[] NeighborDY = { 1, 0, 0, -1 };

        private static readonly int[] CheckDX = { 0, 0, 1, -1, 0 };
        private static readonly int[] CheckDY = { 0, 1, 0, 0, -1 };

        // Layers checked inside an acid-occupied cell (zero exemptions: includes MeshTile, liquid conduits & bridges).
        private static readonly ObjectLayer[] SelfBuildingLayers =
        {
            ObjectLayer.FoundationTile,
            ObjectLayer.Building,
            ObjectLayer.Wire,
            ObjectLayer.WireTile,
            ObjectLayer.LogicWire,
            ObjectLayer.LogicWireTile,
            ObjectLayer.LogicGate,
            ObjectLayer.SolidConduit,
            ObjectLayer.SolidConduitTile,
            ObjectLayer.GasConduit,
            ObjectLayer.GasConduitTile,
            ObjectLayer.LiquidConduit,
            ObjectLayer.LiquidConduitTile,
            ObjectLayer.LiquidConduitConnection,
            ObjectLayer.Backwall
        };

        // Layers checked when acid flows inside a liquid conduit cell.
        private static readonly ObjectLayer[] LiquidConduitLayers =
        {
            ObjectLayer.LiquidConduit,
            ObjectLayer.LiquidConduitTile,
            ObjectLayer.LiquidConduitConnection
        };

        // Metals corroded by non-oxidizing H2SO4 / HCl and amphoteric metals corroded by NaOH(aq).
        // Metals absent from this table (Cu, Au, W, Nb, Thermium, Ir, Hg, etc.) are immune.
        private static readonly Dictionary<SimHashes, MetalCorrosionSpec> MetalSpecs = new Dictionary<SimHashes, MetalCorrosionSpec>
        {
            // Amphoteric metals: corroded by H2SO4, HCl, and aqueous NaOH.
            { SimHashes.Aluminum,         new MetalCorrosionSpec(3, 26.982f,  true,  true,  1f) },
            { SimHashes.AluminumOre,      new MetalCorrosionSpec(3, 26.982f,  true,  true,  1f) },
            { SimHashes.Zinc,             new MetalCorrosionSpec(2, 65.38f,   true,  true,  2f) },
            { SimHashes.ZincOre,          new MetalCorrosionSpec(2, 65.38f,   true,  true,  2f) },
            // Acid-only reactive metals (immune to NaOH).
            { SimHashes.Iron,             new MetalCorrosionSpec(2, 55.845f,  true,  true) },
            { SimHashes.IronOre,          new MetalCorrosionSpec(2, 55.845f,  true,  true) },
            { SimHashes.Steel,            new MetalCorrosionSpec(2, 55.845f,  true,  true) },
            { SimHashes.Cobalt,           new MetalCorrosionSpec(2, 58.933f,  true,  true) },
            { SimHashes.Cobaltite,        new MetalCorrosionSpec(2, 58.933f,  true,  true) },
            { SimHashes.Nickel,           new MetalCorrosionSpec(2, 58.693f,  true,  true) },
            { SimHashes.NickelOre,        new MetalCorrosionSpec(2, 58.693f,  true,  true) },
            { SimHashes.UraniumOre,       new MetalCorrosionSpec(4, 238.029f, true,  true) },
            { SimHashes.DepletedUranium,  new MetalCorrosionSpec(4, 238.029f, true,  true) },
            { SimHashes.EnrichedUranium,  new MetalCorrosionSpec(4, 238.029f, true,  true) },
            // Lead forms insoluble PbSO4 passivation layer in H2SO4 (lead-chamber process), but reacts with HCl.
            { SimHashes.Lead,             new MetalCorrosionSpec(2, 207.2f,   false, true) },
            { SimHashes.Galena,           new MetalCorrosionSpec(2, 207.2f,   false, true) }
        };

        // Zero building exemptions: any building/tile/pipe/reservoir/machine made of reactive metals
        // corrodes whether submerged in acid externally OR containing/carrying acid internally.

        private static float accumDt;
        private static ushort hydrogenIdx = ushort.MaxValue;
        private static bool indicesReady;

        private static string cachedSourceText;
        private static string cachedPopText;
        private static string cachedAlkaliSourceText;
        private static string cachedAlkaliPopText;

        // Per-tick caps so each target corrodes at most 4 HP/s (buildings) or 4%/s (tiles/debris) even when surrounded.
        private static readonly Dictionary<int, float> naturalDoneFrac = new Dictionary<int, float>();
        private static readonly Dictionary<int, float> buildingDoneDmg = new Dictionary<int, float>();
        private static readonly Dictionary<int, float> debrisDoneFrac = new Dictionary<int, float>();

        // Persistent fractional HP accumulator so low-HP buildings (e.g. 30 HP wires/pipes) still corrode smoothly.
        private static readonly Dictionary<int, float> fractionalBuildingHp = new Dictionary<int, float>();

        // Buildings queued for removal at the end of the pass (avoids mutating Grid/Components while iterating).
        private static readonly HashSet<GameObject> pendingDestroyBuildings = new HashSet<GameObject>();

        public static void RegisterStrings()
        {
            Strings.Add("STRINGS.ONIUTILS.ACID_CORROSION.SOURCE", "强酸腐蚀");
            Strings.Add("STRINGS.ONIUTILS.ACID_CORROSION.POP", "强酸腐蚀");
            Strings.Add("STRINGS.ONIUTILS.ALKALI_CORROSION.SOURCE", "强碱腐蚀");
            Strings.Add("STRINGS.ONIUTILS.ALKALI_CORROSION.POP", "强碱腐蚀");
        }

        public static void Reset()
        {
            accumDt = 0f;
            hydrogenIdx = ushort.MaxValue;
            indicesReady = false;
            cachedSourceText = null;
            cachedPopText = null;
            cachedAlkaliSourceText = null;
            cachedAlkaliPopText = null;
            naturalDoneFrac.Clear();
            buildingDoneDmg.Clear();
            debrisDoneFrac.Clear();
            fractionalBuildingHp.Clear();
            pendingDestroyBuildings.Clear();
        }

        private static bool EnsureIndices()
        {
            if (indicesReady && hydrogenIdx != ushort.MaxValue)
            {
                return true;
            }
            if (!SulfurChemistryElements.EnsureIndices() || !ChlorAlkaliElements.EnsureIndices())
            {
                return false;
            }
            hydrogenIdx = ElementLoader.GetElementIndex(SimHashes.Hydrogen);
            indicesReady = hydrogenIdx != ushort.MaxValue;
            return indicesReady;
        }

        private static string GetSourceText(CorrosiveAgent agent)
        {
            if (agent == CorrosiveAgent.SodiumHydroxideSolution)
            {
                if (cachedAlkaliSourceText == null)
                {
                    cachedAlkaliSourceText = Strings.Get("STRINGS.ONIUTILS.ALKALI_CORROSION.SOURCE");
                }
                return cachedAlkaliSourceText;
            }
            if (cachedSourceText == null)
            {
                cachedSourceText = Strings.Get("STRINGS.ONIUTILS.ACID_CORROSION.SOURCE");
            }
            return cachedSourceText;
        }

        private static string GetPopText(CorrosiveAgent agent)
        {
            if (agent == CorrosiveAgent.SodiumHydroxideSolution)
            {
                if (cachedAlkaliPopText == null)
                {
                    cachedAlkaliPopText = Strings.Get("STRINGS.ONIUTILS.ALKALI_CORROSION.POP");
                }
                return cachedAlkaliPopText;
            }
            if (cachedPopText == null)
            {
                cachedPopText = Strings.Get("STRINGS.ONIUTILS.ACID_CORROSION.POP");
            }
            return cachedPopText;
        }

        private static bool TryClassifyHash(SimHashes hash, out CorrosiveAgent agent)
        {
            if (hash == SulfurChemistryElements.SulfuricAcidHash)
            {
                agent = CorrosiveAgent.SulfuricAcid;
                return true;
            }
            if (hash == ChlorAlkaliElements.HydrochloricAcidHash)
            {
                agent = CorrosiveAgent.HydrochloricAcid;
                return true;
            }
            if (hash == ChlorAlkaliElements.SodiumHydroxideSolutionHash)
            {
                agent = CorrosiveAgent.SodiumHydroxideSolution;
                return true;
            }
            agent = default;
            return false;
        }

        private static SimHashes GetAgentHash(CorrosiveAgent agent)
        {
            switch (agent)
            {
                case CorrosiveAgent.SulfuricAcid:
                    return SulfurChemistryElements.SulfuricAcidHash;
                case CorrosiveAgent.HydrochloricAcid:
                    return ChlorAlkaliElements.HydrochloricAcidHash;
                default:
                    return ChlorAlkaliElements.SodiumHydroxideSolutionHash;
            }
        }

        public static bool TryGetSpec(SimHashes hash, CorrosiveAgent agent, out MetalCorrosionSpec spec)
        {
            if (MetalSpecs.TryGetValue(hash, out spec))
            {
                switch (agent)
                {
                    case CorrosiveAgent.SulfuricAcid:
                        return spec.CorrodedByH2SO4;
                    case CorrosiveAgent.HydrochloricAcid:
                        return spec.CorrodedByHCl;
                    case CorrosiveAgent.SodiumHydroxideSolution:
                        return spec.CorrodedByNaOH;
                    default:
                        return false;
                }
            }
            spec = default;
            return false;
        }

        public static bool TryGetBuildingFullStoichiometry(GameObject go, CorrosiveAgent agent, out float reagentForFull, out float h2ForFull)
        {
            reagentForFull = 0f;
            h2ForFull = 0f;
            if (go == null)
            {
                return false;
            }

            BuildingComplete bc = go.GetComponent<BuildingComplete>();
            Deconstructable decon = go.GetComponent<Deconstructable>();
            bool anyResolved = false;
            if (decon != null && decon.constructionElements != null && decon.constructionElements.Length > 0
                && bc != null && bc.Def != null && bc.Def.Mass != null && bc.Def.Mass.Length > 0)
            {
                int count = Mathf.Min(decon.constructionElements.Length, bc.Def.Mass.Length);
                for (int i = 0; i < count; i++)
                {
                    Element elem = ElementLoader.GetElement(decon.constructionElements[i]);
                    if (elem != null)
                    {
                        anyResolved = true;
                        if (TryGetSpec(elem.id, agent, out MetalCorrosionSpec spec))
                        {
                            float dm = bc.Def.Mass[i];
                            reagentForFull += dm * spec.GetAgentPerKg(agent);
                            h2ForFull += dm * spec.H2PerKgMetal;
                        }
                    }
                }
            }
            if (!anyResolved && go.TryGetComponent<PrimaryElement>(out PrimaryElement pe)
                && TryGetSpec(pe.ElementID, agent, out MetalCorrosionSpec fallbackSpec))
            {
                float dm = pe.Mass;
                reagentForFull = dm * fallbackSpec.GetAgentPerKg(agent);
                h2ForFull = dm * fallbackSpec.H2PerKgMetal;
            }

            return reagentForFull > 0f;
        }

        public static void Tick(float dt)
        {
            if (Game.Instance == null || Grid.CellCount <= 0 || !Grid.IsValidCell(0))
            {
                return;
            }
            if (!EnsureIndices())
            {
                return;
            }

            accumDt += dt;
            if (accumDt < TickIntervalSec)
            {
                return;
            }
            accumDt -= TickIntervalSec;
            if (accumDt > TickIntervalSec)
            {
                accumDt = 0f;
            }

            RunPass();
        }

        private static void RunPass()
        {
            int count = Grid.CellCount;
            int width = Grid.WidthInCells;
            int height = Grid.HeightInCells;
            ChemistryTickLock.EnsureFrame();

            naturalDoneFrac.Clear();
            buildingDoneDmg.Clear();
            debrisDoneFrac.Clear();
            pendingDestroyBuildings.Clear();

            ushort h2so4Idx = SulfurChemistryElements.SulfuricAcidIdx;
            ushort hclAqIdx = ChlorAlkaliElements.HydrochloricAcidIdx;
            ushort naohAqIdx = ChlorAlkaliElements.SodiumHydroxideSolutionIdx;
            ushort vacIdx = SulfurChemistryElements.VacuumIdx;

            for (int cell = 0; cell < count; cell++)
            {
                ushort idx = Grid.ElementIdx[cell];
                CorrosiveAgent agent;
                if (idx == h2so4Idx)
                {
                    agent = CorrosiveAgent.SulfuricAcid;
                }
                else if (idx == hclAqIdx)
                {
                    agent = CorrosiveAgent.HydrochloricAcid;
                }
                else if (idx == naohAqIdx)
                {
                    agent = CorrosiveAgent.SodiumHydroxideSolution;
                }
                else
                {
                    continue;
                }
                if (ChemistryTickLock.IsCellLocked(cell) || ChemistryTickLock.HasPendingLiquid(cell))
                {
                    continue;
                }

                float remainingAcid = Grid.Mass[cell];
                if (remainingAcid < MinAcidMassKg)
                {
                    continue;
                }

                float acidTemp = Grid.Temperature[cell];
                int cx = cell % width;
                int cy = cell / width;
                float totalAcidConsumed = 0f;
                float totalH2 = 0f;

                // A. Immersed buildings/tiles/wires/pipes in the corrosive cell itself.
                for (int i = 0; i < SelfBuildingLayers.Length && remainingAcid >= MinAcidMassKg; i++)
                {
                    GameObject go = Grid.Objects[cell, (int)SelfBuildingLayers[i]];
                    if (go != null)
                    {
                        TryCorrodeBuilding(go, agent, ref remainingAcid, ref totalAcidConsumed, ref totalH2);
                    }
                }

                // B. Orthogonal 4 neighbors: built tiles, natural metal tiles, and closed doors.
                for (int d = 0; d < 4 && remainingAcid >= MinAcidMassKg; d++)
                {
                    int nx = cx + NeighborDX[d];
                    int ny = cy + NeighborDY[d];
                    if (nx < 0 || ny < 0 || nx >= width || ny >= height)
                    {
                        continue;
                    }
                    int nCell = ny * width + nx;

                    GameObject tileGo = Grid.Objects[nCell, (int)ObjectLayer.FoundationTile];
                    if (tileGo != null)
                    {
                        TryCorrodeBuilding(tileGo, agent, ref remainingAcid, ref totalAcidConsumed, ref totalH2);
                    }
                    else if (Grid.Solid[nCell] && !ChemistryTickLock.IsCellLocked(nCell))
                    {
                        TryCorrodeNaturalTile(nCell, agent, ref remainingAcid, ref totalAcidConsumed, ref totalH2);
                    }

                    if (remainingAcid >= MinAcidMassKg)
                    {
                        GameObject bldGo = Grid.Objects[nCell, (int)ObjectLayer.Building];
                        if (bldGo != null && bldGo.GetComponent<Door>() != null)
                        {
                            TryCorrodeBuilding(bldGo, agent, ref remainingAcid, ref totalAcidConsumed, ref totalH2);
                        }
                    }
                }

                // C. Metal debris in self + 4 orthogonal neighbors.
                for (int d = 0; d < CheckDX.Length && remainingAcid >= MinAcidMassKg; d++)
                {
                    int nx = cx + CheckDX[d];
                    int ny = cy + CheckDY[d];
                    if (nx < 0 || ny < 0 || nx >= width || ny >= height)
                    {
                        continue;
                    }
                    int checkCell = ny * width + nx;
                    CorrodeDebrisInCell(checkCell, agent, ref remainingAcid, ref totalAcidConsumed, ref totalH2);
                }

                // D. Commit remaining reagent and emit Hydrogen gas.
                if (totalAcidConsumed > 0f)
                {
                    int h2Target = FindHydrogenTarget(cell, cx, cy, width, height, vacIdx, hydrogenIdx);
                    if (remainingAcid <= MinAcidMassKg)
                    {
                        if (h2Target == cell && totalH2 > MinEmitH2Kg)
                        {
                            SimMessages.ReplaceElement(cell, SimHashes.Hydrogen, CellEventLogger.Instance.ReceiveElementChanged,
                                totalH2, acidTemp, byte.MaxValue, 0);
                            totalH2 = 0f;
                        }
                        else
                        {
                            SimMessages.ReplaceElement(cell, SimHashes.Vacuum, CellEventLogger.Instance.ReceiveElementChanged,
                                0f, 0f, byte.MaxValue, 0);
                        }
                    }
                    else
                    {
                        SimHashes agentHash = GetAgentHash(agent);
                        SimMessages.ReplaceElement(cell, agentHash, CellEventLogger.Instance.ReceiveElementChanged,
                            remainingAcid, acidTemp, Grid.DiseaseIdx[cell], Grid.DiseaseCount[cell]);
                    }

                    if (totalH2 > MinEmitH2Kg)
                    {
                        SimMessages.AddRemoveSubstance(h2Target, SimHashes.Hydrogen, CellEventLogger.Instance.ExhaustSimUpdate,
                            totalH2, acidTemp, byte.MaxValue, 0);
                    }

                    ChemistryTickLock.LockCell(cell);
                }
            }

            // Internal corrosion: acid flowing inside liquid pipes / bridges / fittings.
            RunLiquidConduitPass(width, height, vacIdx);

            // Internal corrosion: acid stored inside any building Storage, Distiller bath, or Condenser coolant buffer.
            RunBuildingInternalAcidPass(width, height, vacIdx);

            // Destroy buildings reduced to 0 HP (or already at 0 HP in an acid environment) directly without repair state.
            if (pendingDestroyBuildings.Count > 0)
            {
                foreach (GameObject go in pendingDestroyBuildings)
                {
                    if (go != null)
                    {
                        Util.KDestroyGameObject(go);
                    }
                }
                pendingDestroyBuildings.Clear();
            }
        }

        private static void RunLiquidConduitPass(int width, int height, ushort vacIdx)
        {
            ConduitFlow liquidFlow = Game.Instance != null ? Game.Instance.liquidConduitFlow : null;
            if (liquidFlow == null || liquidFlow.soaInfo == null)
            {
                return;
            }

            ConduitFlow.SOAInfo soa = liquidFlow.soaInfo;
            int entries = soa.NumEntries;

            for (int i = 0; i < entries; i++)
            {
                int cell = soa.GetCell(i);
                if (!Grid.IsValidCell(cell))
                {
                    continue;
                }

                ConduitFlow.ConduitContents contents = liquidFlow.GetContents(cell);
                if (contents.mass < MinAcidMassKg)
                {
                    continue;
                }

                if (!TryClassifyHash(contents.element, out CorrosiveAgent agent))
                {
                    continue;
                }

                float remainingAcid = contents.mass;
                float totalAcidConsumed = 0f;
                float totalH2 = 0f;

                GameObject conduitGo = soa.GetConduitGO(i);
                if (conduitGo != null)
                {
                    TryCorrodeBuilding(conduitGo, agent, ref remainingAcid, ref totalAcidConsumed, ref totalH2);
                }

                for (int l = 0; l < LiquidConduitLayers.Length && remainingAcid >= MinAcidMassKg; l++)
                {
                    GameObject go = Grid.Objects[cell, (int)LiquidConduitLayers[l]];
                    if (go != null && go != conduitGo)
                    {
                        TryCorrodeBuilding(go, agent, ref remainingAcid, ref totalAcidConsumed, ref totalH2);
                    }
                }

                if (totalAcidConsumed > 0f)
                {
                    liquidFlow.RemoveElement(cell, totalAcidConsumed);
                    if (totalH2 > MinEmitH2Kg)
                    {
                        int cx = cell % width;
                        int cy = cell / width;
                        int h2Target = FindHydrogenTarget(cell, cx, cy, width, height, vacIdx, hydrogenIdx);
                        SimMessages.AddRemoveSubstance(h2Target, SimHashes.Hydrogen, CellEventLogger.Instance.ExhaustSimUpdate,
                            totalH2, contents.temperature, byte.MaxValue, 0);
                    }
                }
            }
        }

        private static void RunBuildingInternalAcidPass(int width, int height, ushort vacIdx)
        {
            if (Components.BuildingCompletes == null)
            {
                return;
            }

            List<BuildingComplete> buildings = Components.BuildingCompletes.Items;

            for (int i = 0; i < buildings.Count; i++)
            {
                BuildingComplete bc = buildings[i];
                if (bc == null)
                {
                    continue;
                }
                GameObject go = bc.gameObject;
                if (go == null)
                {
                    continue;
                }

                int cell = Grid.PosToCell(go);
                if (!Grid.IsValidCell(cell))
                {
                    continue;
                }

                // 1. Standard Storage components (reservoirs, pumps, bottlers, emptiers, scrubbers, contactors, rocket tanks, etc.)
                Storage[] storages = go.GetComponents<Storage>();
                if (storages != null)
                {
                    for (int sIdx = 0; sIdx < storages.Length; sIdx++)
                    {
                        Storage storage = storages[sIdx];
                        if (storage == null || storage.items == null || storage.items.Count == 0)
                        {
                            continue;
                        }

                        for (int j = storage.items.Count - 1; j >= 0; j--)
                        {
                            GameObject item = storage.items[j];
                            if (item == null || !item.TryGetComponent<PrimaryElement>(out PrimaryElement pe) || pe.Mass < MinAcidMassKg)
                            {
                                continue;
                            }

                            if (!TryClassifyHash(pe.ElementID, out CorrosiveAgent agent))
                            {
                                continue;
                            }

                            float remainingAcid = pe.Mass;
                            float totalAcidConsumed = 0f;
                            float totalH2 = 0f;
                            float acidTemp = pe.Temperature;

                            TryCorrodeBuilding(go, agent, ref remainingAcid, ref totalAcidConsumed, ref totalH2);
                            if (totalAcidConsumed <= 0f)
                            {
                                continue;
                            }

                            if (remainingAcid <= MinAcidMassKg)
                            {
                                storage.Remove(item, do_disease_transfer: false);
                                Util.KDestroyGameObject(item);
                            }
                            else
                            {
                                pe.Mass = remainingAcid;
                                storage.Trigger(-1697596308, item);
                                storage.Trigger(-778359855, storage);
                            }

                            EmitHydrogenFromCell(cell, width, height, vacIdx, totalH2, acidTemp);
                        }
                    }
                }

                // 2. Custom black-box Distiller liquid bath
                if (go.TryGetComponent<Distiller>(out Distiller distiller) && distiller != null)
                {
                    if (distiller.TryGetCorrosiveInfo(out CorrosiveAgent agent, out float availAcid, out float acidTemp) && availAcid >= MinAcidMassKg)
                    {
                        float remainingAcid = availAcid;
                        float totalAcidConsumed = 0f;
                        float totalH2 = 0f;
                        TryCorrodeBuilding(go, agent, ref remainingAcid, ref totalAcidConsumed, ref totalH2);
                        if (totalAcidConsumed > 0f)
                        {
                            distiller.ConsumeCorrosiveMass(agent, totalAcidConsumed);
                            EmitHydrogenFromCell(cell, width, height, vacIdx, totalH2, acidTemp);
                        }
                    }
                }

                // 3. Custom black-box Condenser coolant buffer
                if (go.TryGetComponent<Condenser>(out Condenser condenser) && condenser != null)
                {
                    if (condenser.TryGetCorrosiveCoolantInfo(out CorrosiveAgent agent, out float availAcid, out float acidTemp) && availAcid >= MinAcidMassKg)
                    {
                        float remainingAcid = availAcid;
                        float totalAcidConsumed = 0f;
                        float totalH2 = 0f;
                        TryCorrodeBuilding(go, agent, ref remainingAcid, ref totalAcidConsumed, ref totalH2);
                        if (totalAcidConsumed > 0f)
                        {
                            condenser.ConsumeAcidCoolant(totalAcidConsumed);
                            EmitHydrogenFromCell(cell, width, height, vacIdx, totalH2, acidTemp);
                        }
                    }
                }
            }
        }

        private static void EmitHydrogenFromCell(int cell, int width, int height, ushort vacIdx, float h2Mass, float tempK)
        {
            if (h2Mass <= MinEmitH2Kg)
            {
                return;
            }
            int cx = cell % width;
            int cy = cell / width;
            int h2Target = FindHydrogenTarget(cell, cx, cy, width, height, vacIdx, hydrogenIdx);
            SimMessages.AddRemoveSubstance(h2Target, SimHashes.Hydrogen, CellEventLogger.Instance.ExhaustSimUpdate,
                h2Mass, tempK, byte.MaxValue, 0);
        }

        private static void TryCorrodeNaturalTile(
            int nCell, CorrosiveAgent agent,
            ref float remainingAcid, ref float totalAcidConsumed, ref float totalH2)
        {
            Element elem = Grid.Element[nCell];
            if (elem == null || !TryGetSpec(elem.id, agent, out MetalCorrosionSpec spec))
            {
                return;
            }
            float tileMass = Grid.Mass[nCell];
            if (tileMass <= MinAcidMassKg)
            {
                return;
            }

            naturalDoneFrac.TryGetValue(nCell, out float done);
            float remainFrac = 1f - done;
            if (remainFrac <= 0.001f)
            {
                return;
            }

            float dmFull = tileMass * NaturalCorrodeFracPerSec * remainFrac;
            float needAcid = dmFull * spec.GetAgentPerKg(agent);
            if (needAcid <= 0f)
            {
                return;
            }

            float scale = Mathf.Min(1f, remainingAcid / needAcid);
            if (scale <= 0f)
            {
                return;
            }

            float usedAcid = needAcid * scale;
            float usedMetal = dmFull * scale;
            remainingAcid -= usedAcid;
            totalAcidConsumed += usedAcid;
            totalH2 += usedMetal * spec.H2PerKgMetal;
            naturalDoneFrac[nCell] = done + remainFrac * scale;

            float dmg = Grid.Damage[nCell] + NaturalCorrodeFracPerSec * remainFrac * scale;
            if (dmg >= 1f)
            {
                Grid.Damage[nCell] = 0f;
                // Dissolve cleanly without spawning 50% ghost debris.
                SimMessages.ReplaceElement(nCell, SimHashes.Vacuum, CellEventLogger.Instance.ReceiveElementChanged,
                    0f, 0f, byte.MaxValue, 0);
                ChemistryTickLock.LockCell(nCell);
            }
            else
            {
                Grid.Damage[nCell] = dmg;
            }
        }

        private static void TryCorrodeBuilding(
            GameObject go, CorrosiveAgent agent,
            ref float remainingAcid, ref float totalAcidConsumed, ref float totalH2)
        {
            if (go == null || pendingDestroyBuildings.Contains(go)
                || !go.TryGetComponent<BuildingComplete>(out _)
                || !go.TryGetComponent<BuildingHP>(out BuildingHP hp))
            {
                return;
            }
            if (hp.invincible || hp.MaxHitPoints <= 0)
            {
                return;
            }
            int hpId = hp.GetInstanceID();
            if (!TryGetBuildingFullStoichiometry(go, agent, out float acidForFull, out float h2ForFull))
            {
                return;
            }
            // Any corrodible building already at 0 HP in an acid environment vanishes on the next tick.
            if (hp.IsBroken || hp.HitPoints <= 0)
            {
                fractionalBuildingHp.Remove(hpId);
                pendingDestroyBuildings.Add(go);
                return;
            }
            buildingDoneDmg.TryGetValue(hpId, out float doneDmg);
            float remainDmg = Mathf.Min(BuildingDamagePerSec - doneDmg, hp.HitPoints);
            if (remainDmg <= 0.001f)
            {
                return;
            }

            float fracOfMaxHp = remainDmg / hp.MaxHitPoints;
            float needAcid = acidForFull * fracOfMaxHp;
            if (needAcid <= 0f)
            {
                return;
            }

            float scale = Mathf.Min(1f, remainingAcid / needAcid);
            if (scale <= 0f)
            {
                return;
            }

            float dmgApplied = remainDmg * scale;
            float fracApplied = fracOfMaxHp * scale;
            float usedAcid = needAcid * scale;
            remainingAcid -= usedAcid;
            totalAcidConsumed += usedAcid;
            totalH2 += h2ForFull * fracApplied;
            buildingDoneDmg[hpId] = doneDmg + dmgApplied;

            fractionalBuildingHp.TryGetValue(hpId, out float acc);
            acc += dmgApplied;
            int intDmg = Mathf.FloorToInt(acc);
            if (intDmg >= hp.HitPoints)
            {
                // Destroy directly instead of entering broken / pending-repair state or spawning repair alerts.
                fractionalBuildingHp.Remove(hpId);
                pendingDestroyBuildings.Add(go);
                return;
            }
            if (intDmg >= 1)
            {
                acc -= intDmg;
                go.BoxingTrigger(-794517298, new BuildingHP.DamageSourceInfo
                {
                    damage = intDmg,
                    source = GetSourceText(agent),
                    popString = GetPopText(agent)
                });
            }

            if (hp == null || hp.HitPoints <= 0)
            {
                fractionalBuildingHp.Remove(hpId);
                if (go != null)
                {
                    pendingDestroyBuildings.Add(go);
                }
            }
            else
            {
                fractionalBuildingHp[hpId] = acc;
            }
        }

        private static void CorrodeDebrisInCell(
            int checkCell, CorrosiveAgent agent,
            ref float remainingAcid, ref float totalAcidConsumed, ref float totalH2)
        {
            GameObject head = Grid.Objects[checkCell, (int)ObjectLayer.Pickupables];
            if (head == null)
            {
                return;
            }
            Pickupable headPickup = head.GetComponent<Pickupable>();
            ObjectLayerListItem node = headPickup != null ? headPickup.objectLayerListItem : null;

            while (node != null && remainingAcid >= MinAcidMassKg)
            {
                // Always capture nextItem before destroying the current GameObject.
                ObjectLayerListItem next = node.nextItem;
                Pickupable p = node.pickupable;
                node = next;

                if (p == null || p.storage != null || p.KPrefabID == null
                    || p.KPrefabID.HasTag(GameTags.Stored) || p.KPrefabID.HasTag(GameTags.StoredPrivate))
                {
                    continue;
                }

                PrimaryElement pe = p.PrimaryElement;
                if (pe == null || pe.Mass <= MinAcidMassKg)
                {
                    continue;
                }

                if (!TryGetSpec(pe.ElementID, agent, out MetalCorrosionSpec spec))
                {
                    continue;
                }

                int pId = p.GetInstanceID();
                debrisDoneFrac.TryGetValue(pId, out float done);
                float remainFrac = 1f - done;
                if (remainFrac <= 0.001f)
                {
                    continue;
                }

                float targetDm = Mathf.Min(pe.Mass, Mathf.Max(DebrisMinCorrodeKg, pe.Mass * DebrisCorrodeFracPerSec)) * remainFrac;
                float needAcid = targetDm * spec.GetAgentPerKg(agent);
                if (needAcid <= 0f)
                {
                    continue;
                }

                float scale = Mathf.Min(1f, remainingAcid / needAcid);
                if (scale <= 0f)
                {
                    break;
                }

                float usedMetal = targetDm * scale;
                float usedAcid = needAcid * scale;
                remainingAcid -= usedAcid;
                totalAcidConsumed += usedAcid;
                totalH2 += usedMetal * spec.H2PerKgMetal;
                debrisDoneFrac[pId] = done + remainFrac * scale;

                pe.Mass -= usedMetal;
                if (pe.Mass <= MinAcidMassKg)
                {
                    Util.KDestroyGameObject(p.gameObject);
                }
            }
        }

        private static int FindHydrogenTarget(int selfCell, int cx, int cy, int width, int height, ushort vacIdx, ushort h2Idx)
        {
            // Prefer open vacuum or existing Hydrogen (up -> right -> left -> down).
            for (int d = 0; d < 4; d++)
            {
                int nx = cx + NeighborDX[d];
                int ny = cy + NeighborDY[d];
                if (nx < 0 || ny < 0 || nx >= width || ny >= height) continue;
                int nCell = ny * width + nx;
                if (Grid.Solid[nCell]) continue;
                ushort nIdx = Grid.ElementIdx[nCell];
                if (nIdx == vacIdx || nIdx == h2Idx) return nCell;
            }
            // Next prefer any non-solid gas tile.
            for (int d = 0; d < 4; d++)
            {
                int nx = cx + NeighborDX[d];
                int ny = cy + NeighborDY[d];
                if (nx < 0 || ny < 0 || nx >= width || ny >= height) continue;
                int nCell = ny * width + nx;
                if (Grid.Solid[nCell]) continue;
                Element e = Grid.Element[nCell];
                if (e != null && e.IsGas) return nCell;
            }
            return selfCell;
        }
    }

    [HarmonyPatch(typeof(Game), "SimEveryTick")]
    public static class Game_SimEveryTick_AcidCorrosion_Patch
    {
        public static void Postfix(float dt)
        {
            AcidCorrosion.Tick(dt);
        }
    }
}
