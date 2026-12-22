using HarmonyLib;

namespace OniUtils
{
    [HarmonyPatch(typeof(MopTool), "OnPrefabInit")]
    public static class MopTool_OnPrefabInit_Patch
    {
        public static void Postfix()
        {
            MopTool.maxMopAmt = float.PositiveInfinity;
        }
    }
}
