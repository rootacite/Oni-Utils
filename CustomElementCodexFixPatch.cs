using HarmonyLib;

namespace OniUtils
{
    /// <summary>
    /// Fixes the "无可用的数据库条目" disabled Codex button on custom element debris / bottles.
    /// Root cause:
    ///   - CodexEntryGenerator_Elements keys entries by element.id.ToString(), which for mod-defined
    ///     SimHashes outside the compiled enum resolves to a numeric string (e.g. "-123456789").
    ///   - Selecting a tile (ICellSelectionProxy) queries element.id.ToString() and matches,
    ///     whereas selecting debris/bottles falls back to PrefabID (e.g. "AMMONIUMCHLORIDE") and misses.
    /// This Postfix resolves PrimaryElement.ElementID.ToString() when the vanilla lookup returns empty,
    /// without duplicating entries in the Codex sidebar.
    /// </summary>
    [HarmonyPatch(typeof(DetailsScreen), "CodexEntryButton_GetCodexId")]
    public static class DetailsScreen_CodexEntryButton_GetCodexId_CustomElem_Patch
    {
        public static void Postfix(DetailsScreen __instance, ref string __result)
        {
            if (!string.IsNullOrEmpty(__result) || __instance == null || __instance.target == null)
            {
                return;
            }

            PrimaryElement pe = __instance.target.GetComponent<PrimaryElement>();
            if (pe == null || pe.Element == null)
            {
                return;
            }

            string id = CodexCache.FormatLinkID(pe.ElementID.ToString());
            if (!string.IsNullOrEmpty(id) && CodexCache.entries != null && CodexCache.entries.ContainsKey(id))
            {
                __result = id;
            }
        }
    }
}
