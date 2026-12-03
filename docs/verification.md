# Verification

The dev VM has **no GPU and no live editor access for agents**. Agents verify logic; Las judges how it looks and feels.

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

Test assembly rules:
- EditMode test assemblies set `"includePlatforms": ["Editor"]`; otherwise Unity treats them as PlayMode and EditMode finds 0 tests.
- PlayMode test assemblies keep `"includePlatforms": []`.
- Sim tests live in `Assets/Sim/Tests` (EditMode); engine-level tests in `Assets/Game/Tests` (PlayMode).

## What an agent cannot check
- Look, feel, camera, UI layout, readability, art quality. Say what Las should look at.
- Real frame rate on a GPU. The VM does not measure it.

## Definition of done for a task
1. Compiles in batchmode with no errors.
2. All tests pass; new sim logic has tests that failed first.
3. Docs updated (`roadmap.md` status, `decisions.md`).
4. Report: what changed, how it was verified, what could not be verified, whether `dev` has unpushed commits.

## Before Las pulls to his host
Las reviews `dev` before he pulls it. He looks closely at changes to packages, `Editor/` scripts, hooks,
`.github/`, `.claude/`, `.mcp.json`, assembly definitions and anything that looks like a secret. Expect to explain such changes.
