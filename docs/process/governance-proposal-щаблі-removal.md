# Governance Proposal — Щаблі Removal from the Constitutional Layer

Trace ID: TRC-DOCS-NORM-CLEANUP-001 (T6-5)
Status: DRAFT — requires quorum per Article V before any constitutional file is edited.
Source: DISC-001 (discrepancy-register.md), owner resolution 2026-06-14 (refined 2026-06-15).
Related: product-constitution.md (TRC-CONSTITUTION-001), constitution-governance.md
(TRC-CONSTITUTION-GOV-001), trust-economy.md (TRC-TRUST-ECONOMY-001), trust-mechanism-spec.md
§"Trust ≠ Mastery" (RES-007).

---

## Problem statement

RES-007 in `trust-mechanism-spec.md` removed **Щаблі** (the trust ladder
Намір→Учень→Практик→Майстер→Наставник) from the trust mechanism (trust ≠ mastery). This is
settled and reflected in the spec and `invariants.md INV-TRUST-001`.

However, Щаблі remain **load-bearing** in the constitutional layer in three locations:

1. **`product-constitution.md` Article III-B.2** — weight-parameter changes require
   *"a quorum of actors who have reached Майстер щабель"*. Since Щаблі are removed, this
   trigger no longer has a valid gate. Community governance for trust weights is therefore
   constitutionally stranded.

2. **`constitution-governance.md` Expansion policy** — *"100 active practitioners with Майстер
   щабель"* as a trigger for community constitution ownership. This trigger is void.

3. **`trust-economy.md` §"Trust Milestones — Щаблі"** — presents Щаблі as a live, designed
   mechanism with named stages, GDPR portability, and W3C Verifiable Credential design intent.
   This section contradicts RES-007.

This is a CRITICAL discrepancy (DISC-001): the community-governance mechanism for trust
weights lost its constitutional gate. The platform cannot currently activate community
governance of weights in a constitutionally valid way.

---

## Owner resolution (2026-06-14, refined 2026-06-15, for governance quorum)

The following resolution was confirmed by the owner. It is the basis for the replacement
language in this proposal. All three items require constitutional quorum (Article V) before
any file is edited.

