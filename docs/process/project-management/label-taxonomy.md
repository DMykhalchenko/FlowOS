# FlowOS Label Taxonomy

Trace ID: TRC-PROC-LABELS-001

**The source of truth is [`.github/labels.json`](../../../.github/labels.json), not this page.** The manifest
declares every label the repository may have; `scripts/tooling/labels-reconcile.ps1` brings GitHub into line
with it; `LabelTaxonomyGuardTests` fails the build when this document and the manifest disagree. This page
explains the families and the rules — it is not the registry.

## Add a label in the manifest, never in the GitHub UI

A label clicked into existence in the UI is a label no tool was taught to read.

The reason is sharper than tidiness (#2313): **`IssueFieldValueInferrer` matches labels by exact equality.**
A label one space away from the one a tool looks for is not a weaker signal — it is *no* signal, silently,
and it looks perfectly correct in the GitHub UI. A spaced twin — **status:&nbsp;ready**, one space after the
colon — sat beside `status:ready`; two issues carried it and no inference ever saw them. That is the
collision the guard now blocks: two labels may never collapse to the same key once whitespace is stripped.
(Retired label names appear in this document as prose, never in backticks: a backticked name here means the
label exists.)

```powershell
./scripts/tooling/labels-reconcile.ps1          # plan (dry-run); exits 2 on drift
./scripts/tooling/labels-reconcile.ps1 -Apply   # reconcile GitHub to the manifest
```

Retiring a label is a manifest edit too: move it to `retired` with a `reason` and, when anything carries it,
a `replaceWith`. The script migrates open items onto the replacement, then deletes the label.

## Type

Exactly one per issue. **Task vs Bug:** `type:task` for planned work with no wrong behaviour today;
`type:bug` when behaviour is wrong, reproducible, and needs severity triage.

`type:epic` · `type:feature` · `type:task` · `type:bug` · `type:chore`

## Priority

`priority:P0` · `priority:P1` · `priority:P2` · `priority:P3` · `priority:P4`

## Severity (bugs)

`severity:S1` · `severity:S2` · `severity:S3` · `severity:S4`

## Status

Mirrors the Project status field for the tools that read labels rather than project fields.

`status:open` · `status:ready` · `status:in-progress` · `status:in-review` · `status:blocked` ·
`status:needs-info` · `status:deferred`

`status:blocked` carries a written reason — a native `blocked by` relation plus a comment — or it is not
allowed (owner, 2026-10-19; [collaboration-workflow.md](collaboration-workflow.md) → *Status Transition
Policy*). Count blocked issues by this label on GitHub, not by `project-health`, which can list fewer
(flowos-ops#2469).

## Domain — the one area-like family that is *read*

`domain:*` drives **Owner Role**, and therefore which subagent an issue routes to (see
[context-routing.md](../context-routing.md)). It is the only area-like family any tool consults — which is
why the parallel `area:*` family was retired in #2313: it said the same thing and nothing listened.

`domain:analytics` · `domain:architecture` · `domain:attendance` · `domain:auth` · `domain:booking` ·
`domain:ci` · `domain:content` · `domain:content-hub` · `domain:conversations` · `domain:crm` ·
`domain:developer-platform` · `domain:documentation` · `domain:gamification` · `domain:infra` ·
`domain:integrations` · `domain:leasing` · `domain:memberships` · `domain:notifications` · `domain:ops` ·
`domain:payments` · `domain:platform` · `domain:practitioner` · `domain:process` ·
`domain:project-management` · `domain:quality` · `domain:relationships` · `domain:scheduling` ·
`domain:security` · `domain:shop` · `domain:telegram` · `domain:telegram-bot` ·
`domain:telegram-miniapp` · `domain:testing` · `domain:tooling` · `domain:trust` · `domain:ui`

The nine labels #12546 declared here had grown in the GitHub UI; each is one `IssueFieldValueInferrer`
(flowos-ops) already maps to an Owner Role. Those it does not map routed nowhere and were retired onto the
label they duplicate.

## Risk

`risk:security` · `risk:tenant-isolation`

## Size (optional)

`size:XS` · `size:S` · `size:M` · `size:L` · `size:XL`

## Cross-cutting

Orthogonal to domain — an issue may carry these alongside any other family.

- `source:community` — reported by a real user, not by the team.
- `human-only` — needs a human: taste, product judgement, or an account no agent holds. Agent
  work-selection skips it (flowos-ops#566).
- `audience:practitioner` · `audience:studio` · `audience:client` — who a release note is for (`changelog.md`). An
  issue may carry several; **no audience label means internal and the issue is left out of the changelog**.
- `tenant` — touches tenancy.
- `audit` — audit-trail / traceability work.
- `marketing-blocker` — a main user path does not work, or does not do what a public material about the product
  says, so that material cannot be made or published. Set on a `type:bug` together with `priority:P1`; a closed
  issue keeps it as the record ([release-windows.md](release-windows.md) → *After a promotion*).
- `tech-debt` — deliberate debt being repaid.
- `dependencies` — a dependency update; `.github/dependabot.yml` sets it on every Dependabot PR.
- `good first issue` — needs no internal context: an outside contributor can start from the issue body alone
  (#12542 item 5). The spaced name is the one GitHub's contributor pages look for.

## See also

- `release-windows.md` — the hotfix-lane criteria and the bug-vs-feature prioritization read these
  families (`type:*`, `priority:*`, `severity:*`, `risk:security`, `risk:tenant-isolation`).
