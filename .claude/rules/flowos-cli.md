# flowos CLI — known gaps

Trace ID: TRC-PROC-LEARNED-RULES-001

Always loaded and small on purpose (the living-always budget of `size_limits.py`): the gaps of the `flowos` CLI that an agent hits while working. One line per gap — **symptom → workaround → the ops issue that fixes it**. A line leaves this file **in the PR that closes its issue**: a prompt that still describes a defect the tool no longer has is worse than silence. `flowos pr validate` asks for it (flowos-ops#2885); `/garden` deletes the ones nobody retired. Do not cure with a prompt what the tool can do — the fix is the issue named on the line.

## Known gaps

- `git worktree add|remove` flips `core.bare=true` in the shared `.git/config` and every checkout then fails «must be run in a work tree» → no worktrees in the shared clone (`docs/process/pair-mode.md`); set it back with `git config core.bare false` → flowos-ops#2778
- no command reads the checks of a COMMIT on `main` (`flowos pr checks` is for a PR head; raw `gh` is refused by the guard, and so is the override) → read the daemon log or `flowos release builds` instead, and say what could not be read → flowos-ops#3020
- `flowos grant check` exits 1 both for «not granted» and for «could not ask» → read its message (the `grant-check` hook does: only «is not granted» refuses) → flowos-ops#3014
- `./dev.ps1 tools` fails `NETSDK1045` from a FlowOS checkout (the tool targets .NET 11, `global.json` pins SDK 10.0.300) → in the ops checkout: `DOTNET_CLI_HOME=<FlowOS>/.flowos-tooling/dotnet-cli-home bash scripts/build-cli.sh`, then re-arm the watch with `--takeover` → flowos-ops#3032
