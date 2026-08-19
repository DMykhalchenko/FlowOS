# ADR-0006: Scenario and Blueprint Visualization Strategy

- Status: Accepted (Structurizr-DSL clause partially superseded — see note below)
- Date: 2026-06-05
- Trace ID: TRC-ADR-0006

> **Partially superseded (2026-08-19).** The *Structurizr DSL* clause below (architecture/C4 diagrams)
> was never built — no `.dsl` file or Structurizr Lite container ever existed in this repo — and is
> superseded by [ADR-0018](0018-derived-mermaid-diagrams-supersede-structurizr-dsl.md): derived Mermaid
> module class diagrams + a cross-module dependency graph, generated from the code by
> `flowos diagram generate`. The **Mermaid-for-scenarios** and **FigJam-for-discovery** clauses below are
> unaffected and remain in force as written. See ADR-0018 for the as-built model.

## Context

FlowOS blueprints (`docs/architecture/domain/`) describe domain scenarios, workflows,
aggregates, events, and invariants as structured text. As the domain grows — especially
with the practitioner-first model, multi-actor trust economy, and cross-tenant
scenarios — text-only blueprints become difficult to review, communicate to
stakeholders, and validate against implementation.

Two distinct visualization needs exist:

1. **Architecture diagrams** — system boundaries, module relationships, deployment
   topology, container and component structure. These are structural and change
   slowly.

2. **Scenario and workflow diagrams** — how actors interact, how state flows through
   aggregates, how events propagate across contexts in a specific use case. These
   are behavioural and evolve with each blueprint.

These needs are different enough to warrant different tools.

## Decision

### Architecture diagrams — Structurizr DSL

Use **Structurizr DSL** (via Structurizr Lite, self-hosted in Podman) for C4-level
architecture diagrams: System Context, Container, and Component views.

- DSL source files live in `docs/architecture/diagrams/*.dsl`.
- Diagrams are version-controlled as code alongside the documentation they describe.
- Structurizr Lite runs as a container; no external service dependency.
- C4 Dynamic diagrams in Structurizr DSL may be used for cross-system interaction
  overviews where Mermaid sequence diagrams are insufficient.

Structurizr is **not** used for user-facing scenario flows or actor journey maps.

### Scenario and workflow diagrams — Mermaid

Use **Mermaid** for scenario-level diagrams embedded directly in blueprint `.md` files.

Diagram types per use case:

| Need | Mermaid type |
|---|---|
| Actor interaction / message flow | `sequenceDiagram` |
| Aggregate state machine / lifecycle | `stateDiagram-v2` |
| Multi-actor user journey / swimlane | `sequenceDiagram` with actor lanes |
| Event flow across bounded contexts | `sequenceDiagram` |
| Decision flow / business rules | `flowchart TD` |

Rules:
- Every domain blueprint must include at least one Mermaid diagram illustrating
  the primary scenario.
- State machine aggregates (Booking, Membership, StudioCollaboration, TrustLedger,
  etc.) must include a `stateDiagram-v2` showing all valid state transitions.
- Cross-context event flows must include a `sequenceDiagram` showing which context
  emits and which consumes each event.
- Diagrams are embedded inline in the `.md` file using fenced code blocks
  (` ```mermaid `). GitHub renders them natively; no build step required.

### FigJam / Figma — discovery and workshop only

Use **FigJam** (or Figma) for collaborative discovery sessions: EventStorming,
scenario mapping, actor journey workshops. FigJam outputs are inputs to blueprint
authoring, not the blueprint themselves.

FigJam diagrams are **not** version-controlled in this repository. A blueprint
`.md` file with Mermaid diagrams is the durable artefact.

## Considered Options

| Option | Verdict |
|---|---|
| Mermaid only | Accepted for scenario/workflow diagrams — lightweight, git-native, GitHub-rendered |
| Structurizr only | Rejected for scenarios — C4 model describes structure, not behaviour |
| PlantUML | Rejected — requires external renderer, no native GitHub rendering |
| draw.io / Lucidchart | Rejected — binary or XML files, poor diff/review experience |
| Figma/FigJam as source of truth | Rejected — not version-controlled, requires separate access |

## Consequences

Positive:
- Blueprints are self-contained: prose + diagrams in one `.md` file.
- Diagrams are reviewable in GitHub PRs with no external tooling.
- Architecture diagrams are version-controlled as DSL code, not image exports.
- Structurizr DSL is blockchain-analogue for architecture: append-only, reviewable,
  auditable.

Trade-offs:
- Mermaid syntax has limits for very complex diagrams; large sequence diagrams
  become hard to read above ~15 participants.
- Structurizr Lite requires a running container for rendering; diagrams are not
  rendered natively in GitHub.
- Authors must learn Mermaid syntax (low barrier; well-documented).

Mitigation for complex diagrams: split into multiple focused diagrams rather than
one mega-diagram. Each scenario gets its own diagram; do not combine unrelated flows.

## Rollback / Revisit Criteria

Revisit if:
- Mermaid rendering quality in GitHub degrades for complex diagrams in practice.
- A better git-native diagram format gains wide adoption (.e.g. D2, ASCII art tools).
- Team adopts a dedicated architecture-as-code platform that subsumes both needs.

## Related Documents

- `docs/architecture/domain-design-process.md` — blueprint authoring process (updated)
- `docs/architecture/domain/first-vertical-slice-blueprint.md` — reference blueprint
- `docs/architecture/domain/` — all domain blueprints (Mermaid diagrams required)
- `docs/adr/README.md` — ADR index
