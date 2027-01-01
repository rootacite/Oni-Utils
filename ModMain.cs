using System.Collections.Generic;
using HarmonyLib;
using KMod;
using TMPro;
using UnityEngine;

namespace OniUtils
{
    public class ModMain : UserMod2
    {
        public override void OnLoad(Harmony harmony)
        {
            SpecialTraits.SetHarmony(harmony);
            base.OnLoad(harmony);
            ModConfig.Load();
            Strings.Add(TransferArmNoMinionPickup.TitleKey, "拾取限制");
            ExtendedConduitBridgeRegistry.RegisterStrings();
            GermFilterRegistry.RegisterStrings();
            DiseaseOverlayEnhanced.RegisterFilterStrings();
            ZombieSicknessEnhanced.RegisterStrings();
            SpecialTraits.RegisterStrings();
            ResetSkillsStationSpecialTrait.RegisterStrings();
            SulfurChemistryElements.RegisterStrings();
            SulfurChemistryHazards.RegisterStrings();
            BurnerRework.RegisterStrings();
            ChlorAlkaliElements.RegisterStrings();
            ChlorAlkaliHazards.RegisterStrings();
            ChlorAlkaliBuildings.RegisterStrings();
            CalciumCarbonateElements.RegisterStrings();
            CalciumCarbonateBuildings.RegisterStrings();
            NitrogenChemistryElements.RegisterStrings();
            NitrogenChemistryBuildings.RegisterStrings();
            CyanideChemistryElements.RegisterStrings();
            CyanideChemistryHazards.RegisterStrings();
            CyanideChemistryBuildings.RegisterStrings();
            ArgonElements.RegisterStrings();
            SemiPermeableTileConfig.RegisterStrings();
            GypsumMedical.RegisterStrings();
            AcidCorrosion.RegisterStrings();
            DistillerRegistry.RegisterStrings();
            CondenserRegistry.RegisterStrings();
            CrucibleRegistry.RegisterStrings();
            ColdStorageRegistry.RegisterStrings();
            LeadAcidBatteryRegistry.RegisterStrings();
            CorpseConveyable.RegisterStrings();
            Debug.Log("[Oni-Utils] Loaded and Harmony patches applied!");
        }

        public override void OnAllModsLoaded(Harmony harmony, IReadOnlyList<Mod> mods)
        {
            base.OnAllModsLoaded(harmony, mods);
            FoodCardTintHelper.TryPatchBetterInfoCards(harmony);
            DebugBridgeEndpoints.RegisterAll();
            DebugBridgeServer.EnsureInitialized();
        }
    }

    [HarmonyPatch(typeof(TopLeftControlScreen), "OnActivate")]
    public static class TopLeftControlScreen_OnActivate_Patch
    {
        public static void Postfix(TopLeftControlScreen __instance)
        {
            LocText loc = Traverse.Create(__instance).Field("locText").GetValue<LocText>();
            if (loc != null)
            {
                CircuitPowerChartPanel.SetFontHint(loc.font);
                CircuitPowerOverlayView.SetFontHint(loc.font);
                PriorityStatsPanel.SetFontHint(loc.font);
                PriorityOverlayView.SetFontHint(loc.font);
                ConduitFlowOverlayView.SetFontHint(loc.font);
                WireRebuildPanel.SetFontHint(loc.font);
                DebugPlotPlantPanel.SetFontHint(loc.font);
                DebugDupeSicknessPanel.SetFontHint(loc.font);
                SmartPriorityUI.SetFontHint(loc.font);
                FlexScheduleUI.SetFontHint(loc.font);
            }
        }
    }

