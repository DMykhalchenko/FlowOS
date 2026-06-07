# ADR-0007: Documentation System and Methodology

- Status: Proposed
- Date: 2026-06-08

## Context

FlowOS documentation is ~168 Markdown files under `docs/`, authored ad hoc and
discovered through a hand-maintained `docs/README.md` index. A documentation audit
(2026-06-08) found systemic drift that grows with the corpus:

- ~10 files exist on disk but are absent from the `README` index; at least one index
  entry points to a file that no longer exists.
- Broken and misplaced cross-references (e.g. links to `docs/architecture/domain/invariants.md`
  where the file lives at `docs/domain/invariants.md`).
- Referenced-but-missing documents the team is expected to author
  (`architecture/data-model.md`, `process/deployment.md`, practitioner specs).
- No content-typing methodology: tutorials, how-tos, reference, and explanation are
  mixed within single files, making docs hard to write to and to find.
- The architecture corpus (45 files) has no canonical skeleton.
- Residual references to a prior agent ("Codex") after the agent-config consolidation.

The team is small, the stack is .NET 10 / DDD modular-monolith, documentation lives
as Markdown in git (docs-as-code), and ADR-0006 already accepted **C4 + Structurizr
Lite + Mermaid** for diagrams but left it unimplemented. We want structured authoring
and low drift **without** heavy XML tooling (DITA/CCMS), and — at least through MVP —
**zero licensing cost**.

This ADR selects a documentation *system and methodology*. It does not itself migrate
content; a follow-up implementation Epic does that in phases.

## Decision

Adopt a layered, docs-as-code documentation system. Every layer is free and
open-source.

### 1. Content methodology — Diátaxis

