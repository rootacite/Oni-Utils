using System.Collections.Generic;
using HarmonyLib;
using Klei.AI;
using TUNING;
using UnityEngine;

namespace OniUtils
{
    /// <summary>
    /// Redirects Duplicant urinary waste from vanilla DirtyWater to SuspendedDirtyWater,
    /// while keeping WaterPurifier and FertilizerMaker compatible with SuspendedDirtyWater.
    ///   - FlushToilet / WallToilet (via ToiletWorkableUse + FlushToilet status/descriptor patches)
    ///   - Floor pee &amp; airtight-suit pee (via PeeChore.StatesInstance.SpawnDirtyWater)
    ///   - WaterPurifier (adds a parallel ElementConverter + output dispenser filter entry)
    ///   - FertilizerMaker (conduit bridge feeding SuspendedDirtyWater into DirtyWater converter slot)
    /// </summary>
    [HarmonyPatch(typeof(ToiletWorkableUse), "OnCompleteWork")]
    public static class ToiletWorkableUse_OnCompleteWork_SuspendedDW_Patch
    {
        public static void Postfix(ToiletWorkableUse __instance)
        {
            if (__instance == null) return;
            // Only replace biological urinary waste (leave bionic Gunk untouched).
            if (__instance.lastElementRemovedFromDupe == SimHashes.DirtyWater)
            {
                __instance.lastElementRemovedFromDupe = NitrogenChemistryElements.SuspendedDirtyWaterHash;
            }
        }
    }

    [HarmonyPatch(typeof(FlushToilet.SMInstance), nameof(FlushToilet.SMInstance.HasContaminatedMass))]
    public static class FlushToilet_HasContaminatedMass_SuspendedDW_Patch
    {
        public static void Postfix(FlushToilet.SMInstance __instance, ref bool __result)
        {
            if (__result || __instance == null) return;
            Storage storage = __instance.GetComponent<Storage>();
            if (storage == null || storage.items == null) return;
            for (int i = 0; i < storage.items.Count; i++)
            {
                GameObject item = storage.items[i];
                if (item == null) continue;
                PrimaryElement pe = item.GetComponent<PrimaryElement>();
                if (pe != null && pe.ElementID == NitrogenChemistryElements.SuspendedDirtyWaterHash && pe.Mass > 0f)
                {
                    __result = true;
                    return;
                }
            }
        }
    }

    [HarmonyPatch(typeof(FlushToilet), nameof(FlushToilet.EffectDescriptors))]
    public static class FlushToilet_EffectDescriptors_SuspendedDW_Patch
    {
        public static void Postfix(FlushToilet __instance, ref List<Descriptor> __result)
        {
            if (__instance == null || __result == null || __result.Count == 0) return;
            Element dw = ElementLoader.FindElementByHash(SimHashes.DirtyWater);
            Element sdw = ElementLoader.FindElementByHash(NitrogenChemistryElements.SuspendedDirtyWaterHash);
            if (dw == null || sdw == null) return;

            string oldName = dw.tag.ProperName();
            string newName = sdw.tag.ProperName();
            if (string.IsNullOrEmpty(oldName) || string.IsNullOrEmpty(newName)) return;

            for (int i = 0; i < __result.Count; i++)
            {
                Descriptor d = __result[i];
                if (d.text != null && d.text.Contains(oldName))
                {
                    d.text = d.text.Replace(oldName, newName);
                    if (d.tooltipText != null) d.tooltipText = d.tooltipText.Replace(oldName, newName);
                    __result[i] = d;
                }
            }
        }
    }

