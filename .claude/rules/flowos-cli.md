# flowos CLI — known gaps

Trace ID: TRC-PROC-LEARNED-RULES-001

Always loaded and small on purpose (the living-always budget of `size_limits.py`): the gaps of the `flowos` CLI that an agent hits while working. One line per gap — **symptom → workaround → the ops issue that fixes it**. A line leaves this file **in the PR that closes its issue**: a prompt that still describes a defect the tool no longer has is worse than silence. `flowos pr validate` asks for it (flowos-ops#2885); `/garden` deletes the ones nobody retired. Do not cure with a prompt what the tool can do — the fix is the issue named on the line.

## Known gaps

- `git worktree add|remove` flips `core.bare=true` in the shared `.git/config` and every checkout then fails «must be run in a work tree» → no worktrees in the shared clone (`docs/process/pair-mode.md`); set it back with `git config core.bare false` → flowos-ops#2778
- A PR for an issue whose branch `issue start` linked is a CLOSING PR unless opened with `--relates` (or `--stack k/n` below the last layer): `pr open --issue N` alone lists the issue as closing at once (`pr validate`: LINKED_BUT_NOT_CLOSING) and the only way back is close the PR and reopen with `--relates`, because the unlink happens BEFORE the PR exists. Measured 2026-11-25, flowos-ops, same repo: `--relates` with and without `--stack` unlinked and the merges closed nothing; the closings seen on #11261 / #7673 (and a cross-repo `pr open` that ignores `--body-file`) are not reproduced; nine PRs of #11443 on FlowOS (layers 1–9), all `--relates`, stayed Related → decide Closes vs Related before `pr open`, check `gh pr view <N> --json closingIssuesReferences`, reword with `flowos pr body <N> --file` → flowos-ops#3111 (#3138 warns at open; #3173 refuses a bare `pr open` on an issue that lists DoD items until `--closes` or `--relates` — `flowos update` first)
- `flowos pr open --issue N --relates` titles the PR with issue N's title, so a Related PR is named after a different change (#11510, #11511 on 26.11) → pass `--title` at open, or fix it with `flowos pr title <N> --file` → flowos-ops#3183
