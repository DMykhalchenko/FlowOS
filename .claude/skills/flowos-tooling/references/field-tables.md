# Issue and PR field tables, and the config files that drive automation

Moved out of `SKILL.md` by FlowOS#4713: the skill was 150% of the 5,000-token
re-attach budget, so this material was silently dropped at the first compaction.

## Issue and PR field tables

Issue requirements — every issue needs a `type:*` label, `priority:P*` label, milestone, and (for Feature/Task/Bug) a parent relation:

| Type | Additional required fields |
|------|---------------------------|
| Epic | `Trace Scope:`, `Coverage Goal:` |
| Feature | `Parent relation: #N`, `Trace IDs:`, `Invariants Covered:`, `Events Affected:` |
| Task | `Parent relation: #N`, `Trace IDs:`, `Command/Query Scope:` |
| Bug | `severity:S*` label, `Regression Test Needed:` |

PR requirements (enforced by `flowos pr validate <N>`): required body sections `## Summary`, `## Related Issues`, `## Scope / Impact`, `## Validation`, `## Traceability`, `## Notes`; a `Trace IDs:` line under Traceability; a `Commands run / reason not run:` line under Validation; and a `Closes #N` or `Related: #N` reference. Use `flowos issue finish` / `flowos pr open` to generate a correctly structured body.

---

## Config files — source of truth for automation

Removed: `scripts/github/backlog-map.flowos.json` — the one-time bootstrap seed was retired in the
flowos-ops migration (`docs/process/context-routing.md` records it); `scripts/github/` no longer
exists in this repo. Native GitHub parent/child relations are canonical.

| Artifact | Owner | Purpose |
|----------|-------|---------|
| `.github/pull_request_template.md` | Repo config | PR body contract |
| `.github/ISSUE_TEMPLATE/*.yml` | Repo config | Required fields per issue type |
| `compose/config/appsettings.local.json` (flowos-ops deploy) | Daemon | Per-repo `Repositories[]` config — `DocsRoot`, working dirs, `SyncEnabled`/`CiEnabled`/`DeployEnabled` |
| `$env:APPDATA\flowos-ops\config.json` or `~/.config/flowos-ops/config.json` | Local machine | `flowos` CLI daemon URL/token, `repoRoot` (working checkout), `sourceRoot` (flowos-ops checkout) |

