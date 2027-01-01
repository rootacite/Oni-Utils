# Oni-Utils

A comprehensive Quality-of-Life (QoL), visualization, automation, and building utility mod for **Oxygen Not Included** (`net48` / Harmony).

> **Note:** In-game UI labels inside the mod are currently localized in Simplified Chinese (`zh-CN`). All features and mechanics work identically regardless of your game locale.

---

## Table of Contents

- [Feature Overview](#feature-overview)
- [1. Conduit Overlay & Extended Bridges](#1-conduit-overlay--extended-bridges)
  - [Extended Liquid & Gas Bridges (Span 2/3/4/5)](#extended-liquid--gas-bridges-span-2345)
  - [Single-Pathway Highlighting & Continuous Flow Arrows](#single-pathway-highlighting--continuous-flow-arrows)
  - [Sticky Single-Pathway Mode & Pathway-Scoped Deconstruction](#sticky-single-pathway-mode--pathway-scoped-deconstruction)
- [2. Power Overlay: Density Heatmap & Circuit Breakdown](#2-power-overlay-density-heatmap--circuit-breakdown)
  - [Directly-Connected Wire Highlight & "Rebuild All Connected"](#directly-connected-wire-highlight--rebuild-all-connected)
  - [Energy-Based Engie's Tune-Up (`PowerTinker`)](#energy-based-engies-tune-up-powertinker)
  - [Pressure-Based Steam Turbine Thresholds (`kPa`)](#pressure-based-steam-turbine-thresholds-kpa)
- [3. Priority Management, Tracking & DAG Sequencing](#3-priority-management-tracking--dag-sequencing)
  - [Priority Statistics & World-Wide +/-1 Shift](#priority-statistics--world-wide-1-shift)
  - [On-Screen & Off-Screen Priority Tracking](#on-screen--off-screen-priority-tracking)
  - [Sort Mode: Quotient DAG Sequencing & Ctrl Grouping](#sort-mode-quotient-dag-sequencing--ctrl-grouping)
  - [Same-Duplicant Continuity for Sequential Errands](#same-duplicant-continuity-for-sequential-errands)
  - [Smart Personal Priorities & Dynamic Takeover](#smart-personal-priorities--dynamic-takeover)
  - [Smart Chore Routing (Utility & Craft-Chain Continuity)](#smart-chore-routing-utility--craft-chain-continuity)
- [4. Logistics, Automation & Hauling QoL](#4-logistics-automation--hauling-qol)
  - [Flydo (FetchDrone) Errand Restrictions](#flydo-fetchdrone-errand-restrictions)
  - [Auto-Sweeper & Auto-Pickup/Drop Floor-Debris Pickup Restriction](#auto-sweeper--auto-pickupdrop-floor-debris-pickup-restriction)
  - [Auto-Sweeper Liquid & Gas Bottle Hauling](#auto-sweeper-liquid--gas-bottle-hauling)
  - [Bulk Move-To Similar Items & Parallel Hauling](#bulk-move-to-similar-items--parallel-hauling)
- [5. Visual, UI & Building QoL Tweaks](#5-visual-ui--building-qol-tweaks)
  - [Default Player Command Priority = 7](#default-player-command-priority--7)
  - [Unlimited Mop Tool](#unlimited-mop-tool)
  - [Food Info Card Preservation Coloring](#food-info-card-preservation-coloring)
  - [Insulated Tile Material Tinting](#insulated-tile-material-tinting)
  - [Metal Refinery Graphite Recipe](#metal-refinery-graphite-recipe)
  - [Standalone Cluster Rocket Engines](#standalone-cluster-rocket-engines)
  - [Deconstructable & Conveyable Duplicant / Bionic Corpses](#deconstructable--conveyable-duplicant--bionic-corpses)
  - [Attackable Duplicants & Bionics (Flee All + No Mourning)](#attackable-duplicants--bionics-flee-all--no-mourning)
  - [GeoTuner Overpressure Limit Scaling](#geotuner-overpressure-limit-scaling)
  - [Printing Pod Bias, Profession Targeting & Logic I/O](#printing-pod-bias-profession-targeting--logic-io)
  - [Corpse Germ Breeding & Germ Filter (`滤菌器`)](#corpse-germ-breeding--germ-filter-滤菌器)
  - [Shift + Drag Rectangular Fill Building](#shift--drag-rectangular-fill-building)
  - [Fast-Worker `PendingCompletion` Deadlock Fix](#fast-worker-pendingcompletion-deadlock-fix)
  - [Auto-Dig Entombed Buildings](#auto-dig-entombed-buildings)
  - [Enhanced Disease Overlay (`F9`) & Native Source Filters](#enhanced-disease-overlay-f9--native-source-filters)
  - [Enhanced Germ Sensor (Circular LOS Range & Threshold Pickup Block)](#enhanced-germ-sensor-circular-los-range--threshold-pickup-block)
  - [Enhanced Radiation Lamp (4-Way Mount & Exponential Cone Spill)](#enhanced-radiation-lamp-4-way-mount--exponential-cone-spill)
  - [Enhanced Slimelung (10-Cycle Progressive Respiratory Failure)](#enhanced-slimelung-10-cycle-progressive-respiratory-failure)
  - [Enhanced Food Poisoning (Interrupting Vomiting, +20% Calories & Grisly Meals)](#enhanced-food-poisoning-interrupting-vomiting-20-calories--grisly-meals)
  - [Reworked Zombie Spores (Progressive Debuff & Hostile Zombification)](#reworked-zombie-spores-progressive-debuff--hostile-zombification)
  - [Starvation Attribute Penalty (`饥饿虚弱`)](#starvation-attribute-penalty-饥饿虚弱)
  - [Double Bedroom (`双人卧室`)](#double-bedroom-双人卧室)
  - [Flex Schedule (`弹性工作制`)](#flex-schedule-弹性工作制)
  - [Reworked Mourning (Corpse LOS & Rest-Time Contagion)](#reworked-mourning-corpse-los--rest-time-contagion)
  - [Accurate Hit-Point Death Causes](#accurate-hit-point-death-causes)
  - [Special Duplicant Traits & Skill Scrubber Reroll](#special-duplicant-traits--skill-scrubber-reroll)
  - [Burner, Sulfur, Chlor-Alkali, Calcium, Nitrogen & Cyanide Chemistry](#burner-sulfur-chlor-alkali-calcium-nitrogen--cyanide-chemistry)
    - [Custom Solid Element Sprites](#custom-solid-element-sprites)
  - [Semi-Permeable Tile (`半透砖`)](#semi-permeable-tile-半透砖)
  - [Distiller (`蒸馏器`), Condenser (`冷凝器`) & Crucible (`坩埚`)](#distiller-蒸馏器-condenser-冷凝器--crucible-坩埚)
  - [Cold Storage (`冷库`)](#cold-storage-冷库)
  - [Lead-Acid Smart Battery (`铅酸智能电池`)](#lead-acid-smart-battery-铅酸智能电池)
  - [Gypsum Medical Cast (`石膏固定`)](#gypsum-medical-cast-石膏固定)
- [6. Debug Tools & Live Hot-Patch Bridge](#6-debug-tools--live-hot-patch-bridge)
  - [Debug-Mode Farm Plot Plant Selector](#debug-mode-farm-plot-plant-selector)
  - [Debug-Mode Duplicant Sickness Panel](#debug-mode-duplicant-sickness-panel)
  - [Loopback Debug HTTP Bridge & Hot-Patch Loader](#loopback-debug-http-bridge--hot-patch-loader)
- [Building & Installation](#building--installation)
- [Project Structure](#project-structure)
- [Optional Future Screenshots](#optional-future-screenshots)

---

## Feature Overview

| Category | Feature | Source File(s) |
| --- | --- | --- |
| **Conduits** | Extended 2/3/4/5-span liquid & gas bridges | `ExtendedConduitBridges.cs`, `tools/generate_bridge_kanims.py`, `anim/` |
| **Conduits** | Single-pathway highlighting, dimming & directional flow arrows | `ConduitPathwayOverlayPatch.cs` |
| **Conduits** | Pinned single-pathway mode with pathway-scoped `X` deconstruction & Empty Pipe | `ConduitPathwayOverlayPatch.cs` |
| **Power (`F2`)** | Spatial power density heatmap inside Power Overlay | `PowerDensityOverlayMode.cs` |
| **Power (`F2`)** | Draggable, collapsible circuit stats panel with recursive transformer penetration & map tracking | `CircuitPowerAnalyzer.cs`, `CircuitPowerChartPanel.cs`, `CircuitPowerOverlayView.cs` |
| **Power (`F2`)** | Directly-connected wire highlight (color-coded by wire type) & bulk in-place wire rebuild / conversion panel | `WireNetworkHighlight.cs`, `WireRebuildPanel.cs`, `WireInPlaceUpgradeManager.cs` |
| **Power** | Engie's Tune-Up (`PowerTinker`) consumed by energy generated rather than elapsed time | `PowerTinkerByEnergyPatch.cs` |
| **Power** | Steam Turbine driven by steam partial pressure (`1000–3200 kPa`, toggleable in Mod Options) | `SteamTurbinePressurePatch.cs`, `ModConfig.cs`, `ModOptionsScreen.cs` |
| **Priorities (`P`)** | Per-world priority stats, `+/-1` global shift, highlighting & off-screen arrows | `PriorityStatsAnalyzer.cs`, `PriorityStatsPanel.cs`, `PriorityOverlayView.cs` |
| **Priorities (`P`)** | `Sort` mode (`Double-tap P` / `Shift+P`) DAG sequencing, WCC coloring, Ctrl grouping & duplicant continuity | `PriorityDagManager.cs`, `PrioritySortController.cs`, `PriorityManagementPatches.cs` |
| **Priorities (`L`)** | Per-asteroid `智能设置` & 3 s `动态接管` with active-facility quotas, locked UI dimming & neutral staffing notices | `SmartPrioritySolver.cs`, `SmartPriorityManager.cs`, `SmartPriorityUI.cs` |
| **Routing** | Smart Chore Routing: continuous utility scoring, craft-chain reservations, empty-handed recall & local material pickup (toggleable in Mod Options) | `SmartChoreRouter.cs` |
| **Logistics** | Flydo excluded from construction supply and priority `>= 7` errands | `FetchDroneBuildSupplyPatch.cs`, `FetchDroneMaxPriorityPatch.cs` |
| **Logistics** | Side-screen toggle forbidding duplicants from picking up floor debris around Auto-Sweepers, Dispensers, Chutes & Sweepy Docks | `TransferArmNoMinionPickupPatch.cs` |
| **Logistics** | Auto-Sweepers haul loose liquid/gas bottles and draw from Bottlers / Pitcher Pumps to supply Emptiers & fluid consumers (not conveyor rails) | `TransferArmBottleHaulingPatch.cs` |
| **Logistics** | Bulk Move-To button for matching items with parallel multi-duplicant hauling | `BulkMoveSimilarPatch.cs` |
| **QoL** | Default player command priority raised from `5` to `7` (`Enable/Disable` preserves `> 7`) | `DefaultPriorityPatch.cs` |
| **QoL** | Removes the "too much liquid" cap on `MopTool` | `MopUnlimitedPatch.cs` |
| **Visuals** | Food hover card tinting by refrigeration + atmosphere (Better Info Cards compatible) | `FoodInfoCardTintPatch.cs` |
| **Visuals** | Ceramic insulated tiles tinted sky blue; Insulation tiles tinted dark green | `InsulationTileTintPatch.cs` |
| **Industry** | Metal Refinery recipe: `100 kg Refined Carbon -> 1 kg Graphite + 99 kg Coal` | `MetalRefineryGraphitePatch.cs` |
| **Rocketry** | Spaced Out! cluster engines available in Rocketry menu & buildable without a LaunchPad | `RocketEngineBuildMenuPatch.cs` |
| **QoL** | Dead Duplicant/Bionic corpses can be moved (`Move To`), deconstructed (`[X]` → `30 kg` Meat/Steel), loaded onto rails (`1 unit/tile`), and processed in an unmanned `MilkPress` recipe (`30 kg` Meat) | `CorpseDeconstructablePatch.cs`, `CorpseConveyablePatch.cs` |
| **QoL** | Living Duplicants/Bionics can be targeted with Attack (`[T]` / menu); victims flee all colonists, die directly, and do not trigger Mourning | `MinionAttackAndFleePatch.cs` |
| **QoL** | GeoTuner scales target geyser overpressure limit (`maxPressure`) by the same percentage as its output boost | `GeoTunerOverpressurePatch.cs` |
| **QoL** | Printing Pod bias selector (with optional Duplicant profession targeting, strict discovery, cycle-scaled rarity up to `75%`) & automation I/O | `PrintingPodBiasPatch.cs`, `TelepadLogicPatch.cs` |
| **Bio / Industry** | Organic corpse biological germ breeding (`4.5B` cap → `30 kg` Fossil) & 3×3 three-buffer **Germ Filter (`滤菌器`)** crafting SlimeMold up to `1500 g/s` | `CorpseGermBreederPatch.cs`, `GermFilterBuilding.cs`, `tools/generate_germfilter_kanim.py`, `anim/` |
| **Building QoL** | `Shift + Drag` rectangular fill building (wires/pipes retain straight-line drag) | `BuildToolRectFillPatch.cs` |
| **Bugfix** | Eliminates the 10-second `PendingCompletion` freeze on fast-finishing `Workable` tasks | `WorkerPendingCompletionFixPatch.cs` |
| **QoL** | Auto-places matching-priority tile dig errands on solid material entombing completed buildings | `AutoDigEntombedPatch.cs` |
| **Disease (`F9`)** | All-source Disease Overlay with clear `log10` tinting & native multi-select legend filters (pipes/rails OFF by default) | `DiseaseOverlayEnhanced.cs` |
| **Disease / Auto** | Germ Sensor with radius-6 circular LOS range (open space/rooms, excludes pipes/rails) & strictest-threshold debris pickup blocking | `DiseaseSensorEnhancedPatch.cs`, `TransferArmNoMinionPickupPatch.cs` |
| **Radiation** | Radiation Lamp with 4-way mounting (`R360`), 4-layer concentric exponential cone spill & radius-16 coverage preview | `RadiationLightEnhancedPatch.cs` |
| **Disease** | Enhanced Slimelung (`10`-cycle duration): progressive `-16 / cycle` `BreathMax` & `+200 g / cycle` minimum O₂ pressure | `SlimeSicknessEnhancedPatch.cs` |
| **Disease** | Enhanced Food Poisoning (`1.7` cycles): avg `3` interrupting vomits (`300k` germs each), `+100%` toilet germs, `+20%` calorie burn & `Grisly Meal` | `FoodSicknessEnhancedPatch.cs` |
| **Disease** | Reworked Zombie Spores: `0% → -100%` attribute decay over cycles `1–3`; hostile zombification at cycle `4` (`50%` stats, `< 32`-tile LOS chase, chain conversion) | `ZombieSicknessEnhancedPatch.cs` |
| **Survival** | Starvation Attribute Penalty (`饥饿虚弱`): below `1000 kcal`, scales positive skill attributes by `Clamp(calories / 1000, 0.25, 1.0)` | `StarvationPenaltyPatch.cs` |
| **Rooms** | Double Bedroom (`双人卧室`): 2 Comfy Beds + `PrivateBedroom` rules; `+2` base Morale, `+2` extra companion Morale (`1.5` cycles) & conditional stamina recovery | `DoubleBedroomPatch.cs` |
| **Schedule** | Flex Schedule (`弹性工作制`): per-asteroid hourly scheduling with debounce locks, rate-aware bladder & stress thresholds, daily showers, role staggering & Double Bedroom sync | `FlexScheduleManager.cs`, `FlexScheduleUI.cs` |
| **Colony / Morale** | Reworked Mourning: event-driven `< 32`-tile LOS corpse discovery (`Shock → Cringe`), rest-time same-room contagion (`Disappointed`), once per `(Duplicant, corpse)` | `MourningReworkPatch.cs` |
| **Bugfix** | Accurate Hit-Point Death Causes (`Overheating`, `Frozen`, `HitByHighEnergyParticle`, `Explosion`, `Combat`, `Generic`) | `DeathCauseFixPatch.cs` |
| **Colony / Traits** | 11 isolated Special Duplicant Traits obtained via Skill Scrubber `改变特殊特性` mode (`2×` power & time, preserves skills) | `SpecialTraitsPatch.cs`, `ResetSkillsStationSpecialTraitPatch.cs` |
| **Chemistry / Power** | Dual-fuel **Burner (`燃烧器`)**, **Aerosol Scrubber (`气溶器`, 25 recipes)**, dual-input **Electrolyzer** (`3×` Brine speed), dynamic-power **Kiln (`窑炉`, gas pipe output, rust reduction & wood-ash calcination)**, **Solid-Liquid Contactor (`固液接触器`, 16 recipes incl. kraft pulping & ash leaching)**, **Glass Forge** soda-lime 100% lossless recipe, **Metal Refinery** quicklime Steel recipe, **Molecular Forge** `HCN` bottle recipe, **Gold Amalgam** nerf (`-80%`) + `NaCN` lossless leaching, **69** custom elements (**27** custom solid KAnims, incl. debug-only inert **Argon**, **WoodAsh** & **LeadAcidElectrode**), coal/gas/petroleum generators emitting **`SO2`**, **Suspended Polluted Water (`悬浊污染水`)**, `DirtyWater` dissolution (`SO2`/`SO3`/`HCl`/`NH3`/`NaOH` → acid/base + `5%` `Dirt`), submerged vent absorption, `SO3` hydration & acid/alkali metal corrosion (`H2SO4`/`HCl`/`NaOH(aq)` → `H2`); **Gypsum** buildable in drywall/tiles/sculptures with `2×` decor | `BurnerReworkPatch.cs`, `SulfurChemistry*.cs`, `ChlorAlkali*.cs`, `CalciumCarbonate*.cs`, `NitrogenChemistry*.cs`, `SuspendedDirtyWaterPatch.cs`, `CyanideChemistry*.cs`, `ArgonElements.cs`, `GeneratorSulfurEmissionsPatch.cs`, `AcidCorrosionPatch.cs`, `CustomSolidTexturesPatch.cs`, `CustomElementCodexFixPatch.cs` |
| **Building / Fluids** | **Semi-Permeable Tile (`半透砖`)**: liquid-permeable, gas-impermeable, 47-state 8-bit auto-connecting translucent tile (`50 kg` Refined Metal + `50 kg` Plastic); blocks gas-liquid reactions inside & captures falling/emitted liquids from buildings above | `SemiPermeableTile.cs`, `tools/generate_semipermeable_tile_kanim.py`, `anim/` |
| **Thermal / Refining** | Adjustable **Distiller (`蒸馏器`, `320–4096 W`, germ-free gas, `+350 °C` overheat buff)**, unpowered **Condenser (`冷凝器`, `+350 °C` overheat buff)** & **Crucible (`坩埚`, `800 W`, solid conduit → liquid conduit, stops on blocked output)** with animated KAnims & auto-edge blueprints | `DistillerBuilding.cs`, `CondenserBuilding.cs`, `CrucibleBuilding.cs`, `tools/generate_distiller_kanim.py`, `tools/generate_condenser_kanim.py`, `tools/generate_crucible_kanim.py`, `anim/` |
| **Storage / Thermal** | **Cold Storage (`冷库`, `3×3`, `50 t`, `0 W`)**: `200 kg` displacement-flow coolant vault (supports solids, food, liquid & gas bottles), optional `5 kg` gas atmosphere, `45×` ForceConduction heat exchange, `3 s` door-open leak (`≤ 5 kg/tile`), sealed Auto-Sweeper access & Automatable side-screen manual-operation toggle | `ColdStorageBuilding.cs`, `tools/generate_coldstorage_kanim.py`, `anim/` |
| **Power** | **Lead-Acid Smart Battery (`铅酸智能电池`)**: `2×2` Smart Battery skin built from `200 kg` Copper + `500 kg` Lead-Acid Electrode (`铅酸电极`) + `350 kg` bottled Sulfuric Acid; `-65%` leak, `+1000%` capacity (`220 kJ`); electrode crafted at `工作台` (`70 kg Lead + 30 kg Plastic → 100 kg`) | `LeadAcidBatteryBuilding.cs` |
| **Medical** | **Gypsum Cast (`石膏固定`)**: injured Duplicants receive auto-delivered `5 kg Gypsum` for `+50%` HP recovery | `GypsumMedicalPatch.cs` |
| **Debug / Dev** | Debug-mode docked UI on farm plots to plant, mature, or clear compatible crops | `DebugPlotPlantPanel.cs` |
| **Debug / Dev** | Debug-mode docked UI on living Duplicants to toggle sicknesses (incl. debug-only **`尿频`**), advance progress (`+0.25` cycle), cure all, set Bladder to **`99%`**, or set Calories to **`200 kcal`** | `DebugDupeSicknessPanel.cs`, `FrequentUrinationSickness.cs` |
| **Debug / Dev** | Local loopback (`127.0.0.1`) HTTP debug bridge & in-memory Harmony hot-patch loader (toggleable in Mod Options) | `DebugBridgeServer.cs`, `DebugBridgeEndpoints.cs`, `HotPatchManager.cs` |

---

## 1. Conduit Overlay & Extended Bridges

### Extended Liquid & Gas Bridges (Span 2/3/4/5)

Adds **8 new buildable bridges** continuing seamlessly after vanilla's 1-tile-span (3-tile-wide) bridge, all using `BuildLocationRule.Conduit` and `R360` rotation so crossing pipes underneath remain completely independent:

| Type | Span (Middle Tiles) | Total Width | Mass (Raw Mineral) | Menu Category | Tech Unlock | Prefab ID |
| --- | :---: | :---: | :---: | --- | --- | --- |
| Liquid | 2 | 4 | 125 kg | Plumbing / Pipes | `LiquidPiping` | `OniUtils_LiquidBridgeSpan2` |
| Liquid | 3 | 5 | 150 kg | Plumbing / Pipes | `LiquidPiping` | `OniUtils_LiquidBridgeSpan3` |
| Liquid | 4 | 6 | 175 kg | Plumbing / Pipes | `LiquidPiping` | `OniUtils_LiquidBridgeSpan4` |
| Liquid | 5 | 7 | 200 kg | Plumbing / Pipes | `LiquidPiping` | `OniUtils_LiquidBridgeSpan5` |
| Gas | 2 | 4 | 75 kg | HVAC / Pipes | `GasPiping` | `OniUtils_GasBridgeSpan2` |
| Gas | 3 | 5 | 100 kg | HVAC / Pipes | `GasPiping` | `OniUtils_GasBridgeSpan3` |
| Gas | 4 | 6 | 125 kg | HVAC / Pipes | `GasPiping` | `OniUtils_GasBridgeSpan4` |
| Gas | 5 | 7 | 150 kg | HVAC / Pipes | `GasPiping` | `OniUtils_GasBridgeSpan5` |

- **Native-quality spliced KAnim assets** (no `animWidth` stretching): generated directly from vanilla `utilityliquidbridge` and `utilitygasbridge` sprites by `tools/generate_bridge_kanims.py`. End caps, elbows, and center directional arrows retain 100% original Klei proportions; middle spans are spliced with clean horizontal pipe/duct segments and subtle riveted seams for both built (`bridge`) and blueprint (`bridge_place`) states.
- **Badged UI icons**: crisp 2x-supersampled pill badges (`2`, `3`, `4`, `5`; cyan border for liquid, amber border for gas) are baked directly into each KAnim's `ui` symbol.
- **Full overlay integration**: registered in `OverlayScreen.LiquidVentIDs` / `GasVentIDs`, automatically traced by BFS pathway isolation, highlighted/dimmed with the rest of the network, and rendered with AABB-culled flow chevrons so long bridges still display arrows when zoomed onto their middle span.

![Extended Liquid and Gas Conduit Bridges](docs/images/extended_bridges_sheet.png)

![In-Game Extended Liquid Bridges](docs/images/extended_bridges_ingame.png)

### Single-Pathway Highlighting & Continuous Flow Arrows

In the **Liquid** or **Gas** Conduit Overlay, clicking any pipe, bridge, sensor, or pass-through building isolates its full connected pathway:

- Connected pipes, bridges, and packets stay bright; **unrelated pipes and fluid/gas packets dim substantially**.
- **Animated directional chevrons** march continuously along the selected pathway, including across bridges and multi-tile pass-through buildings.
- **Dual-source BFS pass-through discovery** traverses all of the following without falsely connecting perpendicular pipes crossing underneath a bridge's middle tiles:
  - `ConduitBridge` (vanilla & extended 2/3/4/5 bridges)
  - `ContactConductivePipeBridge` (Conduction Panel, queried via `GetSMI`)
  - `ValveBase` (Liquid/Gas Valve & Shutoff Valve) & `LimitValve`
  - `ConduitOverflow`, `ConduitPreferentialFlow` (handles secondary input direction), and `ElementFilter`
  - `AirConditioner` (Aquatuner / Thermo Regulator), `Reservoir`, and `LiquidCooledRefinery` (coolant loop)
- Automatically refreshes when pipes or bridges are built or deconstructed (`OnUtilityNetworksRebuilt`, `ConduitBridge.OnSpawn`, `ConduitBridge.OnCleanUp`).
- Isolated selected bridges stay brightly lit instead of dimming themselves.

![Conduit Pathway Highlighting and Flow Arrows](docs/images/conduit_pathway_flow.png)

### Sticky Single-Pathway Mode & Pathway-Scoped Deconstruction

Once you select a conduit pathway, it stays **pinned/locked** even when switching tools:

- Pressing **`X` (Deconstruct)**, selecting items from the **Build Menu**, **Copy (`B`)**, **Cancel (`C`)**, **Disconnect (`T`)**, or backing out to `SelectTool` will **not** exit single-pathway mode.
- **Pathway-scoped tool protection**: while locked in single-pathway mode:
  - `DeconstructTool` (`X`) **only deconstructs `Conduit` pipes and `ConduitBridge` bridges belonging to the currently locked pathway** (crossing pipes, other bridges, tiles, wires, valves, and machines are protected; vanilla filter layers and priority selection still apply).
  - `EmptyPipeTool` (Empty Pipe) **only marks/empties pipes belonging to the currently locked pathway**, protecting unrelated pipes and crossing lines.
- **Top-center status banner**:
  - Normal view: cyan border (liquid) or amber border (gas) showing locked cell count.
  - During `X` Deconstruct: turns **coral-red** (`单通路拆除保护`) to indicate active pathway-only deconstruction protection.
  - During Empty Pipe: turns **warm orange** (`单通路清空保护`) to indicate active pathway-only emptying protection.
- **Exit / switch**: click the `[Exit]` button on the banner, left-click empty space or a non-conduit object in `SelectTool` (clicking another pipe switches directly to it), close/right-click the info card (`DetailsScreen.DeselectAndClose`), leave/switch the conduit overlay, switch asteroids, or demolish the entire pathway.

![Sticky Single-Pathway Mode](docs/images/conduit_single_pathway_lock.png)

![Pathway-Scoped Deconstruction Protection](docs/images/conduit_deconstruct_red_banner.png)

---

## 2. Power Overlay: Density Heatmap & Circuit Breakdown

Inside the **Power Overlay (`F2`)**:

- **Spatial power density heatmap** (`PowerDensityOverlayMode.cs`): stamps active `EnergyConsumer` wattage (and transformer-backed battery draw) into a Gaussian-like 6-tile radius field on the active asteroid and renders a cool-to-hot gradient (blue -> green -> yellow -> orange -> red) directly into the power overlay.
- **Circuit power breakdown panel** (`CircuitPowerAnalyzer.cs`, `CircuitPowerChartPanel.cs`, `CircuitPowerOverlayView.cs`):
  - Styled to match vanilla ONI's plum header (`#5E3850`) + warm charcoal body (`#212028`).
  - **Draggable header** (remembers position, clamped to screen bounds) and **collapsible** (`-` / `+`, preserves active tracking).
  - **Recursive transformer penetration toggle** (`穿透变压器: 开/关`, enabled by default): expands downstream consumers through parallel and chained transformers, excluding transformers that have downstream loads while keeping empty/disconnected ones visible.
  - **Two-level expandable hierarchy**: `Building Category -> Building Name`, displaying real-time wattage, rated demand, and wire capacity.
  - **Click-to-track**: click any category or building entry to highlight matching consumers across the current asteroid with pulsing blueprint brackets, on-screen wattage pills, and **24-sector clickable off-screen edge arrows** showing aggregated wattage and building count.
- **Scroll-wheel protection**: zooming while the pointer is over the stats panel is consumed so the camera stays put.

![Power Overlay Density Heatmap, Transformer Penetration and Tracking](docs/images/circuit_panel_restyled.png)

### Directly-Connected Wire Highlight & "Rebuild All Connected"

Click any wire segment in the **Power Overlay (`F2`)** and every part that is *physically, directly* wired to it gets traced with a **breathing dash-dot outline** (`WireNetworkHighlight.cs`):

- **What counts as "directly connected"**: wire tiles joined by their physical connections, **Wire Bridges** and **Joint Plates** (both ends), and **circuit switches** sitting on the wire (`Switch`, `Power Shutoff`, `Thermo Sensor` switch...). Switches are traversed **regardless of on/off state** - an open switch still belongs to the same physical run. **Transformers are endpoints and are never crossed**, so the trace stops at the transformer boundary.
- **Color-coded by wire type** (each segment uses its own type, mixed joints are split half-and-half):

  | Wire family | Prefabs | Dash color |
  | --- | --- | --- |
  | Standard | `Wire`, `WireBridge` | Pale ice blue |
  | Heavi-Watt | `HighWattageWire`, `WireBridgeHighWattage` (Joint Plate) | Orange |
  | Conductive | `WireRefined`, `WireRefinedBridge` | Green |
  | Heavi-Watt Conductive | `WireRefinedHighWattage`, `WireRefinedBridgeHighWattage` | Pink |
  | Insulated (Rubber) | `WireRubber`, `WireRubberBridge` | Violet |
  | Modded / unknown | falls back to wattage rating, else | Yellow |

- Bridges/joint plates are drawn as a **double rail** between their two endpoints so they visibly "jump"; switches get a **white dash-dot box**. The whole outline pulses on a ~1.8 s breathing cycle (alpha + subtle stroke swell) and is culled to the visible screen area.
- A dedicated top-center **Wire Rebuild panel** (`WireRebuildPanel.cs`) opens alongside the trace and summarizes it in its header card: `<wire type> · 电线 N 格 · 桥/板 M · 开关 K`.
- **Mixed wire-type warning**: when multiple wire/bridge/joint-plate categories are mixed on the same directly-connected run, the panel displays a warning card naming the lowest-wattage bottleneck, a color-coded per-family breakdown, and a `定位` button that cycles the camera through outlier parts (the collapsed header also shows `[混杂]`). On the map, non-dominant outlier wires and bridges/joint-plates are marked with pulsing diamond indicators (coral-red for the weakest bottleneck, amber-gold for other mixed types).
- The trace follows the selection live: building/removing wires, bridges or toggling switches re-walks the graph (throttled, plus a 2 s safety refresh). Leaving the Power Overlay or deselecting clears it.

**Wire Rebuild Panel (`电线批量重建`)** - instead of hijacking the vanilla Material tab, a self-contained ONI-styled panel (`WireRebuildPanel.cs`) opens automatically while a wire / bridge / switch is selected in the Power Overlay:

- **Visual style**: matches our other panels and vanilla ONI - 2 px dark frame, plum draggable header (`#5E3850`), charcoal body (`#212028`), bordered cards and teal/rose action buttons. It is **draggable**, **collapsible** (`-`/`+`) and dismissible (`×`, reappears when you select something else). When paused (`F2` also shows the circuit breakdown panel), it automatically docks just **below** the circuit panel - or to its **right** if vertical room is tight.
- **Live trace summary card**: color-coded dot + wire type + counts of connected wires, bridges/joint plates and switches.
- **Target wire type picker**: a 3×2 chip row lets you either **保持原类型** (material-only rebuild, each part keeps its own prefab and connected switches are included) or convert every connected wire/bridge to one of the five families (`普通电线`, `高负荷电线`, `导线`, `高负荷导线`, `绝缘导线`).
  - Selecting a target family automatically switches the material list and required mass to that family's recipe and changes the action button to `重建为<target> (N)` (e.g. `重建为导线 (5)`).
  - Wire tiles map to the target family's wire prefab (`Wire` / `HighWattageWire` / `WireRefined` / `WireRefinedHighWattage` / `WireRubber`); bridges and joint plates map to the family's bridge/joint-plate prefab (`WireBridge` / `WireBridgeHighWattage` / `WireRefinedBridge` / `WireRefinedBridgeHighWattage` / `WireRubberBridge`), keeping orientation and endpoints.
  - Connected switches are left untouched in conversion mode (`开关 N 不变`), and existing target-type parts with the selected material are skipped; parts that still need a material change are rebuilt normally.
  - **In-place direct construction (no power outage)**: instead of ordering a deconstruction first (duplicants racing to strip every wire, then slowly rebuilding), a construction blueprint is placed *over* each old part while it keeps carrying power. When construction finishes, the old part is removed at the exact same moment the new one spawns.
    - **Wire tiles** and **joint plates** use ONI's native replacement-tile flow, preserving directional wire connections and joint-plate orientation until construction finishes.
    - **3-wide wire bridges and circuit switches** (non-replacement buildings) use an overlay blueprint + swap flow in `WireInPlaceUpgradeManager`: the blueprint is constructed on top, `HasInvalidPorts` flags are cleared, and on completion the old part is refunded and deleted; cancelling the blueprint restores the old part's grid registration untouched.
    - **Joint-plate conversion** (`重建为高负荷导线` converts `WireBridgeHighWattage` → `WireRefinedBridgeHighWattage`) and cross-geometry bridge/plate conversions are handled too; the old material is refunded via `Deconstructable.SpawnItemsFromConstruction` and the new blueprint uses the normal fetch/build chores at the player's current build priority.
  - Tech must be researched (unless sandbox/debug) and materials are consumed by the normal blueprint construction. The panel's `取消全部相连重建` / `取消已下达的重建` buttons cancel the placed blueprints without touching the still-working old wires.
- **Material picker**: a 2-column scrollable chip grid populated with the valid build materials for the selected part (discovered materials only, like vanilla; sandbox/debug shows all). Each chip shows the material icon (`Def.GetUISprite`), localized name and current world-cluster stock (`WorldInventory.GetAmount`, including related worlds), turns red when stock is below one part's mass, and highlights in teal when selected. The default is pre-picked as the highest-stock material that can actually rebuild at least one connected part.
- **Status breakdown**: live counts of `可重建 / 同材料 / 不兼容 / 未研究 / 已有重建单 / 不可拆` (or `可转换 / 已是目标 / 不兼容 / 开关不变` in conversion mode), plus a coral warning if stock is short for all pending parts.
- **One-click rebuild**: `重建全部相连 (N)` issues a native `Reconstructable.RequestReconstruct(selectedMaterial)` order for **every directly-connected part** compatible with the chosen material.
  - Parts are **skipped** when they are already made of that material, when the material is not valid for that building's recipe (e.g. raw metal ore on Conductive Wire), when not researched, when deconstruction is disallowed, or when they already have a pending rebuild order (no accidental toggling-off).
  - If every eligible part already has an order pending, the primary button flips to `取消全部相连重建 (N)` and cancels them all; when both pending and already-requested parts exist, a secondary `取消已下达的重建 (N)` button appears.
- **Scroll-wheel protection**: zooming over the panel is consumed; the material grid scrolls instead.

### Energy-Based Engie's Tune-Up (`PowerTinker`)

Converts the **Engie's Tune-Up** (`PowerTinker`) generator buff from a wall-clock cycle timer into an **energy budget** (`PowerTinkerByEnergyPatch.cs`):

- **Zero waste while idle**: `Effects.Sim1000ms` no longer ticks `PowerTinker` down on `Generator` buildings. A tuned generator parked behind a smart battery or dry steam room keeps its buff indefinitely.
- **Full-output energy conversion**: total energy budget equals the buff's original duration (including the duplicant's Machinery scaling) multiplied by the generator's **nominal buffed wattage** (`BaseWattageRating` × `PowerTinker` `GeneratorOutput` multiplier — e.g. `900 W` Coal, `1200 W` Hydrogen/Natural Gas, `3000 W` Petroleum, `1275 W` Steam Turbine).
- **Exact consumption per joule generated**: every `Generator.GenerateJoules` call deducts `joulesAvailable / nominalBuffedWattage` from the remaining equivalent full-load time (so low-temperature Steam Turbines drain proportionally slower). Once exhausted, the buff is removed immediately and the boost visual is refreshed.
- **Live tooltip readout**: hovering the buff on a generator shows `剩余发电量` (remaining `kJ`/`MJ` plus equivalent full-load cycles) instead of a static wall-clock timer. The Power Control Station's effect tooltip also notes energy-based consumption (`按发电量消耗`).
- **Zero extra save data**: `EffectInstance.timeRemaining` continues to store equivalent full-load seconds, so existing saves work immediately and uninstalling the mod reverts cleanly.

### Pressure-Based Steam Turbine Thresholds (`kPa`)

Replaces the vanilla Steam Turbine's temperature-only limits (`125°C` start / `200°C` max output) with **ideal-gas steam partial pressure** (`SteamTurbinePressurePatch.cs`):

- **Formula**: `P (kPa) = 0.46153 × m (kg) × T (K)` (using water vapor's specific gas constant `R / M` with `V = 1 m³` per ONI tile).
- **Balanced thresholds** ("easy to start, hard to max out"):
  - **Minimum start pressure**: **`1000 kPa`** (e.g. `~160°C` at `5 kg/tile`, or any steam `> 100°C` at `~5.8+ kg/tile`).
  - **Full-output pressure**: **`3200 kPa`** (e.g. `~14.7 kg/tile` at `200°C`, or `~420°C` at `10 kg/tile`).
- **Linear power curve**: `JoulesToGenerate` scales linearly from `0%` at `1000 kPa` to `100%` `WattageRating` (`850 W`, or `1275 W` with `PowerTinker`) at `3200 kPa`, using the mass-weighted average partial pressure across steam intake cells.
- **kPa UI readout**: overrides the low-temperature and active-wattage status items to show minimum/ideal pressure thresholds alongside current effective and max `kPa`.
- **Toggleable in Mods menu**: **Main Menu → Mods → `Oni-Utils` → 选项** (`ModOptionsScreen.cs`, persisted to `mods/config/Oni-Utils/config.json` via `ModConfig.cs`) exposes 3 live toggles requiring no restart:
  - `蒸汽涡轮机气压机制` (default ON) — turning it off restores vanilla temperature thresholds and tooltips immediately.
  - `智能任务路由（效用与工艺链）` (default ON) — see [Smart Chore Routing](#smart-chore-routing-utility--craft-chain-continuity).
  - `本地调试与热补丁接口` (default ON) — see [Loopback Debug HTTP Bridge & Hot-Patch Loader](#loopback-debug-http-bridge--hot-patch-loader).

---

## 3. Priority Management, Tracking & DAG Sequencing

### Priority Statistics & World-Wide `+/-1` Shift

When entering Priority Management (`P`):

- Right-side **Priority Statistics** panel scoped strictly to the **active asteroid** (never mixes other planetoids).
- Shows overall distribution across priorities `1`-`9` and emergency (`!!`), plus expandable per-category / per-building task breakdowns.
- **Global priority shift buttons** in the panel raise or lower **every task's priority on the current world by `1`** in a single click.
- **Scroll-wheel protection**: hovering the panel blocks accidental camera zoom.

### On-Screen & Off-Screen Priority Tracking

- Click a priority tier checkbox in the Priority Statistics panel to highlight all matching tasks on the current asteroid:
  - **On-screen tasks**: highlighted with ONI-styled glowing brackets.
  - **Off-screen tasks**: clickable directional edge indicators pointing toward them.

![Priority Statistics Panel and DAG Visualization](docs/images/priority_stats_and_dag.png)

### Sort Mode: Quotient DAG Sequencing & Ctrl Grouping

Click **`Sort`** inside the Priority Statistics panel (or press **`Double-tap P`** / **`Shift+P`**) to sequence errands into a **Directed Acyclic Graph (DAG)**:

- **Click or drag `A -> B`** to require task `A` to finish before task `B` becomes eligible.
- **Cycle rejection**: automatically checks for and blocks edges that would create a cycle.
- **Weakly Connected Component (WCC) coloring**: each connected graph component gets its own distinct color (preset palette first, then dynamically generated distinct colors).
- **Ctrl-Grouping** (unit-level quotient DAG): hold **`Ctrl`** and click/drag across tasks to merge them into a single unordered group (`DagUnit`) that participates in `Sort` edges as a whole.
  - Works reliably even though vanilla ONI's `PlayerController` drops `Ctrl + Mouse0` (handled via direct modifier-guarded polling with frame deduplication).
- **Shift + Click**: dissolves a group or clears edges connected to the clicked node.
- **Clean input & UI handling**: right-click / `Esc` exits `Sort` mode cleanly without leaking clicks into the base game, and vanilla `PrioritizeTool` hover cards/visualizers are suppressed while sorting.
- **Save persistence**: serialized directly into save files via `PriorityDagSaveComponent` on `SaveGame`.
- **Construction-task nuance**: `BuildFetch` supply chores are **exempt** from DAG blocking so duplicants can haul materials in parallel ahead of time, while `BuildDig`, `BuildUproot`, child `Deconstruct`, and the `Build` chore itself remain strictly ordered.

### Same-Duplicant Continuity for Sequential Errands

Prevents duplicants from scattering or walking away after finishing one step of a sequential dig/deconstruct/build chain:

- **Instant synchronous unblocking**: triggers downstream unblocking and lease grants in `Workable.CompleteWork` **Prefix** (before synchronous `DeleteObject()` inside `Constructable` / `Deconstructable` removes the node) and in `StandardChoreBase.Succeed` **Prefix** as fallback for non-`Workable` chores, calling `Game.BrainScheduler.PrioritizeBrain(brain)` immediately.
- **Lock-free continuity lease** (`SequenceContinuityLease`): when a duplicant finishes a step whose next unlocked step shares the same category, that duplicant gets a high-priority affinity boost (within `basic` priority class only: `personalPriority = 60`, `masterPriority = 9`, `priorityMod += 1000`):
  - **1.5 s** exclusive handoff window + **6.0 s** affinity window for same-category successors.
  - Soft-only affinity for remaining siblings inside a Ctrl group.
  - Immediate lease release in `ChoreDriver.SetChore` Postfix if the duplicant picks something else (or enters `Idle` while off-duty).
  - Strictly checks `Schedulable.IsAllowed(Db.Get().ScheduleBlockTypes.Work)` (Red Alert allowed per vanilla): off-duty duplicants are never granted new continuity leases or woken for follow-up steps.
  - Never overrides survival needs (`personalNeeds`, `high`, `topPriority`, `compulsory`), schedule blocks, skills, or permissions.
- `Prioritizable.OnCleanUp` also triggers wake-up for async tile destruction edge cases.

### Smart Personal Priorities & Dynamic Takeover

Adds per-asteroid **`智能设置`** (one-shot baseline assignment) and **`动态接管`** (3-second live scheduling persisted per world on `SaveGame`) directly inside the Priorities screen (`L`), mounted on each asteroid divider in Spaced Out! (or the title bar in Base Game) (`SmartPrioritySolver.cs`, `SmartPriorityManager.cs`, `SmartPriorityUI.cs`):

- **Task taxonomy & active-facility quotas**:
  - **Category 3 (polarized `^^` / `×`)**: `Research`, `Art`, and `Rocketry` (skill-gated, allowing under-fill rather than assigning unqualified duplicants).
  - **Category 2 (daily operations)**: `≥8` dupes → `≥2` cooks (counting only recipe-active stations), effective planted plots → `≥2` farmers, ranches → `≥2` ranchers, `ceil(powerPlants / 2)` engineers, and high-Athletics `LifeSupport` runners.
  - **Category 1 (specialist-first player commands)**: `Combat`, `Toggle`, `Basekeeping` (including `ClearableManager.markedClearables` **Sweep** commands), `Build` (including `Deconstruct`/`Demolish`), `Dig`, and `Hauling` — protected with **Flagship Protection** (standout specialists keep their `^^` slot) and **Dynamic Burst Dispatch** (promotes a responder for unclaimed Mop / Sweep / Repair / Toggle orders before infinite Hauling drains slots).
  - **Fallback & excluded**: `Storage` acts as an idle fallback (`-` when haulers or no active work exist, `v` otherwise); `MedicalAid` is left at default (`-`).
- **Live attribute awareness & non-interruption shield**: `智能设置` strips timed buffs to plan off permanent stats, while `动态接管` uses live buffed attributes/boosters, skips DAG-blocked downstream chores during demand/shortage scans, and never drops a Duplicant's currently executing chore group to `×`.
- **Grayed-out locked UI** (`SmartPriorityUI.cs`): when Dynamic Takeover is enabled on an asteroid, its personal priority cells desaturate and dim (`alpha = 0.50` + neutral gray veil `OniUtils_LockedVeil`), row-level `▲/▼` buttons dim (`alpha = 0.42`), and column-level `...` buttons dim (`alpha = 0.45`) when every minion row is locked. Portrait and Name columns stay crisp and clickable for selection/focusing, and hover tooltips explain `[动态接管已锁定]`.
- **Native non-alert staffing shortage notifications** (`SmartPriorityShortageNotifier`): uses `NotificationType.Neutral` (blue-gray bar, **no `!` icon, no alert sound**) for sustained hard capability/quota gaps (`30 s` dwell) and severe workload backlogs (`90 s` dwell). Auto-clears after `15 s` once resolved; dismissing (`×`) snoozes that `(world, role)` for `600 s` (1 cycle). Tooltips state the exact gap and suggest the matching Printing Pod profession bias; clicking focuses the asteroid and opens the Priorities screen.

![Smart Priority Dynamic Takeover Locked UI](docs/images/smart_priority_dynamic_lock.png)

### Smart Chore Routing (Utility & Craft-Chain Continuity)

Toggleable live (default **ON**) from **Main Menu → Mods → `Oni-Utils` → 选项** (`ModConfig.EnableSmartChoreRouting`), `SmartChoreRouter.cs` improves `ChoreConsumer.ChooseChore` for live Duplicants (leaving `compulsory`, `personalNeeds`, `high`, and `idle` in exact vanilla order) and adds local craft-chain continuity:

- **Layer 1 — Continuous utility scoring**: ranks `basic` and `topPriority` (`!!`) candidates in common "seconds" units using `PathGrid` travel scaling (`10` cost units per floor tile):
  - `personalPriority` (`22 s`/step) + `masterPriority` (`10 s`/step) + `^^` specialist protection (`+20 s`)
  - Minus travel time (`1.0 × tMove`) and work time (`0.45 × tWork`)
  - Quick-job bonus (`+18 s` when `tMove <= 4 s` and `tWork <= 4 s` in `basic` class)
  - Anti-starvation aging (starts after `30 s`, ramps up to `+35 s`)
- **Layer 3 — Craft-chain stickiness, soft reservations, safe recall & local material pickup**:
  - Bidirectional hooks on `Diggable`, `Deconstructable`, `Constructable`, and `FetchAreaChore.StatesInstance.DeliverComplete` maintain `8 s` chain memory (`5`-tile radius, up to `+24 s` locality bonus) and `6 s` soft target reservations (`+80 s` handoff bonus for the owner; other duplicants `> 4` tiles away yield even during `!!` interruptions).
  - **Safe worker recall** (`TryRecallRecentWorker`, up to `15` tiles within `7 s` / `3` tiles of recent work): stops idle-walking or empty-handed `FetchAreaChore` (`fetching.movetopickupable` with empty storage, not already delivering nearby) workers to immediately handle follow-up Dig / Deconstruct / Build orders, while protecting active DAG continuity leases and nodes with outgoing edges (`dagProtected`).
  - **DAG & idle-band safety**: `idle` sits strictly below soft-reservation yield (`-2 < -1 < basic = 0`), active `IdleChore` workers are eligible for full utility scoring, `TargetReservation` skips DAG-blocked work and active foreign DAG leases, and DAG soft-yield applies a `-45 s` effective deterrent so passersby do not steal leased steps.
  - **Off-duty schedule respect**: checks `Schedulable.IsAllowed(Db.Get().ScheduleBlockTypes.Work)` (Red Alert allowed per vanilla) so off-duty duplicants skip reranking/bonuses, are never recalled or selected for new chain reservations, and any existing `TargetReservation` owned by a newly off-duty duplicant expires immediately.
  - **Local material pickup** (`FetchChore.FindFetchTarget` Prefix, `6`-tile radius): overrides the vanilla pickup when nearby debris achieves a lower round-trip cost (`costToPickup + Manhattan(pickup, dest) × 10`).
- **Live tuning**: all 20 scoring weights can be inspected and adjusted at runtime via the debug bridge (`GET/POST /routing/params`, `tools/inspect_routing.py`).

---

## 4. Logistics, Automation & Hauling QoL

### Flydo (FetchDrone) Errand Restrictions

Two independent safeguards keep Flydo focused on low-priority errands:

1. **No construction supply** (`FetchDroneBuildSupplyPatch.cs`): disables the `Build` chore group on Flydo spawn and adds a `NotBuildFetchForFetchDrone` precondition to every `BuildFetch` / `Constructable`-targeted `FetchChore`.
2. **Forbidden from priority `>= 7` tasks** (`FetchDroneMaxPriorityPatch.cs`):
   - Blocks `basic` priorities `7`, `8`, `9`, legacy `high`, and `topPriority` (`!!`).
   - Checks both `context.masterPriority` and `Pickupable.prioritizable` (handles `ClearableManager`'s precondition ordering quirk).
   - Prevents high-priority fetches from shadowing eligible `< 7` fetches inside `GlobalChoreProvider.UpdateFetches` / `Fetch.IsBetterThan`.
   - **Immediately interrupts** a Flydo mid-task if the player raises its target's priority to `7+` via `Prioritizable.SetMasterPriority`.
   - Preserves Flydo's own idle, `personalNeeds`, and `compulsory` chores.

### Auto-Sweeper & Auto-Pickup/Drop Floor-Debris Pickup Restriction

Adds a native **`ICheckboxControl` SideScreen toggle** (`拾取限制` / "Forbid duplicants from picking up debris in range") to buildings that automatically pick up or drop floor debris:

| Building | Prefab | Restricted Range |
| --- | --- | --- |
| Auto-Sweeper | `SolidTransferArm` | Reachable pickup range (`pickupRange = 4`, line-of-sight) |
| Automatic Dispenser | `ObjectDispenser` | `3×3` around its rotated drop cell (`dropOffset`) |
| Conveyor Chute | `SolidVent` (`SolidConduitDropper`) | `3×3` around the chute cell |
| Sweepy's Dock | `SweepBotStation` | Same-floor walkable patrol line (up to `32` tiles per side, auto-refreshes every `2 s`) |

- When enabled, duplicants are blocked from picking up **floor debris** (`storage == null`, non-`Creature`) inside that building's range across:
  - `Pickupable.CouldBePickedUpByMinion`
  - `StandardChoreBase` constructor precondition
  - `FetchAreaChore.StatesInstance.Begin`
- **Containers stay unaffected**: items inside Storage Bins, Refrigerators, Conveyor Loaders, etc. remain freely accessible to duplicants.
- **Auto-Sweepers, Sweepy and Flydo are exempt** so automated logistics keep flowing.
- Supports **`CopyBuildingSettings`** (preserving `ObjectDispenser`'s existing `StorageLocker` copy group) and full **save/load serialization** (class/field names preserved for existing saves).

![Auto-Sweeper Floor-Debris Pickup Restriction](docs/images/autosweeper_pickup_toggle.png)

### Auto-Sweeper Liquid & Gas Bottle Hauling

Enables **Auto-Sweepers (`SolidTransferArm`)** to automate liquid and gas bottle deliveries within their reachable range (`TransferArmBottleHaulingPatch.cs`):

- **Supported sources**: loose liquid bottles and gas canisters on the floor, plus **Liquid Bottler (`LiquidBottler`)**, **Gas Bottler (`GasBottler`)**, and **Pitcher Pump (`LiquidPumpingStation`)** (`ignoreSourcePriority = true` so bottles flow into Cold Storage and Storage Bins regardless of priority, while Bottlers still unlock once filled to their configured capacity).
- **Supported destinations**: **Bottle Emptier (`BottleEmptier`)**, **Canister Emptier (`BottleEmptierGas`)**, **Bottle Drainer (`BottleEmptierConduitLiquid`)**, **Canister Drainer (`BottleEmptierConduitGas`)**, and bottled-fluid consumers (e.g., `MicrobeMusher`, `ResearchCenter`, `WaterCooler`, `Apothecary`, `EspressoMachine`, `SupermaterialRefinery`). Emptiers still honor their native `allowManualPumpingStationFetching` toggle so Pitcher Pumps won't loop into adjacent Emptiers unless explicitly enabled.
- **No conveyor rail support**: liquid/gas bottles are intentionally excluded from **Conveyor Loaders (`SolidConduitInbox`)** and conveyor rails.

### Bulk Move-To Similar Items & Parallel Hauling

Adds a native **`ISidescreenButtonControl` button** (`批量搬运`) on `MovePickupablePlacer`:

- Copies an existing Move-To order to **all matching items on the current world**.
- **Parallel hauling**: dispatches up to `Clamp(liveMinions + 4, 8, 32)` concurrent haulers so large stacks (e.g. 100+ water bottles) move quickly across the colony.

![Bulk Move-To and Flydo Priority Restriction](docs/images/bulk_move_and_flydo_guard.png)

---

## 5. Visual, UI & Building QoL Tweaks

### Default Player Command Priority = 7

- Raises the default `PriorityScreen` priority (on `InstantiateButtons` and `ResetPriority`) from `5` to **`7`** for player-issued Dig, Build, Deconstruct, Demolish, and Operate orders.
- **Enable / Disable smart bump**: clicking Enable/Disable on a building (`BuildingEnabledButton.OnMenuToggle`, guarded against `OnSpawn`) raises its priority to `7` **only if it was below `7`**; existing priorities `8`, `9`, or `!!` are left untouched.

### Unlimited Mop Tool

- Sets `MopTool.maxMopAmt = float.PositiveInfinity` in `MopTool.OnPrefabInit`, completely removing the "Too much liquid" mopping limit.

### Food Info Card Preservation Coloring

Tints food hover info card backgrounds based on refrigeration level + atmosphere quality (automatically detects and hooks **Better Info Cards** at runtime with zero compile-time dependency, while remaining compatible with vanilla cards; skips `Dehydrated` and `Preserved` items):

| Score | Condition Examples | Card Color |
| :---: | --- | --- |
| `4` | Deep Freeze + Sterilizing atmosphere | Deep Blue |
| `3` | Deep Freeze + Normal, or Refrigerated + Sterilizing | Blue |
| `2` | Refrigerated + Normal, Deep Freeze + Polluted, or Unrefrigerated + Sterilizing | Green |
| `1` | Unrefrigerated + Normal, or Refrigerated + Polluted | Yellow |
| `0` | Unrefrigerated + Polluted | Red |

![Food Info Card Preservation Coloring](docs/images/food_card_tinting.png)

### Insulated Tile Material Tinting

Hooks `BlockTileRenderer.GetCellColour` to distinguish high-tier insulated tiles at a glance:

- **Ceramic** insulated tiles: bright sky blue (`0.58, 0.85, 1.00`)
- **Insulation (`SuperInsulator`)** insulated tiles: dark green (`0.22, 0.52, 0.28`)

![Insulated Tile Material Tinting](docs/images/insulated_tile_tinting.png)

### Metal Refinery Graphite Recipe

Registers a new recipe in the Metal Refinery (`MetalRefineryConfig`):

- **Input:** `100 kg` Refined Carbon
- **Output:** `1 kg` Graphite + `99 kg` Coal
- **Duration:** `200 s`
- **Heat output:** scaled to match `100 kg` Iron refining equivalent (updated consistently in both `SpawnOrderProduct` `thermalFudge` and the `AdditionalEffectsForRecipe` UI tooltip).

![Metal Refinery Graphite Recipe](docs/images/metal_refinery_graphite.png)

### Standalone Cluster Rocket Engines

Exposes all **8 Spaced Out! cluster rocket engines** directly in the **`Rocketry` -> `engines`** build menu and allows building/cancelling/deconstructing them **without a LaunchPad** (`BuildLocationRule.Anywhere`):

- `CO2Engine`, `SugarEngine`, `SteamEngineCluster`, `KeroseneEngineClusterSmall`, `KeroseneEngineCluster`, `BiodieselEngineCluster`, `HydrogenEngineCluster`, `HEPEngine`
- Standalone engines support placement, material switching, cancellation, and deconstruction without a LaunchPad or `CraftInterface`.

![Standalone Cluster Rocket Engines](docs/images/rocket_engines_menu.png)

### Deconstructable & Conveyable Duplicant / Bionic Corpses

Adds `CorpseDeconstructable` (`CorpseDeconstructablePatch.cs`) and conveyor/pulverizer support (`CorpseConveyablePatch.cs`) so dead duplicants and bionics can be reclaimed or routed automatically:

- **Yields**:
  - Standard Duplicant corpse → **`30 kg` Meat** (`MeatConfig.ID`)
  - Bionic Duplicant corpse → **`30 kg` Steel** (`SimHashes.Steel`)
- **Movable corpses**: attaches native `Movable` with `tagRequiredForMove = GameTags.Corpse` so dead Duplicants and Bionics show the **Move To (`搬运至`)** command (and support `[C]` cancel), while living duplicants and stored/buried corpses remain unaffected.
- **Conveyor rail transport**: exposes dead Duplicant corpses under **`尸体` (`GameTags.Corpse`)** in the **Conveyor Loader (`运输装载器` / `SolidConduitInbox`)** with native Duplicant headshot filter icons (`BaseMinionConfig.GetSpriteForMinionModel`), allowing Auto-Sweepers to load corpses onto rails (**`1` corpse = `1` unit = `30 kg` per rail tile**). Living or dying Duplicants (`!Corpse || !Dead || Dying`) are strictly blocked across `SolidTransferArm.IsPickupableRelevantToMyInterests`, `Pickupable.CouldBePickedUpByTransferArm`, `FetchManager.IsFetchablePickup` / `IsFetchablePickup_Exclude`, and `FetchAreaChore.IsPickupableStillValidForChore`.
- **Unmanned Plant Pulverizer (`MilkPress`) recipe**: adds **`复制人尸体 → 肉 (30 千克)`** (`1` unit Duplicant corpse → `30 kg` Meat, `20 s`), running automatically with no Duplicant operator required (vanilla MilkPress recipes remain Duplicant-operated).
- **Safety guards**: strictly ignores living duplicants and corpses currently carried or stored (`GameTags.Stored`, e.g., inside a Grave); auto-cancels the deconstruct errand if the corpse gets picked up for burial or hauling.
- **Tool & overlay integration**: works with `DeconstructTool` (`[X]`) and `CancelTool` (`[C]`) when the `Buildings` / `ALL` filter is active (so wiring/plumbing overlays won't accidentally target corpses), honors priority settings, persists marked state across saves, and supports `InstantBuildMode`.
- **Feedback**: displays `PendingDeconstruction`, plays the small deconstruction sound safely, applies standard falling debris velocity, and spawns a `PopFX` label for the recovered Meat/Steel.

### Attackable Duplicants & Bionics (Flee All + No Mourning)

Completes the resource-recycling loop with `CorpseDeconstructablePatch.cs` (`MinionAttackAndFleePatch.cs`):

- **Player-targetable Duplicants & Bionics**: living Duplicants/Bionics can be marked via the **Attack (`[T]`)** drag tool or the side-menu `Attack / Cancel Attack` button, and cancelled with `[C]` or the button.
- **Immediate mob response & direct kill**: marking refreshes every living Duplicant's `ThreatMonitor` on the same world so all eligible duplicants converge with `AttackChore`; when a targeted victim hits `0 HP`, `canBeIncapacitated` is bypassed so they go straight to `Deaths.Slain` instead of collapsing for rescue.
- **Smart multi-threat flee**: the targeted victim is forced out of `WillFight()` and runs a custom `FleeAllMinionsChore` that scores reachable tiles against **every other living Duplicant** on the same world (maximizing minimum distance + average distance, replanning when pursuers close within `3.5` tiles, and avoiding notification spam).
- **No Mourning buff**: `MinionHostileMarker` persists `SuppressMourning` through the dying animation and save/load, ensuring player-targeted victims never trigger the reworked sight-based Mourning check either.

<table>
  <tr>
    <td width="50%" align="center">
      <img src="docs/images/1.png" alt="Attacked Duplicant fleeing from colony members" width="100%" />
      <br /><sub>Attacked Duplicant fleeing all other colony members</sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/images/2.png" alt="Deconstructing a slain Duplicant corpse for meat" width="100%" />
      <br /><sub>Deconstructing a slain Duplicant corpse for 30 kg Meat</sub>
    </td>
  </tr>
</table>

### GeoTuner Overpressure Limit Scaling

Scales each geotuned geyser's **overpressure limit** (`maxPressure`) by the exact same percentage as its **output boost** (`massPerCycleModifier`) (`GeoTunerOverpressurePatch.cs`):

- **Native pipeline**: syncs `maxPressureModifier = massPerCycleModifier` across both `GeoTunerConfig.CategorySettings` and `GeoTunerConfig.geotunerGeyserSettings` (e.g. `+20%` per Water/Gas/Volcano/Metal/CO2 GeoTuner → 5 GeoTuners double both output and overpressure limit; `+10%` for default).
- **Existing-save safe**: `Geyser.UpdateModifier` backfills legacy active GeoTuner entries whose saved `maxPressureModifier` is `0` without mutating `modifications`, keeping `RemoveModification` and uninstall behavior clean.
- **UI readout**: appends `超压上限：<base> → <current> (+%)` to the `GeyserGeotuned` status tooltip.

### Printing Pod Bias, Profession Targeting & Logic I/O

Adds a **Printing Bias (`打印倾向`)** selector to the Printing Pod side screen (`TelepadSideScreen`) and a live status badge on the printing screen (`ImmigrantScreen`), persisted per colony on `SaveGame` (`PrintingPodBiasPatch.cs`):

- **Six modes**:
  - **`无倾向` (None)**: 100% vanilla behavior.
  - **`复制人` (Duplicant)**: all 4 slots offer Duplicants and expand a collapsible 3-column **职业倾向** selector (`不限`, `供应者`, `建造者`, `挖掘者`, `研究者`, `操作员`, `厨师`, `农夫`, `牧民`, `整理员`, `太空服`, `艺术家`, `医生`, `宇航员`, automatically filtered to active DLCs — e.g. hides `宇航员` without Spaced Out!).
    - Persisted on `SaveGame` (`savedDuplicantArchetype`) and validated against both `SkillGroups` and `DUPLICANTSTATS.ARCHETYPE_BIONIC_TRAIT_COMPATIBILITY` so it works cleanly for Standard and Bionic Duplicants alike.
    - Hooks `CharacterContainer.GenerateCharacter(bool, string)` (`is_starter == false` only — never affects New Game starting dupes) and automated Telepad deliveries to pass `guaranteedAptitudeID` into `MinionStartingStats`, guaranteeing the chosen aptitude/booster on all 4 slots.
    - The `ImmigrantScreen` header badge updates to display the active profession bias alongside the main mode.
  - **`动物` (Critter)**: all 4 slots offer discovered critters/eggs.
  - **`金属与人造材料` (Metals & Manufactured)**: ores/lead (common) vs. Steel, Plastic, Glass, Ceramic, refined metals, Thermium, Super Insulator, Niobium, Isoresin (rare).
  - **`非金属矿物` (Non-metallic Minerals)**: raw rocks/sand/coal/salt/fossil (common) vs. Obsidian, Diamond, Refined Carbon, Ceramic, Lime, Graphite, Fullerene (rare).
  - **`有机物` (Organics)**: dirt/algae/slime/fertilizer/wood/peat/common seeds (common) vs. ethanol/oil/petroleum/super coolant/reed fiber/rare seeds/foods (rare).
- **Cycle-scaled rarity (cap at cycle `1000`)**: rare-tier probability per slot scales linearly from **`10%`** (cycle `0`) to **`75%`** (cycle `1000+`).
- **Strict discovery rule**: never offers any resource, item, or critter the colony has **never obtained/discovered** (`DiscoveredResources.Instance.IsDiscovered`, without vanilla's cycle-500 bypass).
- **No duplicate slots**: enforces unique `id` across all 4 slots (both in our picker and by patching `CarePackageContainer.IsCharacterRedundant` to compare `Info.id` rather than object reference). Falls back to other unique discovered care packages only if the chosen category has fewer than 4 discovered items.
- **Printing Pod Logic I/O** (`TelepadLogicPatch.cs`): adds an automation **output** port that emits **Green** when new printables are available, and an automation **input** port whose rising edge automatically prints one random deliverable respecting the active bias and profession targeting settings.

<p align="center">
  <img src="docs/images/printing_pod_profession_bias.png" alt="Printing Pod Bias and Duplicant Profession Selector" width="460" />
</p>

### Corpse Germ Breeding & Germ Filter (`滤菌器`)

Turns organic Duplicant corpses into a high-concentration biological germ fermentation source paired with a dedicated **Germ Filter (`滤菌器`)** building (`~1 corpse = ~24.9 kg SlimeMold/cycle`, feeding ~6 Dusk Caps / 2 Duplicants) while locking out vanilla free-germ exploits:

- **Corpse germ breeding** (`CorpseGermBreederPatch.cs`):
  - Attached to `BaseMinionConfig.BaseMinion`; **organic Duplicants only** (`model == Standard`; Bionic corpses and living/stored/buried corpses are ignored).
  - **Decay grace & thermal limits**: `300 s` (`0.5` cycle) grace period after death; pauses below `0°C` (cold preservation), above `100°C` (heat sterilization), or inside vacuum/solids/chlorine.
  - **Inoculation & dominant-strain competition**: sterile corpses auto-inoculate from ambient cell germs or germy debris on the same tile (`>= 10,000` initial seed when available); conflicting strains cross-expose and follow vanilla dominant-germ resolution. Works with any biological germ (Food Poisoning, SlimeLung, Zombie Spores, Floral Scents) and excludes Radiation (`RadiationSickness`).
  - **Saturation overflow & fossilization**: corpse storage caps at **`6,000,000`** germs with doubling time **`20 s`** when submerged in Polluted Water (`>= 1 kg`), **`60 s`** in other liquids, and **`180 s`** in gas/thin film. Overflow pours into the corpse's tile (capped at **`500,000,000`** per cell to prevent `int32` overflow). After releasing **`4,500,000,000` (`45亿`)** cumulative germs (`900 kg` SlimeMold equivalent, ~35 cycles for 2 Duplicants), the corpse turns into **`30 kg` Fossil** (`SimHashes.Fossil`).
- **Germ Filter building (`OniUtils_GermFilter`)** (`GermFilterBuilding.cs`):
  - **3×3 building** (`Refining` → `organic` after Algae Distiller, unlocked by `Distillation`), `120 W`, liquid input `(-1, 0)` / output `(+1, 0)`, automation port `(0, 1)`, `FlipH` rotation, custom animated KAnim + white-on-transparent `place` blueprint outline (`oniutils_germfilter_kanim`).
  - **Three-buffer synthesis (`1 kg` SlimeMold = `2/3 kg` Water + `1/3 kg` Dry Matter + `5,000,000` biological germs)**: reverse of vanilla Algae Distiller (`600 g → 400 g pwater + 200 g algae`), persisted with `double` + `long` buffers (`20 kg` Water / `10 kg` Dry Matter / `150,000,000` Germs). Runs independently of liquid conduit input (`RequireInputs` only requires power) via `ISim200ms` at up to **`1,500 g/s`**, dropping `1 kg` SlimeMold chunks whenever stored mass reaches `1 kg`.
  - **Mass-balance routing (`5%` dry matter / `95%` water split from Polluted Water)**:
    - While Dry Matter has room, a single unified tick tops up Water (up to `1.0 kg/s`), extracts `5%` dry matter (even with zero germs), and immediately emits any excess `95%` clean `Water` to the output pipe (preventing tiny-buffer stalling).
    - Once Dry Matter is full, Polluted Water passes straight through while still absorbing qualifying germs.
    - Clean `Water` tops up the Water buffer and emits excess cleanly when full; other liquids pass straight through without consuming power. Liquid-port status and independent crafting status are tracked separately so neither overwrites the other.
  - **Concentration gate (`>= 25,000 germs/kg`)**: only absorbs biological germs into the germ buffer at or above this threshold (blocking natural puddles at `5,000/kg`, toilets at `~8,547/kg`, and Polluted Water Geysers at `20,000/kg`). Unabsorbed/overflow germs stay on the outgoing liquid. Sets `RequireOutputs.ignoreFullPipe = true`.

<table>
  <tr>
    <td width="50%" align="center">
      <img src="docs/images/germ_filter_farm_loop.png" alt="Corpse fermentation pond feeding dual Germ Filters and Dusk Cap farm" width="100%" />
      <br /><sub>Corpse fermentation pond → dual Germ Filters → clean water tank & Dusk Cap farm</sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/images/germ_filter_three_buffers.png" alt="Germ Filter conduit overlay and live three-buffer status tooltip" width="100%" />
      <br /><sub>Liquid conduit view & live three-buffer status (Water / Dry Matter / Germs)</sub>
    </td>
  </tr>
</table>

### Shift + Drag Rectangular Fill Building

Hold **`Shift` + Left-Drag** while placing any standard (non-`OnePerWorld`) building in `BuildTool` to fill a rectangular area instead of placing one building at a time (`BuildToolRectFillPatch.cs`):

- **Leaves utility tools untouched**: `BaseUtilityBuildTool` (wires, pipes, conveyor rails) still uses Shift for vanilla straight-line dragging.
- **Native drag UI**: clones ONI's native `DragTool.areaVisualizer` box and `NameDisplayScreen` area label (`W x H (N)`), tinted translucent blueprint blue when valid and soft red when scanned anchors have no valid placements (capped at `400` preview checks per rect/orientation for smooth dragging).
- **Multi-tile & rotation support**: packs footprints edge-to-edge based on rotated `PlacementOffsets` bounds, updates the drag box immediately when pressing rotate mid-drag (`BuildTool.TryRotate`), aligns the `visualizer` per cell for `LogicPorts` / `LogicGateBase` buildings, updates pending construction resource counts, and batches placement sounds / `NOMATERIAL` PopFX.
- **Hover hint & clean cancel**: appends `按住 Shift 拖拽：矩形填充建造` to `BuildToolHoverTextCard`; right-click, `Esc`, `DragTool.CancelDragging`, or tool deactivation cleanly tears down the preview.

### Fast-Worker `PendingCompletion` Freeze Fix

Resolves the 10-second `PendingCompletion` pause when high-skill duplicants finish a fast `Workable` (e.g. lit tiles) before the multitool intro animation ends (`WorkerPendingCompletionFixPatch.cs`). Fast tasks transition directly into post-work completion and release the worker after at most `0.25 s` if stuck.

### Auto-Dig Entombed Buildings

Automatically places tile dig errands (`Diggable.DiggableType.Tile`) on solid material entombing completed buildings (`AutoDigEntombedPatch.cs`):

- **Matches vanilla `Structure` semantics**: hooks `Structure.OnSpawn` and `Structure.OnSolidChanged` (not `EntombVulnerable`, which covers plants/creatures) and defers placement to `Game.LateUpdate` to avoid load-order duplicate `DigPlacer` races.
- **Priority matching & sync**: new dig orders inherit the entombed building's priority (highest priority when multiple entombed buildings overlap a cell). Changing an entombed building's priority (`Prioritizable.SetMasterPriority`) syncs existing dig errands on its entombed cells.
- **Safe boundaries & manual cancel memory**: skips foundations/doors (`Grid.Foundation`), undiggable elements (e.g. Neutronium), cells with `Constructable` blueprints, unrevealed fog-of-war cells, and cells that already have a `Diggable`. Manually canceling an auto-dig order (`CancellableDig.OnCancel`) suppresses re-placing it until the solid tile is cleared.

### Enhanced Disease Overlay (`F9`) & Native Source Filters

Replaces vanilla `SimDebugView` disease coloring (which ignores non-grid objects and hides `<= 100` germs) with a lock-free double-buffered per-cell aggregator (`DiseaseOverlayEnhanced.cs`):

- **All-source coverage** (refreshed every `0.25 s` only while `F9` is open): grid gas/liquid/natural solids, completed buildings/tiles/backwalls, loose/stored/carried `Pickupables`, plants/crops, duplicants/critters, and liquid/gas/solid conduits.
- **Crisp, clearly visible scaling**: switches the disease texture to `FilterMode.Point` and maps `log10(count)` from `alpha = 0.30` (visible even at `1` germ) up to `0.96` (`>= 1,000,000` germs), respecting fog-of-war and resolving mixed-germ cells by dominant type.
- **Source filters**: native multi-select checkboxes in the top-right legend (`气体`, `液体`, `自然方块`, `建筑与砖块`, `物品碎片`, `植物与生物` ON by default; `液体管道`, `气体管道`, `运输轨道` OFF by default). Unchecked categories are excluded cleanly from the overlay.

<p align="center">
  <img src="docs/images/disease_overlay_filters.png" alt="Enhanced Disease Overlay with all-source tinting and native legend checkboxes" width="100%" />
  <br /><sub>Enhanced Disease Overlay (F9): crisp per-cell germ tinting across sources &amp; native multi-select legend filters (pipes/rails OFF by default)</sub>
</p>

### Enhanced Germ Sensor (Circular LOS Range & Threshold Pickup Block)

Upgrades `LogicDiseaseSensor` (`DiseaseSensorEnhancedPatch.cs`) with three cohesive behaviors:

- **Radius-6 circular range**: displays a `13×13` Euclidean radius-6 Auto-Sweeper-style LOS boundary; solid tiles themselves are sensed without seeing through walls.
- **Sensing scope**: scans grid media, loose debris, building surfaces and internal storage, foundation tiles, plants, and duplicants/critters within visible cells (including vacuum), tinting the sensor icon with the dominant germ detected. Liquid/gas pipes and shipping rails are excluded so conduit/rail germ sensors keep their dedicated role.
- **Threshold pickup blocking**: floor debris and bottles (`storage == null`, non-`Creature`) inside range whose `DiseaseCount` strictly exceeds the threshold are forbidden to Duplicants (Auto-Sweepers, Sweepies, and stored items remain unaffected). Overlapping sensors enforce the strictest (minimum) threshold; lowering the slider interrupts Duplicants already heading for now-blocked items.

<p align="center">
  <img src="docs/images/germ_sensor_los_range.png" alt="Enhanced Germ Sensor radius-6 circular Auto-Sweeper-style LOS range" width="100%" />
  <br /><sub>Enhanced Germ Sensor: radius-6 circular line-of-sight sensing boundary (no wall penetration) &amp; threshold configuration</sub>
</p>

### Enhanced Radiation Lamp (4-Way Mount & Exponential Cone Spill)

Upgrades `RadiationLight` (`RadiationLightEnhancedPatch.cs`):

- **4-way mounting (`PermittedRotations.R360`)**: attaches to left, right, ceiling, or floor tiles (existing `FlipH` lamps remain compatible). Foundation checks follow the rotated anchor tile, so removing the supporting ceiling/floor tile triggers missing-foundation status.
- **4-layer concentric emission**: distributes radiation across four nested cones (`rx = ry = 16`) for smooth exponential spill beyond the original `±45°` cone:
  - `90°` (`±45°`): `96 rads`
  - `120°` (`±60°`): `48 rads`
  - `150°` (`±75°`): `24 rads`
  - `180°` (`±90°`): `12 rads`
  - Combined output is `180 rads` inside `±45°` (versus vanilla `240`), stepping down outside (`84 → 36 → 12`).
- **Range preview**: build and selection overlays render a radiation-green radius-16 semicircle aligned to the lamp's direction (theoretical unoccluded coverage).

<p align="center">
  <img src="docs/images/radiation_lamp_4way_range.png" alt="Ceiling-mounted Radiation Lamp with unoccluded radius-16 semicircle coverage preview" width="100%" />
  <br /><sub>Ceiling-mounted Radiation Lamp showing the unoccluded radius-16 theoretical coverage preview in radiation-green</sub>
</p>

### Enhanced Slimelung (10-Cycle Progressive Respiratory Failure)

Makes `SlimeSickness` a genuinely dangerous infection for organic Duplicants (`MinionConfig.ID`) while keeping vanilla contagion mechanics intact (`SlimeSicknessEnhancedPatch.cs`):

- **Extended self-cure**: `10` cycles (`6000 s`, up from `3.7` cycles). Vanilla symptoms (`Athletics -3`, `BreathDelta -1.25×`, Polluted Oxygen coughs with `1000` Slimelung germs, and Sick Bay treatment) still apply.
- **Progressive lung capacity loss (`BreathMax`)**: `-16 / cycle`. Without the Swimming skill (`+100` lung capacity), `BreathMax` reaches `0` at **`6.25` cycles** (fatal suffocation even in oxygen or Atmo Suits); with Swimming, Duplicants retain `40` capacity at cycle `10` and can recover. Learning Swimming mid-sickness restores positive capacity immediately.
- **Rising minimum O₂ pressure**: `+200 g / cycle` above the `50 g` base threshold (`1.30 kg` at `6.25` cycles, `2.05 kg` at `10` cycles).
- **Notes**: breath/low-oxygen/suffocation thresholds scale proportionally while `0 < BreathMax < 100`. Resuscitation (`CPR`) is unavailable while `BreathMax <= 0` unless the Swimming skill is learned during the `120 s` window. Live tooltips display both the current `BreathMax` penalty and minimum breathable O₂ pressure.

### Enhanced Food Poisoning (Interrupting Vomiting, +20% Calories & Grisly Meals)

Keeps `FoodSickness` non-lethal (`Severity.Minor`, `1020 s` / `1.7` cycles, vanilla `BladderDelta`, `ToiletEfficiency`, `StaminaDelta`, anims/emotes, and Curative Tablet cure unchanged) while making outbreaks acutely disruptive for organic Duplicants (`FoodSicknessEnhancedPatch.cs`):

- **Interrupting vomiting (avg `3` times per sickness)**: triggers random `VomitChore` episodes (`0.9 kg` Polluted Water carrying **`300,000`** Food Poisoning germs plus `-30,000 cal/s` drain during vomiting). Interrupts work (including `!!`), sleep, eating, and downtime. Episodes occurring inside Transit Tubes, while falling, at checkpoints/suit markers, during peeing, life-safety/incapacity chores, or clinic rest are deferred and fire immediately on exit.
- **`+100%` toilet germ output**: doubles both waste germs and hand germs when an infected Duplicant uses an Outhouse, Lavatory, or Wall Toilet.
- **`+20%` calorie burn**: adds `-200 kcal/cycle` to calorie consumption.
- **Blocked food morale**: all meal quality buffs (`EdibleMinus2`–`Edible3`) are downgraded to `Grisly Meal` (`-1` Morale) while infected, including any buff already active at infection.

### Reworked Zombie Spores (Progressive Debuff & Hostile Zombification)

Transforms `ZombieSickness` into a two-stage existential colony threat while keeping the vanilla medical cure window open before full zombification (`ZombieSicknessEnhancedPatch.cs`):

- **Cycles `1–3` (Incubation / Deterioration, `0–1800 s`)**:
  - Keeps vanilla `Severity.Major`, `spore_fx_kanim` FX, `anim_idle_spores_kanim` / `anim_loco_spore_kanim`, `SickSpores` expression, and the vanilla `AdvancedDoctorStation` + `SerumVial` cure.
  - Replaces vanilla flat `-10` attribute penalties with progressive percentage modifiers (`is_multiplier: true`) ramping linearly from **`0%` to `-100%`** across all 11 Duplicant attributes, tracked independently via a serialized `ZombieSicknessTracker` so medical beds cannot shorten the transformation timer.
- **Cycle `4+` (Full Zombification, `>= 1800 s`)**:
  - Safely defers while inside Transit Tubes or `Stored` states, then transforms the Duplicant in-place into a custom hostile creature prefab (`OniUtils_ZombieDuplicant`, labeled `尸变 · <Name>`).
  - Drops carried items, unassigns beds/equipment, plays death audio, posts a notification, and removes the original Duplicant from colony rosters and priority solvers (no Mourning broadcast since no corpse remains).
  - **Attributes & appearance**: snapshots `50%` of pre-infection living stats (after temporarily removing the `-100%` sickness debuff), driving movement speed via `Athletics` and melee damage via `Strength`/`Digging`. Retains original `Personality`, hair/face overrides, spore locomotion overrides, necrotic green tint, and `FXHelpers`-created `spore_fx_kanim` loop.
  - **AI, sight & contagion**:
    - Uses custom `ZombiePathFinderAbilities` (respects locked door permissions; blocks Transit Tubes, Hover, and Swim nav types) with `UpdateTarget` chase tracking, clean `Fallers`/`Gravities` clearing during navigation, and a `2.5 s` stuck-transition watchdog (ignoring legitimate door waits).
    - Scans for living **uninfected** (no `ZombieSickness`) Duplicants on the same asteroid within **`< 32` tiles** Euclidean distance and unobstructed line-of-sight (`Grid.VisibilityTest`, sees through glass/mesh/airflow tiles, blocked by opaque solid tiles).
    - Attacks visible reachable targets using bare-hand punch overrides (`anim_out_of_reach_destructive_low/high_kanim`, fallback `anim_break_kanim`) + `AttackSplashId` hit sparks and spore splash (`50,000` germs on cell / `10,000` on target surface).
    - **Chain zombification**: any Duplicant killed or incapacitated by a zombie immediately transforms into a new hostile zombie on the spot.
    - When no target is visible, wanders aimlessly while continuously spraying Zombie Spores (`10,000/s` wandering, `20,000/s` chasing, capped at `200M`/cell; bursts `300,000` spores + drops `4 kg` contaminated `RotPile` on defeat).
- **Compact sickness tooltips**: collapses excess blank lines (`\n{3,}` → `\n\n`) in `SicknessInstance.ResolveString` and normalizes symptom formatting across Slimelung, Food Poisoning, and Zombie Spores.

<p align="center">
  <img src="docs/images/zombie_spore_zombification.png" alt="Zombie Spores zombification transforming a Duplicant into a hostile creature" width="49%" />
  &nbsp;
  <img src="docs/images/zombie_spore_germ_spray.png" alt="Zombified Duplicant spraying Zombie Spores along its path" width="49%" />
  <br /><sub>Left: cycle-4 zombification into a hostile infected Duplicant &nbsp;|&nbsp; Right: continuous Zombie Spore emission seen in the Disease Overlay</sub>
</p>

### Starvation Attribute Penalty (`饥饿虚弱`)

Applies a dynamic skill penalty to standard Duplicants running critically low on calories (`StarvationPenaltyPatch.cs`; skips Bionics since `MAX_CALORIES == 0`):

- **Threshold & scaling**: below **`1,000 kcal`**, positive skill attributes are multiplied by `Clamp(calories / 1000, 0.25, 1.0)` (up to **`-75%`**) across all 12 skills (`Athletics`, `Strength`, `Digging`, `Construction`, `Art`, `Caring`, `Learning`, `Machinery`, `Cooking`, `Botanist`, `Ranching`, `SpaceNavigation`).
- **Impact & notes**: applies only to standard Duplicants (Bionics are unaffected). Negative attributes are left unchanged, and combined multiplier penalties (e.g. alongside late-stage Zombie Spores) are clamped so stats do not flip sign. Displays the `饥饿虚弱` status effect with remaining kcal and penalty percentage until back at `>= 1,000 kcal`.

### Double Bedroom (`双人卧室`)

Adds a Sleep-category room rewarding shared housing with compatible schedules (`DoubleBedroomPatch.cs`):

- **Room requirements**: exactly `2` Comfy Beds (`两张舒适的床`) plus all 7 `PrivateBedroom` constraints (no cots, `24–64` tiles, ceiling height `>= 4`, `>= 2` decor buildings, no industrial machinery, full backwall).
- **Morale bonuses**:
  - **Base**: **`+2` Morale** (`RoomDoubleBedroom`, same non-stacking sleep-room tier as `PrivateBedroom`).
  - **Companion (`相伴入眠`)**: sleeping concurrently for at least **`1` schedule block (`25 s`)** with a compatible roommate (`MALE ↔ FEMALE` or `NB ↔ NB`) grants **`+2` extra Morale** for **`1.5` cycles (`900 s`)** on waking. While active, the buff is bound to that partner (non-stacking; only the same partner can refresh it).
- **Stamina recovery trade-off**:
  - Qualifying for `相伴入眠` → slower **`LuxuryBarracksStamina`**.
  - Solo / incompatible / partner-bound elsewhere → faster **`BedroomStamina`**.
- **Notes**: requires full background walls (drywall/pixel pack) on every room tile and at least `2` decor buildings.

![Double Bedroom Room Type Overlay](docs/images/double_bedroom.png)

### Flex Schedule (`弹性工作制`)

Per-asteroid hourly dynamic scheduling for standard Duplicants (`FlexScheduleManager.cs`, `FlexScheduleUI.cs`):

- **Scope & toggles**: controlled independently per asteroid via top-right buttons on `ScheduleScreen` (`弹性工作制：开/关` and `双人：优先保士气/优先保排班`). Existing vanilla schedules are preserved untouched and resume immediately when toggled off. Bionic Duplicants stay on vanilla schedules.
- **Hourly decision rules**:
  - **Sleep / break hysteresis**: once asleep, stays asleep until stamina **`>= 95%`** (interrupted only at `< 500 kcal` or bladder `>= 98%`); consecutive `Recreation` exits early once calories `>= 2,200 kcal`, bladder `< 40%`, and stress `< 60%`.
  - **Critical needs** (bypass role staggering): stamina `< 20%` → `Sleep`; calories `< 1,300 kcal` → `Recreation`; bladder **`>= 80%`** (or **`>= 60%`** when bladder gain exceeds `1.05×` vanilla rate, e.g. Food Poisoning / Small Bladder) → `Recreation`; stress **`>= 60%`** → `Recreation`.
  - **Daily showers**: guarantees `1` staggered `Hygene` block per Duplicant per cycle (concurrency capped by functional `Shower` count on the asteroid).
  - **Double Bedroom sync**: automatically detects room bed assignments and pairs compatible roommates. **`优先保士气`** pulls a roommate (`< 75%` stamina) to sleep when either needs a buff refresh; **`优先保排班`** only syncs at `< 40%` stamina without vacating the roommate's primary role.
  - **Role staggering**: weights personal priority alongside attributes and interests (matching the Priorities panel) and keeps at least `1` member on duty during preventive breaks for roles with `>= 2` Duplicants.
- **UI & notes**: while enabled on the active asteroid, manual schedule edits are locked and `ScheduleScreen` displays compact read-only cards with portrait, primary role, live stats (`体% 食千卡 压% 膀%`), assigned roommate, current decision reason, and 24-hour color-coded history (today bright with reason tooltips, yesterday dimmed). Downtime Morale bonuses (`+1..+5`) continue to accumulate normally.

![Flex Schedule Native UI](docs/images/flex_schedule.png)

### Reworked Mourning (Corpse LOS & Rest-Time Contagion)

Replaces colony-wide automatic `Mourning` with line-of-sight discovery and rest-time social spread (`MourningReworkPatch.cs`):

- **Corpse discovery**: every living, awake Duplicant/Bionic checks visible dead corpses on the same asteroid upon moving cells (and immediately when a nearby Duplicant dies or a corpse is carried past). Sight range is **`< 32` tiles** Euclidean distance with unobstructed `Grid.VisibilityTest` (transparent tiles such as glass/mesh/airflow allow sight; opaque solid tiles block it).
- **Rest-time contagion**: a Duplicant actively mourning a corpse (from seeing it or hearing about it) spreads Mourning for that corpse to other living, awake Duplicants in the **same enclosed room** during the mourner's **`Recreation` (`休息`)** schedule block (ignored during Red Alert). Active spread ends once the `Mourning` effect expires or completes at a grave.
- **Once per corpse**: each Duplicant records mourned corpse IDs persistently across saves, so the same corpse triggers `Mourning` at most once per Duplicant.
- **Reactions**:
  - Seeing a corpse plays **`Shock` → `Cringe`** (`anim_react_shock_kanim` → `anim_cringe_kanim`) with `目睹尸骸`.
  - Hearing the news plays **`Disappointed`** (`anim_disappointed_kanim`) with `听说死讯`.
  - Reactions halt movement for the duration of the animation and sync `PopFX` to the first animation frame (deferred while in Transit Tubes, sleeping, falling, peeing, vomiting, or other uninterruptible states).
- **Notes**: viewers inside Transit Tubes do not trigger Mourning until exit. Buried corpses in graves or containers are hidden, while corpses carried on a Duplicant's shoulder remain visible. Player-targeted attack victims (`MinionHostileMarker`) remain exempt. Multiple simultaneous discoveries merge into one `Mourning` buff (duration refreshed, all corpse IDs recorded) and a single reaction.

<p align="center">
  <img src="docs/images/mourning_blocked_by_tile.png" alt="Solid tile blocking line-of-sight prevents Mourning" width="32%" />
  &nbsp;
  <img src="docs/images/mourning_saw_corpse.png" alt="Direct corpse sighting triggering Shock to Cringe reaction and Mourning" width="32%" />
  &nbsp;
  <img src="docs/images/mourning_heard_news.png" alt="Rest-time room contagion triggering Disappointed reaction and Mourning" width="32%" />
  <br /><sub>Left: blocked by solid tile (no Mourning) &nbsp;|&nbsp; Center: direct sighting (<code>Shock → Cringe</code>) &nbsp;|&nbsp; Right: rest-time room contagion (<code>Disappointed</code>)</sub>
</p>

### Accurate Hit-Point Death Causes

Tracks actual HP damage sources so death reports match what killed the Duplicant (`DeathCauseFixPatch.cs`):

- **Mapped causes**:
  - Scalding → **`Overheating`**
  - Frostbite → **`Frozen`**
  - Radbolt impact → **`HitByHighEnergyParticle`**
  - Comet strike → **`Explosion`**
  - Combat (`Hit.DeliverHit`) → **`Slain` / `Combat`**
  - Other / unknown HP depletion → **`Generic`**
- **Notes**: the last recorded damage cause persists across incapacitation save/load and clears on recovery (`Health.OnRecover`). Applies to both direct kills (`canBeIncapacitated = false`) and bleed-out deaths from incapacitation.

### Special Duplicant Traits & Skill Scrubber Reroll

Adds 11 opt-in special traits (`SpecialTraitsPatch.cs`, `ResetSkillsStationSpecialTraitPatch.cs`) granted solely through the **Skill Scrubber (`技能涤除器`)**:

- **Acquisition & isolation**:
  - Special traits are never added to starting or Printing Pod trait pools, do not consume vanilla trait slots, and are limited to **1 per Duplicant** (persisted natively and shown under the Duplicant's **Traits** panel).
  - The Skill Scrubber gains a native checkbox side-screen toggle: **`改变特殊特性`**. When enabled (copyable via Copy Settings), active power and work time double (**`960 W` / `360 s`**); upon completion, skill points and hats are kept intact and the Duplicant receives a random special trait (always replacing an existing one with a different trait). Applies to standard Duplicants only.
- **Trait catalog**:
  - **`光合作用` (Photosynthesis)**: requires light to breathe (even in an atmosuit); inhales `CarbonDioxide` instead of oxygen and exhales an equal mass of `Oxygen`. Automatically pathfinds to reachable lit `CO2` cells when recovering breath.
  - **`切尔诺贝利之光` (Chernobyl Glow)**: `1.5×` calorie burn (does not stack with Bottomless Stomach), emits constant radiation matching a Wheezewort (`480 rads`, radius `6`), and converts liquid waste (flush toilets and floor accidents) into liquid `NuclearWaste`.
  - **`天生丽质` (Natural Beauty)**: adds **`+70`** decor to all cells inside the current enclosed room (or within a radius-`5` LOS circle outdoors). Sharing a Double Bedroom with this Duplicant grants the roommate an extra **`赏心悦目`** (**`+3` Morale**, `1.5` cycles).
  - **`素食主义者` (Vegetarian)**: refuses meat, fish, shellfish, lice, and tallow-fried dishes (eggs remain allowed); vegetarian meals grant **`+3` Morale** (`清淡满足`).
  - **`肉食主义者` (Carnivore)**: downgrades vegetarian meal quality by **`1` tier**; meat, fish, shellfish, lice (counts as meat), and tallow-fried dishes grant **`+3` Morale** (`大口吃肉`).
  - **`嗜辣如命者` (Spice Lover)**: eating dishes made with Pincha Peppernut (`Salsa`, `SpiceBread`, `SpicyTofu`) grants **`+2` Morale** and **`+2` to all core attributes** for `1` cycle (`火辣上头`).
  - **`浪费粮食者` (Food Waster)**: fetches `2×` the needed calories and drops half of the portion on the floor when sitting down to eat.
  - **`强迫症患者` (OCD)**: gains **`+20% / cycle`** Stress while unstored floor items lie within a radius-`4` LOS area; otherwise gains a steady **`+3` Morale** (`井井有条`).
  - **`带薪拉屎` (Paid Poop)**: toilet use takes **`3×`** as long, relieves **`-60% / cycle`** Stress while seated, and grants **`带薪摸鱼`** (**`+2` Morale**, `1` cycle) upon finishing.
  - **`异食癖` (Pica)**: when preparing to eat (`35%` chance, or automatically when starving without regular food), eats reachable `Dirt`, `Sand`, or `Carbon` for **`200 kcal / 10 kg`**.
  - **`视线焦虑` (Stage Fright)**: checks live camera frustum on the active asteroid. Inside the camera view: **`+45%` work speed**, **`+30% / cycle` Stress** (`老板在背后盯着`). Outside the camera view: **`-45%` work speed**, **`-30% / cycle` Stress**, **`+2` Morale** (`无人注视`). Eating and sleeping speed are unaffected.

### Burner, Sulfur, Chlor-Alkali, Calcium, Nitrogen & Cyanide Chemistry

Extends ONI with **69 real custom elements** (with complete solid/liquid/gas phase-change chains, **27 custom solid KAnim sprites**, and full Codex entry lookup from both tiles and debris/bottles), contact reactions, thermal decompositions, submerged gas-vent absorption, mass-consuming corrosive/toxic hazards, and reworked/extended industrial buildings (`BurnerReworkPatch.cs`, `SulfurChemistry*.cs`, `ChlorAlkali*.cs`, `CalciumCarbonate*.cs`, `NitrogenChemistry*.cs`, `SuspendedDirtyWaterPatch.cs`, `CyanideChemistry*.cs`, `ArgonElements.cs`, `GeneratorSulfurEmissionsPatch.cs`, `LeadAcidBatteryBuilding.cs`).

#### Reworked & Extended Buildings

- **Burner (`燃烧器`, formerly Wood Burner / `WoodGasGenerator`)**:
  - Rated at **`800 W`** with a dedicated **Oxygen** gas input port at offset `(1, 0)`.
  - Uses a native side-screen selector (`FewOptionSideScreen`, copyable via Copy Settings) to switch between two fuels (dropping the old fuel automatically on switch):
    - **`木料燃烧`**: `650 g/s` Wood + `320 g/s` O₂ → `470 g/s` CO₂ + `500 g/s` Steam (`≥ 160 °C`).
    - **`硫燃烧`**: `500 g/s` Sulfur + `499 g/s` O₂ → `999 g/s` Sulfur Dioxide (`≥ 280 °C`).
    > **TODO:** Wood mode paired with domestic Arbor Trees and an Electrolyzer is slightly water-positive (`+3.1 g/s` net water, consuming Dirt) compared to real cellulose combustion (`~770 g O₂ → ~361 g H₂O`); balance tuning deferred.
- **Aerosol Scrubber (`气溶器`, formerly Carbon Skimmer / `CO2Scrubber`)**:
  - Checks only the gas inside the **sample cell `(0, 0)`** and the liquid arriving via its input pipe. Mismatched pairs block operation with the **`气液不匹配`** status item.
  - Uses separate input and output storages so reactive liquids never leak straight into the output pipe.
  - Supported recipes (**25 total**; all except `CO2 + Water` also occur via direct gas-liquid contact; `DirtyWater` variants treat it as `95%` water + `5%` dry mass, dropping `Dirt`):
    - `CO2 + Water` → `DirtyWater` (`0.300 : 1.000 → 1.000 kg/s`, scrubber only)
    - `SO2 + Water` → `SulfurousAcid` (`1.000 : 0.281 → 1.281 kg/s`)
    - `O2 + SulfurousAcid` → `SulfuricAcid` (`0.195 : 1.000 → 1.195 kg/s`)
    - `Cl2 + Water` → `ChlorineWater` (`0.180 : 1.000 → 1.180 kg/s`, `18%` game-balanced solubility)
    - `Cl2 + SulfurousAcid` → `LiquidSulfurTrioxide + HCl(g)` (`0.864 : 1.000 → 0.975 + 0.888 kg/s`; liquid `SO3` solidifies/boils and bursts pipes outside `16.9–44.9 °C`)
    - `Cl2 + NaOH(aq)` → `Brine + Water + BleachStone(s)` (`0.224 : 1.000 → 0.615 + 0.374 + 0.112 kg/s`; `BleachStone` capped to `0.5 × Cl₂` consumed so chlorine is conserved)
    - `HCl(g) + Water` → `HydrochloricAcid` (`0.253 : 1.000 → 1.253 kg/s`, `20.2 wt%`)
    - `HCl(g) + NaOH(aq)` → `Brine` (`0.230 : 1.000 → 1.230 kg/s`, exact `30.00%` NaCl, exothermic)
    - `CO2 + NaOH(aq)` → `SodiumCarbonateSolution` (`29.385 wt%`)
    - `SO3(g) + Water` → `SulfuricAcid` (`1.000 : 0.225 → 1.225 kg/s`, exothermic)
    - `SO2(g) + NaOH(aq)` → `Water + SodiumSulfite(s)`
    - `SO3(g) + NaOH(aq)` → `Water + SodiumSulfate(s)`
    - `SO2(g) + Na2CO3(aq)` → `Water + SodiumSulfite(s) + CO2(g)`
    - `SO3(g) + Na2CO3(aq)` → `Water + SodiumSulfate(s) + CO2(g)`
    - `HCl(g) + Na2CO3(aq)` → `Brine + CO2(g)`
    - `NH3(g) + Water` → `AmmoniaWater` (`25.00 wt%`)
    - `NH3(g) + HCl(aq)` → `Water + AmmoniumChloride(s)`
    - `HCl(g) + AmmoniaWater` → `Water + AmmoniumChloride(s)`
    - `NH3(g) + SulfuricAcid` → `AmmoniumSulfate(s)` (pure solid byproduct, no liquid output)
    - `SO3(g) + AmmoniaWater` → `Water + AmmoniumSulfate(s)`
    - `HCN(g) + NaOH(aq)` → `Water + SodiumCyanide(s)` (`0.171 : 1.000 → 0.861 + 0.310 kg/s`)
    - `SO2(g) + DirtyWater` → `SulfurousAcid + Dirt`
    - `SO3(g) + DirtyWater` → `SulfuricAcid + Dirt`
    - `HCl(g) + DirtyWater` → `HydrochloricAcid + Dirt`
    - `NH3(g) + DirtyWater` → `AmmoniaWater(25%) + Dirt`
- **Electrolyzer (`电解器`)**:
  - Retains standard **Water** electrolysis (`O2 + H2`) and preserves vanilla overpressure flood-fill behavior (`stop_at_liquid: true`, compatible with standard liquid-sealed Hydra SPOM builds).
  - Adds **`30%` Brine** electrolysis (`3.0 kg/s` Brine — **3× faster** than Water electrolysis — → `15.51 g/s H2 + 545.97 g/s Cl2` at `(0, 1)`, plus **`2,438.5 g/s` `25.26 wt%` NaOH Solution** leaked directly at `(0, 0)`).
  - Explicitly rejects **Salt Water** and other liquids with vanilla wrong-element handling. Keeps `Floodable = true`, so mount it on mesh/airflow tiles when electrolyzing Brine.
- **Kiln (`窑炉`)**:
  - Gains a power input port (`(0, 0)`, without adding a logic power port) with recipe-dependent dynamic wattage, and a **gas output conduit at `(1, 1)`** (registered on the Gas Vent overlay). Gas products no longer vent into the world: they buffer internally and exit through the gas conduit (`RequireOutputs` pauses operation when the output pipe is missing/blocked).
    - **Lime calcination (`100 kg Lime → CaO + CO2`)**: **`1,800 W`** (`40 s`), products heated to at least `900 °C`, `CO2` piped out at `(1, 1)`.
    - **Calcium Hydroxide calcination (`100 kg Ca(OH)2 → CaO + Steam`)**: **`1,200 W`** (`40 s`), products heated to at least `520 °C`, `Steam` piped out at `(1, 1)`.
    - **Wood calcination (`100 kg WoodLog → 40 kg WoodAsh + 60 kg CO2`)**: **`120 W`** (`40 s`), `CO2` piped out at `(1, 1)`.
    - **Rust reduction (`100 kg Rust + ~11.28 kg RefinedCarbon → ~69.94 kg Iron + ~41.34 kg CO2`)**: **`120 W`** (`40 s`, `2 Fe2O3 + 3 C → 4 Fe + 3 CO2`), `CO2` piped out at `(1, 1)`.
    - **All other Kiln recipes**: **`120 W`**.
- **Glass Forge (`玻璃熔炉`, `GlassForge`)**:
  - Retains vanilla `100 kg Sand → 25 kg Molten Glass` and adds a **100% lossless soda-lime glass** recipe: **`75 kg Sand + 15 kg Na2CO3 + 10 kg CaO → 100 kg Molten Glass`** (`40 s`).
- **Solid-Liquid Contactor (`固液接触器`, formerly Emulsifier / `ChemicalRefinery`)**:
  - Retains all vanilla recipes plus `74.74 kg Water + 25.26 kg NaOH → 100 kg NaOH Solution (25.26 wt%)` (`40 s`; solid `NaOH` does not self-dissolve).
  - Adds **16 stoichiometric recipes** (`CO2` vents at `(0, 1)`; `CaO` hydration applies real exotherm capped `≤ 520 °C`):
    - `Lime + HCl(aq) → CaCl2 + Water + CO2`
    - `Na2CO3 + HCl(aq) → Brine + Water + CO2`
    - `Na2CO3 + H2SO4 → Na2SO4 + Water + CO2`
    - `Na2CO3 + H2SO3 → Na2SO3 + Water + CO2`
    - `Lime + H2SO4 → Gypsum + Water + CO2`
    - `Ca(OH)2 + Na2CO3(aq) → NaOH(aq) + Water + Lime` (causticizing)
    - `Na2CO3 + Ca(OH)2 + Water → NaOH(aq) + Lime` (solid causticizing)
    - `Na2CO3 + Water → Na2CO3(aq, 29.385 wt%)`
    - `CaO + Water → Ca(OH)2` (exothermic)
    - `Ca(OH)2 + HCl(aq) → CaCl2 + Water`
    - `Ca(OH)2 + H2SO4 → Gypsum + Water`
    - `100 kg Urea + 527.32 kg NaOH(aq) → 176.48 kg Na2CO3(s) + 226.86 kg AmmoniaWater(25%) + 223.97 kg Water` (**Contactor only**, no open-world reaction)
    - `NH4Cl + NaOH(aq) → AmmoniaWater(25%) + Brine(30%) + Salt(s)` (precipitates excess `NaCl` past `30%` solubility)
    - `(NH4)2SO4 + NaOH(aq) → AmmoniaWater(25%) + Water + Na2SO4(s)`
    - `100 kg WoodLog + 20 kg NaOH(aq) + 5 kg Na2SO4 → 5 kg ReedFiber + 120 kg Water` (**kraft pulping**)
    - `100 kg WoodAsh + 150 kg Water → 50 kg Dirt + 200 kg Na2CO3(aq, 29.385 wt%)` (**wood ash leaching**)
- **Crafting Station (`工作台`, `CraftingTable`)**:
  - Adds **`50 kg Urea + 50 kg Refined Phosphorus → 100 kg Fertilizer`** (`20 s`, lossless mass).
  - Adds **`70 kg Lead + 30 kg Plastic → 100 kg Lead-Acid Electrode (铅酸电极)`** (`20 s`, used to build the Lead-Acid Smart Battery).
- **Water Purifier (`净水器`) & Fertilizer Synthesizer (`肥料合成器`)**:
  - Accept **`SuspendedDirtyWater`** seamlessly alongside vanilla `DirtyWater`.
- **Molecular Forge (`分子熔炉`, `SupermaterialRefinery`)**:
  - Adds **`16.04 kg Methane + 17.03 kg Ammonia → 27.03 kg HydrogenCyanide + 6.05 kg Hydrogen`** (`40 s`, gas bottles on input/output; `CH4 + NH3 → HCN + 3 H2`).
- **Metal Refinery (`金属精炼器`) & Rock Crusher (`碎石机`) — Gold Amalgam Rework**:
  - Vanilla `GoldAmalgam` refining yield is cut by **`80%`** (Metal Refinery: `100 → 20 kg Gold`; Rock Crusher: `100 → 10 kg Gold + 50 kg Sand`).
  - **Metal Refinery only** adds cyanidation leaching: **`99 kg GoldAmalgam + 1 kg SodiumCyanide → 99 kg Gold`** (`40 s`, lossless). Rock Crusher does not support `NaCN` leaching.
  - Vanilla **Steel** recipe ingredient changed from **`Lime`** to **`10 kg CalciumOxide (生石灰)`** (`70 kg Iron + 20 kg RefinedCarbon + 10 kg CaO → 100 kg Steel`).
- **Polluting Generators — Sulfur Dioxide Emissions (`GeneratorSulfurEmissionsPatch.cs`)**:
  - **Coal Generator (`Generator`)**: `20 g/s CO2 + 5 g/s SO2` (`1/4` of CO2).
  - **Natural Gas Generator (`MethaneGenerator`)**: `45 g/s DirtyWater + 22.5 g/s CO2 + 22.5 g/s SO2` (stored and dispensed via its gas output pipe).
  - **Petroleum Generator (`PetroleumGenerator`)**: `750 g/s DirtyWater + 250 g/s CO2 + 250 g/s SO2`.
  - Unscrubbed `SO2` dissolves in water to `SulfurousAcid`, oxidizes with `O2` to `SulfuricAcid`, and corrodes metal buildings.
- **Biological Waste Redirect (`SuspendedDirtyWaterPatch.cs`)**:
  - Flush Toilets, Wall Toilets, floor accidents, and airtight-suit accidents emit **`SuspendedDirtyWater`** (bionic `Gunk` and Outhouse `Polluted Dirt` are unchanged). Boiling or distilling at **`104 °C`** produces **`60% Steam + 20% Urea + 20% Dirt`**.

#### Custom Elements & Thermophysical Properties

| Element | State | Molar Mass / `maxMass` | SHC | TC | Low Temp | High Temp / Decomposition |
| --- | :---: | :---: | :---: | :---: | :---: | --- |
| **二氧化硫 (`SulfurDioxide`)** | Gas | `64.064` (heavier than CO₂) | `0.622` | `0.0096` | `-10.0 °C` → Liquid SO₂ | — |
| **液态二氧化硫 (`LiquidSulfurDioxide`)** | Liquid | `64.064` / `1460` | `1.36` | `0.20` | `-72.7 °C` → Solid SO₂ | `-10.0 °C` → Gas SO₂ |
| **固态二氧化硫 (`SolidSulfurDioxide`)** | Solid | `64.064` / `1920` | `0.90` | `0.40` | — | `-72.7 °C` → Liquid SO₂ |
| **三氧化硫 (`SulfurTrioxide`)** | Gas | `80.064` | `0.633` | `0.011` | `44.9 °C` → Liquid SO₃ | — |
| **液态三氧化硫 (`LiquidSulfurTrioxide`)** | Liquid | `80.064` / `1920` | `3.22` | `0.22` | `16.9 °C` → Solid SO₃ | `44.9 °C` → Gas SO₃ |
| **固态三氧化硫 (`SolidSulfurTrioxide`)** | Solid | `80.064` / `1970` | `1.20` | `0.45` | — | `16.9 °C` → Liquid SO₃ |
| **亚硫酸 (`SulfurousAcid`)** | Liquid | `82.079` / `1000` | `1.40` | `0.55` | `-5.0 °C` → `SulfurousAcidIce` | `100.0 °C` → Steam + SO₂ |
| **亚硫酸冰 (`SulfurousAcidIce`)** | Solid | `82.079` / `1050` | `1.25` | `1.20` | — | `-5.0 °C` → `SulfurousAcid` |
| **硫酸 (`SulfuricAcid`)** | Liquid | `98.079` / `1840` | `1.42` | `0.33` | `3.0 °C` → `SulfuricAcidIce` | `600.0 °C` → SO₃(g) + Steam (`81.6% / 18.4%`) |
| **硫酸冰 (`SulfuricAcidIce`)** | Solid | `98.079` / `1960` | `1.15` | `0.90` | — | `3.0 °C` → `SulfuricAcid` |
| **氯水 (`ChlorineWater`)** | Liquid | `70.906` / `1000` | `4.10` | `0.60` | `-2.0 °C` → `ChlorineIce` | `80.0 °C` → Cl₂ + Water |
| **氯冰 (`ChlorineIce`)** | Solid | `70.906` / `1000` | `2.05` | `2.18` | — | `-2.0 °C` → `ChlorineWater` |
| **盐酸 (`HydrochloricAcid`)** | Liquid | `36.461` / `1100` | `3.20` | `0.40` | `-50.0 °C` → `HydrochloricAcidIce` | `110.0 °C` → HCl(g) + Steam |
| **盐酸冰 (`HydrochloricAcidIce`)** | Solid | `36.461` / `1150` | `1.85` | `1.60` | — | `-50.0 °C` → `HydrochloricAcid` |
| **氯化氢 (`HydrogenChloride`)** | Gas | `36.461` | `0.799` | `0.0198` | `-85.1 °C` → Liquid HCl | — |
| **液态氯化氢 (`LiquidHydrogenChloride`)** | Liquid | `36.461` / `1190` | `1.65` | `0.21` | `-114.2 °C` → Solid HCl | `-85.1 °C` → Gas HCl |
| **固态氯化氢 (`SolidHydrogenChloride`)** | Solid | `36.461` / `1470` | `1.05` | `0.45` | — | `-114.2 °C` → Liquid HCl |
| **氢氧化钠溶液 (`SodiumHydroxideSolution`)** | Liquid | `39.997` / `1280` | `3.60` | `0.64` | `-18.0 °C` → `SodiumHydroxideIce` | `112.0 °C` → Steam + solid NaOH debris |
| **氢氧化钠冰 (`SodiumHydroxideIce`)** | Solid | `39.997` / `1350` | `1.95` | `1.80` | — | `-18.0 °C` → `SodiumHydroxideSolution` |
| **氢氧化钠 (`SodiumHydroxide`)** | Solid | `39.997` / `2130` | `1.49` | `0.90` | — | `318.0 °C` → Molten NaOH |
| **熔融氢氧化钠 (`MoltenSodiumHydroxide`)** | Liquid | `39.997` / `1780` | `2.14` | `0.60` | `318.0 °C` → Solid NaOH | `1388.0 °C` → NaOH Gas |
| **气态氢氧化钠 (`SodiumHydroxideGas`)** | Gas | `39.997` | `1.24` | `0.04` | `1388.0 °C` → Molten NaOH | — |
| **硫酸钠 (`SodiumSulfate`)** | Solid | `142.04` / `2664` | `0.90` | `0.55` | — | `884.0 °C` → Molten Na₂SO₄ |
| **熔融硫酸钠 (`MoltenSodiumSulfate`)** | Liquid | `142.04` / `2060` | `1.39` | `0.50` | `884.0 °C` → Solid Na₂SO₄ | `1429.0 °C` → Na₂SO₄ Gas |
| **气态硫酸钠 (`SodiumSulfateGas`)** | Gas | `142.04` | `0.85` | `0.03` | `1429.0 °C` → Molten Na₂SO₄ | — |
| **亚硫酸钠 (`SodiumSulfite`)** | Solid | `126.04` / `2633` | `0.86` | `0.45` | — | `500.0 °C` → Molten Na₂SO₃ |
| **熔融亚硫酸钠 (`MoltenSodiumSulfite`)** | Liquid | `126.04` / `2100` | `1.25` | `0.45` | `500.0 °C` → Solid Na₂SO₃ | `1300.0 °C` → Na₂SO₃ Gas |
| **气态亚硫酸钠 (`SodiumSulfiteGas`)** | Gas | `126.04` | `0.78` | `0.03` | `1300.0 °C` → Molten Na₂SO₃ | — |
| **生石灰 (`CalciumOxide`)** | Solid | `56.077` / `3340` | `0.75` | `2.00` | — | `2572.0 °C` → Molten CaO |
| **熔融生石灰 (`MoltenCalciumOxide`)** | Liquid | `56.077` / `2900` | `1.12` | `1.50` | `2572.0 °C` → Solid CaO | `2850.0 °C` → CaO Gas |
| **气态氧化钙 (`CalciumOxideGas`)** | Gas | `56.077` | `0.65` | `0.04` | `2850.0 °C` → Molten CaO | — |
| **氢氧化钙 (`CalciumHydroxide`)** | Solid | `74.093` / `2210` | `1.18` | `0.85` | — | `520.0 °C` → CaO + Steam |
| **碳酸钠溶液 (`SodiumCarbonateSolution`)** | Liquid | `105.99` / `1320` | `3.30` | `0.58` | `-2.1 °C` → `SodiumCarbonateIce` | `105.0 °C` → Steam + Na₂CO₃ debris |
| **碱冰 (`SodiumCarbonateIce`)** | Solid | `105.99` / `1380` | `1.85` | `1.90` | — | `-2.1 °C` → `SodiumCarbonateSolution` |
| **碳酸钠 (`SodiumCarbonate`)** | Solid | `105.99` / `2540` | `1.06` | `0.70` | — | `851.0 °C` → Molten Na₂CO₃ |
| **熔融碳酸钠 (`MoltenSodiumCarbonate`)** | Liquid | `105.99` / `1970` | `1.79` | `0.65` | `851.0 °C` → Solid Na₂CO₃ | `1600.0 °C` → Na₂CO₃ Gas |
| **气态碳酸钠 (`SodiumCarbonateGas`)** | Gas | `105.99` | `0.95` | `0.035` | `1600.0 °C` → Molten Na₂CO₃ | — |
| **氯化钙 (`CalciumChloride`)** | Solid | `110.98` / `2150` | `0.66` | `0.60` | — | `772.0 °C` → Molten CaCl₂ |
| **熔融氯化钙 (`MoltenCalciumChloride`)** | Liquid | `110.98` / `2085` | `0.92` | `0.55` | `772.0 °C` → Solid CaCl₂ | `1935.0 °C` → CaCl₂ Gas |
| **气态氯化钙 (`CalciumChlorideGas`)** | Gas | `110.98` | `0.54` | `0.03` | `1935.0 °C` → Molten CaCl₂ | — |
| **石膏 (`Gypsum`)** | Solid | `136.14` / `2960` | `0.73` | `0.52` | — | `1460.0 °C` → Molten Gypsum |
| **熔融石膏 (`MoltenGypsum`)** | Liquid | `136.14` / `2500` | `1.10` | `0.50` | `1460.0 °C` → Solid Gypsum | `2000.0 °C` → Gypsum Gas |
| **气态硫酸钙 (`GypsumGas`)** | Gas | `136.14` | `0.65` | `0.03` | `2000.0 °C` → Molten Gypsum | — |
| **悬浊污染水 (`SuspendedDirtyWater`)** | Liquid | `20.0` / `1000` | `4.179` | `0.58` | `-20.7 °C` → Dirty Ice | `104.0 °C` → 60% Steam + 20% Urea + 20% Dirt |
| **尿素 (`Urea`)** | Solid | `60.056` / `1320` | `1.55` | `0.50` | — | `133.0 °C` → Molten Urea |
| **熔融尿素 (`MoltenUrea`)** | Liquid | `60.056` / `1220` | `2.05` | `0.35` | `133.0 °C` → Solid Urea | `200.0 °C` → Urea Gas |
| **气态尿素 (`UreaGas`)** | Gas | `60.056` | `1.25` | `0.025` | `200.0 °C` → Molten Urea | — |
| **氨气 (`Ammonia`)** | Gas | `17.031` | `2.175` | `0.0244` | `-33.3 °C` → Liquid NH₃ | — |
| **液氨 (`LiquidAmmonia`)** | Liquid | `17.031` / `682` | `4.70` | `0.50` | `-77.7 °C` → Solid NH₃ | `-33.3 °C` → Gas NH₃ |
| **固态氨 (`SolidAmmonia`)** | Solid | `17.031` / `817` | `2.10` | `0.80` | — | `-77.7 °C` → Liquid NH₃ |
| **氨水 (`AmmoniaWater`, 25 wt%)** | Liquid | `17.031` / `910` | `4.28` | `0.52` | `-57.5 °C` → `AmmoniaIce` | `100.0 °C` → 25% NH₃ + 75% Steam |
| **氨冰 (`AmmoniaIce`)** | Solid | `17.031` / `960` | `2.05` | `1.65` | — | `-57.5 °C` → `AmmoniaWater` |
| **硫酸铵 (`AmmoniumSulfate`)** | Solid | `132.14` / `1770` | `1.42` | `0.45` | — | `280.0 °C` → Molten (NH₄)₂SO₄ |
| **熔融硫酸铵 (`MoltenAmmoniumSulfate`)** | Liquid | `132.14` / `1550` | `1.80` | `0.40` | `280.0 °C` → Solid (NH₄)₂SO₄ | `550.0 °C` → (NH₄)₂SO₄ Gas |
| **气态硫酸铵 (`AmmoniumSulfateGas`)** | Gas | `132.14` | `1.15` | `0.03` | `550.0 °C` → Molten (NH₄)₂SO₄ | — |
| **氯化铵 (`AmmoniumChloride`)** | Solid | `53.492` / `1527` | `1.57` | `0.42` | — | `338.0 °C` → HCl(g) + NH₃(g) |
| **熔融氯化铵 (`MoltenAmmoniumChloride`)** | Liquid | `53.492` / `1300` | `1.95` | `0.38` | `520.0 °C` → Solid NH₄Cl | `650.0 °C` → NH₄Cl Gas |
| **气态氯化铵 (`AmmoniumChlorideGas`)** | Gas | `53.492` | `1.10` | `0.03` | `650.0 °C` → Molten NH₄Cl | — |
| **氰化氢 (`HydrogenCyanide`)** | Gas | `27.025` | `1.33` | `0.015` | `25.6 °C` → Liquid HCN | — |
| **液态氰化氢 (`LiquidHydrogenCyanide`)** | Liquid | `27.025` / `687` | `2.60` | `0.25` | `-13.4 °C` → Solid HCN | `25.6 °C` → Gas HCN |
| **固态氰化氢 (`SolidHydrogenCyanide`)** | Solid | `27.025` / `900` | `1.50` | `0.45` | — | `-13.4 °C` → Liquid HCN |
| **氰化钠 (`SodiumCyanide`)** | Solid | `49.007` / `1600` | `1.40` | `0.60` | — | `563.7 °C` → Molten NaCN |
| **熔融氰化钠 (`MoltenSodiumCyanide`)** | Liquid | `49.007` / `1250` | `1.75` | `0.50` | `563.7 °C` → Solid NaCN | `1496.0 °C` → NaCN Gas |
| **气态氰化钠 (`SodiumCyanideGas`)** | Gas | `49.007` | `1.05` | `0.03` | `1496.0 °C` → Molten NaCN | — |
| **氩气 (`Argon`)** | Gas | `250.0` (heaviest gas) | `0.520` | `0.0177` | `-185.9 °C` → Liquid Ar | — (inert, debug-only) |
| **液氩 (`LiquidArgon`)** | Liquid | `250.0` / `1395` | `1.117` | `0.125` | `-189.3 °C` → Solid Ar | `-185.9 °C` → Gas Ar |
| **固态氩 (`SolidArgon`)** | Solid | `250.0` / `1656` | `0.65` | `0.30` | — | `-189.3 °C` → Liquid Ar |
| **草木灰 (`WoodAsh`)** | Solid | `100.0` / `1600` | `0.85` | `0.65` | — | — |
| **铅酸电极 (`LeadAcidElectrode`)** | Solid | `200.0` / `1600` | `0.80` | `0.55` | — | — (crafted at `工作台`) |

#### Custom Solid Element Sprites

All **27 custom solid elements** have dedicated KAnim sprite packs (`anim/assets/oniutils_solid_*/`), wired in `CustomSolidTexturesPatch.cs`. Natural tiles retain vanilla `SolidChlorine` / `Salt` / `Lime` materials tinted to match each sprite.

| Icon | Element | ID | Formula | Overview |
| :---: | --- | --- | :---: | --- |
| <img src="docs/images/solids/solidsulfurdioxide.png" width="52" /> | **固态二氧化硫** | `SolidSulfurDioxide` | SO₂ | `-72.7 °C` 以下凝固的鹅黄色晶体，升温融化为液态 SO₂。 |
| <img src="docs/images/solids/solidsulfurtrioxide.png" width="52" /> | **固态三氧化硫** | `SolidSulfurTrioxide` | SO₃ | `16.9 °C` 以下凝固的 γ 型类冰晶体；遇水剧烈放热生成硫酸。 |
| <img src="docs/images/solids/sulfurousacidice.png" width="52" /> | **亚硫酸冰** | `SulfurousAcidIce` | H₂SO₃(s) | `-5 °C` 以下冻结的亚硫酸固体，升温融化回亚硫酸。 |
| <img src="docs/images/solids/sulfuricacidice.png" width="52" /> | **硫酸冰** | `SulfuricAcidIce` | H₂SO₄(s) | `3 °C` 以下凝固的深鹅黄色硫酸晶体，升温融化回硫酸。 |
| <img src="docs/images/solids/solidhydrogenchloride.png" width="52" /> | **固态氯化氢** | `SolidHydrogenChloride` | HCl | `-114.2 °C` 以下凝固的浅翠绿色晶体。 |
| <img src="docs/images/solids/sodiumhydroxide.png" width="52" /> | **氢氧化钠** | `SodiumHydroxide` | NaOH | 烧碱固体（熔点 `318 °C`）；需在固液接触器配制或自然溶水为强碱溶液。 |
| <img src="docs/images/solids/sodiumsulfate.png" width="52" /> | **硫酸钠** | `SodiumSulfate` | Na₂SO₄ | 硫酸/硫酸铵与碱反应生成的惰性白色晶体（熔点 `884 °C`）。 |
| <img src="docs/images/solids/sodiumsulfite.png" width="52" /> | **亚硫酸钠** | `SodiumSulfite` | Na₂SO₃ | 还原性固体（熔点 `500 °C`）；碎片暴露在氧气中会被氧化为硫酸钠。 |
| <img src="docs/images/solids/chlorineice.png" width="52" /> | **氯冰** | `ChlorineIce` | Cl₂(aq) | `-2 °C` 以下冻结的翠绿色氯水冰体，升温融化回氯水。 |
| <img src="docs/images/solids/hydrochloricacidice.png" width="52" /> | **盐酸冰** | `HydrochloricAcidIce` | HCl(aq) | `-50 °C` 以下冻结的盐酸冰体，升温融化回 20.2% 盐酸。 |
| <img src="docs/images/solids/sodiumhydroxideice.png" width="52" /> | **氢氧化钠冰** | `SodiumHydroxideIce` | NaOH(aq) | `-18 °C` 以下冻结的烧碱溶液冰体，升温融化回氢氧化钠溶液。 |
| <img src="docs/images/solids/calciumoxide.png" width="52" /> | **生石灰** | `CalciumOxide` | CaO | 煅烧石灰或氢氧化钙得到（熔点 `2572 °C`）；遇水剧烈放热生成熟石灰。原版石灰堆暖米白染色。 |
| <img src="docs/images/solids/calciumhydroxide.png" width="52" /> | **氢氧化钙** | `CalciumHydroxide` | Ca(OH)₂ | 熟石灰（`520 °C` 分解）；可吸收 CO₂ 或与碳酸钠苛化再生氢氧化钠溶液。 |
| <img src="docs/images/solids/sodiumcarbonate.png" width="52" /> | **碳酸钠** | `SodiumCarbonate` | Na₂CO₃ | 纯碱晶体（熔点 `851 °C`）；溶于水或与各类酸反应放出 CO₂。 |
| <img src="docs/images/solids/calciumchloride.png" width="52" /> | **氯化钙** | `CalciumChloride` | CaCl₂ | 含钙碱/石灰与盐酸反应生成的白色氯盐（熔点 `772 °C`）。 |
| <img src="docs/images/solids/gypsum.png" width="52" /> | **石膏** | `Gypsum` | CaSO₄ | 含钙碱/石灰与硫酸反应生成（熔点 `1460 °C`）；自动用于受伤复制人石膏固定（`+50%` 回血）。原版石灰堆冷灰白染色。 |
| <img src="docs/images/solids/sodiumcarbonateice.png" width="52" /> | **碱冰** | `SodiumCarbonateIce` | Na₂CO₃(aq) | `-2.1 °C` 以下冻结的淡蓝色碳酸钠溶液冰体，升温融化回碳酸钠溶液。 |
| <img src="docs/images/solids/urea.png" width="52" /> | **尿素** | `Urea` | CO(NH₂)₂ | 悬浊污染水蒸干析出（熔点 `133 °C`）；工作台无损合成肥料，或在固液接触器碱解产氨水。 |
| <img src="docs/images/solids/solidammonia.png" width="52" /> | **固态氨** | `SolidAmmonia` | NH₃ | `-77.7 °C` 以下凝固的氨晶体，升温融化为液氨。 |
| <img src="docs/images/solids/ammoniaice.png" width="52" /> | **氨冰** | `AmmoniaIce` | NH₃(aq) | `-57.5 °C` 以下冻结的 25% 氨水冰体，升温融化回氨水。 |
| <img src="docs/images/solids/ammoniumsulfate.png" width="52" /> | **硫酸铵** | `AmmoniumSulfate` | (NH₄)₂SO₄ | 硫酸/SO₃ 与氨或氨水生成（熔点 `280 °C`，暂不分解）；可被 NaOH 置换回氨水。 |
| <img src="docs/images/solids/ammoniumchloride.png" width="52" /> | **氯化铵** | `AmmoniumChloride` | NH₄Cl | 氯化氢/盐酸与氨/氨水化合生成；`338 °C` 分解回 HCl 与 NH₃，低温重新化合。 |
| <img src="docs/images/solids/solidhydrogencyanide.png" width="52" /> | **固态氰化氢** | `SolidHydrogenCyanide` | HCN | `-13.4 °C` 以下凝固的剧毒氰化氢晶体。 |
| <img src="docs/images/solids/sodiumcyanide.png" width="52" /> | **氰化钠** | `SodiumCyanide` | NaCN | 由 HCN 与氢氧化钠溶液反应生成（熔点 `563.7 °C`）；金属精炼器独占 `99:1` 无损炼金。 |
| <img src="docs/images/solids/solidargon.png" width="52" /> | **固态氩** | `SolidArgon` | Ar | `-189.3 °C` 以下凝固的惰性氩晶体（气态沉于所有气体最底层，仅调试可获取）。 |
| <img src="docs/images/solids/woodash.png" width="52" /> | **草木灰** | `WoodAsh` | 灰分 | 木料在窑炉中煅烧得到的灰白色碱性灰烬；在固液接触器中浸出碳酸钠溶液并留下泥土。 |
| <img src="docs/images/solids/leadacidelectrode.png" width="52" /> | **铅酸电极** | `LeadAcidElectrode` | Pb + Plastic | 在工作台用铅与塑料压合而成的电极组件，用于建造铅酸智能电池。 |

#### World Reactions, Submerged Vents & Hazards

- **Contact reaction cadence (`1` game second, with `3 s` post-load grace period)**:
  - Open-world reaction passes, debris monitors, and submerged vent absorption pause for the first **`3.0 s`** of simulated time after loading a save (`ChemistryTickLock.LoadGraceSeconds`) so tile markers and `Grid` finish settling cleanly.
  - When a reacting liquid is in excess (e.g., `SO2 + H2O`, `H2SO3 + O2`, `Cl2 + H2O`, `HCl + H2O`, `HCl + NaOH(aq)`, `Cl2 + NaOH(aq)`, `Cl2 + H2SO3`, `CO2 + NaOH(aq)`, `SO2/SO3/HCl + Na2CO3(aq)`), the **original liquid cell turns into the product** and leftover reactant liquid merges into **other adjacent cells of the same liquid first**, moving to the original gas cell only if neighbors are full.
  - **`SO3` hydration**: gas/liquid/solid tiles, debris, liquid bottles, and gas canisters absorb Water in their own cell and 4 orthogonal neighbors (`5 kg/s` cap for debris), releasing real hydration enthalpy (`1,655` / `1,089` / `921 kDTU/kg SO3` for gas / liquid / solid; skipped if product temperature would exceed `600 °C`).
    > **Note:** Open-world and Distiller `H2SO4 → SO3 + Steam` decomposition currently has no endothermic sink while `SO3 + H2O → H2SO4` is strongly exothermic, so cycling them purely for heat should be treated as an open balance caveat.
  - **Calcium, carbonate & solid-gas reactions**: open-world thermal decomposition (`Lime ≥ 900 °C`, `Ca(OH)2 ≥ 520 °C`, `Na2CO3(aq) ≥ 105 °C`), `CaO`/`Ca(OH)2`/`Lime`/`Na2CO3`/`NaOH(s)` tile & debris reactions (including `NaOH(s)/Na2CO3(s)` reacting with `SO2`, `SO3(g)`, `HCl(g)`), and real exotherms (`CaO+H2O`: `1,162.7 kDTU/kg`, `CaO+CO2`: `3,179.5`, `Ca(OH)2+CO2`: `1,526.5`, `NaOH+H2O`: `1,112.6`).
  - **Chlorine Water sterilization**: clears **100%** of germs inside its own cell and kills **50%** in the 4 orthogonal adjacent cells every game second.
  - **Exothermic acid-base neutralization**: `NaOH(aq)` reacts on contact with `HCl(aq)` (`→ Brine + Water`), `H2SO4` (`→ Water + Na2SO4 debris`), and `H2SO3` (`→ Water + Na2SO3 debris`), releasing heat (capped at `370 K`).
  - **Sodium Sulfite oxidation**: unstored `Na2SO3` debris absorbs adjacent `Oxygen` and oxidizes into inert `Na2SO4` debris (`2 Na2SO3 + O2 → 2 Na2SO4`).
  - **Submerged Gas Vent / High-Pressure Gas Vent absorption**:
    - Venting `SO2`, `SO3`, `HCl`, or `NH3` into `Water` or `DirtyWater` (mixed temp `< 100 °C` for `SO2`/`NH3`, `< 110 °C` for `HCl`, or below `600 °C` for exothermic `SO3`), or `O2` into `SulfurousAcid`, absorbs directly into the liquid cell instead of overpressuring. Excess liquid is merged out into the connected pool (bounded 64-cell BFS); if the pool is sealed with no room for remaining liquid, or liquid runs out before the gas packet finishes, normal overpressure applies.
  - **Dissolution in Polluted Water (`DirtyWater`)**:
    - **`SO2`**, **`SO3`** (gas/liquid/solid & packaged debris/bottles), **`HCl`** (gas), **`NH3`** (gas), and solid **`NaOH`** also dissolve in **`DirtyWater`** to form their corresponding acids/alkalis (`SulfurousAcid`, `SulfuricAcid`, `HydrochloricAcid`, `AmmoniaWater`, `NaOH(aq)`).
    - Treated as **`95%` water + `5%` dry matter** (matching the Germ Filter's `DryMatterExtractRatio = 0.05`): the consumed `DirtyWater`'s `5%` dry mass precipitates directly in-place as **`Dirt` debris**, while the `95%` water portion reacts stoichiometrically (excess `DirtyWater` merges into neighboring `DirtyWater` cells).
  - **Nitrogen & cyanide contact reactions**:
    - `NH3(g) + H2O(l) → AmmoniaWater(25%)` (`< 100 °C`; water excess turns the **NH₃ cell** into AmmoniaWater and leaves spare water in the water cell; NH₃ excess turns the **water cell** into AmmoniaWater and keeps leftover NH₃).
    - `AmmoniaWater ≥ 100 °C → 25% NH3 + 75% Steam`; `HCl(g) + NH3(g) ⇌ NH4Cl(s)` (`338 °C` threshold, tiles & debris).
    - `HCl(aq) + NH3(g)`, `HCl(g) + NH3(aq)`, `HCl(aq) + NH3(aq)`, `H2SO4 + 2 NH3(g)`, `H2SO4 + 2 NH3(aq)`, and `SO3(g/l/s) + 2 NH3(aq)` form ammonium salts on contact; `NaOH(aq)` displaces `NH4Cl` and `(NH4)2SO4` back into `AmmoniaWater`.
    - `HCN(g) + NaOH(aq) → NaCN(s) + Water` on contact and in the Aerosol Scrubber.
  - **Gypsum construction & decor**: **`Gypsum (石膏)`** is opened as a selectable material for **Drywall (`干板墙`)**, **Tiles (`砖块`)**, **Large Sculpting Block (`大型雕塑块`)**, and **Sculpting Block (`雕塑块`)**; `Gypsum` carries a `+100%` (`2×`) `Decor` material multiplier (`AttributeModifier("Decor", 1f, is_multiplier: true)`).
- **Duplicant hazards**:
  - **`SO2`**, **`SO3` (gas)**, **`HCl` (gas)**, **`NH3` (gas)**, and **`AmmoniaWater`** irritate eyes/skin at Chlorine Gas rate (`1f`); **`HCN` (gas)** irritates at `2f`; **`SO3` (liquid)** irritates like corrosive liquids (`3f`).
  - **`HydrogenCyanide` (`氰化氢中毒`)**: **`7×7`**-bounded **4-connected BFS** detection area (radius `3`, seeded from feet and head) blocked by solid walls, closed airlocks, liquid locks, and semi-permeable tiles (airflow/mesh tiles and open doors pass). Triggers a top-left **`!!` threatening alert** (`DuplicantThreatening`). Unprotected exposure increases breath drain speed by **`+300%`** (`4×` total when also suffocating) **and simultaneously reduces `Breath` max capacity** (persisted; clamped `≥ 5`; recovers slowly at `0.5/s` outside the zone). Remaining exposed with `Breath ≤ 5` for **`1 s`** kills the Duplicant outright (death cause: **`中毒`**, preventing indefinite survival inside Oxygen + HCN). Blocked by airtight suits and transit tubes.
  - **`SulfuricAcid`**, **`HydrochloricAcid`**, **`SodiumHydroxideSolution`**, and **`MoltenSodiumHydroxide`** deal **`15 HP/s`** damage to unprotected Duplicants and consume **`1 kg` of the corresponding liquid per `1 HP` dealt** (blocked by airtight suits and transit tubes), each with its own status item and death cause (`被硫酸腐蚀`, `被盐酸腐蚀`, `被氢氧化钠溶液腐蚀`, `被熔融氢氧化钠烧蚀`).
  - **`SulfuricAcid` proximity range**: triggers whenever any cell within the Duplicant's **`3×3` surrounding area** holds `> 0.1 kg` Sulfuric Acid (consumed in feet → head → orthogonal → diagonal order). The other three corrosive liquids require direct cell overlap.
- **Acid & alkali corrosion of metals** (`AcidCorrosionPatch.cs`):
  - **`SulfuricAcid` (`H2SO4`)**, **`HydrochloricAcid` (`HCl`, `20.2 wt%`)**, and **`SodiumHydroxideSolution` (`NaOH(aq)`, `25.26 wt%`)** corrode reactive metal **natural tiles**, **built tiles / mesh tiles**, **closed doors**, **debris** (self + 4 orthogonal neighbors), and **all metal buildings** — both **externally** (submerged) and **internally** (pipes/bridges/fittings, `Storage`, Distiller bath, Condenser coolant buffer) — at **`4 HP/s`** for buildings (and **`4%/s`** for natural tiles and metal debris, matching `100 HP` tiles).
  - **Stoichiometry**: converts dealt damage into consumed construction-material fraction (`damage / MaxHitPoints`), consumes acid/alkali according to the metal's real oxidation state, and emits **`Hydrogen`** gas (dissolved metal salts/aluminates/zincates are omitted).
  - **Corrodible vs. immune metals**:
    - Corroded by both `H2SO4` and `HCl`: `Aluminum` / `AluminumOre` (`+3`), `Iron` / `IronOre` / `Steel` (`+2`), `Zinc` / `ZincOre` (`+2`), `Cobalt` / `Cobaltite` (`+2`), `Nickel` / `NickelOre` (`+2`), `UraniumOre` / `DepletedUranium` / `EnrichedUranium` (`+4`).
    - Corroded by `HCl` only: `Lead` / `Galena` (`+2`, passivated by insoluble `PbSO4` in `H2SO4`).
    - Corroded by `NaOH(aq)` (amphoteric metals only; anhydrous `MoltenSodiumHydroxide` excluded): `Aluminum` / `AluminumOre` (`5.868 kg/kg Al`, `0.112 kg H2/kg Al`), `Zinc` / `ZincOre` (`4.843 kg/kg Zn`, `0.031 kg H2/kg Zn`). All other metals (`Fe`, `Steel`, `Cu`, `Au`, `Co`, `Ni`, `Pb`, `U`, etc.) are immune to `NaOH(aq)`.
    - Acid-proof: `Copper`, `Cuprite`, `Gold`, `GoldAmalgam`, `Electrum`, `Tungsten`, `Wolframite`, `Niobium`, `Thermium`, `Iridium`, `Mercury`, `Cinnabar`, `Pyrite`, `Rust`.
  - **No building exemptions**: every building, pipe, bridge, reservoir, pump, bottler, emptier, distiller, condenser, aerosol scrubber, electrolyzer, and contactor built from reactive metals corrodes whether the reagent is outside or inside. Buildings reduced to `0 HP` (or already at `0 HP` in a corrosive environment) **vanish immediately** without entering a broken/repair state or refunding construction materials.
  - **TODO — Nitric Acid (`硝酸`, `HNO3`)**: planned oxidizing acid that can corrode metals immune to `H2SO4`/`HCl` (such as `Copper` and noble/alloy targets) and emits **`NO2`** instead of `H2`.

### Distiller (`蒸馏器`), Condenser (`冷凝器`) & Crucible (`坩埚`)

Adds three thermal processing buildings under **Refining → Organic** (`Distiller` and `Condenser` unlocked by `Distillation`; `Crucible` unlocked by `Smelting`), each with animated KAnims (`working_pre` → `working_loop` → `working_pst`) and auto-extracted blueprint silhouettes generated via `tools/generate_distiller_kanim.py`, `tools/generate_condenser_kanim.py`, and `tools/generate_crucible_kanim.py`:

- **Distiller (`OniUtils_Distiller`, `2×3`, Refined Metals)** (`DistillerBuilding.cs`):
  - **Ports**: Liquid input `(0, 0)`, Gas output `(1, 2)`, Logic input `(1, 0)`, `FlipH`, `OverheatTemperature = 475 °C + material bonus` (built-in **`+350 °C`** over its `125 °C` base).
  - **Adjustable power & heating**: side-screen slider from **`320 W` to `4,096 W`** (default **`960 W`** / **`4,064 kDTU/s`**, scaling linearly with wattage). Native `sim.dll` handles building-to-environment heat exchange directly, so surround it with insulated tiles to reduce heat loss.
  - **Uniform-bath chunked vaporization**: stores up to **`10 kg`** liquid (`1 kg` chunks, auto-merged by element). Heats the entire liquid bath uniformly to **`boiling point − 5 K`**, then boils the lowest-boiling-point chunk (up to **`+18 K`**, keeping distilled Urea below its `133 °C` melting point). Gas exits through the top pipe, higher-boiling liquid products stay in the bath, and solid residues (`NaOH`, `Na2CO3`, `Urea`, etc.) drop into the bottom drawer (stops accepting/running at **`300 kg`** solid capacity; uses standard storage priority rules so higher-priority Conveyor Loaders / Storage Bins pull residue out cleanly without equal-priority ping-pong).
  - **Germ-free gas output**: all gases emitted from the Distiller (both newly queued and already-pending packets) are strictly stripped of germs (`diseaseIdx = 255`, `diseaseCount = 0`).
  - **Input trace clearing**: microgram residual packets (`≤ 1e-4 kg`) on the Distiller, Condenser, and Fertilizer Synthesizer `SuspendedDirtyWater` pipe bridge inputs are cleared automatically so tiny leftovers do not block incoming flow.
  - **Thermal decomposition support**: handles both phase-change boiling and chemistry decompositions (`H2SO4 → SO3 + Steam`, `Na2CO3(aq) → Steam + Na2CO3`, etc.).
  - **Animation pacing**: drives `off` / `on` / `working_pre` (frames `1–100`) → `working_loop` (`101–240`, `±3.2%` vertical breathing) → `working_pst` (`100→1` step 2) from the debounced `DistillerState` while keeping `operational.SetActive` tied strictly to actual heating wattage.
- **Condenser (`OniUtils_Condenser`, `3×2`, Refined Metals)** (`CondenserBuilding.cs`):
  - **Ports**: Coolant liquid input `(-1, 0)` → Coolant liquid output `(1, 0)`, Gas input `(-1, 1)`, Condensed liquid product output `(1, 1)`, Logic input `(0, 0)`, `FlipH`, `OverheatTemperature = 425 °C + material bonus` (built-in **`+350 °C`** over its `75 °C` base).
  - **Zero-power heat exchanger**: accepts any liquid as coolant, buffering up to **`100 kg`** internally while keeping the coolant pipe moving at **`10 kg/s`** without blocking.
  - **Condensation rule**: stores up to **`1 kg`** gas; condenses and outputs liquid at **`boiling point − 10 K`** whenever the buffered coolant stays **below `boiling point − 10 K`** after absorbing the full cooling heat (excessively hot coolant flashes/bursts pipes natively).
  - **Animation pacing**: drives `off` / `on` / `working_pre` (frames `1–200`) → `working_loop` (`201–240`, `±2.6%` vertical breathing) → `working_pst` (`200→1` step 4) with a `1.5 s` idle debounce. The KAnim generator restricts chroma-key soft alpha/decontamination to the 3 px halo around pure background blue so the sky-blue coolant inside the glass cylinder stays 100% opaque.
- **Crucible (`OniUtils_Crucible`, `3×3`, Raw Minerals / `SuperInsulator`)** (`CrucibleBuilding.cs`):
  - **Placement & specs**: `Refining → organic` after `Condenser`, unlocked by `Smelting`. **`800 W`** (`~3,387 kDTU/s`, matching Liquid Heater / Distiller efficiency), `2 + 2 kW` waste heat, `ThermalConductivity = 1`, `Overheatable = false`, `Floodable = false`, `meltingPoint = 2400 K`. Built from `MATERIALS.RAW_MINERALS` (includes Sandstone, Igneous Rock, Granite, Obsidian, Ceramic, and `SuperInsulator`).
  - **Ports**: Solid conduit input `(0, 2)` (`20 kg` max, conveyor-only — no manual delivery or removal; clears `≤ 1e-4 kg` dust), Liquid output `(-1, 0)`, Power input `(0, 0)`, Logic input `(1, 0)`, `FlipH`.
  - **Pipe-driven melting & blocking**: heats solids to **`trigger temperature + 18 K`**. Molten liquids enter a serialized FIFO buffer and pump directly out through the liquid output pipe (`10 kg/packet`; native pipe melting/damage applies if the pipe cannot withstand the molten temperature). Heating **halts immediately** whenever buffered molten liquid is waiting to drain, or before melting a liquid-producing solid while the output pipe is disconnected, full, or occupied by a different liquid (`1.5 s` debounce suppresses flickering during normal 2-packet `20 kg` drains; missing pipe reports immediately).
  - **Gases & solid decompositions**: direct gas/sublimation products vent from the top. Custom thermal decompositions (`Lime → CaO + CO2`, `Ca(OH)2 → CaO + Steam`, `NH4Cl → HCl + NH3`) and vanilla solid-to-solid transitions remain inside the crucible and keep heating until melting or vaporizing (use the Kiln for solid `CaO` output). Dead-end unmeltable solids halt with `无法熔融`.

### Cold Storage (`冷库`)

Adds a passive, high-capacity thermal storage vault under **Base → Storage** (right after `StorageLockerSmart`, unlocked by `RenewableEnergy` alongside Steam Turbine) (`ColdStorageBuilding.cs`):

- **Construction**: `3×3`, **`50,000 kg` (`50 t`)** capacity, **`0 W`**, **`400 kg Steel + 200 kg Ceramic / SuperInsulator + 200 kg Plastic`**, `Overheatable = false`, `Floodable = false`.
- **Ports**: required liquid coolant input `(-1, 0)` → output `(1, 0)` (`200 kg` internal buffer; once full, incoming liquid displaces existing coolant out and blocks intake if output is blocked), optional gas input `(0, 2)` (`5 kg` internal buffer), `FlipH`. Clears microgram packets (`≤ 1e-4 kg`) on all inputs.
- **Conductive heat exchange & in-vault phase changes**: every `0.2 s`, strictly conserves DTUs using actual element thermal conductivities with a **`45×`** conductivity boost and ONI `GameUtil.ForceConduction`-style mass scaling (no instant forced equilibration, and large piles/bottles are not choked to single-pebble speed):
  - **Coolant ↔ Gas**: `k_eff = 45 × √(k_c · k_g) × min(m_c, m_g)`.
  - **Gas ↔ Stored items**: `k_eff = 45 × min(k_g, k_i) × min(m_g, m_i)`.
  - **Coolant ↔ Stored items**: passive floor/wall coil contact (`k_eff = 45 × min(k_c, k_i) × √min(m_c, m_i) × 0.0625`, matching vanilla `SimTemperatureTransfer.groundTransferScale`), so vacuum vaults still chill slowly while high-TC gases like Hydrogen remain clearly superior.
  - Pure stored elements (debris, liquid bottles, gas canisters) undergo native `lowTemp` / `highTemp` phase transitions inside the vault with vanilla `3 K` hysteresis (e.g., cooled Liquid Phosphorus freezes into solid Phosphorus in place; byproduct ore conversions are preserved).
- **Controlled atmosphere**: accepts standard storage, food, **liquid bottles**, and **gas canisters** (`STORAGEFILTERS.LIQUIDS` / `STORAGEFILTERS.GASES`); supports `UserNameable`, `Prioritizable`, `CopyBuildingSettings`, and Auto-Sweepers. While the internal gas buffer is non-empty, stored rottables evaluate preservation using that gas's atmosphere quality and `min(gasTemp, itemTemp)`; when empty, vanilla ambient-room behavior applies.
- **Door & leakage rules**: Duplicant pickups and deposits open the vault doors immediately upon starting the interaction and keep them open for **`3.0 s`** after completion, venting internal gas at **`500 g/s`** into non-solid, non-liquid tiles strictly below **`5 kg/tile`** (overpressure cap prevents infinite high-pressure storage). Auto-Sweeper pickups and deposits keep the doors sealed and play a brief twitch animation.
- **Manual-operation toggle**: Includes vanilla `Automatable` (`Automatable Storage` side screen, **`允许人力操作`** checkbox, default enabled). Unchecking it (**禁止人力操作**) blocks Duplicant fetch/deliver chores, Duplicant food/edible pickup, and manual `清空库存`, while Auto-Sweepers remain fully functional.
- **KAnim**: animated `oniutils_coldstorage_kanim` generated by `tools/generate_coldstorage_kanim.py` (`opening` / `closing`, `twitch_closed` / `twitch_open`, blueprint `place`, `ui`).

### Lead-Acid Smart Battery (`铅酸智能电池`)

Adds a heavy-duty smart battery under **Power → Batteries** (right after `BatterySmart`, in the same tech tree node) (`LeadAcidBatteryBuilding.cs`):

- **Specs & skin**: `2×2`, `60 HP`, `0.5 kDTU/s` self-heat, `smartbattery_kanim` (Smart Battery visuals & logic output port), no idle power draw.
- **Materials**: requires **`200 kg` Copper** (Copper only), **`500 kg` Lead-Acid Electrode (`铅酸电极`, crafted at `工作台` from `70 kg Lead + 30 kg Plastic → 100 kg`)**, and **`350 kg` Sulfuric Acid** (`SulfuricAcid` bottled liquid). `SulfuricAcid` is permitted in the build material selector via a `MaterialSelector.GetValidMaterials` + `Recipe.Ingredient.GetElementOptions` patch (delivered by Duplicants as bottled `SulfuricAcid`).
- **Effects**: leak **`-65%`** (`joulesLostPerSecond = (2/3) × 0.35 ≈ 0.233 J/s`) and capacity **`+1000%`** (**`220,000 J`** = `20,000 J × 11`).

### Semi-Permeable Tile (`半透砖`)

Adds a composite **liquid-permeable, gas-impermeable** tile under **Base → Tiles** (right after `MeshTile`, unlocked by `PressureManagement`) (`SemiPermeableTile.cs`):

- **Construction**: `1×1`, **`50 kg` Refined Metal + `50 kg` Plastic**, transparent (`setTransparent = true`), `doReplaceElement = false`, `setGasImpermeable = true`, `setLiquidImpermeable = false`.
- **Visuals**: 47-state 8-bit blob auto-connecting KAnim (`oniutils_semipermeabletile_kanim`) generated from `1z.jpeg` + `sc2.jpeg` with a seamless translucent cyan membrane so overlapping liquids remain clearly visible. Straight rows, vertical walls, crosses, and `2×2+` regions merge cleanly without interior seam rivets.
- **Gas-liquid isolation**: liquids inside a semi-permeable tile are strictly excluded from all open-world gas-liquid direct reactions and submerged gas-vent absorption.
- **Direct liquid capture**: Electrolyzers (scanning their `2`-wide footprint), Generators (`FallingWater.AddParticle`), Exhaust vents, and direct world-emitting `ElementConverter` buildings preferentially deposit liquid directly into a compatible semi-permeable tile (vacuum, gas, or matching liquid) directly underneath them.
- **Notes**: chemical reaction ticks suppress emission redirection so open-world reaction byproducts are never pulled into underlying semi-permeable tiles. In debug mode (`DebugHandler.enabled`), any `Cl2 + NaOH(aq)` reaction near a semi-permeable tile logs `[Oni-Utils][SemiPermDebug]` diagnostics.

### Gypsum Medical Cast (`石膏固定`)

Adds automatic **Gypsum (`石膏`)** cast healing for injured Duplicants (`GypsumMedicalPatch.cs`):

- Whenever a Duplicant drops below max HP and at least **`5 kg` of Gypsum** exists on the colony, an automated medical fetch chore requests **another Duplicant** (never self, never Auto-Sweeper) to deliver `5 kg` Gypsum.
- Upon delivery, the patient receives **`石膏固定` (`OniUtils_GypsumCast`)**: **`+50%` HP recovery speed** for up to `3` cycles (`1,800 s`), automatically removed once fully healed.

---

## 6. Debug Tools & Live Hot-Patch Bridge

### Debug-Mode Farm Plot Plant Selector

In native debug mode (`DebugHandler.enabled`), selecting a **Planter Box**, **Farm Tile**, or **Hydroponic Farm** opens a docked UI (`DebugPlotPlantPanel.cs`) to:

- Instantly plant or replace any compatible crop (ignoring seed inventory and resource discovery).
- Set the current plant to mature immediately.
- Clear the plot without dropping stored fertilizer or piped liquid.

### Debug-Mode Duplicant Sickness Panel

In native debug mode (`DebugHandler.enabled`), selecting a **living Duplicant** opens a docked UI (`DebugDupeSicknessPanel.cs`) next to the Details Screen to:

- Toggle-infect or immediately cure any sickness registered in `Db.Get().Sicknesses` (automatically clears matching recovery antibodies when infecting).
- Advance all active sicknesses by **`+0.25` cycle** (`150 s`), refreshing progressive Slimelung and Zombie Spores effects (and triggering cycle-4 zombification) immediately even while paused.
- **Cure All** active sicknesses in one click.
- **Set Bladder to `99%`** (`膀胱 → 99%（当前 XX%）`) in one click (automatically disabled on units without a Bladder amount).
- **Set Calories to `200 kcal`** (`卡路里 → 200 千卡（当前 XXXX）`) in one click (automatically disabled on units without Calories, such as Bionics).
- Includes the debug-only custom sickness **`尿频` (`OniUtils_FrequentUrination`)** (`FrequentUrinationSickness.cs`): zero natural infection vectors; sets Bladder to **`99%`** every **`30 s`** of game simulation time (default duration `3` cycles, non-lethal).

### Loopback Debug HTTP Bridge & Hot-Patch Loader

Toggleable in **Main Menu → Mods → `Oni-Utils` → 选项** (`本地调试与热补丁接口`, default **ON**), this built-in development framework (`DebugBridgeServer.cs`, `DebugBridgeEndpoints.cs`, `HotPatchManager.cs`) enables live inspection and zero-restart iteration:

- **Loopback-only HTTP/1.1 server**: binds strictly to `127.0.0.1` (default port `18765`, automatic `+10` fallback), marshals requests onto Unity's main thread (works on MainMenu and while paused), and writes a BOM-free `debug_server.json` discovery file in `mods/config/Oni-Utils/`.
- **Built-in endpoints**:
  - Core & diagnostics: `/health`, `/routes`, `/debug/probe`, `/config` (`GET`/`POST`), `/logs`
  - Live game & algorithms: `/game/worlds`, `/game/dupes`, `/game/chores`, `/smart-priority/state` (incl. `activeShortages`)
  - Routing telemetry & live tuning: `/routing/state`, `/routing/params` (`GET`/`POST`), `/routing/decisions`, `/routing/recall-debug`, `/routing/reset-stats`
  - Dynamic hot-patching: `/hotpatch/list`, `/hotpatch/load`, `/hotpatch/reload`, `/hotpatch/unload`
- **In-memory Harmony hot-patch loader** (`IOniUtilsHotPatch`): loads `.dll` (+ `.pdb`) bytes from memory with per-module Harmony IDs, custom debug routes, `Update`/`Sim200ms`/`Sim1000ms` hooks, cross-reload KV state, and atomic rollback on failure.
- **CLI helpers**: `tools/inspect_routing.py` (live routing telemetry snapshot) and `tools/test_debug_bridge.py` (end-to-end automated verification against `tools/hotpatch_test/`).

---

## Building & Installation

Requires the .NET SDK supporting `net48` and a local Oxygen Not Included installation.

```bash
dotnet build Oni-Utils.csproj
```

The `DeployToONI` MSBuild target automatically copies:
- `Oni-Utils.dll`
- `mod.yaml` and `mod_info.yaml`
- `anim/**/*` (8 spliced extended-bridge KAnim packages + `oniutils_germfilter`, `oniutils_distiller`, `oniutils_condenser`, `oniutils_crucible`, `oniutils_coldstorage`, `oniutils_semipermeabletile`, and 27 `oniutils_solid_*` element sprite packs)

into:

```text
~/.config/unity3d/Klei/Oxygen Not Included/mods/Dev/Oni-Utils/
```

To regenerate the custom KAnim assets from source artwork / your local ONI installation (requires Python 3, `Pillow`, and `numpy`):

```bash
python3 tools/generate_bridge_kanims.py
python3 tools/generate_germfilter_kanim.py
python3 tools/generate_distiller_kanim.py
python3 tools/generate_condenser_kanim.py
python3 tools/generate_crucible_kanim.py
python3 tools/generate_coldstorage_kanim.py
python3 tools/generate_solid_kanims.py
python3 tools/generate_semipermeable_tile_kanim.py
```

> **Note:** After adding or modifying files under `anim/`, perform a **full game restart** so `KMod.Mod.LoadAnimation()` rescans the custom KAnims.

---

## Project Structure

```text
Oni-Utils/
├── Oni-Utils.csproj                  # Build & auto-deploy configuration (net48)
├── mod.yaml / mod_info.yaml          # ONI mod metadata
├── ModMain.cs                        # Entry point, string registration, font hints, global cleanup
├── ModConfig.cs                      # Persistent JSON configuration (mods/config/Oni-Utils/config.json)
├── ModOptionsScreen.cs               # Main Menu -> Mods "选项" button & modal options dialog
├── ExtendedConduitBridges.cs         # 2/3/4/5-span liquid & gas bridge building configs
├── ConduitPathwayOverlayPatch.cs     # Pathway BFS, dimming, flow chevrons, sticky lock & X protection
├── PowerDensityOverlayMode.cs        # Spatial power density heatmap (F2)
├── CircuitPowerAnalyzer.cs           # Circuit & recursive transformer-penetration analysis
├── CircuitPowerChartPanel.cs         # Draggable/collapsible ONI-styled circuit stats UI
├── CircuitPowerOverlayView.cs        # Full-map brackets, wattage pills & off-screen arrows
├── WireNetworkHighlight.cs           # Directly-connected wire trace (F2)
├── WireRebuildPanel.cs               # Custom ONI-styled wire rebuild panel (type conversion, materials, bulk actions)
├── WireInPlaceUpgradeManager.cs      # In-place blueprint overlay/replacement, connection preservation & swap hooks
├── PowerTinkerByEnergyPatch.cs       # Energy-based Engie's Tune-Up (PowerTinker) consumption & tooltip
├── SteamTurbinePressurePatch.cs      # Ideal-gas partial pressure (kPa) Steam Turbine thresholds & UI
├── PriorityStatsAnalyzer.cs          # Active-asteroid priority breakdown analyzer
├── PriorityStatsPanel.cs             # Priority stats UI, +/-1 shift & Sort toggle
├── PriorityOverlayView.cs            # Priority highlights, edge arrows & DAG rendering
├── PrioritySortController.cs         # Sort mode input, Ctrl grouping & drag handling
├── PriorityDagManager.cs             # Quotient DAG logic, save persistence & continuity lease
├── PriorityManagementPatches.cs      # Overlay/input hooks for Priority & Power panels
├── SmartPrioritySolver.cs            # Per-asteroid smart priority solver, Sweep scan & shortage detection
├── SmartPriorityManager.cs           # Dynamic takeover persistence, tick loop & native shortage notifier
├── SmartPriorityUI.cs                # World-divider controls, locked UI graying & lock tooltips
├── SmartChoreRouter.cs               # Continuous utility scoring, craft-chain reservations, recall & local pickup
├── DebugBridgeServer.cs              # Loopback HTTP/1.1 debug server, main-thread dispatcher & log ring
├── DebugBridgeEndpoints.cs           # Built-in /health, /game/*, /smart-priority/*, /routing/* & /hotpatch/* routes
├── HotPatchManager.cs                # In-memory Harmony hot-patch loader with atomic rollback
├── FetchDroneBuildSupplyPatch.cs     # Blocks Flydo from construction supply
├── FetchDroneMaxPriorityPatch.cs     # Blocks Flydo from priority >= 7 errands (+ mid-task interrupt)
├── TransferArmNoMinionPickupPatch.cs # Auto-Sweeper/device floor-debris block + Germ Sensor threshold hook
├── TransferArmBottleHaulingPatch.cs  # Auto-Sweeper hauling for liquid/gas bottles (excl. conveyor rails)
├── BulkMoveSimilarPatch.cs           # Bulk Move-To button, vanilla bugfix & parallel hauling
├── DefaultPriorityPatch.cs           # Default priority 7 (+ preserve > 7 on Enable/Disable)
├── MopUnlimitedPatch.cs              # Unlimited MopTool liquid threshold
├── FoodInfoCardTintPatch.cs          # Food card tinting (+ Better Info Cards compatibility)
├── InsulationTileTintPatch.cs        # Ceramic (sky blue) & Insulation (dark green) tile tinting
├── MetalRefineryGraphitePatch.cs     # 100 kg Refined Carbon -> 1 kg Graphite + 99 kg Coal
├── RocketEngineBuildMenuPatch.cs     # Standalone cluster engines in Rocketry menu + null guards
├── CorpseDeconstructablePatch.cs     # Move & deconstruct dead Duplicant (30 kg Meat) / Bionic (30 kg Steel) corpses
├── CorpseConveyablePatch.cs          # Conveyor Loader corpse tag, living-dupe guards & unmanned MilkPress recipe
├── CorpseGermBreederPatch.cs       # Organic corpse biological germ breeding, saturation overflow & fossilization
├── GermFilterBuilding.cs             # 3x3 three-buffer Germ Filter (滤菌器): Water/Dry/Germs -> SlimeMold
├── PrintingPodBiasPatch.cs           # Printing Pod bias selector, strict discovery & cycle-scaled rarity
├── TelepadLogicPatch.cs              # Printing Pod logic I/O (ready green signal & rising-edge auto-print)
├── DebugPlotPlantPanel.cs            # Debug-mode docked UI to set/mature/clear crops on farm plots
├── DebugDupeSicknessPanel.cs         # Debug-mode docked UI to infect, advance (+0.25 cycle), cure all, or set Bladder to 99%
├── FrequentUrinationSickness.cs      # Debug-only "尿频" sickness (no natural vector; Bladder -> 99% every 30 s)
├── MinionAttackAndFleePatch.cs       # Attack Duplicants/Bionics, flee all others, suppress Mourning
├── GeoTunerOverpressurePatch.cs      # Scale geyser maxPressure proportionally with GeoTuner output
├── BuildToolRectFillPatch.cs         # Shift + Drag rectangular fill build with native drag box & batched FX
├── WorkerPendingCompletionFixPatch.cs # Fixes vanilla MultitoolController/StandardWorker 10 s PendingCompletion freeze
├── AutoDigEntombedPatch.cs           # Auto-places matching-priority tile digs on entombed buildings
├── DiseaseOverlayEnhanced.cs         # All-source Disease Overlay (F9) with native multi-select legend filters
├── DiseaseSensorEnhancedPatch.cs     # Radius-6 LOS circular Germ Sensor & strictest-threshold pickup block
├── RadiationLightEnhancedPatch.cs    # 4-way mountable Radiation Lamp with 4-layer concentric Constant emitters
├── SlimeSicknessEnhancedPatch.cs     # 10-cycle Slimelung with progressive BreathMax/O2-pressure penalties & safeguards
├── FoodSicknessEnhancedPatch.cs      # Enhanced Food Poisoning: 3× interrupting VomitChore (300k germs), +100% toilet germs, +20% kcal & Grisly Meal
├── ZombieSicknessEnhancedPatch.cs    # Reworked Zombie Spores: 3-cycle 0%→-100% debuff, hostile zombification, punch FX, kill-to-zombie & compact tooltips
├── StarvationPenaltyPatch.cs         # Starvation Attribute Penalty (< 1000 kcal, 25% floor, negative/stack guards)
├── DoubleBedroomPatch.cs             # Double Bedroom room type, compatible co-sleep Morale & inverted stamina recovery
├── FlexScheduleManager.cs            # Per-world Flex Schedule solver, ChoreConsumerState & RecreationTimeMonitor hooks
├── FlexScheduleUI.cs                 # ScheduleScreen toggles, edit lock & compact native ScheduleScreenEntry cards
├── MourningReworkPatch.cs            # Corpse LOS Mourning discovery, rest-time room contagion & per-corpse dedup
├── DeathCauseFixPatch.cs             # Accurate Hit-Point death cause tracking & resolution (incl. acid/base corrosion)
├── SpecialTraitsPatch.cs             # 11 isolated special Duplicant traits, PicaEatChore & effects
├── ResetSkillsStationSpecialTraitPatch.cs # Skill Scrubber "改变特殊特性" toggle (2x power/time reroll)
├── ChemistryTickLock.cs              # Shared per-frame cell lock, reservation ledger & 3 s post-load reaction grace period
├── SulfurChemistryElements.cs        # Gas/liquid/solid SO2, SO3, Sulfurous Acid & Sulfuric Acid element registration
├── SulfurChemistryReactions.cs       # 1 s contact reactions, SO3 hydration, H2SO4 decomp & excess-liquid merge logic
├── SulfurChemistryHazards.cs         # SO2/SO3 irritation, 3x3 Sulfuric Acid damage (1 kg/HP) & submerged vent absorption
├── BurnerReworkPatch.cs              # Dual-fuel 800 W Burner (wood / sulfur) with O2 gas input & recipe selector
├── ChlorAlkaliElements.cs            # Chlorine Water, HCl (x4), NaOH (x4), Na2SO4 (x3) & Na2SO3 (x3) elements
├── ChlorAlkaliReactions.cs           # Sterilization, gas-liquid reactions, neutralization, boiling & Na2SO3 oxidation
├── ChlorAlkaliHazards.cs             # HCl irritation & corrosive liquid damage (1 kg/HP) / death causes
├── ChlorAlkaliBuildings.cs           # Aerosol Scrubber (25 recipes), dual-input Electrolyzer (Hydra-safe, 3× Brine) & NaOH dissolution
├── AcidCorrosionPatch.cs             # H2SO4/HCl/NaOH(aq) metal corrosion (4 HP/s buildings, 4%/s tiles/debris, 0 HP destroy) & H2 emission
├── CalciumCarbonateElements.cs       # CaO (x3), Ca(OH)2, Na2CO3(aq), Na2CO3 Ice, Na2CO3 (x3), CaCl2 (x3), Gypsum (x3), WoodAsh & LeadAcidElectrode
├── CalciumCarbonateReactions.cs      # Calcination, carbonation, solid-gas, acid-carbonate & debris contact reactions
├── CalciumCarbonateBuildings.cs      # Dynamic-power Kiln (gas pipe + rust/wood recipes), Contactor (16 recipes), soda-lime glass, Steel CaO, Gypsum materials
├── GeneratorSulfurEmissionsPatch.cs  # Coal / Natural Gas / Petroleum generator SO2 emissions
├── LeadAcidBatteryBuilding.cs        # Lead-Acid Smart Battery (Copper/LeadAcidElectrode/SulfuricAcid, -65% leak, +1000% capacity), CraftingTable electrode recipe & liquid material selector hook
├── NitrogenChemistryElements.cs      # SuspendedDirtyWater, Urea (x3), NH3 (x3), NH3(aq)/Ice, (NH4)2SO4 (x3) & NH4Cl (x3)
├── NitrogenChemistryReactions.cs     # Waste boil, NH3 absorption/decomp, NH4Cl reversible reaction, acid/base & debris reactions
├── NitrogenChemistryBuildings.cs     # CraftingTable Urea fertilizer & Contactor Urea/ammonium salt displacement recipes
├── SuspendedDirtyWaterPatch.cs       # Toilet/pee waste redirect + WaterPurifier & FertilizerMaker compatibility
├── CyanideChemistryElements.cs       # HCN (x3) & NaCN (x3) element registration
├── CyanideChemistryHazards.cs        # 7x7 wall/liquid-blocked BFS lethal HCN exposure (!! alert, +300% breath drain/max loss, 1s death)
├── CyanideChemistryReactions.cs      # HCN(g) + NaOH(aq) -> NaCN(s) + Water
├── CyanideChemistryBuildings.cs      # Molecular Forge HCN bottle recipe, GoldAmalgam -80% nerf & MetalRefinery NaCN leaching
├── ArgonElements.cs                  # Debug-only inert noble gas Argon (x3; molarMass = 250 sinks below all gases)
├── CustomSolidTexturesPatch.cs       # Binds all 27 custom solid element KAnim sprite packs
├── CustomElementCodexFixPatch.cs     # Resolves Codex links on custom element debris/bottles via numeric SimHashes ID
├── SemiPermeableTile.cs              # Liquid-permeable, gas-impermeable tile (47-state auto-connect, isolation & liquid capture)
├── DistillerBuilding.cs              # Adjustable 320–4096 W Distiller (10 kg chunked bath, +18 K boil cap, germ-free gas, +350 °C overheat)
├── CondenserBuilding.cs              # Unpowered Condenser (100 kg coolant buffer, 10 kg/s passthrough, 1 kg gas, +350 °C overheat)
├── CrucibleBuilding.cs               # 800 W Crucible (solid conduit in, liquid conduit out, halts on blocked output)
├── ColdStorageBuilding.cs            # 3x3 50 t passive Cold Storage (200 kg coolant, 45× ForceConduction heat exchange, bottles, 5 kg gas atmosphere, Automatable toggle, sealed sweeper access)
├── GypsumMedicalPatch.cs             # Auto-delivered 5 kg Gypsum cast (+50% HP recovery while injured)
├── tools/
│   ├── generate_bridge_kanims.py     # Splices vanilla bridge art into 8 custom KAnim packages
│   ├── generate_germfilter_kanim.py  # Cutouts & BILD/ANIM generator for oniutils_germfilter (body/place/ui)
│   ├── generate_distiller_kanim.py   # Homography-stabilized 240-frame blue-key KAnim & auto-edge blueprint generator for oniutils_distiller
│   ├── generate_condenser_kanim.py   # Homography-stabilized 240-frame fringe-keyed KAnim & auto-edge blueprint generator for oniutils_condenser
│   ├── generate_crucible_kanim.py    # 240-frame animated KAnim & blueprint generator for oniutils_crucible
│   ├── generate_coldstorage_kanim.py # Animated door-swing & twitch KAnim generator for oniutils_coldstorage
│   ├── generate_solid_kanims.py      # Cutouts & BILD/ANIM generator for custom solid elements (SS.jpeg / SS2.jpeg)
│   ├── generate_semipermeable_tile_kanim.py # 47-state 8-bit blob auto-connecting KAnim generator for oniutils_semipermeabletile
│   ├── generate_thermal_kanims.py    # Legacy static KAnim generator for oniutils_distiller & oniutils_condenser
│   ├── inspect_routing.py            # Live HTTP telemetry inspector for SmartChoreRouter
│   ├── test_debug_bridge.py          # Automated verification suite for the loopback debug bridge & hot-patcher
│   └── hotpatch_test/                # Sample V1/V2/Broken hot-patch modules for verification
├── anim/assets/                      # Generated bridge (span 2..5), germfilter, distiller, condenser, crucible, coldstorage, semipermeabletile & 27 solid KAnim packages
└── docs/images/                      # Annotated README screenshots & solids/ icon sheet
```

---

## Optional Future Screenshots

All core features are now illustrated above. The only extra visual comparisons not yet captured separately are:

| Suggested Filename | What to Capture |
| --- | --- |
| `food_card_tinting_tiers.png` | Side-by-side comparison showing yellow/red/green food cards in addition to the deep-blue Deep Freeze + Sterilizing cards. |
| `priority_ctrl_group.png` | Priority `Sort` mode showing a `Ctrl`-grouped unordered task cluster participating in DAG edges as a single unit. |
| `wire_connected_trace.png` | Power Overlay with a wire selected: breathing dash-dot trace across mixed wire types, a joint plate and a switch, stopping at a transformer; plus the custom `电线批量重建` panel showing material chips and the `重建全部相连 (N)` button. |
| `insulated_tile_superinsulator.png` | Dark green Insulation (`SuperInsulator`) insulated tiles next to sky-blue Ceramic and vanilla rock tiles. |
