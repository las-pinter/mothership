# Vision

Owner: Las. Settled in a design interview on 2026-12-03 (see `decisions.md`). Game design is Las's call;
agents propose, do not invent.

## The game
Mothership is a space RTS in the spirit of **Frostpunk, but building a ship**. The mothership is the city:
it grows part by part over time. Around it lives a fleet of player-controlled ships and a swarm of
autonomous civilian ships that use whatever the player builds. Inspired by Homeworld in setting, not in controls.

Later the game adds an external threat and a journey: the fleet has to survive and escape a "genesis" caused
by a hostile faction, and during missions the player faces moral questions, as in Frostpunk.
Mechanics and the sandbox come first.

## Pillars
1. **The mothership is the city.** It grows part by part, and most interactions happen at and around it.
2. **A living hub.** Autonomous ships use whatever facilities the player builds.
3. **Ships are individuals.** Any of the player's ships can be selected and ordered, alone or in groups.
4. **Readable 3D.** The game looks 3D but plays on a thin plane, so the whole map stays readable.

## First target: the sandbox tech demo
One open area around a **stationary** mothership. No journey, no automatic threat, one faction.
Simple placeholder visuals; no detailed 3D ship design yet. It doubles as a ship builder for testing the mechanics.

### Space, camera and time
- **3D look, 2D control.** The play space is a thin slab: wide on the plane, with a small height band
  (starting guess: about 1/10 of the map width, tuned later).
- Orders are given on the plane. Ship height is **fully automatic** (separation, layering, dock approaches).
- The camera orbits freely in 3D and zooms from a top-down map view to close-up detail.
- **Real time with pause**; orders can be given while paused; speed controls.

### Ships and parts
- A ship is a **hull** (faction, class) plus a **tree of parts**. Parts attach at **physical snap points** on the
  hull or on other parts, so the ship visibly grows.
- **Slot kinds:** part, weapon, utility, and hybrid (also accepts a weapon, but a big one).
- The player starts by choosing a faction's base mothership and upgrades it with compatible parts.
- Customisation depth scales with the class: a fighter tweaks only weapon and engine; the mothership and
  capital ships (frigate, later carrier, battlecruiser, shipyard) use the full part tree.
- The same system builds the mothership, capital ships and enemy ships.
- Parts carry **gadgets**: cosmetic detail (e.g. maintenance drones) visible only at close zoom.

### Building
- In the sandbox, building is **free and unlimited** (no cost, no budgets), but it **takes time**.
- New ships are built in queues at **shipyard parts**.
- A placed part becomes a **construction site** that construction drones build over time.

### The living hub
- Parts provide **facilities**: docks, drop-offs, refuel points, maintenance docks.
- **Autonomous ships** (civilian, maintenance, construction drones) use installed facilities automatically.
- The civilian population is **fixed**: civilians do not multiply. It grows only when newcomers join the colony,
  through game events in a later skirmish or campaign, and with an "add people" button in the sandbox.
  About 2,000 civilian ships is the load target.
- Civilians live **docked inside** the mothership and launch and land through **launch bays**, as after a
  Homeworld hyperspace jump. Each civilian is Small, Medium or Large; a bay slot takes ships up to its size, and
  a launch or landing takes 1, 2 or 3 s per slot. Waiting ships line up on the approach.
- Two bay classes only: **civilian bays** are part of ship and module hulls; **military/utility bays** are built
  as Launch Bay parts. Civilians may use both; military and utility ships (miners, maintenance ships) only the
  latter.
- Civilians take the job with the most room: **miners** (asteroid to drop-off) and **shuttles** (dock to dock).
  The rest rest docked and **visit** from bay to bay; nobody flies aimlessly. Job ships burn fuel and refuel at
  refuel points or by docking.
- Later (M5): miners are **built** in a factory or shipyard, docked in the ship that built them, autonomous and
  player-controllable, and launched from Launch Bays; until then civilians stand in as miners.

### Player ships
- Classes in the sandbox: **fighter**, **miner**, **tanker**, one **frigate/gunship**.
- Up to about **100** player ships at once, each individually selectable.
- Later: a buildable **mining vessel** that stays near the asteroids and refuels mining ships there.

### Player control (M4, settled 2026-12-04)
- The sandbox starts in command mode; **B** toggles build mode.
- Left click selects, left drag box-selects, Shift adds. **Right click** gives the context order: on the plane move;
  on an own ship tankers refuel it and others escort it; on the mothership guard (Shift: dock); on an asteroid
  miners mine (loop until told otherwise). Right drag orbits the camera.
- **P**, right clicks, **Enter** set a waypoint patrol (Esc cancels); **F** cycles cluster, line, wedge, wall;
  **L** launches docked ships; **Ctrl+digit** saves a control group, the digit recalls it, a double tap centres it.
- **Space** pauses (orders still work); **+/-** set 1x, 2x, 4x.
- Classes: fighter (S, fast), miner (M, cargo), tanker (M, fuel cargo). Below 25 % fuel the marker turns yellow;
  only miners refuel on their own. Idle tankers help stranded player ships within 2 km; maintenance ships rescue
  them too. Player ships avoid each other and pass through civilians. At most 100 player ships.

### Resources and fuel
- One generic resource, mined from asteroids by civilian miners and player miners, unloaded at drop-off
  parts. In the sandbox it is only counted.
- Moving and fighting use **fuel**. At zero a ship **stops**. Maintenance ships rescue it automatically when a
  maintenance dock part is installed, and the player can send a tanker.

### Combat
- Enemies are placed on demand with a sandbox tool, are built from the same part system, and use simple AI.
- Each ship has **one hull HP pool**; it is destroyed at zero.

## Deferred (decide later)
| Topic | Note |
|---|---|
| Threat | Form of the pressure (raids, advancing hazard, ...); none in the sandbox |
| Journey | Moving mothership, leaving the area, escaping the genesis |
| Story and moral choices | Frostpunk-style decisions during missions |
| Economy | Spending resources, costs, budgets (power, mass, crew), resource types |
| Research | Unlocking parts and classes |
| Factions | More than one faction |
| Per-part damage | Knocking out individual parts |
| Manual height control | Only if automatic height feels lacking |
| Art direction | Placeholder visuals until mechanics are fun |

## Non-goals
- No multiplayer, no campaign content, no polished art before the mechanics are fun.

## Glossary
| Term | Meaning |
|---|---|
| Mothership | The player's main ship; a hull with a large part tree; stationary in the sandbox |
| Hull | The base of a ship: faction, class, and its own snap points |
| Part | A buildable piece attached at a snap point; may have its own snap points, facilities and gadgets |
| Part tree | The hull plus all parts attached to it, directly or through other parts |
| Snap point / slot | A physical attachment point with position, orientation, size and kind |
| Slot kind | Part, weapon, utility, or hybrid (accepts a big weapon) |
| Facility | A service a part provides: dock, drop-off, refuel point, maintenance dock, shipyard |
| Shipyard part | A part with a build queue for ships |
| Construction site | A placed part that is not built yet; construction drones build it over time |
| Gadget | Cosmetic detail on a part, visible only at close zoom |
| Fleet ship | A ship the player commands, alone or in a group |
| Autonomous ship | A ship the player cannot control: civilian, maintenance ship, construction drone |
| Civilian ship | An autonomous ship that flies paths and uses facilities, e.g. civilian miners |
| Launch bay | Where small ships launch and land; slots of a size; civilian or military/utility class |
| Maintenance ship | An autonomous ship that services ships and rescues ships out of fuel |
| Thin slab | The play space: wide plane with a small height band |
