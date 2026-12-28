using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace OniUtils
{
    /// <summary>
    /// Handles:
    ///   1. HydrogenChloride gas eye/skin irritation (same rate as ChlorineGas: 1f).
    ///   2. Liquid irritation rates (ChlorineWater = 0.5f, HCl/NaOH/MoltenNaOH = 3f).
    ///   3. Immersion damage (15 HP/s, blocked by airtight suits and transit tubes) with distinct
    ///      status items and death causes for HydrochloricAcid, SodiumHydroxideSolution, and MoltenSodiumHydroxide.
    /// </summary>
    public static class ChlorAlkaliHazards
    {
        public const float CorrosiveDamagePerSecond = 15f;

        public const string HClStatusId = "OniUtils_HClCorrosion";
        public const string NaOHStatusId = "OniUtils_NaOHCorrosion";
        public const string MoltenNaOHStatusId = "OniUtils_MoltenNaOHCorrosion";

        public static StatusItem HClStatusItem;
        public static StatusItem NaOHStatusItem;
        public static StatusItem MoltenNaOHStatusItem;

        public static Death HClDeath;
        public static Death NaOHDeath;
        public static Death MoltenNaOHDeath;

        public static void RegisterStrings()
        {
            Strings.Add("STRINGS.DUPLICANTS.STATUSITEMS.ONIUTILS_HCLCORROSION.NAME", "盐酸腐蚀");
            Strings.Add("STRINGS.DUPLICANTS.STATUSITEMS.ONIUTILS_HCLCORROSION.TOOLTIP",
                "这名复制人正浸泡在<b>盐酸</b>中，正在迅速受到强酸腐蚀伤害。\n穿戴<b>气压服</b>或<b>铅服</b>可免疫。");
            Strings.Add("STRINGS.DUPLICANTS.DEATHS.ONIUTILS_HCLCORROSION.NAME", "被盐酸腐蚀");
            Strings.Add("STRINGS.DUPLICANTS.DEATHS.ONIUTILS_HCLCORROSION.DESCRIPTION", "{Target}在盐酸中被腐蚀殆尽。");

            Strings.Add("STRINGS.DUPLICANTS.STATUSITEMS.ONIUTILS_NAOHCORROSION.NAME", "强碱腐蚀");
            Strings.Add("STRINGS.DUPLICANTS.STATUSITEMS.ONIUTILS_NAOHCORROSION.TOOLTIP",
                "这名复制人正浸泡在<b>氢氧化钠溶液</b>中，正在迅速受到强碱灼伤。\n穿戴<b>气压服</b>或<b>铅服</b>可免疫。");
            Strings.Add("STRINGS.DUPLICANTS.DEATHS.ONIUTILS_NAOHCORROSION.NAME", "被氢氧化钠溶液腐蚀");
            Strings.Add("STRINGS.DUPLICANTS.DEATHS.ONIUTILS_NAOHCORROSION.DESCRIPTION", "{Target}在强碱溶液中被严重灼蚀。");

            Strings.Add("STRINGS.DUPLICANTS.STATUSITEMS.ONIUTILS_MOLTENNAOHCORROSION.NAME", "熔碱烧蚀");
            Strings.Add("STRINGS.DUPLICANTS.STATUSITEMS.ONIUTILS_MOLTENNAOHCORROSION.TOOLTIP",
                "这名复制人正浸泡在<b>熔融氢氧化钠</b>中，正在遭到剧烈烧蚀。\n穿戴<b>气压服</b>或<b>铅服</b>可免疫。");
            Strings.Add("STRINGS.DUPLICANTS.DEATHS.ONIUTILS_MOLTENNAOHCORROSION.NAME", "被熔融氢氧化钠烧蚀");
            Strings.Add("STRINGS.DUPLICANTS.DEATHS.ONIUTILS_MOLTENNAOHCORROSION.DESCRIPTION", "{Target}在熔融氢氧化钠中化为了残渣。");
        }

        public static void EnsureDbEntries()
        {
            Db db = Db.Get();
            if (db == null) return;

            if (HClStatusItem == null)
            {
                HClStatusItem = new StatusItem(HClStatusId, "DUPLICANTS", "", StatusItem.IconType.Exclamation, NotificationType.Bad, false, OverlayModes.None.ID);
            }
            if (NaOHStatusItem == null)
            {
                NaOHStatusItem = new StatusItem(NaOHStatusId, "DUPLICANTS", "", StatusItem.IconType.Exclamation, NotificationType.Bad, false, OverlayModes.None.ID);
            }
            if (MoltenNaOHStatusItem == null)
            {
                MoltenNaOHStatusItem = new StatusItem(MoltenNaOHStatusId, "DUPLICANTS", "", StatusItem.IconType.Exclamation, NotificationType.Bad, false, OverlayModes.None.ID);
            }

            if (db.Deaths != null)
            {
                HClDeath = EnsureDeath(db, HClStatusId, "STRINGS.DUPLICANTS.DEATHS.ONIUTILS_HCLCORROSION");
                NaOHDeath = EnsureDeath(db, NaOHStatusId, "STRINGS.DUPLICANTS.DEATHS.ONIUTILS_NAOHCORROSION");
                MoltenNaOHDeath = EnsureDeath(db, MoltenNaOHStatusId, "STRINGS.DUPLICANTS.DEATHS.ONIUTILS_MOLTENNAOHCORROSION");
            }
        }

        private static Death EnsureDeath(Db db, string id, string strPrefix)
        {
            Death existing = db.Deaths.TryGet(id);
            if (existing != null) return existing;
            return new Death(
                id,
                db.Deaths,
                Strings.Get(strPrefix + ".NAME"),
                Strings.Get(strPrefix + ".DESCRIPTION"),
                "dead_on_back",
                "dead_on_back");
        }
    }

    public class ChlorAlkaliDamageMonitor : KMonoBehaviour, ISim200ms
    {
        [MyCmpGet] private Health health = null;
        [MyCmpGet] private KPrefabID prefabId = null;
        [MyCmpGet] private SuitEquipper suitEquipper = null;
        [MyCmpGet] private OccupyArea occupyArea = null;
        [MyCmpGet] private KSelectable selectable = null;

        private bool inHCl;
        private bool inNaOH;
        private bool inMoltenNaOH;

        public void Sim200ms(float dt)
        {
            if (health == null || health.IsDefeated() || !ChlorAlkaliElements.EnsureIndices())
            {
                UpdateStatuses(false, false, false);
                return;
            }
            if (prefabId != null && (prefabId.HasTag(GameTags.InTransitTube)
                || (prefabId.HasTag(GameTags.HasSuitTank) && suitEquipper != null && suitEquipper.IsWearingAirtightSuit() != null)))
            {
                UpdateStatuses(false, false, false);
                return;
            }

            bool hitHCl = false;
            bool hitNaOH = false;
            bool hitMolten = false;

            int rootCell = Grid.PosToCell(gameObject);
            if (Grid.IsValidCell(rootCell))
            {
                ushort hclIdx = ChlorAlkaliElements.HydrochloricAcidIdx;
                ushort naohIdx = ChlorAlkaliElements.SodiumHydroxideSolutionIdx;
                ushort moltenIdx = ChlorAlkaliElements.MoltenSodiumHydroxideIdx;

                if (occupyArea != null && occupyArea.OccupiedCellsOffsets != null)
                {
                    for (int i = 0; i < occupyArea.OccupiedCellsOffsets.Length; i++)
                    {
                        int c = Grid.OffsetCell(rootCell, occupyArea.OccupiedCellsOffsets[i]);
                        if (!Grid.IsValidCell(c) || Grid.Mass[c] <= 0.1f) continue;
                        ushort idx = Grid.ElementIdx[c];
                        if (idx == hclIdx) hitHCl = true;
                        else if (idx == naohIdx) hitNaOH = true;
                        else if (idx == moltenIdx) hitMolten = true;
                    }
                }
                else if (Grid.Mass[rootCell] > 0.1f)
                {
                    ushort idx = Grid.ElementIdx[rootCell];
                    if (idx == hclIdx) hitHCl = true;
                    else if (idx == naohIdx) hitNaOH = true;
                    else if (idx == moltenIdx) hitMolten = true;
                }
            }

            UpdateStatuses(hitHCl, hitNaOH, hitMolten);
            if (!hitHCl && !hitNaOH && !hitMolten)
            {
                return;
            }

            DeathCauseFix.CauseKind cause = hitMolten
                ? DeathCauseFix.CauseKind.MoltenNaOHCorrosion
                : (hitNaOH ? DeathCauseFix.CauseKind.NaOHCorrosion : DeathCauseFix.CauseKind.HClCorrosion);

            DeathCauseFix.Push(cause, out DeathCauseFix.CauseKind prev);
            try
            {
                health.Damage(ChlorAlkaliHazards.CorrosiveDamagePerSecond * dt);
            }
            finally
            {
                DeathCauseFix.Pop(prev);
            }
        }

        private void UpdateStatuses(bool nextHCl, bool nextNaOH, bool nextMolten)
        {
            if (nextHCl == inHCl && nextNaOH == inNaOH && nextMolten == inMoltenNaOH)
            {
                return;
            }
            ChlorAlkaliHazards.EnsureDbEntries();
            if (selectable != null)
            {
                if (nextHCl != inHCl && ChlorAlkaliHazards.HClStatusItem != null)
                    selectable.ToggleStatusItem(ChlorAlkaliHazards.HClStatusItem, nextHCl);
                if (nextNaOH != inNaOH && ChlorAlkaliHazards.NaOHStatusItem != null)
                    selectable.ToggleStatusItem(ChlorAlkaliHazards.NaOHStatusItem, nextNaOH);
                if (nextMolten != inMoltenNaOH && ChlorAlkaliHazards.MoltenNaOHStatusItem != null)
                    selectable.ToggleStatusItem(ChlorAlkaliHazards.MoltenNaOHStatusItem, nextMolten);
            }
            inHCl = nextHCl;
            inNaOH = nextNaOH;
            inMoltenNaOH = nextMolten;
        }
    }

    [HarmonyPatch(typeof(Db), nameof(Db.Initialize))]
    public static class Db_Initialize_ChlorAlkaliHazards_Patch
    {
        public static void Postfix()
        {
            ChlorAlkaliHazards.EnsureDbEntries();
        }
    }

    [HarmonyPatch(typeof(MinionConfig), nameof(MinionConfig.CreatePrefab))]
    public static class MinionConfig_CreatePrefab_ChlorAlkali_Patch
    {
        public static void Postfix(GameObject __result)
        {
            if (__result != null)
            {
                __result.AddOrGet<ChlorAlkaliDamageMonitor>();
            }
        }
    }

    [HarmonyPatch(typeof(GasLiquidExposureMonitor), "InitializeCustomRates")]
    public static class GasLiquidExposureMonitor_InitializeCustomRates_ChlorAlkali_Patch
    {
        public static void Postfix()
        {
            Dictionary<SimHashes, float> rates =
                Traverse.Create(typeof(GasLiquidExposureMonitor)).Field("customExposureRates").GetValue<Dictionary<SimHashes, float>>();
            if (rates == null) return;

            rates[ChlorAlkaliElements.HydrogenChlorideHash] = 1f;       // same as ChlorineGas
            rates[ChlorAlkaliElements.ChlorineWaterHash] = 0.5f;
            rates[ChlorAlkaliElements.HydrochloricAcidHash] = 3f;
            rates[ChlorAlkaliElements.SodiumHydroxideSolutionHash] = 3f;
            rates[ChlorAlkaliElements.MoltenSodiumHydroxideHash] = 3f;
        }
    }
}
