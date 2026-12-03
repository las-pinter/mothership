# Mothership: agent instructions

Read this first, then `docs/vision.md`, `docs/architecture.md`, `docs/roadmap.md`.
`AGENTS.md` points here, so every harness gets the same rules.

## What this is
A hobby space RTS in Unity 6, inspired by Homeworld. The focus is the **mothership** and how the
**fleet ships** interact with it and each other. Owner: Las. Made for his own amusement.
You are one of several agents working in his development VM. You figure out the local
environment (Unity install, Blender, test runner) yourself. Environment facts live in the agent notes
outside this repo, not in the repo.

## Who decides what
| Topic | Decider |
|---|---|
| Game design (mechanics, rules, balance, look and feel, story) | **Las.** Propose options, do not invent and build. See "Deferred" in `docs/vision.md` |
| Architecture inside the agreed boundaries (`docs/architecture.md`) | You, and record it in `docs/decisions.md` |
| New packages, Editor scripts, build/CI config, `.github/` | **Ask Las first** (see "Protected paths") |

## Hard rules
- **The repo is public.** Never commit secrets, tokens, `.env`, licence files (`*.ulf`), or Unity credentials.
  Never commit paid or licensed assets (Asset Store content, fonts, sounds) or anything you cannot redistribute.
- Two branches: **`dev`** and **`main`**. All work is committed to `dev`. Do not create other branches.
  `main` is protected and stable: never commit, merge or push to it. Never force-push.
- Push `dev` only when Las asks. A release is a PR from `dev` to `main`, opened only when Las asks; Las merges it.
- Small commits with clear messages. Run the tests before every commit.
- Every commit made by an AI agent has its message heading prefixed with `ai:`, for example
  `ai: docs: update the roadmap`. No exceptions. Commits without the prefix are Las's own.
- Do not change `.github/`, `.githooks/`, `.claude/`, `.mcp.json`, `Packages/manifest.json` or `Packages/packages-lock.json`,
  or add `Editor/` scripts or `*.asmdef` files, without Las's approval in the task. Las reviews these paths before pulling.
- Binaries (`.blend`, `.fbx`, `.glb`, images, audio) are Git LFS tracked. If an LFS push fails, stop and tell Las; do not work around it.

## Code rules
- **Simulation is separate from presentation.** Everything gameplay-relevant lives in the `Mothership.Sim` assembly
  with *No Engine References* (no `UnityEngine`, no `MonoBehaviour`). Rendering, input and UI live outside it and read sim state.
- The sim is **deterministic**: fixed timestep, seeded RNG owned by the sim (no `UnityEngine.Random`, no global `System.Random`,
  no wall-clock time), stable iteration order. Same seed plus same inputs gives identical state.
- **Test first** for sim logic. Tests run in batchmode without a GPU and must stay fast.
- Data-driven content: ship classes, modules and research are data (ScriptableObjects or plain data files), not hard-coded.
- Prefer boring code. No speculative frameworks. Do the roadmap milestone you were given, nothing extra.

## Verification (what "done" means)
1. The project compiles with no errors in batchmode.
2. All EditMode and PlayMode tests pass (`docs/verification.md`).
3. For anything visual: say so plainly. **You cannot judge look and feel**; the VM has no GPU. Describe what Las should check.
4. Update the relevant doc (`roadmap.md` status, `decisions.md`).

## Reporting
End each task with: what changed, how you verified it, what you could not verify, and whether `dev` has unpushed commits.
