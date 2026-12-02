# Architecture

Status: **starting point, mostly proposals.** Items marked (decided) were agreed with Las; the rest
can be changed, but record changes in `decisions.md`.

## Engine and stack
| Item | Status |
|---|---|
| Unity 6 (6000.x), Linux editor on Ubuntu 24 | (decided) |
| ECS/DOTS (Entities) for the large civilian swarm | (direction decided, confirm with the swarm spike, M1) |
| Scale target: about 2,000 civilian ships as a plausible real load | (decided, Las: "just an example, but it pretty much can be") |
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

## Repo layout (proposal)
```
Assets/
  Sim/              Mothership.Sim (asmdef, no engine references) + Sim/Tests
  Game/             presentation: scenes, prefabs, input, UI
  Content/          data: ship classes, modules, research (data-driven)
  Spikes/           throwaway experiments, clearly labelled
blender/            Blender sources and export scripts
docs/               vision, architecture, roadmap, decisions, verification, environment notes
scripts/            build/test helpers (review-pull.sh and unpushed-check.sh already exist)
```

## Core domain sketch (proposal, to be validated with Las's answers in `vision.md`)
| Concept | Notes |
|---|---|
| Ship | Class + installed modules at hardpoints; has fuel, cargo, orders |
| Module | Data-defined part (stats, hardpoint type, build cost) |
| Mothership | A ship with many hardpoints and bays; same module system if Las agrees |
| Dock / Drop-off / Refuel | Bays on the mothership with a queue and capacity; ships request, wait, use, leave |
| Order | Move, dock, refuel, drop off, attack...; individual or group |
| Civilian | Autonomous agent following a path graph; shares dock queues with fleet ships |

## Do not do yet
- No networking, no save system, no UI polish, no art pipeline beyond the Blender export spike.
