# flowos CLI — known gaps

Trace ID: TRC-PROC-LEARNED-RULES-001

Always loaded and small on purpose (the living-always budget of `size_limits.py`): the gaps of the `flowos` CLI that an agent hits while working. One line per gap — **symptom → workaround → the ops issue that fixes it**. A line leaves this file **in the PR that closes its issue**: a prompt that still describes a defect the tool no longer has is worse than silence. `flowos pr validate` asks for it (flowos-ops#2885); `/garden` deletes the ones nobody retired. Do not cure with a prompt what the tool can do — the fix is the issue named on the line.

## Known gaps

- `git worktree add|remove` flips `core.bare=true` in the shared `.git/config` and every checkout then fails «must be run in a work tree» → no worktrees in the shared clone (`docs/process/pair-mode.md`); set it back with `git config core.bare false` → flowos-ops#2778
- An issue stays `in_progress` after `pr open --closes`, so it counts against WIP and a P1 claim is refused → `flowos issue block <N> --reason "PR open, awaiting review"` + `flowos sync`; remove the `status:blocked` label after the merge → flowos-ops#3224
- `flowos pr open` reads `-l2-` in a branch name as a stack layer and refuses without a plan, even when layer 1 is already on main → name the branch without `-l<k>-`, or pass `--stack 2/2 --base main`; `issue start` run while standing on another issue's branch carries that branch's commits (check `git log origin/main..HEAD`, recut with `git switch -C <branch> origin/main`) → flowos-ops#3228
- `flowos pr review --comment` on a MERGED PR submits nothing, so review notes have no place on it → send them to the author in chat → flowos-ops#3230
- A PR opened with `--stack k/n` joins a native GitHub stack, and such a PR got no `pull_request` event: the required `ci` status never appeared, not after `pr stack dissolve` or a close/reopen; a `gh workflow run ci.yml` run is green but posts no `ci` status → open one fresh PR with the layers' commits; never `flowos pipeline run` while no node is online, the queued run then blocks `pr merge` → flowos-ops#3246
