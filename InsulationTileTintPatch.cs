using HarmonyLib;
using Rendering;
using UnityEngine;

namespace OniUtils
{
    [HarmonyPatch(typeof(BlockTileRenderer), nameof(BlockTileRenderer.GetCellColour))]
    public static class BlockTileRenderer_GetCellColour_Patch
    {
        private static readonly Tag InsulationTileTag = new Tag(InsulationTileConfig.ID);
        private static readonly Color CeramicTint = new Color(0.58f, 0.85f, 1.00f, 1f);
        private static readonly Color SuperInsulatorTint = new Color(0.22f, 0.52f, 0.28f, 1f);

        public static void Postfix(int cell, SimHashes element, ref Color __result)
        {
            if (element == SimHashes.Void || __result != Color.white || !Grid.IsValidCell(cell))
            {
                return;
            }

            GameObject tileObj = Grid.Objects[cell, (int)ObjectLayer.FoundationTile];
            if (tileObj == null)
            {
                return;
            }

            KPrefabID prefabId = tileObj.GetComponent<KPrefabID>();
            if (prefabId == null || prefabId.PrefabTag != InsulationTileTag)
            {
                return;
            }

            PrimaryElement primaryElement = tileObj.GetComponent<PrimaryElement>();
            if (primaryElement == null)
            {
                return;
            }

            if (primaryElement.ElementID == SimHashes.Ceramic)
            {
                __result = CeramicTint;
            }
            else if (primaryElement.ElementID == SimHashes.SuperInsulator)
            {
                __result = SuperInsulatorTint;
            }
        }
    }
}
