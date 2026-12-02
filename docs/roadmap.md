# Roadmap

Status: **proposed order, Las decides and reorders.** One milestone at a time, committed to `dev`. Update the status column as you go.

| # | Milestone | Done when | Status |
|---|---|---|---|
| M0 | **Bootstrap.** Create the Unity 6 project, `Mothership.Sim` + tests assemblies, batchmode test script, empty scene | A smoke test passes in batchmode; failing tests make the script exit non-zero | todo |
| M1 | **Swarm spike.** About 2,000 civilian ships on looping paths around a dock | Tests `Swarm_2000Ships_NoShipStuck` and `Swarm_Deterministic` pass; frame rate noted by Las on his machine | todo |
| M2 | **Mothership shell and docks.** Mothership with dock, drop-off and refuel bays; ships queue, use a bay, leave | Sim tests for queueing, capacity, fuel refill and resource deposit | todo |
| M3 | **Fleet ship control.** Select a ship, issue orders (move, dock, refuel), individual and group | Sim tests for the order system; basic selection in the Unity view | todo |
| M4 | **Build and economy.** Build queue on the mothership, resources gathered and spent | Sim tests for the economy; one buildable ship class | todo |
| M5 | **Customisation.** Hardpoints and modules on ships, data-driven | Sim tests that modules change ship stats; at least three modules | todo |
| M6 | **Research.** Unlock modules and ship parts | Sim tests for the research tree | todo |
| M7 | **Journey and combat.** Leave the hub, fight, escape the genesis | Depends on Las's answers to the open design questions | later |

## Side spikes (any time, on `dev`, code under `Assets/Spikes/`)
| Spike | Question | Done when |
|---|---|---|
| Blender export | Can an agent script a simple hull, export glTF and render a preview headless? | `.glb` and a PNG are produced; triangle count under 5,000 |
| MCP | Is a Unity MCP link worth the setup in the VM? | Only if Las wants it; optional |
| Rendering check | How does the swarm look and run on Las's host? | Las opens the project on the host after reviewing the pull |

## Notes
- M0 comes first and is a good first task for an agent. Do not start M1 before M0's test script works.
- Anything visual is Las's call. Agents verify logic; Las judges look and feel.
- Do not start M7 or art-heavy work before the design questions in `vision.md` are answered.
