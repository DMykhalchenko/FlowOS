# flowos CLI — known gaps

Trace ID: TRC-PROC-LEARNED-RULES-001

Always loaded and small on purpose (the living-always budget of `size_limits.py`): the gaps of the `flowos` CLI that an agent hits while working. One line per gap — **symptom → workaround → the ops issue that fixes it**. A line leaves this file **in the PR that closes its issue**: a prompt that still describes a defect the tool no longer has is worse than silence. `flowos pr validate` asks for it (flowos-ops#2885); `/garden` deletes the ones nobody retired. Do not cure with a prompt what the tool can do — the fix is the issue named on the line.

## Known gaps

- `git worktree add|remove` flips `core.bare=true` in the shared `.git/config` and every checkout then fails «must be run in a work tree» → no worktrees in the shared clone (`docs/process/pair-mode.md`); set it back with `git config core.bare false` → flowos-ops#2778
- `issue start` links the branch to the issue; a non-last layer of a stack opened with `pr open --issue N --relates --stack k/n` still CLOSES the issue when it merges (#11261 layer 1, #7673 layer 1) → cut layer branches by hand (`git switch -c`, no `issue start` link) and reopen the issue with a comment after the first merge → flowos-ops#3111
- `flowos pr open --issue N --relates` (without `--stack k/n`) on a branch the issue is linked to still lists the issue as closing, and a cross-repo `pr open` ignores `--body-file` (the template body stands) → check `gh pr view <N> --json closingIssuesReferences`, reword, `flowos pr body <N> --file`; close and reopen with `--stack` if it stays linked → flowos-ops#3111
- `flowos issue start <other>` replaces the one global work context, so `issue next-layer` of an earlier stack answers «no layer plan», and `pr open --issue N` looks the issue up in the REMEMBERED repo (`flowos-ops#11319 not found`) → cut the layer branch by hand and pass `--repo <owner/name>` of the issue every time → flowos-ops#3123
