using System.Collections.Generic;
using HarmonyLib;
using Klei.AI;
using KSerialization;
using UnityEngine;

namespace OniUtils
{
    /// <summary>
    /// Handles lethal Hydrogen Cyanide (HCN) exposure for Duplicants:
    ///   - Wide 7x7 Chebyshev detection zone (radius 3) around the Duplicant.
    ///   - Airtight suits (atmosuit / leadsuit) and transit tubes grant full immunity.
    ///   - Increases breath drain speed by +300% (extra 3x vanilla ~100/110 = 0.909/s drain)
    ///     AND simultaneously reduces max breath (Breath.maxAttribute) by the same amount.
    ///   - Max breath is clamped &gt;= 5f to avoid 0/0 UI issues; recovers slowly at 0.5/s once clear.
    ///   - If breath stays at &lt;= 5f while still exposed to HCN for 1s, the Duplicant dies of Poisoning.
    /// </summary>
    public static class CyanideChemistryHazards
    {
        public const string HcnStatusId = "OniUtils_HcnPoison";
        public const string HcnDeathId = "OniUtils_HcnPoison";
        public static StatusItem HcnPoisonStatusItem;
        public static Death HcnPoisonDeath;

        public const int PoisonRadius = 3; // 7x7 = 49 cells wide hazard zone
        public const float BaseBreathDrainPerSec = 100f / 110f; // Vanilla DUPLICANTSTATS.BREATH
        public const float ExtraBreathDrainMult = 3.0f;         // +300% faster breath loss
        public const float MinMaxBreath = 5f;
        public const float MaxBreathRecoveryPerSec = 0.5f;
        public const float LethalExposureDelaySeconds = 1.0f;

        public static void RegisterStrings()
        {
            Strings.Add("STRINGS.DUPLICANTS.STATUSITEMS.ONIUTILS_HCNPOISON.NAME", "氰化氢中毒");
            Strings.Add("STRINGS.DUPLICANTS.STATUSITEMS.ONIUTILS_HCNPOISON.TOOLTIP",
                "这名复制人处于剧毒气体的影响范围内！");
            Strings.Add("STRINGS.DUPLICANTS.STATUSITEMS.ONIUTILS_HCNPOISON.NOTIFICATION_NAME", "氰化氢中毒");
            Strings.Add("STRINGS.DUPLICANTS.STATUSITEMS.ONIUTILS_HCNPOISON.NOTIFICATION_TOOLTIP",
                "这些复制人处于剧毒气体的影响范围内：");

            Strings.Add("STRINGS.DUPLICANTS.DEATHS.ONIUTILS_HCNPOISON.NAME", "中毒");
            Strings.Add("STRINGS.DUPLICANTS.DEATHS.ONIUTILS_HCNPOISON.DESCRIPTION",
                "{Target}因中毒身亡。");
        }

        public static void EnsureDbEntries()
        {
            Db db = Db.Get();
            if (HcnPoisonStatusItem == null)
            {
                HcnPoisonStatusItem = new StatusItem(
                    HcnStatusId,
                    "DUPLICANTS",
                    "",
                    StatusItem.IconType.Exclamation,
                    NotificationType.DuplicantThreatening,
                    allow_multiples: false,
                    OverlayModes.None.ID);
                HcnPoisonStatusItem.AddNotification();
            }

            if (HcnPoisonDeath == null && db != null && db.Deaths != null)
            {
                HcnPoisonDeath = db.Deaths.TryGet(HcnDeathId);
                if (HcnPoisonDeath == null)
                {
                    HcnPoisonDeath = new Death(
                        HcnDeathId,
                        db.Deaths,
                        Strings.Get("STRINGS.DUPLICANTS.DEATHS.ONIUTILS_HCNPOISON.NAME"),
                        Strings.Get("STRINGS.DUPLICANTS.DEATHS.ONIUTILS_HCNPOISON.DESCRIPTION"),
                        "death_suffocation",
                        "dead_on_back");
                }
                SulfurChemistryHazards.RegisterResourceInDbTable(db, HcnPoisonDeath);
            }
        }
    }

    [SerializationConfig(MemberSerialization.OptIn)]
    public class HydrogenCyanidePoisonMonitor : KMonoBehaviour, ISim200ms
    {
        [MyCmpGet] private Health health = null;
        [MyCmpGet] private KPrefabID prefabId = null;
        [MyCmpGet] private SuitEquipper suitEquipper = null;
        [MyCmpGet] private KSelectable selectable = null;

