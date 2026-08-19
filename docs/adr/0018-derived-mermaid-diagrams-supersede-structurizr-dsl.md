# ADR-0018: Derived Mermaid Diagrams Supersede the Structurizr-DSL Clause of ADR-0006

- Status: Accepted
- Date: 2026-08-19
- Trace ID: TRC-ADR-0018
- Supersedes: the Structurizr-DSL clause of [ADR-0006](0006-scenario-and-blueprint-visualization-strategy.md) only

## Context

[ADR-0006](0006-scenario-and-blueprint-visualization-strategy.md) (Accepted 2026-06-05) decided two
separate visualization mechanisms for two separate needs:

1. **Architecture diagrams** (System Context, Container, Component) — decided as **Structurizr DSL**,
   with source files at `docs/architecture/diagrams/*.dsl`, rendered by a self-hosted Structurizr Lite
   container.
2. **Scenario and workflow diagrams** (sequence, state machine, event flow) — decided as **Mermaid**,
   embedded inline in blueprint `.md` files.

As of this ADR, more than two months after ADR-0006 was accepted: **zero** `.dsl` files exist anywhere
in the repository (`docs/architecture/diagrams/` does not exist), and no Structurizr Lite container or
compose configuration exists anywhere in the repo. The Structurizr-DSL clause was decided but never
built.

In the same window, a different mechanism was built and shipped for the same structural need: the
`flowos diagram generate` command (daemon-side, `flowos-ops`) produces **derived, host-local** diagrams
under `.tmp/flowos/diagrams/`:

- One domain class diagram per module (`modules/<Module>.mmd`) — aggregates, value objects,
  inheritance, and the events each type raises.
- One cross-module dependency graph (`module-dependency-graph.mmd`), derived from real `.csproj`
  `ProjectReference` edges — the actual boundary the architecture tests enforce.

Both are Mermaid, both render natively wherever Mermaid does (including GitHub), and — unlike the
Structurizr-DSL clause's design — both are **generated from the code**, not hand-authored, and are
injected automatically into `flowos issue get` for the relevant `domain:*` label. `AGENTS.md` →
*Architecture Rules* already documents this mechanism as load-bearing: it is how implementers are
expected to read the structural model before proposing a domain or module-boundary change.

This is the pattern `docs/process/documentation-review-normalization-plan.md` (TRC-DOCS-NORM-001) calls
out under its own governance principle 3 — *"Docs are a projection of reality; when they diverge, the
doc is stale, not the code."* ADR-0006's Structurizr-DSL clause is exactly this case: an accepted
decision the code moved past without anyone updating the record.

## Decision

**Supersede only the Structurizr-DSL clause of ADR-0006.** The derived-Mermaid module class diagrams and
cross-module dependency graph (`flowos diagram generate` / `flowos diagram list`) are the source of truth
for structural/architectural diagrams going forward, replacing the Structurizr DSL + Structurizr Lite
plan.

ADR-0006's other two clauses are **unaffected and remain in force**:
- Mermaid for scenario/workflow diagrams embedded in blueprint `.md` files — unchanged.
- FigJam/Figma for discovery and workshop input only, never a durable artefact — unchanged.

No Structurizr Lite container is introduced. No `.dsl` files are authored. `docs/architecture/diagrams/`
is not created by this ADR.

### What changes in practice

| Need (ADR-0006 framing) | Old plan | Now |
|---|---|---|
| System Context / Container / Component (structural) | Structurizr DSL, hand-authored, rendered by a container | `flowos diagram generate` → derived `.mmd`, rendered as Mermaid |
| Module-boundary / dependency view | Not explicitly covered by ADR-0006 | `module-dependency-graph.mmd` — derived from real `ProjectReference` edges |
| Scenario / workflow (sequence, state machine) | Mermaid, hand-authored in blueprints | Unchanged |
| Discovery / workshop | FigJam, not versioned | Unchanged |

Consequence for freshness: derived diagrams carry their own staleness contract
(`flowos diagram check`, exit 2 on drift, `--fix` to regenerate) rather than being manually kept in sync
by an author, which was the standing risk with hand-authored Structurizr DSL.

## Considered Options

| Option | Verdict |
|---|---|
| Keep ADR-0006 as-is, file a gap task to actually build Structurizr Lite + author `.dsl` files | Rejected — would add a container to operate and a DSL to hand-author for a need the derived-Mermaid mechanism already meets from real code, for a repo about to go open-core (more moving parts for external contributors, not fewer) |
| Formally supersede the whole of ADR-0006 | Rejected — the Mermaid-for-scenarios and FigJam-for-discovery clauses are still accurate and unrelated to the Structurizr gap; superseding the whole record would falsely imply those are also stale |
| Supersede only the Structurizr-DSL clause (this ADR) | **Accepted** — narrowest correction that fixes the actual staleness without touching what still holds |
| Leave ADR-0006 unmarked, let readers infer the gap | Rejected — an accepted-but-unbuilt decision that nobody flags is exactly the failure mode `documentation-governance.md` principle 2 (docs as projection of reality) exists to prevent |

## Consequences

Positive:
- ADR-0006 no longer silently misrepresents the structural-diagram mechanism as unbuilt DSL when a
  generated, code-derived alternative already exists and is documented as required reading elsewhere.
- No new infrastructure (Structurizr Lite container) to operate, secure, or explain to external
  open-core contributors.
- Structural diagrams cannot drift from the code the way hand-authored DSL can — they are regenerated
  from `.csproj` references and domain types, with `flowos diagram check` catching drift.

Trade-offs:
- The derived diagrams are **host-local, `.tmp/`, never committed** — a fresh clone has none until
  `flowos diagram generate` is run, unlike a committed `.dsl` file that would render on GitHub without
  any local step. This is an accepted trade-off already made by the diagram-generation mechanism itself,
  not newly introduced here.
- No true C4 "System Context" level view (actors/external systems) is produced by the current module
  class diagram + dependency graph — those two diagram types answer "what depends on what inside the
  solution," not "who are FlowOS's external actors and systems." If a System-Context-level diagram is
  ever needed, it remains an open gap under this ADR, not silently reintroduced as a reason to revisit
  Structurizr.

## Rollback / Revisit Criteria

Revisit if:
- A genuine need for a System-Context-level (actors/external systems) diagram emerges that the derived
  module/dependency diagrams cannot express — evaluate against current tooling before reaching for a new
  DSL and container.
- `flowos diagram generate`'s derived diagrams prove insufficient for architecture review in practice
  (not merely "would be nice to have Structurizr's C4 notation").

## Related Documents

- [ADR-0006](0006-scenario-and-blueprint-visualization-strategy.md) — partially superseded by this ADR
  (Structurizr-DSL clause only)
- `AGENTS.md` → *Architecture Rules* — documents `flowos diagram generate`/`list`/`check` as the current,
  load-bearing mechanism
- `docs/architecture/domain-design-process.md` — mirrors this correction in its own Structurizr section
- `docs/process/documentation-review-normalization-plan.md` (TRC-DOCS-NORM-001) — the normalization
  process this correction was found under
- `docs/adr/README.md` — ADR index
