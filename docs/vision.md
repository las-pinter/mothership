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
- **Slot kinds:** part, hardpoint (takes a weapon), utility, and hybrid (also accepts a weapon, but a big one).
- The player starts by choosing a faction's base mothership and upgrades it with compatible parts.
- Customisation depth scales with the class: a fighter tweaks only weapon and engine; the mothership and
  capital ships (frigate, later carrier, battlecruiser, shipyard) use the full part tree.
- The same system builds the mothership, capital ships and enemy ships.
- Parts carry **gadgets**: cosmetic detail (e.g. maintenance drones) visible only at close zoom.

### Building
- In the sandbox, building is **free and unlimited** (no cost, no budgets), but it **takes time**.
- New ships are built in queues at **factory parts** (see Production).
- A placed part becomes a **construction site** that construction drones build over time.

### Production (M5, settled 2026-12-06)
- **Construction:** the mothership hull carries a fixed pool of construction drones (6). A placed part is a faint
  ghost with a progress bar; each part has a work amount (S 10, M 30, L 60 drone-seconds), at most 3 drones work
  one site, sites are built in placement order and a child waits for its parent. A site's facilities, bays and
  snap points work only when it is complete. Deleting is instant. Drones use no fuel and take no crew. They never
  fly through the ship: up out of the hatch, across above the tallest part, straight down onto the site.
- **Factories:** one factory part per ship class. M5 has the Fighter Factory, the Utility Factory (miners,
  tankers) and the Frigate Factory. Each builds one ship at a time from its own queue (build times are class data:
  fighter 10 s, miner and tanker 20 s, frigate 90 s). A Production panel lists every factory and its queue:
  click adds one, Shift+click adds five, any entry can be cancelled. The base mothership starts with no factories.
- **Crew:** civilians are the crew pool. A build takes its crew (fighter 1, miner 1, tanker 2, frigate 10) when it
  starts; without enough free civilians the factory waits and shows "No crew". The instant Add buttons take crew
  too. Cancelling a build or removing its factory returns the crew: they become civilians again (Las,
  2026-12-06); only past the civilian cap are they lost.
- A finished small ship is docked in the mothership and launches through a Launch Bay; a ship with no fitting
  bay or no room in the fleet waits in its factory (Blocked). Built miners act on orders only.
- **Capital ships:** the frigate (Large) is built at the Frigate Factory's exit and stays outside (it then flies to the parade). It has a fixed
  part tree from data; it fires the weapons on its hardpoints (M6). It docks, and refuels, at the nearer of a Dock Arm berth or
  a factory platform (one Large berth on the Frigate Factory, for capital ships only).
- **Parade** (Las, 2026-12-06): ships without orders gather in Homeworld-like class blocks around the mothership.
  The bow is +x. Fighters stand in rows ahead of the bow, frigates alternate between the two long sides from the
  bow aft, miners and then tankers stand in rows behind the stern; every block starts 150 m outside the hull
  outline and faces the bow. A ship launched or built without an order (also with the Launch button or L) goes
  there; G or the Parade button sends the selection there (docked ships launch first). Any other order, a
  mission or running dry takes a ship out, and the ships behind it in its block move up. After a move order a
  ship still holds at its point. Gap, row width and spacings are settings.
- **Later:** a Capital Ship Factory, an add-on whose drones build huge ships outside the hull, and huge ships
  such as a Shipyard; editing a frigate's part tree; reordering construction.
- **Visuals of docks and release points:** every bay, berth, platform, factory exit and the drone hatch has a
  simple marker, one colour per kind. Launch Bays: a door frame with sliding doors and two lights (seen from
  outside: green on the left while a slot is free, blinking on the right while a ship launches or lands). Dock Arm berths: ring pads, lit while a ship is docked,
  with a sliding door. Factory platforms: a pad with corner lights. Factory exits (a frame on the factory's front
  face, or an outline on the platform pad) and the drone hatch flash on release. Doors open for traffic and close 1 s after the last ship; ships fly in and out at speed.

### The living hub
- Parts provide **facilities**: docks, drop-offs, refuel points, maintenance docks.
- **Autonomous ships** (civilian, maintenance, construction drones) use installed facilities automatically.
- The civilian population is **fixed**: civilians do not multiply. It grows only when newcomers join the colony,
  through game events in a later skirmish or campaign, and with an "add people" button in the sandbox. Newcomers
  start docked inside the mothership, like the starting population (Las, 2026-12-10).
  About 2,000 civilian ships is the load target.
- Civilians live **docked inside** the mothership and launch and land through **launch bays**, as after a
  Homeworld hyperspace jump. Each civilian is Small, Medium or Large; a bay slot takes ships up to its size, and
  a launch or landing takes 0.3, 0.6 or 3 s per slot (M5), so small ships stream through an open door. Waiting
  ships line up on the approach.
- Two bay classes only: **civilian bays** are part of ship and module hulls; **military/utility bays** are built
  as Launch Bay parts. Civilians may use both; military and utility ships (miners, maintenance ships) only the
  latter.