        [Serialize] private float maxBreathPenalty;
        [Serialize] private float lethalTimer;

        private bool isPoisoned;
        private AttributeModifier activeModifier;
        private AmountInstance breathAmount;

        protected override void OnSpawn()
        {
            base.OnSpawn();
            breathAmount = Db.Get().Amounts.Breath.Lookup(gameObject);
            SyncModifier();
        }

        protected override void OnCleanUp()
        {
            RemoveModifier();
            SetPoisoned(false);
            base.OnCleanUp();
        }

        public void Sim200ms(float dt)
        {
            DeathMonitor.Instance deathSmi = gameObject.GetSMI<DeathMonitor.Instance>();
            if (health == null || health.IsDefeated() || (deathSmi != null && deathSmi.IsDead()) || !CyanideChemistryElements.EnsureIndices())
            {
                lethalTimer = 0f;
                SetPoisoned(false);
                return;
            }

            if (breathAmount == null)
            {
                breathAmount = Db.Get().Amounts.Breath.Lookup(gameObject);
                if (breathAmount == null) return;
            }

            bool protectedUnit = prefabId != null && (prefabId.HasTag(GameTags.InTransitTube)
                || (prefabId.HasTag(GameTags.HasSuitTank) && suitEquipper != null && suitEquipper.IsWearingAirtightSuit() != null));

            bool exposed = !protectedUnit && IsHcnNearby();
            SetPoisoned(exposed);

            if (exposed)
            {
                float delta = CyanideChemistryHazards.BaseBreathDrainPerSec * CyanideChemistryHazards.ExtraBreathDrainMult * dt;
                float currentMaxWithoutPenalty = breathAmount.GetMax() + maxBreathPenalty;
                float maxAllowedPenalty = Mathf.Max(0f, currentMaxWithoutPenalty - CyanideChemistryHazards.MinMaxBreath);
                maxBreathPenalty = Mathf.Min(maxAllowedPenalty, maxBreathPenalty + delta);
                SyncModifier();

                // Simultaneously drain breath value by +300% rate (4x total when also out of oxygen)
                float nextVal = Mathf.Max(0f, breathAmount.value - delta);
                breathAmount.SetValue(Mathf.Min(nextVal, breathAmount.GetMax()));

                // Prevent eternal survival at the 5-breath floor inside oxygen + HCN.
                if (breathAmount.value <= CyanideChemistryHazards.MinMaxBreath + 0.05f && health.State != Health.HealthState.Invincible)
                {
                    lethalTimer += dt;
                    if (lethalTimer >= CyanideChemistryHazards.LethalExposureDelaySeconds)
                    {
                        CyanideChemistryHazards.EnsureDbEntries();
                        if (deathSmi != null && !deathSmi.IsDead() && CyanideChemistryHazards.HcnPoisonDeath != null)
                        {
                            lethalTimer = 0f;
                            SetPoisoned(false);
                            deathSmi.Kill(CyanideChemistryHazards.HcnPoisonDeath);
                            return;
                        }
                    }
                }
                else
                {
                    lethalTimer = 0f;
                }
            }
            else
            {
                lethalTimer = 0f;
                if (maxBreathPenalty > 0f)
                {
                    maxBreathPenalty = Mathf.Max(0f, maxBreathPenalty - CyanideChemistryHazards.MaxBreathRecoveryPerSec * dt);
                    SyncModifier();
                }
            }
        }

        private readonly int[] bfsQueue = new int[(CyanideChemistryHazards.PoisonRadius * 2 + 1) * (CyanideChemistryHazards.PoisonRadius * 2 + 1)];

        private static readonly int[] BfsDx = { 1, -1, 0, 0 };
        private static readonly int[] BfsDy = { 0, 0, 1, -1 };

        private static bool IsGasBlocked(int cell)
        {
            return !Grid.IsValidCell(cell)
                || Grid.Solid[cell]
                || Grid.IsLiquid(cell)
                || SemiPermeableTileManager.IsSemiPermeableTile(cell);
        }

