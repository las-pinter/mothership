# Decisions

Newest at the bottom. Add an entry whenever you make a choice a later agent would otherwise have to rediscover.
Format: date, decision, who decided, why.

| Date | Decision | Decided by | Why |
|---|---|---|---|
| 2026-11-30 | Engine: **Unity 6** (over Unreal and Godot) | Las, after research | Best fit for the swarm (ECS/DOTS) and tooling; official Linux editor on Ubuntu |
| 2026-11-30 | Agents use Claude Code or opencode over APIs; no local LLM agents | Las | Preference |
| 2026-11-30 | Simulation logic in a separate assembly without Unity references | Agreed in design | Fast deterministic tests without a GPU |
| 2026-11-30 | Git LFS for `.blend` and other binaries | Agreed in design | Repo size |
| 2026-11-30 | Repo `las-pinter/mothership` is **public** | Las | "Does not matter that much." Consequence: no secrets, no licensed assets |
| 2026-12-01 | Dropped the Docker dev-container route. Licensing Unity Personal needs the Unity Hub and a browser, which the locked-down container lacked | Las | Simpler: run the agent and Unity in his existing Ubuntu 24 VM |
| 2026-12-01 | No GPU in the VM | Las | Not worth the passthrough effort; agents verify by batchmode and tests, Las judges visuals on his host |
| 2026-12-02 | Agents use a **fine-grained GitHub personal access token** limited to selected repos, not a personal SSH key | Las | Non-personal credential with limited scope |
| 2026-12-02 | Token permissions: Contents and Pull requests read/write, Metadata read; **no** Workflows, Administration, Actions or Secrets | Recommended by an agent, Las to confirm | Without Workflows, a push cannot change `.github/workflows/` |
| 2026-12-02 | Releases stay a manual step by Las | Recommended, Las to confirm | Publishing should be deliberate |
| 2026-12-03 | Branching: all work on `dev`, pushed now and then; a release is a PR from `dev` to `main`. `main` is protected and stable. No feature branches | Las | Sole developer; feature branches add overhead without benefit |
| 2026-12-03 | Environment notes moved out of the repo into the agents' own notes; `docs/environment-notes.md` removed | Las | Environment facts are kept with the agent notes |
| 2026-12-03 | Game design aligned: Frostpunk-like ship builder; sandbox tech demo first; 3D look with 2D control on a thin slab; hull + part tree on physical snap points; free but timed building; civilian count scales with mothership and fleet size. Full record in `vision.md`, milestones in `roadmap.md` | Las, in a design interview | The original idea was too vague to scope milestones |
| 2026-12-03 | Two-machine split: the VM (no GPU) runs Unity Hub + Editor in batchmode only and Blender headless; Las's host (RTX 4070) runs the Editor and Blender windows. Both use the same Editor version; code moves through `dev` on GitHub, no shared folder | Las | The VirtualBox VM has no usable GPU for the Editor window |
| 2026-12-03 | Tool versions: Unity 6.3 LTS, installed as 6000.3.30f1 (pinned in `ProjectVersion.txt` at M0; Las's host must match), Blender 5.2 LTS (5.2.5) from the official archive | Agent, within the agreed stack | Latest LTS lines at the time; LTS keeps scripts and the project stable |
| 2026-12-03 | Unity changed to the 6.6 Update release, 6000.6.12f1, replacing 6.3 LTS; move to 6.7 LTS once it is released. Las's host must match | Las | Unity recommends Update releases for new productions; upgrading is cheapest before the project exists |
| 2026-12-03 | AI commits carry the heading prefix `ai:` (as in tarragon). The 9 earlier AI commits on `main` and `dev` were rewritten with the prefix and force-pushed once, a one-time exception to the no-force-push rule | Las | AI and human work stay distinguishable in the history |
| 2026-12-02 | Removed the container route's files (`.devcontainer/`, sandbox scripts and tests, Spike 1 report) and the `review-pull.sh` / `unpushed-check.sh` scripts | Las | Legacy; Las reviews pulls himself |
| 2026-12-03 | M0 layout: Unity project at the repo root; `Mothership.Sim` asmdef in `Assets/Sim` with `noEngineReferences: true` and a guard test; EditMode tests in `Assets/Sim/Tests`; PlayMode tests in `Assets/Game/Tests`; scene `Assets/Game/Scenes/Main.unity`; `scripts/test.sh` as the single test entry point | Agent; asmdefs and `com.unity.test-framework` 1.8.0 approved by Las | Matches the proposed layout; one command for agents and Las |
| 2026-12-03 | Kept the Unity 6.6 template's IDE packages (`com.unity.ide.rider`, `com.unity.ide.visualstudio`) | Agent | Las edits code on his host; the packages do nothing in batchmode |
| 2026-12-03 | Render pipeline: URP 17.6.0 replaces the deprecated Built-in pipeline that `-createProject` produced; a PlayMode test guards it | Las | Built-in is deprecated in Unity 6.6; Entities Graphics (likely for the swarm) needs URP or HDRP; HDRP is too heavy |
| 2026-12-03 | Input: `com.unity.inputsystem` 1.20.1 only (Active Input Handling = Input System Package); the old Input Manager is off; a PlayMode test guards it. The control scheme itself is still Las's to design | Las | The Input Manager is marked for deprecation in Unity 6.6 |
| 2026-12-03 | Civilian swarm in plain C# `Mothership.Sim` (struct-of-arrays, `System.Numerics`), not ECS; drawn with `Graphics.RenderMeshInstanced` | Las | 2,000 ships step in about 0.3 ms on the VM, far below the 33 ms tick; keeps the sim engine-free and testable |
| 2026-12-03 | Swarm rules: closed-loop lanes where ships keep a minimum gap and never overtake; 20 % of ships fly point-to-point trips by polar interpolation (never through the hull); no interaction between trip ships | Las | Simplest traffic that looks busy; details in the M1 study |
| 2026-12-03 | Sim ticks at a fixed 30 Hz, decoupled from the frame rate; the renderer interpolates between the last two steps | Las | Determinism and stable test results independent of FPS |
| 2026-12-04 | Slot fit rule: a part has a kind (part, weapon, utility) and a size (S, M, L) and fits a slot of the same kind and equal or bigger size; a hybrid slot takes a part or a Large weapon | Las | Simple, readable; hybrid keeps its "big weapon" meaning |
| 2026-12-04 | Parts may not overlap: oriented collision boxes, separating-axis test, 0.01 m tolerance; a part is not tested against its own parent. The boxes are also the placeholder visuals | Las (agent: tolerance, visuals) | What you see is what collides |
| 2026-12-04 | Detach removes the whole subtree; parts face along their slot with no player rotation; no save/load in M2 | Las | Smallest builder that works |
| 2026-12-04 | Hulls and parts are ScriptableObjects in `Mothership.Game`, converted to plain sim definitions at load; new `Mothership.Game` asmdef | Las | Inspector editing on the host; sim stays engine-free and testable |
| 2026-12-04 | `OrbitCamera` moved from the swarm spike into `Mothership.Game` | Agent | Shared by the builder and the swarm demo |
| 2026-12-04 | Civilian population is fixed and grows only when newcomers join (sandbox: Add 10 / Add 100, start 100, cap 2,000). Replaces "population scales with mothership and fleet size" (2026-12-03) | Las | Frostpunk-like: people join, they do not multiply |
| 2026-12-04 | Civilian jobs by most room: miners (drop-off room), shuttles (dock room), the rest background traffic; jobs without their facility fall back to traffic | Las | The hub reacts to what is built |
| 2026-12-04 | All four facilities in M3: dock, drop-off, refuel point, maintenance dock (3 rescue ships each); berths with first-come-first-served queues and shortest-wait choice; fuel for job ships only, refuel below 30 % or before a leg that would cut into it | Las (agent: refuel-ahead rule) | Living hub with visible needs |
| 2026-12-04 | Asteroid fields 2-4 km from the mothership (was 3-6 km) | Las | A slow miner must reach a field and return on one 4-minute tank |
| 2026-12-04 | Hub in `Mothership.Sim` (`Hub`, `Traffic` (removed in M3b), `FacilityRegistry`, `Route`); one live Sandbox scene with the builder as a mode; hub numbers in a `HubSettings` asset | Agent | Sim stays engine-free; 2,000 civilians step in about 0.2 ms |
| 2026-12-04 | Civilians start docked inside and launch and land through launch bays; slots by ship size (S/M/L, 1/2/3 s per slot), landings before launches, first come first served; the background lanes are removed from the hub (the M1 swarm demo stays) | Las | Homeworld-like docked start; no aimless circling |
| 2026-12-04 | Two bay classes: civilian (hull bow and stern 2S+1L each, Dock Arm 2M, Hab Module 2S) and military/utility (new Launch Bay part, 2M). Stand-in miners and maintenance ships use only military/utility bays; without a Launch Bay nobody mines and nobody is rescued | Las | Military and utility ships need built bays |
| 2026-12-04 | Jobless civilians rest docked 30-120 s and then visit another bay; a job ends with the ship flying home to dock; newcomers fly in from 6 km and dock; docking refuels | Las | Purposeful traffic |
| 2026-12-04 | Waiting ships hold on a line in front of the berth or bay (80 m out, 40 m apart) and glide at 30 m/s; no holding circle, no snaps. `BayRegistry` mirrors `FacilityRegistry`; `Traffic` is deleted | Agent | Smooth queues; one pattern for both registries |
| 2026-12-04 | `Route` keeps a constant speed on the polar sweep (progress follows the local path rate; length by numeric integration) | Agent | Uniform angle steps made far-out ships fly up to 40 % too fast |
| 2026-12-04 | `World` owns the facility and bay registries, asteroids, resources and step order; `Hub` (and later the player fleet) use it with fixed registry id ranges: civilians, maintenance ships, player ships. Asteroids now use their own generator, so a seed gives a different layout than in M3b | Agent | Player ships share berths, queues and bays with civilians |
| 2026-12-04 | Player `Fleet` beside `Hub` in the `World`: ships added docked (immediately, like Add civilians) and launched through military/utility bays; orders (move, dock, launch) are queued and applied at the next step; a move order to a ship inside or landing launches it afterwards; line and bay geometry is shared in `World` | Agent | Commands in, state out; one geometry for civilians and player ships |
| 2026-12-04 | Formations: slots by a pure `Formation` helper (sunflower cluster, line abreast, wedge, wall with rows in height), spacing 3 ship lengths of the largest ship; ships are matched to slots left to right across the direction of travel. Separation: pairs closer than 2 ship lengths push apart (capped at half the speed per tick); a flying ship keeps the push as a fading route offset; a holding ship yields and stays where pushed | Agent, within Las's Q9 and Q25 | Spacing above the safety radius avoids jitter; simple and deterministic |
| 2026-12-04 | Determinism means same build, same machine: the sim uses `MathF` trigonometry, which may differ in the last bit across platforms | Agent | Replays and tests run on one machine; cross-platform lockstep is not a goal |

## Facts that came out of the container attempt (may still be useful)
- Unity Personal licensing needs the Unity Hub sign-in; manual `.alf`/`.ulf` activation does not work for Personal.
- Unity Editor 6000.3.10f1 started in the container, saw the RTX 4070 via Vulkan and had no missing libraries,
  but it never got past the licence prompt, so no project was opened.
- GitHub LFS uploads go to a separate storage host; a locked-down network can block LFS pushes.
- Analytics host `cdp.cloud.unity3d.com` is not needed for licensing.