**Governing principle (fixed — not adaptive):**
Trust weights are formed by a **poll of participants** — actors who earn and spend trust.
This satisfies the rationale of Article III-B itself ("governed by the community of actors
who earn and spend that trust"). The governing body is defined by participation, not by a
removed credential (Щаблі).

**Poll mechanics (adaptive — may evolve with communication channels):**
The poll mechanism (channel, form, participation threshold, quorum) is adaptive, provided:
1. It polls **participants, not the platform or developers**.
2. Results are **public, versioned, and auditable**.
3. The platform retains veto **only over proposals that would violate Articles I–II**
   (e.g. making Довіра purchasable, creating non-act delta sources).

**Poll scope (fixed):**
The poll forms **weight parameters only** — base delta values and multiplier (M) values.
It never forms the trust of specific actors (boundary: invariant 2 / no-hearsay).

**Participation threshold (open — deferred to poll mechanics design):**
Whether votes are equal or weighted by proven participation is a matter of poll mechanics.
The owner has no position yet. Requirement: the poll must resist **vote-stuffing** (the same
anti-gaming concern that removed TrustRank / forbade student↔student edges).

**Mastery disposition (fixed — owner decided 2026-06-15):**
**"Mastery" is removed entirely, not relocated.** The concept of mastery/Щаблі (named stages,
ladder, Учень/Наставник mechanics) leaves the product. It does NOT move into the
discipline-taxonomy as "practice stages" — that would risk reintroducing Щаблі through a side
door. What remains (already executed in T6-2) is the у-син **discipline taxonomy** (grouping +
common vector) and the **qualities view** (colour/aura: saturation from Довіра, glow from
repetitions) — a derived view, WITHOUT named stages. Therefore §3 below takes **Option A
(archive)**; Option B (relocation as practice-stages) is withdrawn.

---

## Proposed replacement language

### 1. `product-constitution.md` Article III-B.2

**Current (void):**
> Changes to act weight parameters require a quorum of actors who have reached Майстер щабель.

**Proposed replacement:**
> Changes to act weight parameters are determined by a **poll of participants** — actors who
> earn and spend Довіра on the platform. The principle is fixed: weights are governed by
> participants, not by the platform. Poll mechanics (channel, form, participation threshold,
> quorum) are adaptive and may change with available communication channels over time, provided:
> (a) the poll reaches participants, not the platform/developers; (b) results are public,
> versioned, and auditable; (c) the platform retains veto only over proposals violating
> Articles I–II; (d) the mechanism resists vote-stuffing. The poll forms weight parameters
> only — never the trust of specific actors.

### 2. `constitution-governance.md` Expansion policy

**Current (void trigger):**
> Community constitution ownership unlocks when: 100 active practitioners with Майстер щабель.

**Proposed replacement:**
> Retire the "100 practitioners with Майстер щабель" trigger. The Щаблі criterion is removed
> (RES-007). The contributor path already exists in the Expansion policy — "external
> open-source contributor with 5+ merged PRs" — and remains unaffected. The participation
> threshold for community ownership transfer is to be determined in the governance session
> as a new clause without reference to Щаблі.

### 3. `trust-economy.md` §"Trust Milestones — Щаблі" — OPTION A (archive), owner-decided

**Option A (archive as trust mechanism) — SELECTED by owner 2026-06-15:**
> Move §Щаблі to the `_archive/product/` folder with a SUPERSEDED marker (mastery ≠ trust, RES-007).
> "Mastery" is removed from the product entirely; it does NOT relocate to the discipline domain
> as practice-stages. The discipline taxonomy + qualities view (T6-2, already executed) carry
> no named stages. The GDPR portability concern from DEC-026 (W3C VC tied to Щаблі stages) is
> now **orphaned** — see open question 4; it requires a deliberate decision (replace with a
> different portable artefact, or defer), NOT an automatic carry into practice-stages.

**Option B (relocate "mastery" to practice/discipline domain) — WITHDRAWN.**
> Withdrawn per owner decision 2026-06-15. Relocating Щаблі as "practice stages" risks
> reintroducing the removed ladder under a new name. If practice-stages are ever wanted, they
> must be designed afresh as a deliberate, invariant-checked practice-domain concept — not as a
> relocation of Щаблі. Not in scope.

---

## Open questions for the governance session

1. **Participation threshold:** equal-vote vs. proven-participation-weighted vote in the
   weight-parameter poll. What anti-gaming property is required?
2. **Poll channel:** how is the poll conducted? (GitHub discussion, dedicated governance tool,
   community forum?) This affects auditability of results.
3. **Quorum definition:** what is a sufficient quorum for weight-parameter changes? (Number
   of participants? Percentage of active actors? Time-boxed response window?)
4. **GDPR portability (ORPHANED — load-bearing, not procedural):** the portable-credential
   design in DEC-026 was tied to Щаблі stages. With mastery removed (Option A), this capability
   has no carrier. Decide deliberately: (a) replace with a non-stage portable artefact (e.g. a
   derived activity-summary / Довіра-history export the actor can take with them — relevant to
   the future trust-portability vision), or (b) defer portability as a separate post-MVP
   capability. Do NOT leave it silently dropped.
5. **Expansion trigger:** what replaces "100 practitioners with Майстер щабель" as the
   community-ownership threshold?

---

## What this proposal does NOT do

- This document does NOT edit any constitutional file.
- No changes to `product-constitution.md`, `trust-economy.md`, or `constitution-governance.md`
  are made without a quorum session per Article V.
- The non-constitutional Щаблі removal (mastery-map.md → discipline-taxonomy split, T6-2) is
  already executed and does not require this proposal.

---

## Next steps

1. Convene a governance session per Article V to review this proposal.
2. If approved, apply replacement language to the three constitutional files (§3 = Option A archive).
3. Resolve open question 4 (GDPR portability) deliberately — it is load-bearing, not procedural.
4. Record the governance session outcome in `decision-log.md` as a DEC entry.
5. Close DISC-001 in `discrepancy-register.md`.
