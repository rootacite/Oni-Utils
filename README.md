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
- [3. Priority Management, Tracking & DAG Sequencing](#3-priority-management-tracking--dag-sequencing)
  - [Priority Statistics & World-Wide +/-1 Shift](#priority-statistics--world-wide-1-shift)
  - [On-Screen & Off-Screen Priority Tracking](#on-screen--off-screen-priority-tracking)
  - [Sort Mode: Quotient DAG Sequencing & Ctrl Grouping](#sort-mode-quotient-dag-sequencing--ctrl-grouping)
  - [Same-Duplicant Continuity for Sequential Errands](#same-duplicant-continuity-for-sequential-errands)
- [4. Logistics, Automation & Hauling QoL](#4-logistics-automation--hauling-qol)
  - [Flydo (FetchDrone) Errand Restrictions](#flydo-fetchdrone-errand-restrictions)
  - [Auto-Sweeper Floor-Debris Pickup Restriction](#auto-sweeper-floor-debris-pickup-restriction)
  - [Bulk Move-To Similar Items & Parallel Hauling](#bulk-move-to-similar-items--parallel-hauling)
- [5. Visual, UI & Building QoL Tweaks](#5-visual-ui--building-qol-tweaks)
  - [Default Player Command Priority = 7](#default-player-command-priority--7)
  - [Unlimited Mop Tool](#unlimited-mop-tool)
  - [Food Info Card Preservation Coloring](#food-info-card-preservation-coloring)
  - [Insulated Tile Material Tinting](#insulated-tile-material-tinting)
  - [Metal Refinery Graphite Recipe](#metal-refinery-graphite-recipe)
  - [Standalone Cluster Rocket Engines](#standalone-cluster-rocket-engines)
  - [Deconstructable Duplicant & Bionic Corpses](#deconstructable-duplicant--bionic-corpses)
- [Building & Installation](#building--installation)
- [Project Structure](#project-structure)
- [Optional Screenshots to Capture](#optional-screenshots-to-capture)

---

## Feature Overview

| Category | Feature | Source File(s) |
| --- | --- | --- |
| **Conduits** | Extended 2/3/4/5-span liquid & gas bridges with spliced KAnims | `ExtendedConduitBridges.cs`, `tools/generate_bridge_kanims.py`, `anim/` |
| **Conduits** | Pathway isolation, pass-through BFS, dimming & flow chevrons | `ConduitPathwayOverlayPatch.cs` |
| **Conduits** | Sticky single-pathway lock + pathway-scoped `X` deconstruction | `ConduitPathwayOverlayPatch.cs` |
| **Power (`F2`)** | Spatial power density heatmap inside Power Overlay | `PowerDensityOverlayMode.cs` |
| **Power (`F2`)** | Draggable, collapsible circuit stats panel with recursive transformer penetration & map tracking | `CircuitPowerAnalyzer.cs`, `CircuitPowerChartPanel.cs`, `CircuitPowerOverlayView.cs` |
| **Power (`F2`)** | Breathing dash-dot highlight of every part directly wired to the selected wire (color-coded by wire type) + custom ONI-styled rebuild panel with in-place construction, material change & wire-type conversion | `WireNetworkHighlight.cs`, `WireRebuildPanel.cs`, `WireInPlaceUpgradeManager.cs` |
| **Power** | Converts Engie's Tune-Up (`PowerTinker`) from wall-clock cycles to an energy budget (duration × buffed wattage; idle generators never decay) | `PowerTinkerByEnergyPatch.cs` |
| **Priorities (`P`)** | Per-world priority stats, `+/-1` global shift, tracking & off-screen arrows | `PriorityStatsAnalyzer.cs`, `PriorityStatsPanel.cs`, `PriorityOverlayView.cs` |
| **Priorities (`P`)** | `Sort` mode DAG sequencing, WCC dynamic colors, Ctrl grouping, save persistence & duplicant continuity | `PriorityDagManager.cs`, `PrioritySortController.cs`, `PriorityManagementPatches.cs` |
| **Logistics** | Flydo forbidden from construction supply AND priority `>= 7` errands | `FetchDroneBuildSupplyPatch.cs`, `FetchDroneMaxPriorityPatch.cs` |
| **Logistics** | Checkbox to forbid duplicants from picking up floor debris around Auto-Sweepers, Automatic Dispensers, Conveyor Chutes & Sweepy Docks | `TransferArmNoMinionPickupPatch.cs` |
| **Logistics** | Bulk Move-To button for matching items + parallel multi-duplicant hauling | `BulkMoveSimilarPatch.cs` |
| **QoL** | Default player command priority raised from `5` to `7` (`Enable/Disable` preserves `> 7`) | `DefaultPriorityPatch.cs` |
| **QoL** | Removes the "too much liquid" restriction on `MopTool` | `MopUnlimitedPatch.cs` |
| **Visuals** | Food hover card tinting by refrigeration + atmosphere (Better Info Cards compatible) | `FoodInfoCardTintPatch.cs` |
| **Visuals** | Ceramic insulated tiles tinted sky blue; Insulation tiles tinted dark green | `InsulationTileTintPatch.cs` |
| **Industry** | Metal Refinery recipe: `100 kg Refined Carbon -> 1 kg Graphite + 99 kg Coal` | `MetalRefineryGraphitePatch.cs` |
| **Rocketry** | Spaced Out! cluster engines exposed in Rocketry menu & buildable without a LaunchPad | `RocketEngineBuildMenuPatch.cs` |
| **QoL** | Dead Duplicant/Bionic corpses can be deconstructed (`[X]`) into `30 kg` Meat or `30 kg` Steel | `CorpseDeconstructablePatch.cs` |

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
- **Live tooltip readout**: hovering the buff on a generator shows `剩余电量` (remaining `kJ`/`MJ` plus equivalent full-load cycles) and `基准功率` instead of a static wall-clock timer. The Power Control Station's effect tooltip also notes the energy-based rule.
- **Zero extra save data**: `EffectInstance.timeRemaining` continues to store equivalent full-load seconds, so existing saves work immediately and uninstalling the mod reverts cleanly.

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

Click **`Sort`** inside the Priority Statistics panel to sequence errands into a **Directed Acyclic Graph (DAG)**:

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

- **Instant synchronous unblocking**: triggers downstream unblocking in `StandardChoreBase.Succeed` **Prefix** for primary completion chores (instead of waiting for deferred `KDestroyGameObject` or async `SimCellOccupier.DestroySelf`).
- **Lock-free continuity lease** (`SequenceContinuityLease`): when a duplicant finishes a step whose next unlocked step shares the same category, that duplicant gets a high-priority affinity boost (within `basic` priority class only: `personalPriority = 60`, `masterPriority = 9`, `priorityMod += 1000`):
  - **1.5 s** exclusive handoff window + **6.0 s** affinity window for same-category successors.
  - Soft-only affinity for remaining siblings inside a Ctrl group.
  - Immediate lease release in `ChoreDriver.SetChore` Postfix if the duplicant picks something else.
  - Never overrides survival needs (`personalNeeds`, `high`, `topPriority`, `compulsory`), schedule blocks, skills, or permissions.
- `Prioritizable.OnCleanUp` also triggers wake-up for async tile destruction edge cases.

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
- Includes targeted null-`CraftInterface` guards across `RocketModuleCluster`, `ReorderableBuilding`, `RocketEngineCluster`, `RocketLaunchConditionVisualizerEffect`, `RocketSimpleInfoPanel`, `LaunchButtonSideScreen`, `RocketInteriorSectionSideScreen`, and `LaunchableRocketCluster` so standalone engines never throw `NullReferenceException`.

![Standalone Cluster Rocket Engines](docs/images/rocket_engines_menu.png)

### Deconstructable Duplicant & Bionic Corpses

Adds a `CorpseDeconstructable` component to `BaseMinionConfig.BaseMinion` (`CorpseDeconstructablePatch.cs`) so dead duplicants and bionics can be reclaimed via the native **Deconstruct (`[X]`)** tool or the corpse's side menu button:

- **Yields**:
  - Standard Duplicant corpse → **`30 kg` Meat** (`MeatConfig.ID`)
  - Bionic Duplicant corpse → **`30 kg` Steel** (`SimHashes.Steel`)
- **Safety guards**: strictly ignores living duplicants and corpses currently carried or stored (`GameTags.Stored`, e.g., inside a Grave); auto-cancels the deconstruct errand if the corpse gets picked up for burial.
- **Tool & overlay integration**: works with `DeconstructTool` (`[X]`) and `CancelTool` (`[C]`) when the `Buildings` / `ALL` filter is active (so wiring/plumbing overlays won't accidentally target corpses), honors priority settings, persists marked state across saves, and supports `InstantBuildMode`.
- **Feedback**: displays `PendingDeconstruction`, plays the small deconstruction sound safely, applies standard falling debris velocity, and spawns a `PopFX` label for the recovered Meat/Steel.

---

## Building & Installation

Requires the .NET SDK supporting `net48` and a local Oxygen Not Included installation.

```bash
dotnet build Oni-Utils.csproj
```

The `DeployToONI` MSBuild target automatically copies:
- `Oni-Utils.dll`
- `mod.yaml` and `mod_info.yaml`
- `anim/**/*` (all 8 spliced extended-bridge KAnim packages)

into:

```text
~/.config/unity3d/Klei/Oxygen Not Included/mods/Dev/Oni-Utils/
```

To regenerate the extended bridge KAnim assets from your local ONI installation (requires Python 3, `Pillow`, and `numpy`):

```bash
python3 tools/generate_bridge_kanims.py
```

> **Note:** After adding or modifying files under `anim/`, perform a **full game restart** so `KMod.Mod.LoadAnimation()` rescans the custom KAnims.

---

## Project Structure

```text
Oni-Utils/
├── Oni-Utils.csproj                  # Build & auto-deploy configuration (net48)
├── mod.yaml / mod_info.yaml          # ONI mod metadata
├── ModMain.cs                        # Entry point, string registration, font hints, global cleanup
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
├── PriorityStatsAnalyzer.cs          # Active-asteroid priority breakdown analyzer
├── PriorityStatsPanel.cs             # Priority stats UI, +/-1 shift & Sort toggle
├── PriorityOverlayView.cs            # Priority highlights, edge arrows & DAG rendering
├── PrioritySortController.cs         # Sort mode input, Ctrl grouping & drag handling
├── PriorityDagManager.cs             # Quotient DAG logic, save persistence & continuity lease
├── PriorityManagementPatches.cs      # Overlay/input hooks for Priority & Power panels
├── FetchDroneBuildSupplyPatch.cs     # Blocks Flydo from construction supply
├── FetchDroneMaxPriorityPatch.cs     # Blocks Flydo from priority >= 7 errands (+ mid-task interrupt)
├── TransferArmNoMinionPickupPatch.cs # Auto-Sweeper checkbox to block floor-debris pickup
├── BulkMoveSimilarPatch.cs           # Bulk Move-To button, vanilla bugfix & parallel hauling
├── DefaultPriorityPatch.cs           # Default priority 7 (+ preserve > 7 on Enable/Disable)
├── MopUnlimitedPatch.cs              # Unlimited MopTool liquid threshold
├── FoodInfoCardTintPatch.cs          # Food card tinting (+ Better Info Cards compatibility)
├── InsulationTileTintPatch.cs        # Ceramic (sky blue) & Insulation (dark green) tile tinting
├── MetalRefineryGraphitePatch.cs     # 100 kg Refined Carbon -> 1 kg Graphite + 99 kg Coal
├── RocketEngineBuildMenuPatch.cs     # Standalone cluster engines in Rocketry menu + null guards
├── CorpseDeconstructablePatch.cs     # Deconstruct dead Duplicant (30 kg Meat) / Bionic (30 kg Steel) corpses
├── tools/
│   └── generate_bridge_kanims.py     # Splices vanilla bridge art into 8 custom KAnim packages
├── anim/assets/                      # Generated oniutils_{liquid,gas}bridge_span{2..5} KAnims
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