    [HarmonyPatch(typeof(TopLeftControlScreen), "OnForcedCleanUp")]
    public static class TopLeftControlScreen_OnForcedCleanUp_Patch
    {
        public static void Prefix()
        {
            CircuitPowerChartPanel.Destroy();
            CircuitPowerOverlayView.Destroy();
            PowerDensityHeatmap.ClearCache();
            PrioritySortController.Reset();
            PriorityStatsPanel.Destroy();
            PriorityOverlayView.Destroy();
            PriorityDagManager.ClearAll();
            TransferArmPickupRestrictManager.ClearAll();
            ConduitPathwayTracker.Reset();
            ConduitFlowOverlayView.Destroy();
            WireNetworkTracker.Reset();
            WireNetworkOverlayView.Destroy();
            WireRebuildPanel.Destroy();
            CorpseDeconstructable.ClearActiveList();
            PrintingPodBiasHelper.Reset();
            BuildToolRectFillHelper.Reset();
            DebugPlotPlantPanel.Destroy();
            DebugDupeSicknessPanel.Destroy();
            SmartPriorityManager.Reset();
            SmartPriorityUI.Reset();
            FlexScheduleManager.Reset();
            FlexScheduleUI.Reset();
            MourningRework.Reset();
            SmartChoreRouter.Reset();
            AutoDigEntombedManager.Reset();
            DiseaseOverlayEnhanced.ClearCache();
            DiseaseSensorEnhanced.Reset();
            RadiationLightEnhanced.Reset();
            SpecialTraits.Reset();
            SulfurChemistryElements.Reset();
            SulfurChemistryReactions.Reset();
            SulfurChemistryHazards.Reset();
            ChlorAlkaliElements.Reset();
            ChlorAlkaliReactions.Reset();
            CalciumCarbonateElements.Reset();
            CalciumCarbonateReactions.Reset();
            NitrogenChemistryElements.Reset();
            NitrogenChemistryReactions.Reset();
            CyanideChemistryElements.Reset();
            CyanideChemistryReactions.Reset();
            ArgonElements.Reset();
            SemiPermeableTileManager.Reset();
            AcidCorrosion.Reset();
            ChemistryTickLock.Reset();
            ColdStoragePatches.Reset();
        }
    }

    [HarmonyPatch(typeof(CameraController), nameof(CameraController.OnKeyDown))]
    public static class CameraController_OnKeyDown_Patch
    {
        public static bool Prefix(KButtonEvent e)
        {
            if (e != null
                && (CircuitPowerChartPanel.IsPointerOverChart() || PriorityStatsPanel.IsPointerOverPanel() || WireRebuildPanel.IsPointerOverPanel() || DebugPlotPlantPanel.IsPointerOverPanel() || DebugDupeSicknessPanel.IsPointerOverPanel())
                && (e.IsAction(Action.ZoomIn) || e.IsAction(Action.ZoomOut)))
            {
                e.TryConsume(e.GetAction());
                return false;
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(SelectTool), nameof(SelectTool.Select))]
    public static class SelectTool_Select_Patch
    {
        public static void Postfix()
        {
            CircuitPowerChartPanel.RefreshVisibility();
            WireRebuildPanel.NotifyLayoutContextChanged();
            ConduitPathwayTracker.RefreshSelection();
            DebugPlotPlantPanel.RefreshSelection();
            DebugDupeSicknessPanel.RefreshSelection();
        }
    }

    [HarmonyPatch(typeof(SpeedControlScreen), nameof(SpeedControlScreen.Pause))]
    public static class SpeedControlScreen_Pause_Patch
    {
        public static void Postfix()
        {
            CircuitPowerChartPanel.RefreshVisibility();
            WireRebuildPanel.NotifyLayoutContextChanged();
            ConduitPathwayTracker.RefreshSelection();
        }
    }

    [HarmonyPatch(typeof(SpeedControlScreen), nameof(SpeedControlScreen.Unpause))]
    public static class SpeedControlScreen_Unpause_Patch
    {
        public static void Postfix()
        {
            CircuitPowerChartPanel.RefreshVisibility();
            WireRebuildPanel.NotifyLayoutContextChanged();
            ConduitPathwayTracker.RefreshSelection();
        }
    }
}
