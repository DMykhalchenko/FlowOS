# Context Routing and Knowledge Ownership Model

Trace ID: TRC-KNOWLEDGE-ROUTING

**What:** which doc owns which knowledge area, and what to load per command/role/team.
**Answer:** see the Knowledge Ownership Model table below; `flowos context` is the exhaustive per-file index, this file is the ownership layer on top of it.
**Status:** as-built.

## Purpose

Define one authoritative source of truth for each knowledge category, and route AI/contributor context loading by command, role, and team — without creating competing sources of truth.

Finding a doc goes through two surfaces: `flowos context` (the generated, always-fresh per-file index — `flowos context rebuild` → `.tmp/flowos/context-index/flowos-context-guide.md`, ranked and grouped by workflow) for the exhaustive list, and `docs/README.md` (the stable top-level areas map) to pick an area. This document is the third surface: it defines *which source of truth owns* each knowledge area and *when* to consult which documentation.

**A doc not in the generated index is a smell.** The index walks all of `docs/**/*.md` on every commit, so a doc that never surfaces there is either misplaced, orphaned, or should not exist as a standalone file — check `flowos-context-guide.md` before assuming a new doc is discoverable.

### Answer-at-top convention

When a doc exists specifically to solve a discoverability problem (a router, an ownership table, a "where do I find X" doc), put a 3-line header directly under the title: **What** this doc is, the **Answer** (the fact or pointer itself, not a promise to read further), and **Status** (`aspiration` — describes intended/target state, not yet true of the running system — or `as-built` — describes what the code does today). This is a targeted convention for high-traffic router docs, not a retrofit mandate for all of `docs/` — apply it where a reader's first question is "where do I look," not to every doc.

---

## Knowledge Ownership Model

| Knowledge Area | Source of Truth |
| --- | --- |
| Architecture decisions | `docs/architecture/*` |
| Domain design | `docs/domain/*` |
| Bounded contexts | `docs/domain/bounded-contexts.md` |
| Domain workflows | `docs/domain/workflows.md` |
| Ubiquitous language | `docs/domain/ubiquitous-language.md` |
| Aggregates and invariants | `docs/domain/aggregates.md`, `docs/domain/invariants.md` |
| Events catalog | `docs/domain/events.md` |
| Commands and queries | `docs/domain/commands-and-queries.md` |
| Stack and technology | `docs/architecture/stack.md` |
| Module and solution structure | `docs/architecture/solution-structure.md`, `docs/architecture/module-boundaries.md` |
| Persistence and data model | `docs/architecture/persistence-strategy.md`, `docs/architecture/data-model.md` |
| Security and authorization | `docs/architecture/security.md`, `docs/architecture/authorization-model.md` |
| Tenant strategy | `docs/architecture/tenant-strategy.md` |
| Privacy and compliance | `docs/architecture/privacy-and-compliance.md` |
| Error handling | `docs/architecture/error-handling.md` |
| Localization | `docs/architecture/localization.md` |
| Telegram Bot runtime | `docs/architecture/telegram-bot-runtime.md` |
| Testing strategy | `docs/architecture/testing-strategy.md` |
| SDLC and release | `docs/architecture/sdlc.md` |
| Completion criteria | `docs/process/definition-of-done.md` |
| Change policy | `docs/process/change-rules.md` |
| Planning metadata | GitHub Project fields |
| Issue format | `.github/ISSUE_TEMPLATE/*` |
| PR format | `.github/pull_request_template.md` |
| Traceability | `.github/ISSUE_TEMPLATE/*`, `docs/process/project-management/issue-traceability-rules.md` |
| GitHub PM workflow | `docs/process/project-management/github-project-management.md` |
| PM automation | `docs/process/project-management/pm-operating-instructions.md` |
| GitHub automation commands | `flowos` CLI (see the `flowos-tooling` skill for the full command reference) |
| GitHub state snapshots | `.tmp/flowos/state/github-state.json`, maintained by the `flowos` daemon (`flowos sync`) |
| Label, milestone, and project field config | Native GitHub relations/labels are canonical (the one-time `scripts/github/*.flowos.json` bootstrap seed files were removed with `tools/FlowOS.Tools.GitHub/` during the `flowos-ops` migration) — see the `flowos-tooling` skill for the current config-files source-of-truth |
| Documentation discovery | `flowos context` generated index (exhaustive, ranked) + `docs/README.md` (top-level areas map) |
| AI agent rules and subagents | `AGENTS.md`, `.claude/agents/` |
| UX and information architecture | `docs/product/ux-ia.md` |
| UI design system | `docs/ui/design-policy.md` |
| MVP scope | `docs/product/mvp-scope.md` |
| Platform billing (studio→platform subscription) | `docs/ui/blueprints/billing-subscription-ux.md` (UX/lifecycle), `docs/adr/0017-order-and-settlement-ledger-in-payments.md` (ledger architecture) |
| Client↔studio payments (bookings, memberships, shop) | `docs/patterns/payment-patterns.md` |
| Platform/client payment separation rule | `docs/architecture/saas-readiness.md` → *Payments and Billing Separation Checklist* |

