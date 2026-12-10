# FlowOS Documentation Map

**English** · [Українська](README.uk.md)

**What:** the stable top-level map of `docs/` — pick an area, then go.
**Answer:** use `flowos context` for the exhaustive per-file index; use this file only to pick an *area* when you don't yet know the doc.
**Status:** as-built.

## Purpose

This file is the **stable top-level map** of `docs/` — one entry per area, so you can pick the right area and go. It is deliberately **not** an exhaustive per-file index: that list drifts the moment a doc is added, and this file had drifted (it listed ~120 of 479 files, ADRs 0001–0006 of 17). The exhaustive, always-fresh index is **generated**.

## How to find a doc

1. **The full ranked index — `flowos context`.** `flowos context rebuild` writes `.tmp/flowos/context-index/flowos-context-guide.md`: every doc, grouped by workflow (Architecture Review, Domain Design, Implement, Review PR, …) and ranked (rank 1 = canonical source of truth). It is rebuilt on every commit and surfaced automatically by the `context-surface` hook, so it never drifts. **Use it to find a specific doc or the rank-1 docs for a task.**
2. **This map (below)** — to pick an *area* when you don't yet know the doc.
3. **`process/context-routing.md`** — which source of truth *owns* each knowledge area, and what to load per command/role. Canonical, hand-authored — not derived from the index.

There is no "add a line here per new doc" rule anymore: the per-file index is generated, and this map lists areas, which change rarely.

---

## Areas

Arriving from outside? The [repository README](../README.md) → *Start Here* sends a practitioner, a studio, a
trust-minded reader and a developer each to their first page; this table is the next click.

| Area | Folder | What lives here | Start here |
| --- | --- | --- | --- |
| Architecture | `architecture/` | Stack, module boundaries, persistence, eventing, tenancy, security model, auth, deployment, testing strategy, integration blueprints | [`architecture/architecture.md`](architecture/architecture.md), [`architecture/module-boundaries.md`](architecture/module-boundaries.md) |
| Architecture — Domain Blueprints | `architecture/domain/` | Per-slice domain blueprints (practitioner-first, content-hub, open-core boundary, scenarios) | [`architecture/domain/practitioner-first-blueprint.md`](architecture/domain/practitioner-first-blueprint.md) |
| Domain | `domain/` | Ubiquitous language, bounded contexts, context map, aggregates, invariants, events, commands/queries, workflows | [`domain/bounded-contexts.md`](domain/bounded-contexts.md) |
| ADR | `adr/` | Architecture Decision Records, numbered; the index lists every one | [`adr/README.md`](adr/README.md) |
| Product | `product/` | Constitution, mission, UX/IA, information architecture, MVP scope, monetization, trust economy | [`product/product-constitution.md`](product/product-constitution.md) |
| UI | `ui/` | Approved boards (the only visual source), frontend specs, canon, sitemap, page/component design (largest area) | [`ui/README.md`](ui/README.md), [`ui/redesign/board-index.md`](ui/redesign/board-index.md) |
| Patterns | `patterns/` | Tenant, Blazor, EF Core, event, payment, error-handling/localization patterns | [`patterns/tenant-patterns.md`](patterns/tenant-patterns.md) |
| Process | `process/` | Definition of Done, developer workflow, change rules, quality gates, project management, AI-assisted engineering, manual QA checklist | [`process/definition-of-done.md`](process/definition-of-done.md), [`process/context-routing.md`](process/context-routing.md), [`process/manual-qa-checklist.md`](process/manual-qa-checklist.md) |
| Planning | `planning/` | Milestone-based roadmap phases (design intent, not live state) | [`planning/development-roadmap.md`](planning/development-roadmap.md) |
| Security | `security/` | Security baseline, audit system, social-auth, OWASP review | [`security/security-baseline.md`](security/security-baseline.md) |
| Operations | `operations/` | Observability, health checks, integration setup runbooks (Telegram, LiqPay, Google, Meta, Zoom), SEO/GEO | [`operations/observability-audit.md`](operations/observability-audit.md) |
| Channels | `channels/` | Telegram channel architecture and boundaries | [`channels/telegram.md`](channels/telegram.md) |
| Research | `research/` | Market/model evaluations | — |
| AI | `ai/` | PR-authoring guidelines and reusable design prompts | [`ai/pull-request-guidelines.md`](ai/pull-request-guidelines.md) |
| Help | `help/` | The product's help-centre articles (Ukrainian), shown at [flowos.in.ua/help](https://flowos.in.ua/help) | [`help/README.md`](help/README.md) |
| Guides | `guides/` | Long-form public guides for practitioners and spaces (Ukrainian) | — |
| Changelog | `changelog/` | What changed for users, one file per week (Ukrainian) | the newest file |

## Cross-cutting canonical sources

- `../AGENTS.md` — canonical operating rules for all agents (the single rule source; `../CLAUDE.md` imports it and adds the Claude-Code layer).
- `../.claude/agents/` — FlowOS subagents (architecture-reviewer, domain-designer, issue-planner, testing-reviewer, pr-author, pr-reviewer).
- `process/context-routing.md` — knowledge-ownership model (one source of truth per area) and command/role routing.

## Reports — generated, not committed

Live reports are daemon-generated: run `flowos report get current-iteration` / `flowos report get project-health` (built live by the daemon; no file lands in the checkout). The `reports/*.md` files in this tree are retired redirect stubs kept only as pointers.