        private bool IsHcnNearby()
        {
            int rootCell = Grid.PosToCell(gameObject);
            if (!Grid.IsValidCell(rootCell)) return false;

            int width = Grid.WidthInCells;
            int height = Grid.HeightInCells;
            int cx = rootCell % width;
            int cy = rootCell / width;
            ushort hcnIdx = CyanideChemistryElements.HydrogenCyanideIdx;
            int r = CyanideChemistryHazards.PoisonRadius;
            int span = r * 2 + 1; // 7x7

            // Zero-allocation 4-connected BFS bounded to the 7x7 box so HCN cannot pass through
            // solid walls, closed airlocks, liquid locks, or semi-permeable tiles.
            ulong visited = 0UL;
            int head = 0;
            int tail = 0;

            void TryEnqueue(int dx, int dy)
            {
                int nx = cx + dx;
                int ny = cy + dy;
                if (nx < 0 || nx >= width || ny < 0 || ny >= height) return;
                int bit = (dy + r) * span + (dx + r);
                ulong mask = 1UL << bit;
                if ((visited & mask) != 0UL) return;
                int c = ny * width + nx;
                if (IsGasBlocked(c)) return;
                visited |= mask;
                bfsQueue[tail++] = (dx + r) | ((dy + r) << 4);
            }

            // Seed from both feet (0, 0) and head (0, 1) so thin puddle at feet doesn't block breathing zone.
            TryEnqueue(0, 0);
            TryEnqueue(0, 1);

            while (head < tail)
            {
                int packed = bfsQueue[head++];
                int dx = (packed & 0xF) - r;
                int dy = ((packed >> 4) & 0xF) - r;
                int c = (cy + dy) * width + (cx + dx);

                if (Grid.ElementIdx[c] == hcnIdx && Grid.Mass[c] > 0.001f)
                {
                    return true;
                }

                for (int dir = 0; dir < 4; dir++)
                {
                    int ndx = dx + BfsDx[dir];
                    int ndy = dy + BfsDy[dir];
                    if (ndx < -r || ndx > r || ndy < -r || ndy > r) continue;
                    TryEnqueue(ndx, ndy);
                }
            }
            return false;
        }

        private void SyncModifier()
        {
            if (breathAmount == null || breathAmount.maxAttribute == null) return;
            RemoveModifier();
            if (maxBreathPenalty > 0.01f)
            {
                activeModifier = new AttributeModifier(
                    breathAmount.maxAttribute.Id,
                    -maxBreathPenalty,
                    Strings.Get("STRINGS.DUPLICANTS.STATUSITEMS.ONIUTILS_HCNPOISON.NAME"));
                gameObject.GetAttributes().Add(activeModifier);
            }
        }

        private void RemoveModifier()
        {
            if (activeModifier != null)
            {
                var attrs = gameObject.GetAttributes();
                if (attrs != null) attrs.Remove(activeModifier);
                activeModifier = null;
            }
        }

        private void SetPoisoned(bool value)
        {
            if (isPoisoned == value) return;
            isPoisoned = value;
            CyanideChemistryHazards.EnsureDbEntries();
            if (selectable != null && CyanideChemistryHazards.HcnPoisonStatusItem != null)
            {
                selectable.ToggleStatusItem(CyanideChemistryHazards.HcnPoisonStatusItem, value);
            }
        }
    }

    [HarmonyPatch(typeof(Db), nameof(Db.Initialize))]
    public static class Db_Initialize_CyanideHazards_Patch
    {
        public static void Postfix()
        {
            CyanideChemistryHazards.EnsureDbEntries();
        }
    }

    [HarmonyPatch(typeof(MinionConfig), nameof(MinionConfig.CreatePrefab))]
    public static class MinionConfig_CreatePrefab_Cyanide_Patch
    {
        public static void Postfix(GameObject __result)
        {
            if (__result != null)
            {
                __result.AddOrGet<HydrogenCyanidePoisonMonitor>();
            }
        }
    }

    [HarmonyPatch(typeof(GasLiquidExposureMonitor), "InitializeCustomRates")]
    public static class GasLiquidExposureMonitor_InitializeCustomRates_Cyanide_Patch
    {
        public static void Postfix()
        {
            Dictionary<SimHashes, float> rates =
                Traverse.Create(typeof(GasLiquidExposureMonitor)).Field("customExposureRates").GetValue<Dictionary<SimHashes, float>>();
            if (rates == null) return;
            rates[CyanideChemistryElements.HydrogenCyanideHash] = 2f; // heavier eye/skin irritation than Chlorine
        }
    }
}
