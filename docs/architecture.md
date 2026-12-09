# Architecture

Status: **starting point, mostly proposals.** Items marked (decided) were agreed with Las; the rest
can be changed, but record changes in `decisions.md`.

## Engine and stack
| Item | Status |
|---|---|
| Unity 6 (6000.x) | (decided) |
| ECS/DOTS (Entities) for the large civilian swarm | (direction decided, confirm with the swarm spike, M1) |
| Scale target: about 2,000 autonomous ships for a large mothership, plus up to about 100 player ships | (decided) |
| Play space: thin slab, navigation on a plane, automatic height in a small band | (decided, see `vision.md`) |
| Render pipeline: URP (`com.unity.render-pipelines.universal` 17.6.0); settings in `Assets/Game/Settings` | (decided) |
| Input: Input System package 1.20.1 only | (decided; M4 controls in `vision.md`, Player control) |
| Blender for models | (decided) |
| Export format glTF (`.glb`) | (proposal) |
| Git LFS for binaries | (decided) |

## The key boundary (decided)
```
┌────────────────────────────┐        reads state / sends commands
│  Presentation (Unity)      │ ─────────────────────────────────────┐
│  rendering, input, UI,     │                                      ▼
│  audio, camera, VFX        │                          ┌──────────────────────┐
└────────────────────────────┘                          │  Mothership.Sim       │
                                                        │  (no Unity references)│
                                                        │  rules, orders,       │
                                                        │  docks, fuel, economy │
                                                        └──────────────────────┘
```
- `Mothership.Sim` is a plain C# assembly (*No Engine References*), unit-tested without Unity running a scene.
- Presentation never owns gameplay state; it reads it and sends **commands** (select, move, build, research).
- The swarm may use Unity ECS for performance. If so, the swarm logic still has a deterministic stepping function
  the tests can drive without rendering (`Step(dt)`), as in the old spike plan.

## Simulation rules (proposal)
- Fixed timestep, seeded RNG owned by the sim, stable iteration order, no wall-clock time. Determinism is tested.
- Commands in, state out. A replay is a seed plus a command log.

## Repo layout (decided at M0 and M2 for `Assets/Sim`, `Assets/Game`, `scripts/`; the rest is a proposal)
```
Assets/
  Sim/              Mothership.Sim (asmdef, no engine references): Swarm/, Parts/, Hub/ (World, Hub, registries),
                    Fleet/ (player ships, formations, missions, the parade, stances and fights),
                    Combat/ (enemies and their AI, hardpoints and gunnery, shots and hit geometry, wrecks, pods)
                    + Sim/Tests (EditMode)
  Game/             Mothership.Game (asmdef): presentation, input, UI + Game/Tests (PlayMode)
    Parts/          ScriptableObject types (HullAsset, PartAsset, PartCatalog) and the converter to sim definitions
    Content/        data assets: hulls, parts, the part catalog (data-driven)
    Builder/        ship builder; Scenes/Builder.unity
    Sandbox/        the live sandbox (world, time control, panels, builder mode); Scenes/Sandbox.unity
    Command/        command mode: selection, picking, context orders, control groups
    Showcase/       scripted showcase scenarios (ScenarioAsset data, ScenarioRunner, picker); Scenes/Showcase.unity,
                    scenario assets in Content/Scenarios. Presentation-side tooling: it drives the sandbox through the
                    same calls as the panels and input, never the sim's internals
  Spikes/           throwaway experiments in the default assembly, clearly labelled
blender/            Blender sources and export scripts
docs/               vision, architecture, roadmap, decisions, verification
scripts/            build/test helpers (test.sh runs all Unity tests in batchmode)
```

## Core domain sketch (proposal, follows the design in `vision.md`)
| Concept | Notes |
|---|---|
| Position | Plane coordinates plus a height clamped to the slab band; pathing is 2D, height is set by the sim |
| Hull | Data: faction, class, snap points, base stats |
| Part | Data: slot kind it fits, size, its own snap points, facilities, gadgets, build time |
| Snap point | Position, orientation, size and kind (part, hardpoint, utility, hybrid) on a hull or part |
| Ship | Hull + part tree; has hull HP, fuel, cargo, orders, owner side. Mothership, frigate and enemies are all ships |
| Facility | Provided by a part: dock, drop-off, refuel, maintenance dock, factory platform; has a queue and capacity; Dock Arms have a door (`FacilityRegistry.IsDoorOpen`) |
| Launch bay | On a hull or part: class (civilian, military/utility), slots by size, a launch pose, a door; ships launch and land through it (`BayRegistry`) |
| Construction site | A placed, unbuilt part on the tree node (`ShipTree.Attach(asSite)`); the hull's drones (`World.Construction`) add progress until it is complete |
| Factory | A part with a `FactoryDef` (roles, exit pose); `World.Production` holds one build queue per built factory and takes crew from the hub |
| Hull markers | Presentation only (`Game/Sandbox/HullMarkers`): read bays, berths, platforms, exits and the drone hatch from the sim each frame and draw them |
| World | Owns the shared facility and bay registries, asteroids, resources and the step order; holds the hub and the fleet (M4) |
| Order | Move, dock, launch, patrol, escort, guard, mine, refuel, attack, collect a pod (M6); individual or group; queued and applied at the next step, so it can be given while paused |
| Side and bodies | Player ships (`Fleet`), enemies (`World.Enemies`), civilians, pods and the mothership are bodies (`BodyRef`: kind and number); `Gunnery` sorts the hittable ones into a grid each step (`BodyGrid`) for shots and line checks |
| Hardpoint and shot | A ship class or weapon part carries hardpoints (pose, weapon, arc); `Gunnery` fires the ready ones, `Shots` moves projectiles and finds the first hit (ship, wreck or hull box, `HitGeometry`) |
| Wreck and pod | `Wrecks` holds destroyed ships' wrecks (HP, a cell grid for steering, `WreckSteering`); `Pods` holds escape pods (fuel, rescue, capture) |
| Bay tunnel | Presentation reads `World.TryGetTunnel` to draw ships in a bay slot inside the tunnel; the builder cuts the opening into the drawn hull (`BayTunnels`, `BoxCarver`); the sim's hull stays solid |
| Civilian door | Part data (`DoorDef`, a pose); `ShipTree.Doors()` lists the doors of built parts, `World.Doors` holds them; the builder cuts them like bays and `HullMarkers` draws their rim lights |
| Lane net | `LaneNet.Build` makes the two-way lanes from the built boxes' outline (`World.Lanes`, rebuilt when the built-part set changes, `LanesVersion`); a civilian's trip is a `LaneFlight` (waypoints, progress); `LaneGaps` holds each ship behind the one ahead in its lane |
| Autonomous agent | Civilian, maintenance ship or construction drone; picks jobs from installed facilities; shares their queues with fleet ships |
| Population | Fixed civilian count; grows only when newcomers join (sandbox: Add buttons) |

## Do not do yet
- No networking, no save system, no UI polish, no art pipeline beyond the Blender export spike.
- Nothing from the deferred list in `vision.md` (economy spending, threat, journey, research, more factions).
