using HarmonyLib;

namespace OniUtils
{
    internal static class DefaultPriorityConfig
    {
        public static readonly PrioritySetting DefaultUserPriority =
            new PrioritySetting(PriorityScreen.PriorityClass.basic, 7);

        public static void ApplyTo(UnityEngine.GameObject go)
        {
            if (go == null)
            {
                return;
            }

            Prioritizable prioritizable = go.GetComponent<Prioritizable>();
            if (prioritizable != null)
            {
                prioritizable.SetMasterPriority(DefaultUserPriority);
            }
        }

        public static void ApplyAtLeastDefault(UnityEngine.GameObject go)
        {
            if (go == null)
            {
                return;
            }

            Prioritizable prioritizable = go.GetComponent<Prioritizable>();
            if (prioritizable == null)
            {
                return;
            }

            PrioritySetting current = prioritizable.GetMasterPriority();
            if (current.priority_class < DefaultUserPriority.priority_class
                || (current.priority_class == DefaultUserPriority.priority_class
                    && current.priority_value < DefaultUserPriority.priority_value))
            {
                prioritizable.SetMasterPriority(DefaultUserPriority);
            }
        }
    }

    [HarmonyPatch(typeof(PriorityScreen), nameof(PriorityScreen.InstantiateButtons))]
    public static class PriorityScreen_InstantiateButtons_Patch
    {
        public static void Postfix(PriorityScreen __instance)
        {
            __instance.SetScreenPriority(DefaultPriorityConfig.DefaultUserPriority);
        }
    }

    [HarmonyPatch(typeof(PriorityScreen), nameof(PriorityScreen.ResetPriority))]
    public static class PriorityScreen_ResetPriority_Patch
    {
        public static void Postfix(PriorityScreen __instance)
        {
            __instance.SetScreenPriority(DefaultPriorityConfig.DefaultUserPriority);
        }
    }

    [HarmonyPatch(typeof(Deconstructable), nameof(Deconstructable.QueueDeconstruction), new[] { typeof(bool) })]
    public static class Deconstructable_QueueDeconstruction_Patch
    {
        public static void Postfix(Deconstructable __instance, bool userTriggered)
        {
            if (userTriggered && __instance.chore != null)
            {
                DefaultPriorityConfig.ApplyTo(__instance.gameObject);
            }
        }
    }

    [HarmonyPatch(typeof(Demolishable), "OnDemolish", new System.Type[0])]
    public static class Demolishable_OnDemolish_Patch
    {
        public static void Postfix(Demolishable __instance)
        {
            if (__instance.chore != null)
            {
                DefaultPriorityConfig.ApplyTo(__instance.gameObject);
            }
        }
    }

    [HarmonyPatch(typeof(BuildingEnabledButton), "OnSpawn")]
    public static class BuildingEnabledButton_OnSpawn_Patch
    {
        internal static int Depth;

        public static void Prefix()
        {
            Depth++;
        }

        public static void Finalizer()
        {
            if (Depth > 0)
            {
                Depth--;
            }
        }
    }

    [HarmonyPatch(typeof(BuildingEnabledButton), "OnMenuToggle")]
    public static class BuildingEnabledButton_OnMenuToggle_Patch
    {
        public static void Postfix(BuildingEnabledButton __instance)
        {
            if (BuildingEnabledButton_OnSpawn_Patch.Depth > 0)
            {
                return;
            }

            bool queuedToggle = Traverse.Create(__instance).Field("queuedToggle").GetValue<bool>();
            if (queuedToggle)
            {
                DefaultPriorityConfig.ApplyAtLeastDefault(__instance.gameObject);
            }
        }
    }
}
