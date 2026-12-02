# Verification

The dev VM has **no GPU and no live editor access for agents**. Agents verify logic; Las judges how it looks and feels.

## What an agent can check
| What | How |
|---|---|
| It compiles | Unity batchmode run with the project path; read the log for errors |
| Sim logic | EditMode tests on `Mothership.Sim` (fast, no scene) |
| Swarm and scene behaviour that needs the engine | PlayMode tests in batchmode with `-nographics` |
| Determinism | Run the same seed twice, assert identical final state |
| Blender output | Headless Blender: export a glTF, count triangles, render a preview with Cycles on CPU |
| Repo hygiene | `scripts/review-pull.sh <base> <head>` and `scripts/unpushed-check.sh` |

Use `-batchmode -nographics -runTests -testPlatform EditMode|PlayMode -testResults <file>` for Unity runs.
Check the exact flags against the installed Editor version and record the working command in `docs/environment-notes.md`.
Batchmode on Linux can be flaky; if a run hangs, kill it, record the symptom and retry once before reporting.

## What an agent cannot check
- Look, feel, camera, UI layout, readability, art quality. Say what Las should look at.
- Real frame rate on a GPU. The VM does not measure it.

## Definition of done for a task
1. Compiles in batchmode with no errors.
2. All tests pass; new sim logic has tests that failed first.
3. Docs updated (`roadmap.md` status, `decisions.md`, `environment-notes.md`).
4. Report: what changed, how it was verified, what could not be verified, branch name.

## Before Las pulls to his host
Las runs `scripts/review-pull.sh` on the branch. It flags changes to packages, `Editor/` scripts, hooks,
`.github/`, `.claude/`, `.mcp.json`, assembly definitions and secret-looking content. Expect to explain such changes.
