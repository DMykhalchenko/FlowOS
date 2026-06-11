# Design Context — Practitioner-First Platform

Trace ID: TRC-AI-PROMPT-PRACTITIONER-001


## Purpose

This prompt provides the accumulated design context for FlowOS's practitioner-first
platform evolution. Paste this into a new Claude Code session to restore the design
vector without re-deriving decisions already made.

---

## Where we are

FlowOS is pivoting from a studio-centric SaaS (Studio owns everything, Instructor
is a staff role) to a practitioner-first platform (Practitioner owns portable
professional identity; Studio is a venue/context they choose to work within).

This pivot is **design-phase only** — no implementation code has changed yet.
All decisions are in docs. The first implementation task is the Practitioner
context blueprint.

---

## Key documents to read first

```
docs/product/vision.md                          — teacher-first vision (TRC-VISION-001)
docs/product/trust-economy.md                   — «Довіра» currency, all 7 invariants resolved
docs/product/licensing-and-monetization.md      — Open Core model (needs practitioner-first update)
docs/domain/decision-log.md                     — DEC-001…DEC-023 (DEC-011–023 are new)
docs/domain/ubiquitous-language.md              — current language (still teacher-specific, pending DEC-013)
docs/domain/bounded-contexts.md                 — current contexts (no Practitioner context yet)
docs/architecture/domain-design-process.md      — blueprint-first process, §16 Mermaid required
docs/adr/0006-scenario-and-blueprint-visualization-strategy.md
```

---

## Decisions already made — do not re-open

| DEC | Decision | Status |
|---|---|---|
| 011 | TeacherProfile = platform-scoped hybrid (IPlatformOwned + InstructorAssignment tenant linking) | Open — ADR needed |
| 012 | Client portability: portable across studios, tenant-linked via ClientStudioMembership | Open |
| 013 | TeacherProfile → PractitionerProfile generalisation | **Must resolve first** |
| 014 | PractitionerDiscipline as first-class VO | Follows DEC-013 |
| 017 | Довіра formation: acts only, no decay, append-only ledger | **Decided** |
| 018 | Намір = minimum visibility act (actor-type specific first act) | **Decided** |
| 019 | Non-convertibility invariant: Довіра cannot be bought/sold/corrected | **Decided** |
| 020 | Порука = tenant-level endorsement, not platform trust transfer | **Decided** |
| 021 | Privacy-first: aggregated public signals, no individual act exposure | **Decided** |
| 022 | GDPR erasure = anonymise actor UUID in ledger, not delete | **Decided** |
| 023 | Shared act + system has no subjectivity: only human actors cause trust changes | **Decided** |
| 024 | Altruism multiplier: ×1.0 commercial, ×M>1 altruistic, ×M>>1 costly altruism | **Open** |
| 025 | Participant evaluation is exclusive; deception = negative multiplier | **Decided** |
| 026 | Trust milestones (Щаблі): Намір→Учень→Практик→Майстер→Наставник; portable VC | **Proposed** |

---

## Open epics — priority order

```
#452  Practitioner-First Domain Model        ← START HERE, blocks everything
#449  merged ✓                               ← done
#451  Business Model / OSS / Freemium        ← parallel with #452 (docs only)
#450  Domain Scenarios (practitioner-first)  ← after #452 DEC-013 resolved
#453  Integration Blueprints                 ← after #452 (practitioner-scoped integrations)
```

---

## What the next session should produce

### Session: Practitioner-First Blueprint (#452)

Output file: `docs/architecture/domain/practitioner-first-blueprint.md`

Must answer these three questions (and only these — time-box):

1. **What is PractitionerProfile and where does it live?**
   - Platform-scoped (IPlatformOwned, no TenantId) per DEC-011/013
   - Separate DbContext, platform-level auth scope
   - PractitionerDiscipline VO (DEC-014)

2. **What is the StudioCollaboration state machine?**
   - States: Invited → Active → Paused → Ended
   - Guards: InstructorAssignment gated by Active state
   - Events: CollaborationInvited, CollaborationActivated, CollaborationPaused, CollaborationEnded

3. **Which events cross context boundaries?**
   - Practitioner context → Scheduling, Booking, Notifications, Gamification
   - What triggers what

Must include (per ADR-0006):
- `stateDiagram-v2` for PractitionerProfile lifecycle
- `stateDiagram-v2` for StudioCollaboration lifecycle
- `sequenceDiagram` for practitioner onboards to studio (happy path)
- `sequenceDiagram` for student books via PractitionerPublicPage

Do NOT try to resolve all 10 scenario groups from Epic #450 in this session.
Open items go in the blueprint's open section.

### Session: Update licensing-and-monetization.md (#451)

Existing doc is studio-centric Open Core. Needs a new section:
"Practitioner-First Freemium Layer" that maps to Довіра economy and free/paid
tier boundary from trust-economy.md.

This is a doc update only — no new file, no new epic.

---

## Invariants that must never drift

- `PractitionerProfile` has no `TenantId` — it is `IPlatformOwned`
- `TrustLedger` is append-only — balance derived, never mutable field
- Довіра cannot be purchased or administratively corrected (DEC-019)
- The system itself is not an actor — no automated process may emit a trust delta as its own act (DEC-023)
- Deception of declared act context is a negative multiplier, not a neutral event (DEC-025)
- Milestones (Щаблі) are portable, actor-owned credentials — not platform-held data (DEC-026)
- Every blueprint must have Mermaid diagrams (ADR-0006)
- Blueprint before Feature before Task before Code — always

---

## Vocabulary map (current → target)

| Current (studio-centric) | Target (practitioner-first) | Status |
|---|---|---|
| TeacherProfile | PractitionerProfile | DEC-013 pending |
| Teacher (context) | Practitioner (context) | DEC-013 pending |
| StudioCollaboration | VenueCollaboration (generic) | DEC-013 pending |
| Instructor | PractitionerRole (tenant assignment role) | DEC-013 pending |
| Studio | Venue (generic) / Studio (yoga vertical) | Vertical-specific |
| Student | Client / Participant | Context-dependent |

Until DEC-013 is formally resolved in the blueprint, use "Practitioner" in new
docs but do not rename existing code.

---

## Practical constraints

- `./dev.ps1 fast` must pass before every commit (pre-commit hook enforces this)
- `flowos-github work start --issue <N>` before starting any Feature/Task
- `flowos-github work finish --issue <N>` to create PR (never `gh pr create` directly)
- Mermaid diagrams mandatory in every blueprint (ADR-0006)
- No negative Довіра — floor is 0 (DEC-017)
- No decay — Довіра only changes via acts (DEC-017)