    [HarmonyPatch(typeof(PeeChore.StatesInstance), nameof(PeeChore.StatesInstance.SpawnDirtyWater))]
    public static class PeeChore_SpawnDirtyWater_SuspendedDW_Patch
    {
        public static bool Prefix(PeeChore.StatesInstance __instance, float dt)
        {
            if (__instance == null) return true;
            if (!NitrogenChemistryElements.EnsureIndices()) return true;

            KMonoBehaviour worker = __instance.sm.worker.Get<KMonoBehaviour>(__instance);
            if (worker == null) return false;

            AmountInstance bladder = Db.Get().Amounts.Bladder.Lookup(worker.gameObject);
            AmountInstance bodyTemp = Db.Get().Amounts.Temperature.Lookup(worker.gameObject);
            if (bladder == null || bodyTemp == null) return false;

            int cell = Grid.PosToCell(worker);
            byte diseaseIdx = Db.Get().Diseases.GetIndex(DUPLICANTSTATS.STANDARD.Secretions.PEE_DISEASE);
            float frac = dt * (0f - bladder.GetDelta()) / Mathf.Max(0.001f, bladder.GetMax());
            if (frac <= 0f) return false;

            float mass = DUPLICANTSTATS.STANDARD.Secretions.PEE_PER_FLOOR_PEE * frac;
            int diseaseCount = Mathf.CeilToInt((float)DUPLICANTSTATS.STANDARD.Secretions.DISEASE_PER_PEE * frac);

            SuitEquipper equipper = __instance.GetComponent<SuitEquipper>();
            Equippable suit = equipper != null ? equipper.IsWearingAirtightSuit() : null;
            if (suit != null)
            {
                Storage suitStorage = suit.GetComponent<Storage>();
                if (suitStorage != null)
                {
                    suitStorage.AddLiquid(NitrogenChemistryElements.SuspendedDirtyWaterHash, mass, bodyTemp.value, diseaseIdx, diseaseCount);
                    return false;
                }
            }

            if (Grid.IsValidCell(cell))
            {
                SimMessages.AddRemoveSubstance(cell, NitrogenChemistryElements.SuspendedDirtyWaterHash,
                    CellEventLogger.Instance.Vomit, mass, bodyTemp.value, diseaseIdx, diseaseCount);
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(WaterPurifierConfig), nameof(WaterPurifierConfig.ConfigureBuildingTemplate))]
    public static class WaterPurifierConfig_SuspendedDW_Patch
    {
        public static void Postfix(GameObject go)
        {
            if (go == null) return;

            ElementConverter suspendedConverter = go.AddComponent<ElementConverter>();
            suspendedConverter.consumedElements = new ElementConverter.ConsumedElement[]
            {
                new ElementConverter.ConsumedElement(new Tag("Filter"), 1f),
                new ElementConverter.ConsumedElement(new Tag(NitrogenChemistryElements.SuspendedDirtyWaterId), 5f)
            };
            suspendedConverter.outputElements = new ElementConverter.OutputElement[]
            {
                new ElementConverter.OutputElement(5f, SimHashes.Water, 0f, useEntityTemperature: false, storeOutput: true, 0f, 0.5f, 0.75f),
                new ElementConverter.OutputElement(0.2f, SimHashes.ToxicSand, 0f, useEntityTemperature: false, storeOutput: true, 0f, 0.5f, 0.25f)
            };

            ConduitDispenser dispenser = go.GetComponent<ConduitDispenser>();
            if (dispenser != null && dispenser.elementFilter != null)
            {
                bool hasSdw = false;
                for (int i = 0; i < dispenser.elementFilter.Length; i++)
                {
                    if (dispenser.elementFilter[i] == NitrogenChemistryElements.SuspendedDirtyWaterHash)
                    {
                        hasSdw = true;
                        break;
                    }
                }
                if (!hasSdw)
                {
                    SimHashes[] next = new SimHashes[dispenser.elementFilter.Length + 1];
                    dispenser.elementFilter.CopyTo(next, 0);
                    next[dispenser.elementFilter.Length] = NitrogenChemistryElements.SuspendedDirtyWaterHash;
                    dispenser.elementFilter = next;
                }
            }
        }
    }

    /// <summary>
    /// Allows vanilla FertilizerMaker to consume SuspendedDirtyWater directly from its liquid input pipe
    /// without altering ConduitConsumer's WrongElementResult.Dump behavior for unrelated liquids.
    /// </summary>
    public class FertilizerMakerSuspendedWaterBridge : KMonoBehaviour, ISim200ms
    {
        [MyCmpGet] private Building building = null;
        [MyCmpGet] private Storage storage = null;
        [MyCmpGet] private Operational operational = null;

        private const float TargetBufferKg = 0.19500001f;

        public void Sim200ms(float dt)
        {
            if (building == null || storage == null || Game.Instance == null || Game.Instance.liquidConduitFlow == null)
            {
                return;
            }
            if (operational != null && !operational.IsOperational)
            {
                return;
            }

            float stored = storage.GetMassAvailable(SimHashes.DirtyWater);
            if (stored >= TargetBufferKg)
            {
                return;
            }

            int inputCell = building.GetUtilityInputCell();
            if (!Grid.IsValidCell(inputCell))
            {
                return;
            }

            ConduitFlow flow = Game.Instance.liquidConduitFlow;
            ConduitFlow.ConduitContents contents = flow.GetContents(inputCell);
            if (contents.element != NitrogenChemistryElements.SuspendedDirtyWaterHash || contents.mass <= 0f)
            {
                return;
            }

            // Clear trace residual packets so they never permanently block the input pipe.
            if (contents.mass <= 0.0005f)
            {
                flow.RemoveElement(inputCell, contents.mass);
                return;
            }

            float need = Mathf.Min(contents.mass, TargetBufferKg - stored);
            ConduitFlow.ConduitContents taken = flow.RemoveElement(inputCell, need);
            if (contents.mass - need > 0f && contents.mass - need <= 0.0005f)
            {
                flow.RemoveElement(inputCell, contents.mass - need);
            }
            if (taken.mass > 0.0005f)
            {
                storage.AddLiquid(SimHashes.DirtyWater, taken.mass, taken.temperature, taken.diseaseIdx, taken.diseaseCount);
            }
        }
    }

    [HarmonyPatch(typeof(FertilizerMakerConfig), nameof(FertilizerMakerConfig.ConfigureBuildingTemplate))]
    public static class FertilizerMakerConfig_SuspendedDW_Patch
    {
        public static void Postfix(GameObject go)
        {
            if (go != null)
            {
                go.AddOrGet<FertilizerMakerSuspendedWaterBridge>();
            }
        }
    }
}
