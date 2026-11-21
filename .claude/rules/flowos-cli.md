# flowos CLI — known gaps

Trace ID: TRC-PROC-LEARNED-RULES-001

Always loaded and small on purpose (the living-always budget of `size_limits.py`): the gaps of the `flowos` CLI that an agent hits while working. One line per gap — **symptom → workaround → the ops issue that fixes it**. A line leaves this file **in the PR that closes its issue**: a prompt that still describes a defect the tool no longer has is worse than silence. `flowos pr validate` asks for it (flowos-ops#2885); `/garden` deletes the ones nobody retired. Do not cure with a prompt what the tool can do — the fix is the issue named on the line.

## Known gaps

- `git worktree add|remove` flips `core.bare=true` in the shared `.git/config` and every checkout then fails «must be run in a work tree» → no worktrees in the shared clone (`docs/process/pair-mode.md`); set it back with `git config core.bare false` → flowos-ops#2778
- `flowos issue next-layer` on `main` after the previous layer was squash-merged answers «cut from layer k's branch, you are on main» (that branch is spent) → `git switch -c <name> origin/main`, then `flowos pr open --stack k/n --issue N --relates --branch <name>` → flowos-ops#2951
- `flowos review list` reads `to review · opened by unknown` for a PR whose opener the daemon cannot name; it may be your own → check `gh pr view <N> --json author` and who ran `pr open`; the hook `pending_reviews` skips `unknown` → flowos-ops#2952
- `flowos issue start` creates the branch on GitHub (linked) but leaves the local one with no upstream: a bare `git push` pushes nothing and `pr open` answers «No commits between» → `git push -u origin HEAD` → flowos-ops#2948
- A `Related:` / stack PR can still list its issue in `closingIssuesReferences`, and the merge then closes it early (the daemon re-closes a reopen); cause not found → check `gh pr view <N> --json closingIssuesReferences` is empty BEFORE merging → flowos-ops#2950
