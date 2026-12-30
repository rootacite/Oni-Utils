using HarmonyLib;

namespace OniUtils
{
    /// <summary>
    /// Allows Auto-Sweepers (SolidTransferArm) to pick up loose liquid/gas bottles and draw from
    /// LiquidBottler, GasBottler, and LiquidPumpingStation to supply BottleEmptier variants and
    /// bottled-fluid consumers within reach.
    /// Does NOT add liquid/gas tags to SolidConduitInbox or SOLID_TRANSFER_ARM_CONVEYABLE, so
    /// bottles remain excluded from conveyor rails.
    /// </summary>
    [HarmonyPatch(typeof(SolidTransferArm), "IsPickupableRelevantToMyInterests")]
    public static class SolidTransferArm_IsPickupableRelevant_Bottles_Patch
    {
        // Runs on GlobalJobManager worker threads inside SolidTransferArm.AsyncUpdate():
        // keep strictly read-only and allocation-free.
        public static bool Prefix(SolidTransferArm __instance, KPrefabID prefabID, int storage_cell, ref bool __result)
        {
            if (prefabID == null)
            {
                return true;
            }
            Tag tag = prefabID.PrefabTag;
            if (GameTags.LiquidElements.Contains(tag) || GameTags.GasElements.Contains(tag))
            {
                __result = __instance.IsCellReachable(storage_cell);
                return false;
            }
            return true;
        }
    }

    // Prevent Bottler from attaching a fake bottle MeterController to "snapto_chest" on SolidTransferArm.
    [HarmonyPatch(typeof(Bottler), "CreateBottleProxyObject")]
    public static class Bottler_CreateBottleProxyObject_TransferArm_Patch
    {
        public static bool Prefix(WorkerBase worker)
        {
            if (worker != null && worker.GetComponent<SolidTransferArm>() != null)
            {
                return false;
            }
            return true;
        }
    }

    // Strip Duplicant override anims/SMIs when a SolidTransferArm interacts with Bottler or LiquidPumpingStation.
    [HarmonyPatch(typeof(Workable), nameof(Workable.GetAnim))]
    public static class Workable_GetAnim_TransferArm_Patch
    {
        public static void Postfix(WorkerBase worker, ref Workable.AnimInfo __result)
        {
            if (worker != null && worker.GetComponent<SolidTransferArm>() != null)
            {
                __result.overrideAnims = null;
                __result.smi = null;
            }
        }
    }

    // Prevent default "working_pst" animations (e.g. LiquidPumpingStation) from stalling SolidTransferArm.
    [HarmonyPatch(typeof(Workable), nameof(Workable.GetWorkPstAnims))]
    public static class Workable_GetWorkPstAnims_TransferArm_Patch
    {
        public static void Postfix(WorkerBase worker, ref HashedString[] __result)
        {
            if (worker != null && worker.GetComponent<SolidTransferArm>() != null)
            {
                __result = null;
            }
        }
    }
}