No knowledge category has multiple authoritative locations. Cross-references are allowed; duplicated definitions are not.

---

## Command / Task Routing

Load only the context relevant to the task at hand.

| Command / Task | Primary context to load |
| --- | --- |
| `design` | `docs/domain/bounded-contexts.md`, `docs/domain/workflows.md`, `docs/domain/aggregates.md`, `docs/architecture/tenant-strategy.md`, `docs/architecture/module-boundaries.md` |
| `plan` | GitHub Project fields, `docs/process/project-management/github-project-management.md`, `docs/planning/development-roadmap.md` |
| `create issue` | `.github/ISSUE_TEMPLATE/*`, `docs/process/project-management/issue-traceability-rules.md`, GitHub Project fields |
| `review pr` | `.github/pull_request_template.md`, linked issue, `docs/process/definition-of-done.md`, `docs/architecture/testing-strategy.md` |
| `implement` | Linked issue, `docs/architecture/*` (relevant subset), `docs/process/definition-of-done.md`, `docs/architecture/testing-strategy.md` |
| `test` | `docs/architecture/testing-strategy.md`, `docs/process/definition-of-done.md`, acceptance criteria on linked issue |
| `document` | `docs/README.md`, changed behavior/policy/architecture doc, `docs/domain/ubiquitous-language.md` if terms change |
| `triage / bug` | `.github/ISSUE_TEMPLATE/*`, `docs/process/bug-reporting.md`, `docs/process/change-rules.md` |
| `architecture decision` | `docs/architecture/domain-design-process.md`, `docs/domain/decision-log.md`, `docs/architecture/module-boundaries.md` |
| `GitHub governance / backlog audit` | `docs/process/project-management/pm-operating-instructions.md`, the `flowos-tooling` skill (command reference + config-files source-of-truth), `.tmp/flowos/state/github-state.json` when present |

---

## Role Routing

Context priorities by Owner Role. Load only what the role needs for the current task.

### Architect

- Read: `docs/architecture/*`, `docs/domain/bounded-contexts.md`, `docs/domain/context-map.md`, `docs/domain/decision-log.md`
- Prioritize: module boundaries, tenant rules, event contracts, invariants
- Expected outputs: ADRs, module boundary updates, design reviews, sequence/flow decisions

### Platform Engineer

- Read: `docs/architecture/stack.md`, `docs/architecture/solution-structure.md`, `docs/architecture/persistence-strategy.md`, `docs/architecture/deployment.md`, `docs/patterns/efcore-patterns.md`
- Prioritize: infrastructure correctness, tenant data isolation, build pipeline
- Expected outputs: infrastructure PRs, EF migrations, CI/CD changes, tooling improvements

### Product Engineer

- Read: Linked issue, `docs/domain/workflows.md`, `docs/domain/commands-and-queries.md`, `docs/architecture/testing-strategy.md`, `docs/process/definition-of-done.md`
- Prioritize: vertical slice delivery, domain rule compliance, tenant boundaries
- Expected outputs: feature implementation PRs with tests and doc updates

### Domain Engineer

- Read: `docs/domain/*`, `docs/architecture/eventing.md`, `docs/architecture/authorization-model.md`, `docs/domain/ubiquitous-language.md`
- Prioritize: aggregate invariants, event contracts, bounded context boundaries, domain glossary integrity
- Expected outputs: domain model changes, event catalog updates, invariant/policy definitions

### QA / Test Engineer

- Read: `docs/architecture/testing-strategy.md`, `docs/process/definition-of-done.md`, `docs/process/manual-qa-checklist.md` (periodic role-walkthrough coverage, living doc), acceptance criteria on linked issue
- Prioritize: coverage gaps, tenant isolation tests, regression risk
- Expected outputs: test cases, quality gate checks, coverage reports

### Technical Writer

- Read: `docs/README.md`, changed behavior/architecture doc, `docs/domain/ubiquitous-language.md`, `docs/domain/domain-glossary-status.md`
- Prioritize: doc accuracy, term consistency, discovery map alignment
- Expected outputs: doc updates, README updates, glossary corrections

### Delivery Owner

- Read: live milestone set (`gh api 'repos/:owner/:repo/milestones?state=all'` or `flowos preplan` — never hardcode, see AGENTS.md "Current Roadmap"), GitHub Project fields, `docs/planning/development-roadmap.md`, `docs/process/project-management/planning-cadence.md`
- Prioritize: milestone health, readiness gaps, iteration status
- Expected outputs: planning reports, readiness flags, iteration plans

