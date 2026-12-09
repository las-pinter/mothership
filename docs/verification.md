# Verification

Agents work **without a GPU**. Agents verify logic; Las judges how it looks and feels.

## What an agent can check
| What | How |
|---|---|
| It compiles | Unity batchmode run with the project path; read the log for errors |
| Sim logic | EditMode tests on `Mothership.Sim` (fast, no scene); a guard test fails if the sim references a Unity assembly |
| Swarm and scene behaviour that needs the engine | PlayMode tests in batchmode with `-nographics` |
| Determinism | Run the same seed twice, assert identical final state |
| Blender output | Headless Blender: export a glTF, count triangles, render a preview with Cycles on CPU |

Run all tests with **`scripts/test.sh`** (both platforms; or `scripts/test.sh EditMode`). It exits 0 only when every
platform ran at least one test and all passed. It exits 1 on a failing test, a compile error (no results file),
a hang (`TEST_TIMEOUT`, default 600 s) or a run with zero tests. Results and logs go to `TestResults/` (ignored).
It uses the Editor version in `ProjectSettings/ProjectVersion.txt` from the Hub folder, or `UNITY_EDITOR`.
Batchmode on Linux can be flaky; if a run hangs, kill it, record the symptom and retry once before reporting.

**Commit gate:** `.githooks/pre-commit` runs `scripts/test.sh` before a commit that touches `Assets/`, `Packages/`,
`ProjectSettings/` or `scripts/`, and stops the commit if a test fails. Commits of docs only skip it. Enable it once
per clone with `git config core.hooksPath .githooks`. It tests the working tree, so stage or stash the rest first.

Test assembly rules:
- EditMode test assemblies set `"includePlatforms": ["Editor"]`; otherwise Unity treats them as PlayMode and EditMode finds 0 tests.
- PlayMode test assemblies keep `"includePlatforms": []`.
- Sim tests live in `Assets/Sim/Tests` (EditMode); engine-level tests in `Assets/Game/Tests` (PlayMode).

## Showcase scenarios (visual checks)
Open `Assets/Game/Scenes/Showcase.unity` and press Play. The picker (top right, under the top bar) lists the
scenarios; a click restarts the scene with that one. Each scenario sets the camera and the speed itself and pauses
after its last step; Space resumes it as a normal sandbox, and +/- step the speed (0.1x, 0.25x, 0.5x, 1x, 2x, 4x).
The `ScenarioRunner` component's `scenario` (index) and `restart` fields do the same from the Inspector or an
editor tool. A new scenario is a `ScenarioAsset` (Create > Mothership > Showcase Scenario) added to the runner's
list; `ShowcaseTests` then runs it fast-forwarded and checks its expected ship counts and sites, so update
`ScenarioCount` and the name list there too.

## What an agent cannot check
- Look, feel, camera, UI layout, readability, art quality. Say what Las should look at.
- Real frame rate on a GPU.

## Definition of done for a task
1. Compiles in batchmode with no errors.
2. All tests pass; new sim logic has tests that failed first.
3. Docs updated (`roadmap.md` status, `decisions.md`).
4. Report: what changed, how it was verified, what could not be verified, whether `dev` has unpushed commits.

## Before Las pulls
Las reviews `dev` before he pulls it. He looks closely at changes to packages, `Editor/` scripts, hooks,
`.github/`, `.claude/`, `.mcp.json`, assembly definitions and anything that looks like a secret. Expect to explain such changes.