- Civilians take the **shuttle** job (dock to dock) while docks have room. The rest rest docked and go on
  **outings**; nobody flies aimlessly. Job ships burn fuel and refuel at refuel points or by docking.
- Civilians are **half the length** of fleet ships of their size: S 6 m, M 10 m, L 16 m for the model and the hit
  radius (M6b). Bay slots, slot times and tunnels keep the fleet sizes.
- There are **no civilian miners** (M5): miners are built in a factory and mine on the player's orders.
  Civilians become the crew of built ships.

### Hull traffic (M6b, settled 2026-12-09)
- **Civilian doors** are small openings (about 20 x 10 m, a shallow dark tunnel, warm rim lights) in the hull and
  module boxes: the base hull has 4, a Hab Module 2, a Dock Arm 1 (part data). A door is a **pass-through gate**:
  ships fly in, stay hidden for a random 5 to 20 s, and come out of a random door (possibly the same one). Any number
  of ships fit in a door. Ships still launch and land only at bays.
- **Lane net:** every civilian flight follows a net of lanes 40 m off the built hull boxes, along the hull's outline
  at top, middle and bottom height, with vertical lanes at the corners. Each edge has **two lanes, one each way, 20 m
  apart; ships keep right.** A ship joins at the nearest lane point, takes a random path through the net, and leaves
  at the point nearest its bay, door or dock.
- **Outings:** a jobless civilian launches, passes 1 to 3 doors, then lands at a random usable bay. Shuttles fly the
  lanes to their dock without door stops. All sizes use doors.
- **Lane gap:** a ship keeps 3 of its own lengths behind the ship ahead in its lane and slows to its speed; no
  overtaking. Ships pass through each other where lanes cross.
- The net is **rebuilt** when a part is finished or removed (sites do not count); ships in flight re-plan from where
  they are.
- **Fleeing:** ships outside land at the nearest bay as in M6; a ship inside a door stays hidden until the all-clear.

### Player ships
- Classes in the sandbox: **fighter**, **miner**, **tanker**, one **frigate/gunship**.
- Up to about **100** player ships at once, each individually selectable.
- Later: a buildable **mining vessel** that stays near the asteroids and refuels mining ships there.

### Player control (M4, settled 2026-12-04)
- The sandbox starts in command mode; **B** toggles build mode.
- Left click selects, left drag box-selects, Shift adds. **Right click** gives the context order: on the plane move;
  on an own ship tankers refuel it and others escort it; on the mothership guard (Shift: dock); on an asteroid
  miners mine (loop until told otherwise). Right drag orbits the camera, **W A S D** pan it (2026-12-08),
  **Alt+left click** makes it follow a ship, **Home** brings it back to the mothership.
- **P**, right clicks, **Enter** set a waypoint patrol (Esc cancels); **F** cycles cluster, line, wedge, wall;
  **L** launches docked ships; **Ctrl+digit** saves a control group, the digit recalls it, a double tap centres it.
- **Space** pauses (orders still work); **+/-** step the speed from 0.05x to 32x (a test range; the finished
  game will offer fewer).
- Classes: fighter (S, fast), miner (M, cargo), tanker (M, fuel cargo). Below 25 % fuel the marker turns yellow;
  only miners refuel on their own. Idle tankers help stranded player ships within 2 km; maintenance ships rescue
  them too. Player ships avoid each other and pass through civilians. At most 100 player ships.

### Resources and fuel
- One generic resource, mined from asteroids by player miners, unloaded at drop-off
  parts. In the sandbox it is only counted.
- Moving uses **fuel**; firing does not (M6). At zero a ship **stops** (it can still fire). Maintenance ships rescue
  it automatically when a maintenance dock part is installed, and the player can send a tanker.

### Combat (M6, settled 2026-12-07 and 2026-12-08)
- **Enemies** are placed on demand: the Enemies panel picks fighter or frigate and a group of 1, 5 or 10, and the
  next click on the plane places it. They use the player's ship classes on the enemy side, drawn red. At most 100
  enemies; Clear enemies removes them (and their pods). Enemies burn fuel like player ships and cannot refuel.
- **Enemy AI:** an armed enemy goes for the nearest player ship outside or the nearest point of the mothership's hull,
  closes to a standoff distance and fires. Enemies never pick civilians.
- **HP:** each ship has **one hull HP pool** and is destroyed at zero (fighter 100, miner 150, tanker 200, frigate
  1,500, mothership 20,000; civilians S 40, M 80, L 200; pods 20; all data). Docked ships repair 2 % of their max HP
  per second at any dock. At zero the mothership is lost: a "Mothership lost" screen offers Restart.
