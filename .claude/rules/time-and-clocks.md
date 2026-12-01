---
paths:
  - "tests/**"
  - "src/**/*.cs"
  - "src/**/*.razor"
---

# Time and clocks — no direct wall-clock reads (TIME-003)

Trace ID: TRC-PROC-LEARNED-RULES-001

Loaded when a `.cs`, `.razor` or test file is opened, not in every session. The rule: **code and tests do not read
`DateTime.UtcNow`, `DateTime.Now`, `DateTime.Today` or the `DateTimeOffset` forms directly.** A test that does passes
today and fails when the clock moves (measured under libfaketime: green at today's hours, red at later dates and at a
DST edge); production code that does cannot be tested at a fixed instant.

## What to write instead

- **Production:** take the clock as a dependency and ask it — `public sealed class Handler(TimeProvider clock)` →
  `var now = clock.GetUtcNow();`. Several constructors here already do (`OutboxDrainer`, `AnalyticsProjector`). Or take the
  instant as a parameter and let the caller supply it.
- **A studio-local day or hour:** use `StudioTime` (`src/Web/FlowOS.Web/Scheduling/StudioTime.cs`); do not convert a UTC read
  yourself.
- **A test:** `var clock = new FakeTimeProvider(new DateTimeOffset(2026, 11, 20, 9, 0, 0, TimeSpan.Zero));` and
  `clock.Advance(TimeSpan.FromMinutes(5));` — `FakeTimeProvider` is `Microsoft.Extensions.Time.Testing`, which `tests/Component` does NOT reference: there a test declares its own small clock class (`.claude/rules/learned-tests-and-build.md`). One fixed anchor per
  test class, every other instant as an offset from it.
- **A value the aggregate stamps itself** (`CreatedAt` from the real clock): assert that it is set
  (`Assert.NotEqual(default, x)`), never that it is later than a date — a date floor fails on a clock set before it. A query WINDOW around a fixed instant over such
  a stamp is the same trap, green only on the days near it: open it at both ends (#11762 reddened every PR from 29.11 12:00 UTC).

## Where it is enforced — one detector, one mask

All three read `tests/Architecture/FlowOS.Tests.Architecture/WallClockReadDetector.txt` (`pattern:` the read, `scope:` / `skip:`
the file mask, `exempt:` the files that name it on purpose); change it there and they move together.

1. **When you edit** — `flowos-edit-guard` (PreToolUse on Edit/Write) refuses an edit that RAISES a masked file's read count and
   names the fix. Net reads: replacing a read with a read, or removing one, passes.
2. **When you commit** — `scripts/tooling/wall-clock-read-check.ps1` scans the staged diff.
3. **In CI** — `WallClockReadGuardTests` (`TIME-003`: a file gained a read; `TIME-004`: the baseline is higher than the code).

## When a read is deliberate

Add the marker `flowos-guard:allow` to the edit, and edit `WallClockReadBaseline.txt` by hand (the baseline only shrinks, so
the review sees the line move). What the guards do not see: counts are per file, so removing one read and adding another in the
same file passes; a read inside a `/* */` block comment is counted (only `//` lines are skipped).
