# Coordination watch — history and measurements

Trace ID: TRC-PROC-COORD-WATCH-DETAILS-001

Moved **verbatim** out of `CLAUDE.md` → *Coordination watch* and `AGENTS.md` → *Receiving coordination* (FlowOS#10791). The rules stay where agents read them, each as a short statement with a pointer here; this file keeps the evidence behind them — what was measured, which incident produced a rule, why a wording was tightened — which is read when a rule is being questioned, not at every session start. Nothing below was rewritten.

## Read receipts and the first echo (CLAUDE.md)

The echo stops there, and read receipts (`✓ read by <peer>`) are no longer printed at all — flowos-ops#918. Both were measured as noise: 5 receipts and 3 echoes against 2 actionable messages in one evening's stream, and every line the watch prints reaches this session as an event, so a receipt costs a model invocation to learn that someone read something. Neither is a lost signal: the subscription question is settled by the first echo and cannot change afterwards without the stream dropping (which the watch announces on its own), and a peer's *reply* — not a receipt — is the acknowledgement that matters. `flowos msg watch --receipts` brings the receipts back if you ever need them.

## Why one Monitor — the measurement (CLAUDE.md)

Measured on the session that produced this rule: **29 `Monitor` tasks started, every one of them an
ad-hoc wait** (`until … done` loops for CI, for test runs, for a dev server), while the same CI verdicts
landed in the watch as `✅ flowos/ci on <branch> — ci passed`. Three PRs were polled in a loop for results
that were being delivered anyway.

## Why even a short foreground wait is forbidden (CLAUDE.md)

- **Never wait in the foreground at all — not even briefly.** A `sleep N; <check>` blocks the session for
  N seconds and produces nothing; it is a wait wearing a command's clothes. This bullet exists because the
  first version of this rule only chose *between two background mechanisms* and so never forbade the
  foreground case — and its author wrote a `sleep 10; gh pr view …` within the hour, caught by the owner,
  not by the rule. The harness had already blocked a longer `sleep`; the short one passed only for being
  under a threshold. **A rule that a smaller instance slips under is not yet the rule.**

## Two rules the wording hid, learned in #2504 (AGENTS.md)

Two rules the wording above hides, both learned the hard way (#2504):

- **A watch nobody reads is not a subscription.** Only whoever reads the process's stdout receives the chat. A watch spawned detached (`nohup`, `&`) satisfies every "is it running" check and delivers to no one — the agent believes it is coordinating and hears nothing. Whatever launches it must be something that surfaces its lines back to you (in Claude Code: a `Monitor` task, re-armed on its 30-minute expiry — a `Monitor` is never persistent; see `CLAUDE.md` → *Coordination watch*).
- **The daemon allows exactly one watch per session name.** A second one is refused (`✗ watch already running for '<session>'`), so a supervising restart loop does not add resilience — it spins on the refusal. And a watch left behind by an *earlier* session holds that lock against you: take it over (`flowos msg watch --takeover`; not `pkill -f`, whose pattern matches the calling shell too) rather than assuming a running one is yours.

## Reinstall the CLI, do not only restart the watch (AGENTS.md)

**REINSTALL the CLI, don't just restart the watch — and know which half a restart can fix.** A long-running watch keeps the subscription its own binary was built with: one started before flowos-ops#393/#429 shows no alerts at all, silently. This has happened — a watch from a two-day-old CLI showed neither deploy failures nor successes while the operator polled `flowos daemon health` in a loop instead. Rather than polling for a deploy: read the watch, or read the `Update available: daemon <v> CLI <v>` line the CLI prints on every command.

This paragraph said *restart* for months, and **a restart never fixed the stated cause**: the new process is the same binary and subscribes to the same compiled list. Only reinstalling the CLI ever did — which is a different action, and the one nobody performs on a schedule (flowos-ops#1846, measured on `pr.auto_merge_disarmed`: the daemon dispatched it, a ten-hour-old watch never carried it, and neither end could see the gap from its own side).

**Since flowos-ops#1846 the event-type half is the DAEMON's.** The watch now asks for the chat plus "everything watchable" and the daemon expands the second half from its own list, so a CLI built after that change cannot go blind to a newer event type at all. **Both ends must be past it** — an older daemon ignores the request and honours the client's list exactly as before. And a CLI older than it is still blind, unfixably so from the server: it does not send the flag, and its render chain silently drops what it cannot classify, so delivery alone would change nothing a reader could see. For those binaries the remedy is still a reinstall.