- **Weapons fire projectiles** that fly at a set speed, can miss and expire at their range. Fighters have a forward
  gun that aims up to 5 degrees off the nose, at the target's current position. Light Turrets and Heavy Cannons sit on
  **hardpoints** (frigate, mothership, the Hab Module's two side slots), cover the half-sphere outward from their
  slot and lead a moving target (aim where it will be when the shot arrives). Weapon parts are drawn in the hull
  colour of their ship. Miners and tankers are unarmed.
- **Attack runs** (2026-12-09): a fighting fighter never stops. It flies at its target firing, breaks away about
  100 m from it, flies out to about 500 m, turns (120 degrees a second) and comes back; it turns away before it
  would fly into the mothership. Frigates close to a standoff distance and hold.
- **What shots hit:** the first ship, wreck or hull box in their path, of either side (friendly fire is on). A shot
  crossing a civilian damages it and flies on. Turrets and cannons hold fire while the hull or an own-side ship is in
  the line; fighter guns are not checked.
- **Stances** (Homeworld meanings, default Defensive): Aggressive chases any enemy within 2 km; Defensive fires in
  range and chases up to 500 m from its point, then returns; Passive never fires except at an Attack target. After a
  kill the stance picks the next enemy, else the ship resumes its old order. A Move or Parade order beats fighting in
  every stance, so the player can retreat. Controls: three stance buttons and **V** in the selection panel; right
  click on an enemy is **Attack** (works in every stance).
- **Wrecks:** a destroyed ship (not a civilian) leaves a wreck with a quarter of its HP. Wrecks stop shots, break at
  zero and are obstacles every flying ship steers around (construction drones fly above them). Construction drones
  clear wrecks within 300 m of the hull after the building sites; Clear wrecks removes all.
- **Escape pods:** each crew member escapes with a 50 % chance; with anyone out, a pod launches. A player pod flies
  home (fuel for about 2 km); a dry one waits for the usual rescue. An enemy pod flies away until dry; a tanker
  collects a dry enemy pod (right click, or idle tankers within 2 km) and its crew show as **Captured crew** in the
  top bar.
- **Civilians are decoration in combat:** a destroyed civilian changes nothing (it comes back docked) and launches a
  pod that lands at a bay. Civilians outside with an enemy within 1.5 km land at the nearest civilian bay and come
  out again after 10 s with no enemy near.
- **Readouts:** the selection panel shows one ship's class, HP, speed, fuel, stance and weapons (a group: counts and
  total HP); hovering a ship shows class and HP; damaged ships show an HP bar; the top bar shows the mothership's HP.
  Tracers are cyan (player) and orange (enemy); destruction flashes white; wrecks are grey.
- **Bay tunnels:** bay doors open into dark tunnels two ship lengths deep; ships fly through them when they land and
  launch.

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
| Fleet colour | Choosing the fleet's colour (Las, 2026-12-08: a late visual topic) |
| Salvage | Wrecks as a resource, or drifting out of bay approaches |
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
| Slot kind | Part, hardpoint (takes a weapon), utility, or hybrid (accepts a big weapon) |
| Facility | A service a part provides: dock, drop-off, refuel point, maintenance dock, factory platform |
| Factory | A part with a build queue for one ship class (Fighter, Utility, Frigate Factory); a Shipyard comes later |
| Crew | Civilians taken from the population when a ship is built; they do not come back |
| Capital ship | A Large player ship (the frigate): built outside, docks at Dock Arm berths and factory platforms |
| Construction site | A placed part that is not built yet; construction drones build it over time |
| Gadget | Cosmetic detail on a part, visible only at close zoom |
| Fleet ship | A ship the player commands, alone or in a group |
| Autonomous ship | A ship the player cannot control: civilian, maintenance ship, construction drone |
| Civilian ship | An autonomous ship that flies paths and uses facilities, e.g. shuttles |
| Launch bay | Where small ships launch and land; slots of a size; civilian or military/utility class |
| Maintenance ship | An autonomous ship that services ships and rescues ships out of fuel |
| Thin slab | The play space: wide plane with a small height band |
| Hardpoint | A weapon slot on a hull or part, and the weapon fitted on it (a fighter's built-in gun too) |
| Weapon | A part that goes on a hardpoint: Light Turret, Heavy Cannon |
| Enemy | A ship on the enemy side, placed with the Enemies panel; same classes as the player's, drawn red |
| Stance | How a ship fights on its own: Aggressive, Defensive (default) or Passive |
| Shot | A projectile in flight; hits the first ship, wreck or hull box in its path |
| Wreck | What a destroyed ship leaves: an obstacle that stops shots until it breaks or is cleared |
| Escape pod | A small craft with a destroyed ship's escaped crew; flies home (player) or away (enemy) until it lands or runs dry |
| Captured crew | Crew of dry enemy pods collected by tankers; a counter in the top bar |
| Bay tunnel | The dark passage behind a bay door that ships fly through when they land or launch |
| Civilian door | A small pass-through opening in a hull or module box; civilians fly in, stop hidden 5-20 s, come out of any door |
| Lane net | The two-way lanes 40 m off the hull at three heights that every civilian flight follows |
| Outing | A jobless civilian's trip: launch, 1-3 door stops, land at a bay |
