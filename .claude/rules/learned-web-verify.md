---
paths:
  - "src/Web/**"
  - "docs/ui/**"
  - ".claude/skills/verify/**"
---

# Learned gotchas — UI work and live verification

Trace ID: TRC-PROC-LEARNED-RULES-001

Scoped to the UI surface on purpose: loaded when a matching file is opened, not in every session. Same entry
contract and same rules as `learned-gotchas.md` (symptom, cause, the check that proves it, date, who found
it; no duplicate of the core; no host, address or token).

## Entries

### `board-gate` refuses `src/Web` edits after a Read of the board from a worktree
- **Symptom:** a session in a worktree Read the boards and `board-gate` kept refusing; no state file appeared in `$TMPDIR/flowos-board-gate/`.
- **Cause / check:** reads are recorded against the MAIN checkout's absolute path. Re-Read `<main checkout>/docs/ui/redesign/canvas/<Board>.html` and `board-index.md` with the Read tool; the state file then appears. Never fake a hook payload or use `FLOWOS_BOARD_GATE_OFF` to get around it.
- 2026-11-05 · Brushka

### A local dev server has the release flags OFF; staging has them ON
- **Symptom:** at 1440 px a local server showed no rail and a centred column; staging shows a rail and a body to the right edge. A wrong claim («the shell has no rail») reached a PR and a peer's re-measurement overturned a defect.
- **Cause / check:** `appsettings.Staging.json` → `Release` turns 25 flags on (`Shell.DesktopRail`, `Shell.MenuBoard`, `Calendar.PhoneBoards`, …); a plain `dotnet run` has them off. Before a 1440 / menu / calendar measurement, flatten `Release` of that file into `Release__<Group>__<Key>=true` env vars (skip `//` keys and `false` ones) and start the server with them (`.claude/skills/verify`, `staging-flags.js`); say in the PR which flag state the numbers are from.
- 2026-11-11 · Brushka
