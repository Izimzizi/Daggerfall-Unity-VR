# Contributing to DFUVR

How changes get from an idea into `main`. This applies to people and to coding agents (Claude Code and others). For how the code works, see `CLAUDE.md`.

## Repositories

- **This repo** is `Izimzizi/Daggerfall-Unity-VR`, a fork of `LokiusV/Daggerfall-Unity-VR` (upstream).
- Pull requests go to **this fork's `main`** unless a change is meant for upstream. Upstream contributions are their own PRs, opened from a branch based on `upstream/main`.
- To sync with upstream:
  ```
  git remote add upstream https://github.com/LokiusV/Daggerfall-Unity-VR.git   # once
  git fetch upstream
  git switch main && git merge upstream/main && git push origin main
  ```

## Branches

`main` is always in a working, released or releasable state. Nobody commits to it directly. Every change arrives through a pull request.

Work happens on short-lived topic branches, named by type:

| Prefix | For |
|---|---|
| `feature/` | New behaviour (`feature/panel-grab-poke`) |
| `fix/` | Bug fixes (`fix/crouch-stuck`) |
| `docs/` | Documentation only |
| `chore/` | Build, CI, tooling, cleanup |

- One topic per branch. If a second, unrelated thing comes up, start another branch for it.
- Branch from `main`. When work depends on a branch that hasn't been merged yet, branch from that branch instead ("stacking"). Say so in the PR, and rebase onto `main` once the parent merges.
- Keep a branch up to date with `git rebase main`, or with `git rebase <parent>` for a stacked branch. Rebase only your own branch before review; after that, prefer merging `main` in over rewriting history other people have pulled.
- Delete the branch after it is merged.

## Commits

- Use an imperative summary line of 72 characters or fewer that says what changed ("Add wrist quick menu and rework calibration"). Add a body that explains why when it isn't obvious.
- Each commit should build. Work-in-progress commits are fine on a topic branch. Start their summary with `WIP:` and say in the body what doesn't work yet. They get squashed when the PR merges.
- Commits written with an agent end with its `Co-Authored-By:` line.
- Never commit:
  - build output (`bin/`, `obj/`)
  - files copied from a game install
  - logs or screenshots
  - secrets
  - local editor and agent settings (`.claude/settings.local.json`)

## Testing

There are no automated tests, and CI only builds. The game needs SteamVR and a headset, so **every change that affects the game is tested in the headset before it is merged**.

1. Build: `msbuild DFUVR.sln /p:Configuration=Release`. Under the .NET SDK, use `dotnet msbuild DFUVR.sln -p:Configuration=Release`.
2. Install: copy `DFUVR/bin/Release/DFUVR.dll` to `<game>/BepInEx/plugins/`. If anything under `DFUVR/GameFolderFiles/` changed, copy that too.
3. Play the parts you touched. Then check that the basics still work:
   - the title menu with the laser
   - starting or loading a game
   - opening and closing the inventory
   - moving, turning and running
   - drawing a weapon
4. Check `<game>/BepInEx/LogOutput.log` for new errors and exceptions.

Write down which controller and headset you tested with. Bindings differ between Touch, Index, Vive and Frame.

Generated files: the SteamVR manifest and bindings in `DFUVR/GameFolderFiles/BepInEx/plugins/DFUVR_Input/` come from `tools/gen_steamvr_bindings.py`. Edit the script, rerun it, and commit the script and the regenerated JSON together.

## Pull requests

1. Push the branch: `git push -u origin <branch>`.
2. Open a PR against `main` (or against the parent branch, if stacked) with `gh pr create`. Open it as a **draft** while it is untested or WIP.
3. The description covers:
   - **What** changed, and **why**.
   - **Tested:** headset, controller, what was played, and what was *not* tested.
   - **Settings or files** the player has to update (new `Settings.txt` lines, new files in `GameFolderFiles`, rebinding in SteamVR).
4. CI (`.github/workflows/windows64.yml`) must pass.
5. Mark it ready for review once it has been tested in the headset.
6. Merge with **squash and merge**, so `main` gets one clean commit per change. Use a regular merge only when the individual commits are worth keeping.

## Releases

A release is a tag on `main`: `git tag vX.Y.Z && git push origin vX.Y.Z`. The CI artifact (`windows64`) is the package. Mention in the release notes anything players have to do: back up `KeyBinds.txt`, rebind in SteamVR, or new settings.

## Rules for coding agents

On top of everything above:

- **Before editing, check which branch is checked out.** If it is `main`, or a branch for a different topic, create the right topic branch first.
- **Commit, push, open PRs and create tags only when the user asks.** "Commit this" is not permission to push.
- **Never** do any of the following:
  - push to `main`
  - force-push a branch someone else has pulled
  - merge a PR
  - delete remote branches
  - skip hooks (`--no-verify`)
- You can't run the game. Say what you could not verify. Don't mark a PR ready until the user has tested it in the headset.
- Keep a branch to its topic. Report unrelated problems you notice instead of fixing them on the same branch.
- Follow the constraints in `CLAUDE.md`:
  - `Settings.txt` is positional; only append lines.
  - Don't edit `ThirdParty/OpenVR/`.
  - Don't write the player's DFU key bindings.
  - Don't call `DaggerfallUI.Instance` early.
