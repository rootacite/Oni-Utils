using System;
using System.Reflection;
using HarmonyLib;
using OniUtils;

namespace OniUtilsTestHotPatch
{
#if PATCH_V1
    public sealed class TestHotPatchV1 : IOniUtilsHotPatch
    {
        public string ModuleId => "test.probe";
        public string Version => "1.0.0";
        public string Description => "Test hot-patch V1 for probe verification";

        private int updateTicks;

        public void Apply(HotPatchContext context)
        {
            MethodInfo getProbe = AccessTools.Method(typeof(DebugBridgeProbeTarget), nameof(DebugBridgeProbeTarget.GetProbeValue));
            MethodInfo computeMetric = AccessTools.Method(typeof(DebugBridgeProbeTarget), nameof(DebugBridgeProbeTarget.ComputeProbeMetric));

            context.Harmony.Patch(getProbe, prefix: new HarmonyMethod(typeof(TestHotPatchV1), nameof(GetProbePrefix)));
            context.Harmony.Patch(computeMetric, prefix: new HarmonyMethod(typeof(TestHotPatchV1), nameof(ComputeMetricPrefix)));

            context.RegisterRoute("GET", "/test/probe", req => DebugHttpResponse.Json(new
            {
                ok = true,
                variant = "V1",
                version = Version,
                updateTicks
            }));

            context.RegisterUpdateCallback(() => updateTicks++);
            context.SetSharedValue("test.probe.lastVersion", Version);
            context.Log("Applied V1.");
        }

        public void Dispose(HotPatchContext context)
        {
            context.Log($"Disposing V1 (updateTicks={updateTicks}).");
        }

        private static bool GetProbePrefix(ref string __result)
        {
            __result = "patched-by-v1";
            return false;
        }

        private static bool ComputeMetricPrefix(int x, ref int __result)
        {
            __result = x * 10;
            return false;
        }
    }
#elif PATCH_V2
    public sealed class TestHotPatchV2 : IOniUtilsHotPatch
    {
        public string ModuleId => "test.probe";
        public string Version => "2.0.0";
        public string Description => "Test hot-patch V2 for reload verification";

        private int updateTicks;

        public void Apply(HotPatchContext context)
        {
            MethodInfo getProbe = AccessTools.Method(typeof(DebugBridgeProbeTarget), nameof(DebugBridgeProbeTarget.GetProbeValue));
            MethodInfo computeMetric = AccessTools.Method(typeof(DebugBridgeProbeTarget), nameof(DebugBridgeProbeTarget.ComputeProbeMetric));

            context.Harmony.Patch(getProbe, prefix: new HarmonyMethod(typeof(TestHotPatchV2), nameof(GetProbePrefix)));
            context.Harmony.Patch(computeMetric, prefix: new HarmonyMethod(typeof(TestHotPatchV2), nameof(ComputeMetricPrefix)));

            context.TryGetSharedValue("test.probe.lastVersion", out string previousVersion);

            context.RegisterRoute("GET", "/test/probe", req => DebugHttpResponse.Json(new
            {
                ok = true,
                variant = "V2",
                version = Version,
                previousVersion,
                updateTicks
            }));

            context.RegisterRoute("GET", "/test/v2-only", req => DebugHttpResponse.Json(new
            {
                ok = true,
                message = "v2 route active"
            }));

            context.RegisterUpdateCallback(() => updateTicks++);
            context.SetSharedValue("test.probe.lastVersion", Version);
            context.Log($"Applied V2 (previous={previousVersion}).");
        }

        public void Dispose(HotPatchContext context)
        {
            context.Log($"Disposing V2 (updateTicks={updateTicks}).");
        }

        private static bool GetProbePrefix(ref string __result)
        {
            __result = "patched-by-v2";
            return false;
        }

        private static bool ComputeMetricPrefix(int x, ref int __result)
        {
            __result = x * 100;
            return false;
        }
    }
#elif PATCH_BROKEN
    public sealed class TestHotPatchBroken : IOniUtilsHotPatch
    {
        public string ModuleId => "test.broken";
        public string Version => "0.0.1";
        public string Description => "Intentionally failing hot-patch to verify atomic rollback";

        public void Apply(HotPatchContext context)
        {
            context.RegisterRoute("GET", "/test/broken-leak", req => DebugHttpResponse.Json(new
            {
                ok = true,
                leaked = true
            }));

            MethodInfo getProbe = AccessTools.Method(typeof(DebugBridgeProbeTarget), nameof(DebugBridgeProbeTarget.GetProbeValue));
            context.Harmony.Patch(getProbe, prefix: new HarmonyMethod(typeof(TestHotPatchBroken), nameof(LeakedProbePrefix)));

            throw new InvalidOperationException("Simulated Apply failure for rollback test");
        }

        public void Dispose(HotPatchContext context)
        {
            context.Log("Disposing broken patch during rollback.");
        }

        private static bool LeakedProbePrefix(ref string __result)
        {
            __result = "leaked-broken";
            return false;
        }
    }
#endif
}