### Reviewer

- Read: `.github/pull_request_template.md`, linked issue, `docs/process/definition-of-done.md`, `docs/architecture/testing-strategy.md`, `docs/process/change-rules.md`
- Prioritize: DoD compliance, test evidence, traceability, risk/rollback
- Expected outputs: PR review comments, approval/block decisions

### Owner Role → subagent

Once an issue's `Owner Role` is set (inferred from its `domain:*` label — see the note below the table), delegate substantive, well-scoped work to the matching Claude Code subagent in `.claude/agents/` (full catalog table in `CLAUDE.md` → Subagents). `—` means no dedicated subagent: do the work directly or use the general-purpose agent.

| Owner Role | Primary subagent | Also |
|------------|------------------|------|
| Architect | `flowos-architecture-reviewer` | `flowos-domain-designer` for design work |
| Platform Engineer | `flowos-architecture-reviewer` | — (no platform-specific agent; use it for persistence/boundary/infra review) |
| Product Engineer | `flowos-domain-designer` | general-purpose for slice implementation |
| Domain Engineer | `flowos-domain-designer` | — |
| QA / Test Engineer | `flowos-testing-reviewer` | — |
| Domain Engineer **on a `domain:ui` issue** | **`flowos-ux-designer`** | see the note below — the tool special-cases this, the printed Subagent field is correct |
| Technical Writer | **`flowos-content-author`** for public-surface copy (`domain:content`) | internal docs: author directly |
| Delivery Owner | `flowos-issue-planner` | — |
| Reviewer | `flowos-pr-reviewer` | `flowos-pr-author` to draft the PR body |

**`domain:ui` is a special case in the inferrer, and the printed Subagent field can be trusted as printed.**
Measured 2026-08-29 on FlowOS#4718 (before the fix below): `domain:ui` inferred Owner Role *Domain
Engineer*, Team *Product*, and printed Subagent `flowos-domain-designer` — wrong, since that agent is
for bounded contexts, aggregates and invariants, and there are none in the Web layer (`AGENTS.md`:
*"There are no aggregates in the Web layer to draw, so a class diagram is not the artifact — the spec
is."*). **flowos-ops#1500** (PR #1515, merged 2026-08-29) fixed this at the source: `flowos issue get`
now special-cases `domain:ui` and prints Subagent `flowos-ux-designer` directly, whose design source
is the canon spec. Do not second-guess the field for a `domain:ui` issue — route to what it prints.

The Owner Role and Team fields stay *Domain Engineer* / *Product* on `domain:ui` issues deliberately,
not as a leftover of the bug: a new, more accurate Owner Role would first need a matching option added
to the live GitHub Project's single-select field, and `GitHubProjectService.SetFieldValueAsync`
silently skips a value with no matching option — adding one on the inferrer side without the Project
option would silently stop writing anything to that field. The role → agent hop is special-cased in
the inferrer instead of changing the role.

This row makes the role → agent hop explicit; the role itself comes from `IssueFieldValueInferrer.cs` (`domain:*` → Owner Role) in the private `flowos-ops` daemon repo (`src/FlowOS.Ops.Infrastructure/GitHub/`, moved there from the now-removed in-repo `tools/FlowOS.Tools.GitHub/` during the `flowos-ops` migration) and is written to the project `Owner Role` field by `flowos sync`.

---

## Team Routing

Team context influences priority but does not create alternative sources of truth.

### Platform

- Priority context: `docs/architecture/*`, `docs/patterns/efcore-patterns.md`, `docs/patterns/tenant-patterns.md`, `docs/patterns/event-patterns.md`
- Focus: infrastructure, data isolation, persistence, CI/CD

### Product

- Priority context: `docs/domain/*`, `docs/product/*`, `docs/architecture/testing-strategy.md`
- Focus: feature delivery, domain modeling, acceptance criteria

### Quality

- Priority context: `docs/architecture/testing-strategy.md`, `docs/process/definition-of-done.md`
- Focus: test coverage, quality gates, CI health

### Documentation

- Priority context: `docs/README.md`, `docs/domain/ubiquitous-language.md`, `docs/domain/domain-glossary-status.md`, changed architecture docs
- Focus: doc accuracy, discovery map, term consistency

### Governance

- Priority context: `docs/process/project-management/*`, `.github/ISSUE_TEMPLATE/*`, `docs/process/change-rules.md`
- Focus: PM compliance, traceability, workflow adherence — must not block delivery

---

## Governance Boundary

Governance work (process compliance, traceability checks, planning metadata) supports delivery and must not block it unnecessarily.

Delivery takes priority over governance completeness when hard blockers from `docs/process/project-management/pm-operating-instructions.md` are not present.
