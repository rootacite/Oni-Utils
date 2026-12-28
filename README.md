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
  - [Bulk Move-To Similar Items & Parallel Hauling](#bulk-move-to-similar-items--parallel-hauling)
- [5. Visual, UI & Building QoL Tweaks](#5-visual-ui--building-qol-tweaks)
  - [Default Player Command Priority = 7](#default-player-command-priority--7)
  - [Unlimited Mop Tool](#unlimited-mop-tool)
  - [Food Info Card Preservation Coloring](#food-info-card-preservation-coloring)
  - [Insulated Tile Material Tinting](#insulated-tile-material-tinting)
  - [Metal Refinery Graphite Recipe](#metal-refinery-graphite-recipe)
  - [Standalone Cluster Rocket Engines](#standalone-cluster-rocket-engines)
  - [Deconstructable Duplicant & Bionic Corpses](#deconstructable-duplicant--bionic-corpses)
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
| **Conduits** | Extended 2/3/4/5-span liquid & gas bridges with spliced KAnims | `ExtendedConduitBridges.cs`, `tools/generate_bridge_kanims.py`, `anim/` |
| **Conduits** | Pathway isolation, pass-through BFS, dimming & flow chevrons | `ConduitPathwayOverlayPatch.cs` |
| **Conduits** | Sticky single-pathway lock + pathway-scoped `X` deconstruction & Empty Pipe | `ConduitPathwayOverlayPatch.cs` |
| **Power (`F2`)** | Spatial power density heatmap inside Power Overlay | `PowerDensityOverlayMode.cs` |
| **Power (`F2`)** | Draggable, collapsible circuit stats panel with recursive transformer penetration & map tracking | `CircuitPowerAnalyzer.cs`, `CircuitPowerChartPanel.cs`, `CircuitPowerOverlayView.cs` |
| **Power (`F2`)** | Breathing dash-dot highlight of every part directly wired to the selected wire (color-coded by wire type) + custom ONI-styled rebuild panel with in-place construction, material change & wire-type conversion | `WireNetworkHighlight.cs`, `WireRebuildPanel.cs`, `WireInPlaceUpgradeManager.cs` |
| **Power** | Converts Engie's Tune-Up (`PowerTinker`) from wall-clock cycles to an energy budget (duration × buffed wattage; idle generators never decay) | `PowerTinkerByEnergyPatch.cs` |
| **Power** | Replaces Steam Turbine temperature limits (`125°C` / `200°C`) with ideal-gas partial pressure thresholds (`1000 kPa` / `3200 kPa`) and kPa UI tooltips (toggleable in Mod Options) | `SteamTurbinePressurePatch.cs`, `ModConfig.cs`, `ModOptionsScreen.cs` |
| **Priorities (`P`)** | Per-world priority stats, `+/-1` global shift, tracking & off-screen arrows | `PriorityStatsAnalyzer.cs`, `PriorityStatsPanel.cs`, `PriorityOverlayView.cs` |
| **Priorities (`P`)** | `Sort` mode (`Double-tap P` / `Shift+P`) DAG sequencing, WCC dynamic colors, Ctrl grouping, save persistence & duplicant continuity | `PriorityDagManager.cs`, `PrioritySortController.cs`, `PriorityManagementPatches.cs` |
| **Priorities (`L`)** | Per-asteroid one-shot `智能设置` & 3 s `动态接管` (live attributes/buffs, active-facility quotas, Sweep recognition, non-interruption shield, grayed-out locked UI, native `NotificationType.Neutral` staffing shortage alerts) | `SmartPrioritySolver.cs`, `SmartPriorityManager.cs`, `SmartPriorityUI.cs` |
| **Routing** | Smart Chore Routing (`ChoreConsumer.ChooseChore` continuous utility scoring + craft-chain stickiness, 6 s soft target reservations, safe empty-handed recall, local material pickup & strict off-duty schedule respect; toggleable in Mod Options) | `SmartChoreRouter.cs` |
| **Logistics** | Flydo forbidden from construction supply AND priority `>= 7` errands | `FetchDroneBuildSupplyPatch.cs`, `FetchDroneMaxPriorityPatch.cs` |
| **Logistics** | Checkbox to forbid duplicants from picking up floor debris around Auto-Sweepers, Automatic Dispensers, Conveyor Chutes & Sweepy Docks (also hosts Germ Sensor threshold pickup blocking) | `TransferArmNoMinionPickupPatch.cs` |
| **Logistics** | Bulk Move-To button for matching items + parallel multi-duplicant hauling | `BulkMoveSimilarPatch.cs` |
| **QoL** | Default player command priority raised from `5` to `7` (`Enable/Disable` preserves `> 7`) | `DefaultPriorityPatch.cs` |
| **QoL** | Removes the "too much liquid" restriction on `MopTool` | `MopUnlimitedPatch.cs` |
| **Visuals** | Food hover card tinting by refrigeration + atmosphere (Better Info Cards compatible) | `FoodInfoCardTintPatch.cs` |
| **Visuals** | Ceramic insulated tiles tinted sky blue; Insulation tiles tinted dark green | `InsulationTileTintPatch.cs` |
| **Industry** | Metal Refinery recipe: `100 kg Refined Carbon -> 1 kg Graphite + 99 kg Coal` | `MetalRefineryGraphitePatch.cs` |
| **Rocketry** | Spaced Out! cluster engines exposed in Rocketry menu & buildable without a LaunchPad | `RocketEngineBuildMenuPatch.cs` |
| **QoL** | Dead Duplicant/Bionic corpses can be moved (`Move To`) and deconstructed (`[X]`) into `30 kg` Meat or `30 kg` Steel | `CorpseDeconstructablePatch.cs` |
| **QoL** | Living Duplicants/Bionics can be targeted with Attack (`[T]` / menu); victim flees all other Duplicants, dies directly without incapacitation, and triggers no Mourning buff | `MinionAttackAndFleePatch.cs` |
| **QoL** | GeoTuner scales target geyser's overpressure limit (`maxPressure`) by the same percentage as its output boost | `GeoTunerOverpressurePatch.cs` |
| **QoL** | Printing Pod bias selector (`None`, `Duplicant` with optional profession/archetype targeting, `Critter`, `Metals & Manufactured`, `Non-metallic Minerals`, `Organics`): strictly discovered, deduplicated across 4 slots, rarity scales up to `75%` at cycle `1000`; plus automation I/O (output green when ready, rising-edge input auto-prints one random deliverable) | `PrintingPodBiasPatch.cs`, `TelepadLogicPatch.cs` |
| **Bio / Industry** | Organic Duplicant corpses breed biological germs with saturation overflow (`4.5B` lifetime cap → `30 kg` Fossil, ~35 cycles for 2 Duplicants); paired 3×3 three-buffer **Germ Filter (`滤菌器`)** extracts `5%` dry matter & `>= 25k/kg` biological germs (`20 kg` Water / `10 kg` Dry / `150M` Germs buffers; crafts SlimeMold at up to `1500 g/s` even without liquid input, dropping `1 kg` chunks) | `CorpseGermBreederPatch.cs`, `GermFilterBuilding.cs`, `tools/generate_germfilter_kanim.py`, `anim/` |
| **Building QoL** | `Shift + Drag` rectangular fill building (`BuildTool`, leaves pipes/wires straight-line drag untouched) with native drag box, valid/invalid tint, rotation update & batched audio | `BuildToolRectFillPatch.cs` |
| **Bugfix** | Fixes the vanilla `MultitoolController` / `StandardWorker` 10-second `PendingCompletion` freeze when high-skill duplicants finish fast workables (e.g. lit tiles) before `pre` ends | `WorkerPendingCompletionFixPatch.cs` |
| **QoL** | Automatically places tile dig errands on solid material entombing completed buildings, matching the building's priority and respecting manual cancellations | `AutoDigEntombedPatch.cs` |
| **Disease (`F9`)** | Enhanced Disease Overlay tints any cell carrying germs on gas, liquid, solid tiles, buildings, debris, plants, critters/dupes, or conduits/rails (`alpha 0.30–0.96`), with native multi-select source filter checkboxes in the legend panel (pipes/rails OFF by default) | `DiseaseOverlayEnhanced.cs` |
| **Disease / Auto** | Germ Sensor expanded to a radius-6 circular Auto-Sweeper-style LOS range scanning open-space/room germ sources (excludes pipes & rails); forbids Duplicants from picking up floor debris/bottles exceeding the sensor's threshold (strictest minimum when ranges overlap) | `DiseaseSensorEnhancedPatch.cs`, `TransferArmNoMinionPickupPatch.cs` |
| **Radiation** | Radiation Lamp supports 4-way mounting (`R360` left/right/ceiling/floor with foundation monitoring), 4-layer concentric persistent `Constant` emitters (`rx=ry=16`, angles `90°/120°/150°/180°`, rads `96/48/24/12`) for flicker-free exponential spill outside the `±45°` cone, and an unoccluded radius-16 semicircle build/selection range preview | `RadiationLightEnhancedPatch.cs` |
| **Disease** | Enhanced Slimelung (`10`-cycle self-cure): progressive `-16 / cycle` `BreathMax` (hits `0` at `6.25` cycles without Swimming; suffocates even inside oxygen/Atmo Suits) and `+200 g / cycle` minimum breathable O₂ pressure, with proportional breath/suffocation thresholds and CPR guard | `SlimeSicknessEnhancedPatch.cs` |
| **Disease** | Enhanced Food Poisoning (non-lethal `1.7` cycles): Poisson random `VomitChore` (avg `3` times/sickness; `300,000` Food Poisoning germs/vomit; interrupts work/sleep/eating, defers during Transit Tubes & uninterruptible states and fires on exit), `+100%` toilet germ output, `+20%` calorie burn (`-200 kcal/cycle`), and all meals downgraded to `Grisly Meal` (`-1` Morale) | `FoodSicknessEnhancedPatch.cs` |
| **Disease** | Reworked Zombie Spores: cycles `1–3` apply progressive `0% → -100%` percentage debuffs across all 11 attributes (vanilla `SerumVial` cure preserved); cycle `4` transforms Duplicants into irreversible hostile `OniUtils_ZombieDuplicant` creatures (`50%` living stats, `< 32`-tile LOS targeting of uninfected colonists, punch attack + hit FX, instant kill-to-zombie conversion, continuous spore spraying) + compact sickness tooltips | `ZombieSicknessEnhancedPatch.cs` |
| **Survival** | Starvation Attribute Penalty (`饥饿虚弱`): below `1000 kcal`, scales positive skill attributes by `Clamp(calories / 1000, 0.25, 1.0)` with safe negative-stat & multiplier-stacking guards (skips Bionics) | `StarvationPenaltyPatch.cs` |
| **Rooms** | Double Bedroom (`双人卧室`): exactly 2 Comfy Beds + `PrivateBedroom` constraints; `+2` base Morale, `+2` extra companion Morale (`1.5` cycles, non-stacking, locked partner ref) after `1` schedule block (`25 s`) of compatible (`M↔F` / `NB↔NB`) co-sleeping, with inverted stamina recovery (`BedroomStamina` solo / `LuxuryBarracksStamina` when qualifying) | `DoubleBedroomPatch.cs` |
| **Schedule** | Flex Schedule (`弹性工作制`): per-asteroid hourly scheduling for standard Duplicants (skips Bionics, preserves vanilla schedules untouched) with sleep/downtime debounce, rate-aware bladder threshold (`80%` normal / `60%` accelerated), stress threshold (`>= 60%`), staggered daily showers, role staggering (priority-weighted), Double Bedroom roommate sync (`优先保士气` / `优先保排班`), `ChoreConsumerState.scheduleBlock` & `RecreationTimeMonitor` hooks, and compact native `ScheduleScreenEntry` UI | `FlexScheduleManager.cs`, `FlexScheduleUI.cs` |
| **Debug / Dev** | In native debug mode (`DebugHandler.enabled`), selecting a Planter Box, Farm Tile, or Hydroponic Farm opens a docked UI to instantly plant/replace any compatible crop (ignoring seed inventory & discovery), set mature, or clear without dropping stored fertilizer/liquid | `DebugPlotPlantPanel.cs` |
| **Debug / Dev** | In native debug mode (`DebugHandler.enabled`), selecting a living Duplicant opens a docked UI to toggle-infect/cure any registered sickness (auto-clearing antibodies), advance active sickness progress by `+0.25` cycle, or cure all at once | `DebugDupeSicknessPanel.cs` |
| **Debug / Dev** | Local loopback (`127.0.0.1`) HTTP/1.1 debug bridge & dynamic in-memory Harmony hot-patch loader with atomic rollback (toggleable in Mod Options) | `DebugBridgeServer.cs`, `DebugBridgeEndpoints.cs`, `HotPatchManager.cs` |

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
- **Scroll-wheel protection**: zooming while the pointer is over the stats panel is consumed so the camera doesn't jump.
- The legacy top-left `Oni-Utils` button was removed for a cleaner HUD.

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
    - **Wire tiles** (`ReplacementWire`) and **joint plates** (`ReplacementTile`) use ONI's native replacement-tile flow: the old part stays active until the blueprint completes; the blueprint copies the old wire's directional `Connections` (`KAnimGraphTileVisualizer.Connections | electricalConduitSystem.GetConnections(cell, false)`), so rebuilt/upgraded wires keep their exact connectivity instead of becoming isolated nodes. Joint plates also preserve orientation and wait for `SimCellOccupier` cell clearing before placing the new plate (fixing joint plates vanishing on rebuild).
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

### Bulk Move-To Similar Items & Parallel Hauling

Adds a native **`ISidescreenButtonControl` button** (`批量搬运`) on `MovePickupablePlacer`:

- Copies an existing Move-To order to **all matching items on the current world**.
- **Fixes the vanilla `"Unreachable / Cannot Pick Up"` bug** (`MovePickupableChore.States.IsDeliveryComplete` stale precondition) that previously broke bulk-created haul orders.
- **Parallel multi-duplicant dispatch**: spawns parallel move chores scaled to `Clamp(liveMinions + 4, 8, 32)` so large stacks (e.g. 100+ water bottles) get hauled by the whole colony instead of one lone duplicant.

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
- Includes a `CodexEntryGenerator.GenerateDLC1RocketryEntries` transpiler to prevent duplicate-key crashes.
- Includes targeted null-`CraftInterface` guards across `RocketModuleCluster`, `ReorderableBuilding`, `RocketEngineCluster`, `RocketLaunchConditionVisualizerEffect`, `RocketSimpleInfoPanel`, `LaunchButtonSideScreen`, `RocketInteriorSectionSideScreen`, `LaunchableRocketCluster`, and `RocketHeightLimit` so standalone engines never throw `NullReferenceException` (including when opening the Change Module / Material screen).

![Standalone Cluster Rocket Engines](docs/images/rocket_engines_menu.png)

### Deconstructable Duplicant & Bionic Corpses

Adds a `CorpseDeconstructable` component to `BaseMinionConfig.BaseMinion` (`CorpseDeconstructablePatch.cs`) so dead duplicants and bionics can be reclaimed via the native **Deconstruct (`[X]`)** tool or the corpse's side menu button:

- **Yields**:
  - Standard Duplicant corpse → **`30 kg` Meat** (`MeatConfig.ID`)
  - Bionic Duplicant corpse → **`30 kg` Steel** (`SimHashes.Steel`)
- **Movable corpses**: attaches native `Movable` with `tagRequiredForMove = GameTags.Corpse` so dead Duplicants and Bionics show the **Move To (`搬运至`)** command (and support `[C]` cancel), while living duplicants and stored/buried corpses remain unaffected.
- **Safety guards**: strictly ignores living duplicants and corpses currently carried or stored (`GameTags.Stored`, e.g., inside a Grave); auto-cancels the deconstruct errand if the corpse gets picked up for burial or hauling.
- **Tool & overlay integration**: works with `DeconstructTool` (`[X]`) and `CancelTool` (`[C]`) when the `Buildings` / `ALL` filter is active (so wiring/plumbing overlays won't accidentally target corpses), honors priority settings, persists marked state across saves, and supports `InstantBuildMode`.
- **Feedback**: displays `PendingDeconstruction`, plays the small deconstruction sound safely, applies standard falling debris velocity, and spawns a `PopFX` label for the recovered Meat/Steel.

### Attackable Duplicants & Bionics (Flee All + No Mourning)

Completes the resource-recycling loop with `CorpseDeconstructablePatch.cs` (`MinionAttackAndFleePatch.cs`):

- **Player-targetable Duplicants & Bionics**: living Duplicants/Bionics can be marked via the **Attack (`[T]`)** drag tool or the side-menu `Attack / Cancel Attack` button, and cancelled with `[C]` or the button.
- **Immediate mob response & direct kill**: marking refreshes every living Duplicant's `ThreatMonitor` on the same world so all eligible duplicants converge with `AttackChore`; when a targeted victim hits `0 HP`, `canBeIncapacitated` is bypassed so they go straight to `Deaths.Slain` instead of collapsing for rescue.
- **Smart multi-threat flee**: the targeted victim is forced out of `WillFight()` and runs a custom `FleeAllMinionsChore` that scores reachable tiles against **every other living Duplicant** on the same world (maximizing minimum distance + average distance, replanning when pursuers close within `3.5` tiles, and avoiding notification spam).
- **No Mourning buff**: `MinionHostileMarker` persists `SuppressMourning` through the dying animation and save/load; `MinionModifiers.OnDeath` skips granting `Mourning` to the colony when that victim dies. Normal accidental deaths still mourn as usual.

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

### Fast-Worker `PendingCompletion` Deadlock Fix

Fixes the vanilla ONI animation deadlock where high-skill duplicants (e.g. high Construction under Lit Workspace) finish a fast `Workable` before `MultitoolController.pre` completes its intro animation (`WorkerPendingCompletionFixPatch.cs`):

- **Root cause**: vanilla `MultitoolController` only listens for `GameHashes.WorkerPlayPostAnim` inside `loop` (not `pre`), leaving `StandardWorker` frozen in `State.PendingCompletion` playing a looping/idle animation until the 10-second safety timeout forces `CompleteWork()`.
- **Dual safeguard**: adds the missing `pre → pst` transition (and `loop`-entry check) in `MultitoolController.InitializeStates`, plus a `StandardWorker.Work` Prefix that forces `MultitoolController → pst` or clears non-synchronized `Loop`/`Paused` deadlocks after `0.25 s`, logging recoveries to the debug bridge (`/logs`).

### Auto-Dig Entombed Buildings

Automatically places tile dig errands (`Diggable.DiggableType.Tile`) on solid material entombing completed buildings (`AutoDigEntombedPatch.cs`):

- **Matches vanilla `Structure` semantics**: hooks `Structure.OnSpawn` and `Structure.OnSolidChanged` (not `EntombVulnerable`, which covers plants/creatures) and defers placement to `Game.LateUpdate` to avoid load-order duplicate `DigPlacer` races.
- **Priority matching & sync**: new dig orders inherit the entombed building's priority (highest priority when multiple entombed buildings overlap a cell). Changing an entombed building's priority (`Prioritizable.SetMasterPriority`) syncs existing dig errands on its entombed cells.
- **Safe boundaries & manual cancel memory**: skips foundations/doors (`Grid.Foundation`), undiggable elements (e.g. Neutronium), cells with `Constructable` blueprints, unrevealed fog-of-war cells, and cells that already have a `Diggable`. Manually canceling an auto-dig order (`CancellableDig.OnCancel`) suppresses re-placing it until the solid tile is cleared.

### Enhanced Disease Overlay (`F9`) & Native Source Filters

Replaces vanilla `SimDebugView` disease coloring (which ignores non-grid objects and hides `<= 100` germs) with a lock-free double-buffered per-cell aggregator (`DiseaseOverlayEnhanced.cs`):

- **All-source coverage** (refreshed every `0.25 s` only while `F9` is open): grid gas/liquid/natural solids, completed buildings/tiles/backwalls, loose/stored/carried `Pickupables`, plants/crops, duplicants/critters, and liquid/gas/solid conduits.
- **Crisp, clearly visible scaling**: switches the disease texture to `FilterMode.Point` and maps `log10(count)` from `alpha = 0.30` (visible even at `1` germ) up to `0.96` (`>= 1,000,000` germs), respecting fog-of-war and resolving mixed-germ cells by dominant type.
- **Native multi-select legend filters**: injects `isToggleInclusive` checkboxes into the top-right Disease legend (`气体`, `液体`, `自然方块`, `建筑与砖块`, `物品碎片`, `植物与生物` ON by default; `液体管道`, `气体管道`, `运输轨道` OFF by default). Prevents disabled rail items or critters from leaking back in via the `Pickupables` scan.

<p align="center">
  <img src="docs/images/disease_overlay_filters.png" alt="Enhanced Disease Overlay with all-source tinting and native legend checkboxes" width="100%" />
  <br /><sub>Enhanced Disease Overlay (F9): crisp per-cell germ tinting across sources &amp; native multi-select legend filters (pipes/rails OFF by default)</sub>
</p>

### Enhanced Germ Sensor (Circular LOS Range & Threshold Pickup Block)

Upgrades `LogicDiseaseSensor` (`DiseaseSensorEnhancedPatch.cs`) with three cohesive behaviors:

- **Radius-6 circular Auto-Sweeper-style range**: attaches a `RangeVisualizer` across preview, under-construction, and complete prefabs via `BuildingConfigManager.RegisterBuilding`, rendering a crisp `13×13` Euclidean radius-6 circle with `Grid.TestLineOfSight(..., Grid.IsSolidCell, blocking_tile_visible: true)` so solid tiles themselves are sensed without seeing through walls.
- **Open-space sensing & dominant-germ icon tint**: scans grid media, `Pickupables` linked lists, building surfaces + `Storage.items`, foundation tiles, plants, and duplicants/critters within visible cells (no vacuum freeze), tinting the sensor's `germs` symbol with the dominant germ detected. Intentionally excludes liquid/gas pipes and shipping rails so dedicated conduit/rail germ sensors keep their role.
- **Strict threshold pickup blocking**: publishes an immutable `cell -> min(threshold)` snapshot consumed by `TransferArmPickupRestrictManager` (`TransferArmNoMinionPickupPatch.cs`). Any floor debris or bottle (`storage == null`, non-`Creature`) inside range whose `DiseaseCount` strictly exceeds the threshold is forbidden to Duplicants (Auto-Sweepers, Sweepies, and stored items are unaffected); overlapping sensors apply the strictest (minimum) threshold. Adjusting the threshold slider immediately interrupts Duplicants heading to pick up now-blocked items.

<p align="center">
  <img src="docs/images/germ_sensor_los_range.png" alt="Enhanced Germ Sensor radius-6 circular Auto-Sweeper-style LOS range" width="100%" />
  <br /><sub>Enhanced Germ Sensor: radius-6 circular line-of-sight sensing boundary (no wall penetration) &amp; threshold configuration</sub>
</p>

### Enhanced Radiation Lamp (4-Way Mount & Exponential Cone Spill)

Upgrades `RadiationLight` (`RadiationLightEnhancedPatch.cs`):

- **4-way mounting (`PermittedRotations.R360`)**: allows attaching to left, right, ceiling, or floor tiles (compatible with legacy `FlipH` lamps). Scoped `[ThreadStatic]` hooks on `BuildingDef.IsValidPlaceLocation`, `IsValidBuildLocation`, `RequiresFoundation.OnFoundationChanged`, and `BuildingDef.CheckFoundation` check the rotated anchor block without affecting other `OnWall` buildings, and vertical mounts attach an extra `solidChangedLayer` listener so removing the ceiling/floor anchor tile immediately flags missing foundation.
- **Flicker-free 4-layer concentric emission**: silences the lamp's single built-in emitter and drives 4 persistent native `Constant` Sim emitters per active lamp (`rx = ry = 16`, because native `Sim.dll` zeroes out vertical `270° / -90°` beams when `emitRadiusX != emitRadiusY`):
  - `90°` (`±45°`): `96 rads`
  - `120°` (`±60°`): `48 rads`
  - `150°` (`±75°`): `24 rads`
  - `180°` (`±90°`): `12 rads`
  - Totals `180` inside the original `±45°` cone (balanced against vanilla `240`) and steps down outside (`84 → 36 → 12`), driven purely by spawn/toggle/destroy events with zero per-frame polling or flicker.
- **Build & selection range preview**: attaches a native `RangeVisualizer` rendered by `RangeVisualizerEffect` in radiation-green, displaying the unoccluded theoretical radius-16 semicircle aligned with the lamp's rotated emission direction (ignoring walls/obstructions).

<p align="center">
  <img src="docs/images/radiation_lamp_4way_range.png" alt="Ceiling-mounted Radiation Lamp with unoccluded radius-16 semicircle coverage preview" width="100%" />
  <br /><sub>Ceiling-mounted Radiation Lamp showing the unoccluded radius-16 theoretical coverage preview in radiation-green</sub>
</p>

### Enhanced Slimelung (10-Cycle Progressive Respiratory Failure)

Makes `SlimeSickness` a genuinely dangerous infection for organic Duplicants (`MinionConfig.ID`) while keeping vanilla contagion mechanics intact (`SlimeSicknessEnhancedPatch.cs`):

- **Extended self-cure**: extends `SicknessDuration` from `2220 s` (`3.7` cycles) to `6000 s` (`10` cycles). All vanilla symptoms remain unchanged (`Athletics -3`, `BreathDelta -1.25×`, coughing Polluted Oxygen with `1000` Slimelung germs, and Sick Bay Medical Pack treatment).
- **Progressive lung capacity loss (`BreathMax`)**: continuously applies `-16 / cycle`, tracked directly from vanilla's serialized `SicknessInstance.GetPercentCured()`. Without the Swimming skill (`+100` lung capacity), `BreathMax` hits `0` at **`6.25` cycles** (fatal suffocation); with Swimming, Duplicants reach `10` cycles with `40` remaining capacity and can self-cure. Sets `Breath.maxAttribute.TotalValueLowerBound = 0f` so learning Swimming mid-sickness accurately restores positive capacity from the raw modifier sum.
- **Rising minimum O₂ pressure (`OxygenBreather.noOxygenThreshold`)**: adds `+200 g / cycle` (`+0.20 kg/cycle`) on top of the `50 g` base threshold (`1.30 kg` at `6.25` cycles, `2.05 kg` at `10` cycles).
- **Vanilla breath/suffocation safeguards & live symptoms**:
  - `BreathMonitor.GetBreath` returns `0f` when `BreathMax <= 0` (avoids `NaN` progress bars).
  - `BreathMonitor.IsLowBreath`, `SuffocationMonitor.IsBreathLow`, and `SuffocationMonitor.IsSuffocating` scale thresholds proportionally when `0 < BreathMax < 100` to prevent gasping stun-locks.
  - `SuffocationMonitor.CanBreath` returns `false` when `BreathMax <= 0` (outside transit tubes), forcing suffocation incapacitation and death even inside pure oxygen or Atmo Suits.
  - `ResuscitateSuffocatedChore` checks `OniUtils_HasLungCapacity` so other Duplicants do not get stuck in an infinite CPR loop unless Swimming is assigned during the 120 s window.
  - Live disease descriptors show current `BreathMax` penalty and current minimum breathable O₂ pressure; all modifiers restore cleanly on cure or death.

### Enhanced Food Poisoning (Interrupting Vomiting, +20% Calories & Grisly Meals)

Keeps `FoodSickness` non-lethal (`Severity.Minor`, `1020 s` / `1.7` cycles, vanilla `BladderDelta`, `ToiletEfficiency`, `StaminaDelta`, anims/emotes, and Curative Tablet cure unchanged) while making outbreaks acutely disruptive for organic Duplicants (`FoodSicknessEnhancedPatch.cs`):

- **Interrupting random vomiting (avg `3` times per sickness)**: rolls a Poisson trigger every `SIM_4000ms` calibrated across the active sickness window (`~975 s` after accounting for three `~15 s` vomit chores). Spawns vanilla `VomitChore` (same as `StressVomiter`: `0.9 kg` Polluted Water carrying **`300,000`** Food Poisoning germs + vanilla `Vomiting` calorie drain at `-30,000 cal/s`) and calls `BrainScheduler.PrioritizeBrain` to immediately interrupt work (including `!!`), sleep, eating, and downtime. When rolled during Transit Tube travel, falling, checkpoints, suit markers, life-safety/incapacity chores, peeing, or clinic rest (`interruptExclusion`), the vomit queues in `pendingVomit` and triggers immediately upon exit (guarded by `OniUtils_CanVomitNow` precondition).
- **`+100%` toilet germ output**: doubles both waste germs (`diseasePerFlush`) and hand germs (`diseaseOnDupePerFlush`) when a Food-Poisoned Duplicant uses an Outhouse (`Toilet`), Lavatory, or Wall Toilet (`FlushToilet`).
- **`+20%` calorie burn**: adds a flat `CaloriesDelta` modifier (`CALORIES_BURNED_PER_SECOND * 0.2`, `-200 kcal/cycle`), matching vanilla `CalorieBurner`.
- **Blocked food morale ("always Grisly Meal")**: intercepts `Effects.Add` (3-arg overload) so any `EdibleQuality` effect (`EdibleMinus2`–`Edible3`) added while infected becomes `EdibleMinus3` (`Grisly Meal`, `-1` Morale), and immediately downgrades any existing meal quality buff on infection while preserving its remaining duration.

### Reworked Zombie Spores (Progressive Debuff & Hostile Zombification)

Transforms `ZombieSickness` into a two-stage existential colony threat while keeping the vanilla medical cure window open before full zombification (`ZombieSicknessEnhancedPatch.cs`):

- **Cycles `1–3` (Incubation / Deterioration, `0–1800 s`)**:
  - Keeps vanilla `Severity.Major`, `spore_fx_kanim` FX, `anim_idle_spores_kanim` / `anim_loco_spore_kanim`, `SickSpores` expression, and the vanilla `AdvancedDoctorStation` + `SerumVial` cure.
  - Replaces vanilla flat `-10` attribute penalties with progressive percentage modifiers (`is_multiplier: true`) ramping linearly from **`0%` to `-100%`** across all 11 Duplicant attributes, tracked independently via a serialized `ZombieSicknessTracker` so medical beds cannot shorten the transformation timer.
- **Cycle `4+` (Full Zombification, `>= 1800 s`)**:
  - Safely defers while inside Transit Tubes or `Stored` states, then transforms the Duplicant in-place into a custom hostile creature prefab (`OniUtils_ZombieDuplicant`, labeled `尸变 · <Name>`).
  - Drops carried items, unassigns beds/equipment, plays death audio, triggers colony `Mourning` (unless suppressed on player-targeted Duplicants), posts a safe `GenericMessage`, and destroys the original `Minion` GameObject so zero ghost colonists remain in colony rosters or priority solvers.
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

- **Threshold & scaling**: below **`1,000 kcal`** (ONI internal `1,000,000`), applies a dynamic `is_multiplier` modifier of `Clamp(calories / 1000, 0.25, 1.0) - 1.0` (`0%` down to **`-75%`**) across all 12 skill attributes (`Athletics`, `Strength`, `Digging`, `Construction`, `Art`, `Caring`, `Learning`, `Machinery`, `Cooking`, `Botanist`, `Ranching`, `SpaceNavigation`).
- **Safe math guards**: inspects `AttributeInstance.Modifiers` (`ArrayRef<AttributeModifier>`) directly to skip zero/negative attributes (preventing ONI's `Mathf.Abs(num) * mult` formula from making negative stats worse) and caps combined negative multipliers so stacking with late-stage Zombie Spores never flips totals negative.
- **Status effect**: displays `饥饿虚弱` (`OniUtils_StarvationPenalty`) with live remaining kcal and penalty percentage, clearing immediately once back at `>= 1,000 kcal`.

### Double Bedroom (`双人卧室`)

Adds a new Sleep-category room type rewarding shared housing with coordinated schedules (`DoubleBedroomPatch.cs`):

- **Room requirements** (`OniUtils_DoubleBedroom`): custom primary constraint **`两张舒适的床`** (exactly `2` `LuxuryBedType` buildings) plus all 7 vanilla `PrivateBedroom` constraints (no cots, `24–64` tiles, ceiling height `>= 4`, `>= 2` decor buildings, no industrial machinery, full backwall). Registered in the `upgrade_paths` of `Bedroom` and `Barracks`.
- **Base Morale**: grants **`RoomDoubleBedroom`** (`+2` Morale, sharing `RoomBedroom`'s `stompGroup`, `stompPriority`, and duration so sleep-room bonuses never stack).
- **Companion Morale (`相伴入眠`)**: sleeping concurrently for at least **`1` schedule block (`25 s`)** with a compatible roommate (`MALE ↔ FEMALE` or `NB ↔ NB`) grants **`+2` extra Morale** for **`1.5` cycles (`900 s`)** upon waking. Non-stacking and locked via serialized `Ref<MinionIdentity>` (`buffPartner`): while active, the buff cannot be provided to or refreshed by a third party, though the same partner can refresh it mutually.
- **Inverted stamina recovery**: dynamically swaps between `BedroomStamina` and `LuxuryBarracksStamina` per sleeping session rather than writing a static entry in `Bed.roomSleepingEffects`:
  - **Qualifying for companion Morale** (with a compatible, unlocked partner or already qualified this sleep session) → **`LuxuryBarracksStamina`** (slower);
  - **Solo / incompatible / partner-locked** → **`BedroomStamina`** (faster).
  - Supports mid-sleep save reload recovery via a single-check `Sleepable.OnWorkTick` fallback.

### Flex Schedule (`弹性工作制`)

Per-asteroid hourly dynamic scheduling that leaves vanilla `Schedule` assets completely untouched (`FlexScheduleManager.cs`, `FlexScheduleUI.cs`):

- **Architecture & full vanilla integration**:
  - Toggleable and persisted independently per asteroid (`FlexScheduleSaveComponent`), managing only living standard Duplicants (skips Bionics and preserves `isDefaultForBionics` schedules).
  - Persists each Duplicant's state, debounce locks, and 24-hour cycle-aligned history (`hourGroupIds`, `hourCycles`, `hourReasons`) on `FlexDupeScheduleComponent`.
  - Patches `ScheduleManager.IsAllowed`, `ScheduleManager.Sim33ms`, `Schedule.Tick` (silences chimes/notifications for managed Duplicants while preserving vanilla `progressTimetableIdx` rotation), `RecreationTimeMonitor.Instance.OnScheduleBlocksTick` (preserves `+1..+5` downtime Morale), and **`ChoreConsumerState.Refresh` / constructor** (so `ChorePreconditions.IsScheduledTime` sees the flex virtual `ScheduleBlock` instead of the untouched vanilla schedule).
  - Turning Flex Schedule off instantly snaps Duplicants back to the player's untouched vanilla schedule.
- **Hourly decision pipeline**:
  - **Debounce locks**: once in `Sleep`, stays asleep until stamina **`>= 95%`** (emergency break only at `< 500 kcal` or bladder `>= 98%`); consecutive `Recreation` exits early once fed (`>= 2,200 kcal`), relieved (`bladder < 40%`), and unstressed (`stress < 60%`).
  - **Emergency red lines** (bypass role staggering): stamina `< 20%` → `Sleep`; calories `< 1,300 kcal` → `Recreation` (`300 kcal` buffer above starvation penalty); **bladder `>= 80%` normal / `>= 60%` when `bladder.GetDelta()` exceeds `1.05×` vanilla rate** (Food Poisoning, Small Bladder, etc.) → `Recreation`; **stress `>= 60%`** → `Recreation` (no preventive stress rest below `60%`).
  - **Daily shower guarantee**: tracks functional `Shower` buildings per asteroid via `Shower.OnSpawn` and guarantees `1` staggered `Hygene` block per Duplicant per cycle (capped at concurrent functional shower count).
  - **Double Bedroom roommate sync**: scans `Components.NormalBeds` on the asteroid, resolves real owners via `MinionAssignablesProxy.GetTargetGameObject()`, pairs compatible unlocked roommates per Double Bedroom, and honors the per-world toggle:
    - **`优先保士气`**: pulls a roommate (`< 75%` stamina) into `Sleep` when the partner is sleeping and either needs a buff refresh;
    - **`优先保排班`**: only syncs when `< 40%` stamina and doing so won't vacate the roommate's primary role.
  - **Priority-weighted role staggering**: classifies each Duplicant's primary role using `ChoreConsumer.GetPersonalPriority * 100 + attribute + interest(2)` (aligning with the Priorities panel) and keeps at least `1` member working during preventive breaks for roles with `>= 2` Duplicants.
- **Compact native Schedule UI**:
  - Injects `弹性工作制：开/关` and `双人：优先保士气/优先保排班` buttons in the top-right header of `ScheduleScreen`.
  - When enabled on the active asteroid, blocks manual edits and displays one compact read-only native **`ScheduleScreenEntry`** card per managed Duplicant inside the native scroll container: embedded transparent `CrewPortrait` + name/role in the dark header, live stats (`体% 食千卡 压% 膀%`), paired roommate, current decision reason, and all 24 native `ScheduleBlockButton`s with the live `TimeOfDayPositioner` needle (today full brightness with reason tooltip, yesterday dimmed, unrecorded neutral).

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

### Loopback Debug HTTP Bridge & Hot-Patch Loader

Toggleable in **Main Menu → Mods → `Oni-Utils` → 选项** (`本地调试与热补丁接口`, default **ON**), this built-in development framework (`DebugBridgeServer.cs`, `DebugBridgeEndpoints.cs`, `HotPatchManager.cs`) enables live inspection and zero-restart iteration:

- **Loopback-only HTTP/1.1 server**: binds strictly to `127.0.0.1` (default port `18765`, automatic `+10` fallback), marshals requests onto Unity's main thread (works on MainMenu and while paused), and writes a BOM-free `debug_server.json` discovery file in `mods/config/Oni-Utils/`.
- **Built-in endpoints**:
  - Core & diagnostics: `/health`, `/routes`, `/debug/probe`, `/config` (`GET`/`POST`), `/logs`
  - Live game & algorithms: `/game/worlds`, `/game/dupes`, `/game/chores`, `/smart-priority/state` (incl. `activeShortages`)
  - Routing telemetry & live tuning: `/routing/state`, `/routing/params` (`GET`/`POST`), `/routing/decisions`, `/routing/recall-debug`, `/routing/reset-stats`
  - Dynamic hot-patching: `/hotpatch/list`, `/hotpatch/load`, `/hotpatch/reload`, `/hotpatch/unload`
- **In-memory Harmony hot-patch loader** (`IOniUtilsHotPatch`): loads `.dll` (+ `.pdb`) bytes from memory (zero file locks) with per-module Harmony IDs (`com.oniutils.hotpatch.<moduleId>`), custom debug routes, `Update`/`Sim200ms`/`Sim1000ms` hooks, cross-reload KV state, and atomic rollback on failure (logging via `Debug.LogWarning` so Klei's `KCrashReporter` is never triggered).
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
- `anim/**/*` (8 spliced extended-bridge KAnim packages + `oniutils_germfilter`)

into:

```text
~/.config/unity3d/Klei/Oxygen Not Included/mods/Dev/Oni-Utils/
```

To regenerate the custom KAnim assets from source artwork / your local ONI installation (requires Python 3, `Pillow`, and `numpy`):

```bash
python3 tools/generate_bridge_kanims.py
python3 tools/generate_germfilter_kanim.py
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
├── BulkMoveSimilarPatch.cs           # Bulk Move-To button, vanilla bugfix & parallel hauling
├── DefaultPriorityPatch.cs           # Default priority 7 (+ preserve > 7 on Enable/Disable)
├── MopUnlimitedPatch.cs              # Unlimited MopTool liquid threshold
├── FoodInfoCardTintPatch.cs          # Food card tinting (+ Better Info Cards compatibility)
├── InsulationTileTintPatch.cs        # Ceramic (sky blue) & Insulation (dark green) tile tinting
├── MetalRefineryGraphitePatch.cs     # 100 kg Refined Carbon -> 1 kg Graphite + 99 kg Coal
├── RocketEngineBuildMenuPatch.cs     # Standalone cluster engines in Rocketry menu + null guards
├── CorpseDeconstructablePatch.cs     # Move & deconstruct dead Duplicant (30 kg Meat) / Bionic (30 kg Steel) corpses
├── CorpseGermBreederPatch.cs       # Organic corpse biological germ breeding, saturation overflow & fossilization
├── GermFilterBuilding.cs             # 3x3 three-buffer Germ Filter (滤菌器): Water/Dry/Germs -> SlimeMold
├── PrintingPodBiasPatch.cs           # Printing Pod bias selector, strict discovery & cycle-scaled rarity
├── TelepadLogicPatch.cs              # Printing Pod logic I/O (ready green signal & rising-edge auto-print)
├── DebugPlotPlantPanel.cs            # Debug-mode docked UI to set/mature/clear crops on farm plots
├── DebugDupeSicknessPanel.cs         # Debug-mode docked UI to infect, advance (+0.25 cycle), or cure Duplicant sicknesses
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
├── tools/
│   ├── generate_bridge_kanims.py     # Splices vanilla bridge art into 8 custom KAnim packages
│   ├── generate_germfilter_kanim.py  # Cutouts & BILD/ANIM generator for oniutils_germfilter (body/place/ui)
│   ├── inspect_routing.py            # Live HTTP telemetry inspector for SmartChoreRouter
│   ├── test_debug_bridge.py          # Automated verification suite for the loopback debug bridge & hot-patcher
│   └── hotpatch_test/                # Sample V1/V2/Broken hot-patch modules for verification
├── anim/assets/                      # Generated bridge (span 2..5) & oniutils_germfilter KAnim packages
└── docs/images/                      # Annotated README screenshots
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
