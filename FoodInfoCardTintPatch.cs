using System;
using System.Collections;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace OniUtils
{
    /// <summary>
    /// Tints food hover info card backgrounds based on refrigeration level and atmosphere quality,
    /// with seamless runtime compatibility for Better Info Cards (Aze.BetterInfoCards) and vanilla ONI.
    /// </summary>
    internal static class FoodCardTintHelper
    {
        internal static bool BetterInfoCardsDetected;
        internal static KSelectable ActiveBetterInfoCardSelectable;
        internal static bool IsInVanillaSelectHoverUpdate;
        internal static GameObject CurrentVanillaHoverObject;

        private static readonly FieldInfo ShadowBarsField = AccessTools.Field(typeof(HoverTextDrawer), "shadowBars");
        private static PropertyInfo drawnCountProp;
        private static MethodInfo getDrawnMethod;
        private static bool poolReflectionInitialized;

        // Better Info Cards reflection cache (no compile-time reference to BetterInfoCards.dll).
        private static FieldInfo bicInfoCardsField;
        private static FieldInfo bicVisCardIndexField;
        private static FieldInfo bicSelectableField;

        public static void TryPatchBetterInfoCards(Harmony harmony)
        {
            if (BetterInfoCardsDetected || harmony == null)
            {
                return;
            }

            try
            {
                Type displayCardType = null;
                Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < assemblies.Length; i++)
                {
                    displayCardType = assemblies[i].GetType("BetterInfoCards.DisplayCard", throwOnError: false);
                    if (displayCardType != null)
                    {
                        break;
                    }
                }

                if (displayCardType == null)
                {
                    return;
                }

                MethodInfo drawMethod = AccessTools.Method(displayCardType, "Draw", Type.EmptyTypes);
                FieldInfo infoCardsField = AccessTools.Field(displayCardType, "infoCards");
                FieldInfo visCardIndexField = AccessTools.Field(displayCardType, "visCardIndex");
                Type infoCardType = displayCardType.Assembly.GetType("BetterInfoCards.InfoCard", throwOnError: false);
                FieldInfo selectableField = infoCardType != null ? AccessTools.Field(infoCardType, "selectable") : null;

                if (drawMethod == null || infoCardsField == null || visCardIndexField == null || selectableField == null)
                {
                    Debug.LogWarning("[Oni-Utils] Found BetterInfoCards.DisplayCard but failed to resolve expected members; falling back to vanilla card tint hooks.");
                    return;
                }

                bicInfoCardsField = infoCardsField;
                bicVisCardIndexField = visCardIndexField;
                bicSelectableField = selectableField;

                MethodInfo prefix = AccessTools.Method(typeof(FoodCardTintHelper), nameof(BetterInfoCard_Draw_Prefix));
                MethodInfo finalizer = AccessTools.Method(typeof(FoodCardTintHelper), nameof(BetterInfoCard_Draw_Finalizer));
                harmony.Patch(drawMethod, prefix: new HarmonyMethod(prefix), finalizer: new HarmonyMethod(finalizer));

                BetterInfoCardsDetected = true;
                Debug.Log("[Oni-Utils] Better Info Cards detected; enabled food card tint compatibility.");
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Oni-Utils] Failed to hook Better Info Cards: " + ex);
            }
        }

        private static void BetterInfoCard_Draw_Prefix(object __instance)
        {
            ActiveBetterInfoCardSelectable = null;
            if (__instance == null || bicInfoCardsField == null || bicVisCardIndexField == null || bicSelectableField == null)
            {
                return;
            }

            try
            {
                if (!(bicInfoCardsField.GetValue(__instance) is IList cards) || cards.Count == 0)
                {
                    return;
                }

                int visIdx = (int)bicVisCardIndexField.GetValue(__instance);
                KSelectable selectable = null;

                if (visIdx >= 0 && visIdx < cards.Count && cards[visIdx] != null)
                {
                    selectable = bicSelectableField.GetValue(cards[visIdx]) as KSelectable;
                }

                if (selectable == null)
                {
                    for (int i = 0; i < cards.Count; i++)
                    {
                        if (cards[i] == null)
                        {
                            continue;
                        }
                        selectable = bicSelectableField.GetValue(cards[i]) as KSelectable;
                        if (selectable != null)
                        {
                            break;
                        }
                    }
                }

                ActiveBetterInfoCardSelectable = selectable;
            }
            catch
            {
                ActiveBetterInfoCardSelectable = null;
            }
        }

        private static void BetterInfoCard_Draw_Finalizer()
        {
            ActiveBetterInfoCardSelectable = null;
        }

        public static Image GetLastDrawnShadowBar(HoverTextDrawer drawer)
        {
            if (drawer == null || ShadowBarsField == null)
            {
                return null;
            }

            object pool = ShadowBarsField.GetValue(drawer);
            if (pool == null)
            {
                return null;
            }

            if (!poolReflectionInitialized)
            {
                poolReflectionInitialized = true;
                Type poolType = pool.GetType();
                drawnCountProp = AccessTools.Property(poolType, "DrawnCount");
                getDrawnMethod = AccessTools.Method(poolType, "GetDrawn", new[] { typeof(int) });
            }

            if (drawnCountProp == null || getDrawnMethod == null)
            {
                return null;
            }

            int count = (int)drawnCountProp.GetValue(pool, null);
            if (count <= 0)
            {
                return null;
            }

            return getDrawnMethod.Invoke(pool, new object[] { count - 1 }) as Image;
        }

        public static bool TryGetCurrentCardTint(float alpha, out Color color)
        {
            GameObject go = BetterInfoCardsDetected
                ? (ActiveBetterInfoCardSelectable != null ? ActiveBetterInfoCardSelectable.gameObject : null)
                : CurrentVanillaHoverObject;

            return TryGetFoodCardColor(go, alpha, out color);
        }

        public static bool TryGetFoodCardColor(GameObject go, float alpha, out Color color)
        {
            color = default;
            if (go == null)
            {
                return false;
            }

            if (go.GetComponent<PrimaryElement>() == null)
            {
                return false;
            }

            KPrefabID pid = go.GetComponent<KPrefabID>();
            if (pid != null && (pid.HasTag(GameTags.Dehydrated) || pid.HasTag(GameTags.Preserved)))
            {
                return false;
            }

            Rottable.Instance smi = go.GetSMI<Rottable.Instance>();
            if (smi == null || smi.GetMaster().isNull)
            {
                return false;
            }

            int baseScore = Rottable.RefrigerationLevel(smi) switch
            {
                Rottable.RotRefrigerationLevel.Frozen => 3,
                Rottable.RotRefrigerationLevel.Refrigerated => 2,
                _ => 1
            };

            int envOffset = Rottable.AtmosphereQuality(smi) switch
            {
                Rottable.RotAtmosphereQuality.Sterilizing => 1,
                Rottable.RotAtmosphereQuality.Contaminating => -1,
                _ => 0
            };

            int score = Mathf.Clamp(baseScore + envOffset, 0, 4);
            color = score switch
            {
                4 => new Color(0.06f, 0.15f, 0.42f, alpha), // 深蓝色 (Deep Freeze + Sterilizing)
                3 => new Color(0.11f, 0.34f, 0.58f, alpha), // 蓝色   (Deep Freeze + Normal / Refrigerated + Sterilizing)
                2 => new Color(0.11f, 0.38f, 0.19f, alpha), // 绿色   (Refrigerated + Normal / Deep Freeze + Contaminating / Unrefrigerated + Sterilizing)
                1 => new Color(0.48f, 0.36f, 0.06f, alpha), // 黄色   (Unrefrigerated + Normal / Refrigerated + Contaminating)
                _ => new Color(0.50f, 0.11f, 0.12f, alpha)  // 红色   (Unrefrigerated + Contaminating)
            };

            return true;
        }
    }

    [HarmonyPatch(typeof(HoverTextDrawer), nameof(HoverTextDrawer.EndShadowBar))]
    public static class HoverTextDrawer_EndShadowBar_FoodTintPatch
    {
        public static void Postfix(HoverTextDrawer __instance, bool __runOriginal)
        {
            // Skip Better Info Cards' recording/intercept pass where EndShadowBar Prefix returns false.
            if (!__runOriginal || __instance == null || !__instance.skin.drawWidgets)
            {
                return;
            }

            Image barImg = FoodCardTintHelper.GetLastDrawnShadowBar(__instance);
            if (barImg == null)
            {
                return;
            }

            Color defaultColor = __instance.skin.shadowBarWidget.color;
            if (FoodCardTintHelper.TryGetCurrentCardTint(defaultColor.a, out Color foodTint))
            {
                barImg.color = foodTint;
            }
            else
            {
                // Always reset pooled Image so non-food cards never inherit stale food tints.
                barImg.color = defaultColor;
            }
        }
    }

    [HarmonyPatch(typeof(SelectToolHoverTextCard), nameof(SelectToolHoverTextCard.UpdateHoverElements))]
    public static class SelectToolHoverTextCard_UpdateHoverElements_FoodTintPatch
    {
        public static void Prefix()
        {
            if (!FoodCardTintHelper.BetterInfoCardsDetected)
            {
                FoodCardTintHelper.IsInVanillaSelectHoverUpdate = true;
                FoodCardTintHelper.CurrentVanillaHoverObject = null;
            }
        }

        public static void Finalizer()
        {
            FoodCardTintHelper.IsInVanillaSelectHoverUpdate = false;
            FoodCardTintHelper.CurrentVanillaHoverObject = null;
        }
    }

    [HarmonyPatch(typeof(HoverTextDrawer), nameof(HoverTextDrawer.BeginShadowBar))]
    public static class HoverTextDrawer_BeginShadowBar_FoodTintPatch
    {
        public static void Prefix()
        {
            if (!FoodCardTintHelper.BetterInfoCardsDetected)
            {
                FoodCardTintHelper.CurrentVanillaHoverObject = null;
            }
        }
    }

    [HarmonyPatch(typeof(GameUtil), nameof(GameUtil.GetUnitFormattedName), new[] { typeof(GameObject), typeof(bool) })]
    public static class GameUtil_GetUnitFormattedName_FoodTintPatch
    {
        public static void Postfix(GameObject go)
        {
            if (!FoodCardTintHelper.BetterInfoCardsDetected && FoodCardTintHelper.IsInVanillaSelectHoverUpdate)
            {
                FoodCardTintHelper.CurrentVanillaHoverObject = go;
            }
        }
    }
}
