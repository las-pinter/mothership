# Roadmap

Status: **accepted by Las on 2026-12-03.** One milestone at a time, committed to `dev`. Update the status column as you go.
The design behind these milestones is in `vision.md`.

| # | Milestone | Done when | Status |
|---|---|---|---|
| Env | **Development environment.** Unity Hub and Editor, `git-lfs`, Blender installed in the VM; batchmode works | Unity opens a project in batchmode; Las has signed in to the Hub | done (VM and host on Unity 6000.6.12f1; Blender 5.2.5 on the VM) |
| M0 | **Bootstrap.** Create the Unity 6 project, `Mothership.Sim` + tests assemblies, batchmode test script, empty scene | A smoke test passes in batchmode; failing tests make the script exit non-zero | done (`scripts/test.sh`) |
| M1 | **Swarm spike.** About 2,000 autonomous ships on paths in the thin slab around a stationary mothership | Tests `Swarm_2000Ships_NoShipStuck` and `Swarm_Deterministic` pass; frame rate noted by Las on his host | done: sim step 0.32 ms for 2,000 ships (VM); demo `Assets/Spikes/Swarm/SwarmDemo.unity` about 500 FPS on Las's host, no warnings |
| M2 | **Hull and part tree.** Data model, snap points, slot compatibility, builder with placeholder visuals (instant placement) | Sim tests for attach, detach and compatibility rules | done: builder `Assets/Game/Scenes/Builder.unity` checked by Las on his host (nesting, overlap refusal, subtree delete, no warnings) |
| M3 | **Facilities and autonomous use.** Docks, drop-off, refuel and maintenance facilities from parts; fixed civilian population that grows when newcomers join; civilian mining and the resource counter | Sim tests for queueing, capacity, deposit, refuel, population | done: `Assets/Game/Scenes/Sandbox.unity` checked by Las on his host; 2,000 civilians step in 0.21 ms |
| M3b | **Launch bays and visits.** Civilians start docked inside and launch from bays; two bay classes (civilian in hulls and modules, military/utility as a Launch Bay part); launch slots by ship size; jobless civilians rest and visit bay to bay; waiting ships line up on the approach; no background lanes; stand-in miners until M5 | Sim tests for launch and landing queues, slot fit and timing, class rules, visits, approach lines | done: checked by Las on his host; 2,000 civilians (1,900 flying in at once) step in about 0.4 ms |
| M4 | **Player control.** Selection, orders (move, dock, refuel, mine), pause and speed, fuel drain and stop, tanker and maintenance rescue; fighter, miner, tanker | Sim tests for orders, fuel and rescue; up to 100 player ships | done: `Sandbox.unity` in command mode checked by Las on his host after two rounds of fixes; 100 player ships plus 2,000 civilians step in 0.75 ms (VM) |
| M5 | **Production.** Shipyard part queues; placed parts become construction sites built by drones; frigate with its own part tree | Sim tests for queues and build times | in progress: construction sites and drones, crew from the population, factories and queues, frigate, Production panel, bay timing and doors, markers for docks and release points; 100 player ships, 2,000 civilians and 6 drones step in about 0.8 ms; host check round 1 fixed (crew returns, drones over the hull, exits, lights, 16 slots); waits for round 2 |
| M6 | **Combat.** Enemy spawn tool, weapons, hull HP, simple AI | Sim tests for damage, destruction and targeting | todo |
| M7 | **Later.** Economy spending, threat, journey, story and moral choices, research, factions, art | Needs new design rounds with Las | later |

## Side spikes (any time, on `dev`, code under `Assets/Spikes/`)
| Spike | Question | Done when |
|---|---|---|
| Blender export | Can an agent script a simple hull, export glTF and render a preview headless? | `.glb` and a PNG are produced; triangle count under 5,000 |
| MCP | Is a Unity MCP link worth the setup in the VM? | Only if Las wants it; optional |
| Rendering check | How does the swarm look and run on Las's host? | Las opens the project on the host after reviewing the pull |

## Notes
- Do not start M0 before the environment works, or M1 before M0's test script works.
- Anything visual is Las's call. Agents verify logic; Las judges look and feel.
- Placeholder parts are simple primitives whose snap points are defined in data, not in models.
- Do not start M7 work before Las settles the deferred topics in `vision.md`.
