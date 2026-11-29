# flowos CLI — known gaps

Trace ID: TRC-PROC-LEARNED-RULES-001

Always loaded and small on purpose (the living-always budget of `size_limits.py`): the gaps of the `flowos` CLI that an agent hits while working. One line per gap — **symptom → workaround → the ops issue that fixes it**. A line leaves this file **in the PR that closes its issue**: a prompt that still describes a defect the tool no longer has is worse than silence. `flowos pr validate` asks for it (flowos-ops#2885); `/garden` deletes the ones nobody retired. Do not cure with a prompt what the tool can do — the fix is the issue named on the line.

## Known gaps

- `git worktree add|remove` flips `core.bare=true` in the shared `.git/config` and every checkout then fails «must be run in a work tree» → no worktrees in the shared clone (`docs/process/pair-mode.md`); set it back with `git config core.bare false` → flowos-ops#2778
- `flowos pr open` refuses a repository the daemon does not know (flowos-marketing), and the guarded `gh pr create` retry is denied by auto mode → push, then the owner opens the PR from the compare link → flowos-ops#3223
- An issue stays `in_progress` after `pr open --closes`, so it counts against WIP and a P1 claim is refused → `flowos issue block <N> --reason "PR open, awaiting review"` + `flowos sync`; remove the `status:blocked` label after the merge → flowos-ops#3224
