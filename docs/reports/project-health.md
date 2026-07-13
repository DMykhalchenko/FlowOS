# FlowOS Project Health Dashboard

Trace ID: TRC-REPORT-HEALTH-001

**This file is retired and is not regenerated.** It was hand-authored once
(2026-06-10) and nothing ever updated it — do not read it for current
project-health data, it will not reflect reality.

**Actual, regenerated source:** `.tmp/flowos/reports/<owner>-<name>/project-health.md`
— written weekly by the `flowos-ops` daemon's `ProjectReportScheduler`
(flowos-ops#550). Run `flowos report generate [--repo owner/name]` to refresh
it on demand instead of waiting for the weekly cadence.

Note the new generator is an MVP with a reduced section set (missing parent
relations, `status:blocked` issues, missing milestones) — it does not yet
reproduce this file's original full schema (missing traceability, orphaned
PRs, stale-issue detection, closed-milestone leakage). Format parity is a
tracked follow-up (flowos-ops#550's PR notes it explicitly).

See `.claude/skills/flowos-tooling/SKILL.md` → *Daemon-maintained artifacts*
for the full picture.
