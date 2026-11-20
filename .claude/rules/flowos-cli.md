# flowos CLI — known gaps

Trace ID: TRC-PROC-LEARNED-RULES-001

Always loaded and small on purpose (the living-always budget of `size_limits.py`): the gaps of the `flowos` CLI that an agent hits while working. One line per gap — **symptom → workaround → the ops issue that fixes it**. A line leaves this file **in the PR that closes its issue**: a prompt that still describes a defect the tool no longer has is worse than silence. `flowos pr validate` asks for it (flowos-ops#2885); `/garden` deletes the ones nobody retired. Do not cure with a prompt what the tool can do — the fix is the issue named on the line.

## Known gaps

- `flowos issue create` has no `--repo`, and no `flowos` command makes labels or milestones → file ops issues with `gh issue create --repo DMykhalchenko/flowos-ops`, labels with `gh label create`, milestones with `gh api` → flowos-ops#2889
- `flowos issue finish` / `pr open` refuse a body whose prose says «Closes #N» on a non-last layer, and `pr open --repo … --pr-repo …` prints the work context's definition-of-done warning for an unrelated issue → write «the closing line goes with layer 2» instead of the word, and ignore the DoD warning when `--issue` names the right issue → flowos-ops#2880
- `git worktree add|remove` flips `core.bare=true` in the shared `.git/config` and every checkout then fails «must be run in a work tree» → no worktrees in the shared clone (`docs/process/pair-mode.md`); set it back with `git config core.bare false` → flowos-ops#2778
