# Roadmap

Status: **accepted by Las on 2026-12-03.** One milestone at a time, committed to `dev`. Update the status column as you go.
The design behind these milestones is in `vision.md`.

| # | Milestone | Done when | Status |
|---|---|---|---|
| Env | **Development environment.** Unity Editor, `git-lfs` and Blender installed; batchmode works | Unity opens a project in batchmode | done (Unity 6000.6.12f1; Blender 5.2.5) |
| M0 | **Bootstrap.** Create the Unity 6 project, `Mothership.Sim` + tests assemblies, batchmode test script, empty scene | A smoke test passes in batchmode; failing tests make the script exit non-zero | done (`scripts/test.sh`) |
| M1 | **Swarm spike.** About 2,000 autonomous ships on paths in the thin slab around a stationary mothership | Tests `Swarm_2000Ships_NoShipStuck` and `Swarm_Deterministic` pass; frame rate noted by Las | done: sim step 0.32 ms for 2,000 ships; demo `Assets/Spikes/Swarm/SwarmDemo.unity` about 500 FPS, no warnings |
| M2 | **Hull and part tree.** Data model, snap points, slot compatibility, builder with placeholder visuals (instant placement) | Sim tests for attach, detach and compatibility rules | done: builder `Assets/Game/Scenes/Builder.unity` checked by Las (nesting, overlap refusal, subtree delete, no warnings) |
| M3 | **Facilities and autonomous use.** Docks, drop-off, refuel and maintenance facilities from parts; fixed civilian population that grows when newcomers join; civilian mining and the resource counter | Sim tests for queueing, capacity, deposit, refuel, population | done: `Assets/Game/Scenes/Sandbox.unity` checked by Las; 2,000 civilians step in 0.21 ms |
| M3b | **Launch bays and visits.** Civilians start docked inside and launch from bays; two bay classes (civilian in hulls and modules, military/utility as a Launch Bay part); launch slots by ship size; jobless civilians rest and visit bay to bay; waiting ships line up on the approach; no background lanes; stand-in miners until M5 | Sim tests for launch and landing queues, slot fit and timing, class rules, visits, approach lines | done: checked by Las; 2,000 civilians (1,900 flying in at once) step in about 0.4 ms |
| M4 | **Player control.** Selection, orders (move, dock, refuel, mine), pause and speed, fuel drain and stop, tanker and maintenance rescue; fighter, miner, tanker | Sim tests for orders, fuel and rescue; up to 100 player ships | done: `Sandbox.unity` in command mode checked by Las after two rounds of fixes; 100 player ships plus 2,000 civilians step in 0.75 ms |
| M5 | **Production.** Shipyard part queues; placed parts become construction sites built by drones; frigate with its own part tree | Sim tests for queues and build times | done: checked by Las (two rounds); construction sites and drones, crew from the population, factories and queues, frigate, Production panel, bay timing and doors, markers for docks and release points; 100 player ships, 2,000 civilians and 6 drones step in about 0.8 ms |
| M5b | **Parade.** Ships without orders gather in class blocks around the mothership; parade order (G) | Sim tests for slots, joining, leaving and compaction | done: checked by Las with the "Parade" showcase scenario (layout, spacing, facing, compaction, Parade button, bay approaches); a 100-ship parade with ships leaving and rejoining plus 2,000 civilians steps in about 0.76 ms |
| M6 | **Combat.** Enemy spawn tool, weapons, hull HP, simple AI | Sim tests for damage, destruction and targeting | in progress: study accepted (rounds 1-8); structure decided; hull HP, damage and destruction in the sim; enemy ships (spawn in groups, cap 100, fuel, separation, clear), projectiles and hardpoints (fighter guns, turrets with arcs and line checks), stances, the Attack order and enemy AI in the sim; civilians are decoration in combat (no population loss, not solid for shots, never targeted); wrecks (stop shots, break, drones clear them near the hull); escape pods (player pods fly home or are rescued, enemy pods flee, civilian pods are decoration); tankers collect dry pods (own crew home, enemy crew captured); ships on routes (all but the drones) steer around wrecks; civilians flee from enemies and shelter; docked ships repair; the Connector Strut is gone and the Hab Module's side slots are hardpoints S; an Enemies panel places enemy groups and clears enemies and wrecks; stance buttons and V, right-click Attack and pod collection, captured crew in the top bar; a Mothership lost screen with Restart; combat is drawn (red enemies, tracers, wrecks, pods, flashes); ship stats in the selection panel, a hover tooltip, HP bars on damaged ships and the mothership's HP in the top bar; weapon parts in their ship's hull colour; camera pan (W A S D), follow (Alt+click) and Home; five combat showcase scenarios (fighter skirmish, turret defence, wrecks and pods, capture, civilians flee); mothership turrets now fire at targets straight ahead of their slot; game speed 0.05x to 32x for testing; landing ships reach the door before they disappear; bay doors open into dark tunnels that ships fly in and out of without stopping; a 100-against-100 battle next to 2,000 civilians steps in about 2.2 ms |
| M6b | **Civilian traffic (proposed, Las's idea 2026-12-08).** The mothership starts with civilian doors; civilians fly random routes between the doors that stay near the hull (edgy, not an orbit); routes are rebuilt when a building blocks one or adds an exit | Needs a design round with Las | proposed |
| M7 | **Later.** Economy spending, threat, journey, story and moral choices, research, factions, art | Needs new design rounds with Las | later |

## Side spikes (any time, on `dev`, code under `Assets/Spikes/`)
| Spike | Question | Done when |
|---|---|---|
| Blender export | Can an agent script a simple hull, export glTF and render a preview headless? | `.glb` and a PNG are produced; triangle count under 5,000 |
| Rendering check | How does the swarm look and run with a GPU? | Las opens the project after reviewing the pull |

## Tooling
| Tool | Purpose | Status |
|---|---|---|
| Showcase scenarios and slow motion | Scripted, data-driven set-ups in `Assets/Game/Scenes/Showcase.unity` that play one feature without clicks (factory release, drone construction, bay doors and lights, hull skirting); speeds 0.1x to 4x to watch short events; every scenario also runs as a PlayMode test | built 2026-12-07; checked by Las 2026-12-07 |

## Notes
- Do not start M0 before the environment works, or M1 before M0's test script works.
- Anything visual is Las's call. Agents verify logic; Las judges look and feel.
- Placeholder parts are simple primitives whose snap points are defined in data, not in models.
- Do not start M7 work before Las settles the deferred topics in `vision.md`.