Type every documentation page as one of the four Diátaxis modes — **Tutorial**,
**How-to**, **Reference**, **Explanation** — and structure directories accordingly.
Diátaxis is a lightweight, tool-agnostic framework (the modern, Markdown-friendly
analogue of DITA's information typing) and is the de-facto industry standard.

### 2. Architecture documentation skeleton — arc42

Reshape the `docs/architecture/` corpus to the **arc42** section model (a free,
Creative-Commons template). arc42 gives the 45 architecture files a canonical skeleton
and pairs naturally with the C4 model.

### 3. Architecture model and diagrams — C4 + Structurizr Lite (implement ADR-0006)

Implement the already-accepted ADR-0006: a **Structurizr DSL** workspace under
`docs/architecture/diagrams/`, rendered by **Structurizr Lite** (self-hosted in Podman,
the free tier — never the paid cloud/on-prem service). The workspace binds ADRs
(`!adrs`) and architecture docs (`!docs`) into one navigable model. **Mermaid** remains
the tool for scenario/workflow diagrams embedded in Markdown (GitHub-native, per
ADR-0006).

### 4. ADR format — MADR

Adopt the **MADR** (Markdown ADR) template for new ADRs and migrate existing ADRs
(0001–0006) opportunistically. Numbering is preserved; the FlowOS required-section set
is kept as a MADR superset.

### 5. Authoring format and site — Markdown + Material for MkDocs

Keep authoring in **Markdown** (no migration to AsciiDoc). Add **Material for MkDocs**
(free core; the paid "Insiders" tier is not required) as the static-site generator.
Its generated navigation **replaces the hand-maintained `docs/README.md` index**,
eliminating the index-drift failure mode. Mermaid renders natively; link-checking and
section plugins are available.

### 6. Governance-as-code — Vale + lychee + markdownlint (CI)

Add a `docs-ci` GitHub Actions workflow that runs on documentation changes:

- **Vale** — prose/terminology linting. Seed a FlowOS style and a vocabulary derived
  from `docs/domain/ubiquitous-language.md` to **enforce the DDD ubiquitous language**
  (flag non-canonical synonyms). This is the DDD-specific payoff.
- **lychee** — link-rot detection across the corpus (directly prevents the broken-link
  and orphan findings from the audit).
- **markdownlint** — structural/style consistency.

These run on GitHub Actions' free allowance; doc jobs are lightweight.

### 7. Per-bounded-context structure (forward-looking)

Organize domain and architecture documentation into per-bounded-context units (one
structured doc set per context: ubiquitous language, aggregates, invariants with
`INV-*` codes, events, commands/queries, Trace IDs). These "context packs" are the
single place an agent or contributor loads to work within a context, and they tie
documentation traceability to the existing Trace ID system without per-context tooling.

## Considered Options

| Area | Option | Verdict |
|---|---|---|
| Methodology | **Diátaxis** | **Accepted** — lightweight, Markdown-native, de-facto standard |
| Methodology | DITA (full) | Rejected — XML + CCMS overhead unjustified for a small team |
| Methodology | Lightweight DITA (LwDITA/MDITA) | Rejected — still topic-map overhead, smaller ecosystem than Diátaxis |
| Arch skeleton | **arc42** | **Accepted** — free template, canonical sections, pairs with C4 |
| Diagrams | **C4 + Structurizr Lite + Mermaid** | **Accepted** — confirms ADR-0006; free self-hosted |
| Diagrams | FINOS CALM | Watch-list — promising architecture-as-code, but younger/smaller ecosystem |
| Diagrams | D2 | Rejected for now — Mermaid is already GitHub-native; revisit if needed |
| ADR format | **MADR** | **Accepted** — Markdown, widely used, superset of current format |
| Site/build | **Material for MkDocs** | **Accepted** — simple Python, strong theme, native Mermaid, generated nav |
| Site/build | Docusaurus 3 / Astro Starlight | Rejected — Node/React stack heavier for a .NET team |
| Authoring | AsciiDoc + Antora | Rejected — single-sourcing power not worth migrating 168 `.md`; revisit if versioning becomes critical |
| Authoring source | Notion / Confluence | Rejected — not docs-as-code, not in git, drifts from code, paid tiers |
| Governance | **Vale + lychee + markdownlint** | **Accepted** — free, CI-native, enforces ubiquitous language and kills link rot |

## Consequences

Positive:

- Low drift: link rot, orphans, and terminology violations are caught in CI, not by
  manual review.
- Structured authoring: contributors write to a known content type and a known
  architecture skeleton.
- A single navigable documentation system; the fragile hand-maintained index is retired.
- Ubiquitous-language enforcement aligns docs with the DDD model.
- Architecture-as-code: ADR-0006 finally implemented; diagrams version-controlled as DSL.
- Zero licensing cost for MVP and beyond (all OSS, self-hosted/free tiers).

Trade-offs:

- New build dependencies: Python (MkDocs) and a container (Structurizr Lite). Both are
  isolated to docs tooling and CI.
- Up-front migration effort: arc42 reshaping, MADR conversion, Vale vocabulary seeding,
  Diátaxis typing pass. Mitigated by phasing (below).
- Authoring discipline: writers must type content and respect the skeleton.
- GitHub Actions minutes consumed on a private repo, though doc jobs are light and fit
  the free allowance.

### Phased implementation (becomes the follow-up Epic)

- **Phase 0 — Governance + cleanup (highest ROI, no migration):** wire Vale + lychee +
  markdownlint into CI; fix the audit findings (broken links, misplaced refs, Codex
  residue, README orphans).
- **Phase 1 — Conventions:** convert ADRs to MADR; apply a Diátaxis typing pass to
  top-level docs.
- **Phase 2 — Site:** stand up Material for MkDocs; retire the hand-maintained README index.
- **Phase 3 — Architecture:** reshape `docs/architecture/` to arc42; implement the
  Structurizr Lite workspace and the missing `docs/architecture/diagrams/`.
- **Phase 4 — Gap authoring:** write the missing referenced docs (`data-model.md`,
  `deployment.md`, practitioner specs) into the new structure.

## Rollback / Revisit Criteria

Revisit if:

- MkDocs build/CI overhead outweighs the drift it prevents (fall back to governance-only:
  Vale + lychee on raw Markdown, no site generator).
- Content reuse / multi-version docs become a hard requirement (re-evaluate Antora/AsciiDoc).
- FINOS CALM or D2 reach the maturity to subsume Structurizr/Mermaid.
- The team grows enough to justify a hosted documentation platform.

Each phase is independently reversible; nothing here is load-bearing for the application
build.

## Related Documents

- `docs/adr/0006-scenario-and-blueprint-visualization-strategy.md` — diagrams decision this ADR implements
- `docs/domain/ubiquitous-language.md` — source vocabulary for Vale enforcement
- `docs/process/context-routing.md` — knowledge ownership (to align with the new structure)
- `docs/README.md` — documentation discovery map (to be superseded by generated nav in Phase 2)
- `AGENTS.md` — agent rules; references the documentation structure and subagents
