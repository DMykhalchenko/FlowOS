# Governance Proposal — Ownership and Weight-Governance Model

Trace ID: TRC-GOV-OWNERSHIP-001
Status: DRAFT — owner input for the Article V governance session. NOT a constitutional
edit. This records the owner's worked-through position on questions left open elsewhere,
as structured input to quorum. Numbers, final wording, and the immutable-core list are for
the quorum session, not for unilateral adoption.

**Partially load-bearing as of 2026-08-19 (DEC-068):** Part 3's skeleton/flesh "healthy
organism" model was the direct source for `governance-transfer-trigger-blueprint.md`'s
Option C, which DEC-068 ratified for the Expansion-policy trigger and Article III-B.2 (see
`constitution-governance.md` Amendment History 1.1). That ratification fixed the **trigger
shape** (dual-gate, non-seniority) but deliberately left the **mechanics** (poll cadence,
counterweight numbers, exact skeleton/flesh thresholds) open — Parts 2 and 4 of this
document are still DRAFT, unratified, and not yet applied anywhere. Do not read the
ratification as having adopted this whole document.
Source: owner working session 2026-06-16 (stress-tested in dialogue).
Related:
- governance-proposal-щаблі-removal.md (TRC-DOCS-NORM-CLEANUP-001) — answers its open
  questions Q1 (vote basis), Q3 (quorum definition), Q5 (community-ownership trigger).
- constitution-governance.md (TRC-CONSTITUTION-GOV-001) — CODEOWNERS, Expansion policy
  ("5+ merged PRs" contributor path) extended here.
- product-constitution.md (TRC-CONSTITUTION-001) — Articles I–II (immutable mission),
  Article V (amendment quorum).
- trust-economy.md (TRC-TRUST-ECONOMY-001) — weight model; this never forms actor trust.
- market-thesis.md (TRC-MARKET-THESIS-001) — "two contours" / community-ownership intent.

> **Why this is a separate proposal, not folded into щаблі-removal.** That proposal removes
> a void Щаблі gate; this proposes the positive model that replaces it. Different category
> (cleanup vs ownership design), so kept as its own document per the one-source-per-category
> discipline — but it directly answers that proposal's open questions and belongs to the
> same quorum session.

---

## Context — the pressure this answers

This model was worked out when the project met its first instance of the pressure the
constitution exists to resist: capital that is useful but asks, in exchange, for exactly
what the constitution forbids (saleable rights, control, extraction). The constitution
worked as designed — the pressure was recognised as pressure, not reframed as opportunity.

The correct response is not to refuse capital, but to ensure the structure lets capital in
without letting it become the third party that captures the bond. The model below is that
structure. It is **steward-logic** (mission and core not saleable, pass to community) with a
**constitutionally fixed, individual, non-transferable user right over trust weights** — a
hybrid that closes pressure from both directions (owner capture and quorum capture).

---

## Part 1 — Who governs what (two communities, two rights, an open door)

The platform has two participant groups with two distinct rights. The door between them is
open: a user who forms intent to maintain the construction can become a contributor.

| Community | Governs | How they enter |
|---|---|---|
| **Users** (Довіра-bearers — Practitioner/Studio/Student facets) | trust **weight parameters** (the poll) | by participation (they perform acts) |
| **Contributors** (maintain the construction's integrity) | the **construction** itself (governance / ownership transfer) | by formed intent + act: GitHub + entry into constitution CODEOWNERS |

The distinction is **level of accepted responsibility**, not "users vs programmers":
- Users fill the system with **content** (acts, Довіра, presence).
- Contributors keep the **construction** whole — maintain and develop it. Becoming one is a
  proven act (CODEOWNERS entry), mirroring how trust itself is earned by act, not by claim.

This is intentionally two rights, and it does **not** reproduce the Owen drift (ownership
detaching from the people the product serves), because: (a) the door between groups is open;
(b) ownership transfer is gated on the *whole organism* being alive, including users (Part 3);
(c) the immutable core binds contributors too (Part 4).

---

## Part 2 — Weight governance (answers щаблі-removal Q1, Q3)

The right to govern weights is **individual and personal** — attached to the human, **not to
a facet or a representative**. One person, one voice, regardless of how many facets they hold.
It is never delegated, never bought, never weighted by role.

**Why personal, not per-facet (this is itself anti-gaming):** if the vote attached to a
facet, a person holding three facets (teacher+host+student) would get triple weight —
gaming via facet activation. Personal voice closes this: activate every facet, still one
voice. This directly satisfies щаблі-removal's required "resist vote-stuffing" property (Q1).

**Scope (fixed):** the poll forms weight **parameters** only (base deltas, multipliers) that
apply to everyone — never the trust of specific actors (invariant 2 boundary). "Право на вес"
means the personal right to *participate in forming the shared weights*, not to set the
weight of one's own acts.

### Re-weighting mechanism (the poll) — answers Q3

- **Cadence:** a regular re-weighting poll, roughly every six months.
- **Participation = a commitment to a system event.** A user receives a system notification
  (~one month before re-weighting) + one reminder + the vote itself. Participating is an act
  (reuses the existing Намір→Commitment mechanic — no new entity).
- **Opt-out is a right:** a user may decline and stop receiving further notifications.
- **Results are public, versioned, auditable**, and apply from the **next period** (never
  retroactively).

### Four counterweights against quorum capture (anti-gaming, required by Q1)

A naive "percentage of those who committed" quorum shrinks over time (opt-outs accumulate,
the committed base only contracts), letting a small self-selected group — those with the most
interest in a particular weighting — control weights within a few cycles. This is pressure via
**small-quorum capture** (the non-capital analogue of the capture the constitution resists).
Four counterweights, all owner-accepted:

1. **Quorum from the active base**, not from the historically committed — the threshold is
   computed against those who performed acts in the period, so the base reflects the living
   community, not a self-selected remnant.
2. **Periodic re-confirmation** — opt-out is not permanent; a rare re-check refreshes the base
   rather than only shrinking it (kept infrequent, to respect attention).
3. **Bounded shift per period** — weights cannot move more than X per cycle; capture is slowed
   and, results being public, the community has time to notice.
4. **Minimum absolute quorum** — "no fewer than N participants AND P%", so a percentage of a
   tiny base cannot pass.

(Numbers — cadence, X, N, P — are for the quorum session.)

---

## Part 3 — Ownership transfer to contributors (answers щаблі-removal Q5)

Replaces the void "100 practitioners with Майстер щабель" trigger. Rights to the construction
transfer to **contributors** — defined as those entered into constitution CODEOWNERS by formed
intent + act (extends the existing "5+ merged PRs" contributor path in constitution-governance).

### Two thresholds (do not collapse into one)

- **Entry into CODEOWNERS** = a *role* ("you may maintain the construction"). Low by nature —
  one accepted responsibility for a part.
- **Governance share** (a voice in the construction's fate) = *higher*, and earned the way
  trust is earned: from a **history of acts over the construction** (reviews, integrity
  maintenance, substantive change) across time — **not** from a PR count (gameable by trivial
  PRs). This **applies the existing trust mechanism** to contributors: a separate act-graph
  (code-review acts ≠ session acts) but the same mechanic (history of acts → derived,
  non-gameable standing). Not a new evaluation system — the existing one, reused.

### The success trigger — "a healthy organism ready to go out into the world"

Transfer is gated not on scale/growth but on **proven autonomy from the founder** — the Owen
test (New Harmony fell because it depended on its founder). The owner's criterion, as a whole:

> The construction without content is a skeleton. We part only with a **healthy organism**,
> ready to "go out into the world."

So the trigger requires **both** the skeleton and the flesh to be alive:
- **Skeleton (structural autonomy):** N active contributors; delivery automation at 100% (the
  construction reproduces/ships without the founder's hands); public confirmation of
  contributors; their commitment (the same system-event commitment mechanic).
- **Flesh (living content):** an active body of Довіра-bearing users — the product is not an
  empty shell.

An organism is alive only with both. This binds the transfer to the people the product exists
for: transfer does not fire on a technically-autonomous but empty skeleton. (Exact N and the
"alive" thresholds — for the quorum session.)

---

## Part 4 — Protection against contributor drift (a construction tool, not a signal)

The hardest edge: once contributors hold rights to the construction, what stops a
procedurally-valid decision *against the mission* (relicense, sell-out, quietly weaken a
not-yet-codified invariant)? Users hold weight-rights but **not** construction-rights — they
cannot stop it. This is the Owen drift, deferred: not the founder capturing, but stewards
drifting, with the served left without a lever.

Owner's requirement: **avoid self-referential locks** (a veto held by the very party it
limits is no protection), and use a **construction tool, not a signal** (a "raise the alarm"
right is procedural and weak; the protection must be structural — impossible to violate
without breaking the thing, per the product's own ethics principle #1).

Two structural protections:

1. **Immutable core.** A defined set of invariants (Довіра non-purchasable; the personal,
   non-transferable right over weights; the bond belongs to people, not the place; Articles
   I–II) is **not put to ordinary vote at all** — not by contributors, not by users. It
   changes only by the super-procedure (Article V constitutional amendment), never by ordinary
   governance. Contributor power over the construction is thereby **bounded from above** by the
   constitution.
2. **Openness as a right of continuation.** Because the core is open and rights are bound
   (not saleable, pass to community), drift has a natural limit: if rights-holders steer away
   from the mission, the community can continue the last faithful version (fork right built
   into the licence). The fork is a *construction tool*, not a signal — it needs no one's
   permission; it is a property of openness that cannot be removed. The standing possibility of
   continuation disciplines rights-holders **structurally**, not by promise — and resolves the
   self-referential-lock problem, because the final protection lives in the property of
   openness, not in anyone's veto.

The exact immutable-core list is **for the quorum session** — it is load-bearing and must not
be set unilaterally.

---

## What this proposal answers (mapping to open questions)

| Source open question | Answer here |
|---|---|
| щаблі-removal **Q1** (equal vs weighted vote; anti-gaming) | Part 2 — personal one-person-one-voice (not per-facet), which is itself anti-stuffing; + four counterweights |
| щаблі-removal **Q3** (quorum definition) | Part 2 — re-weighting poll: active-base quorum, min absolute N + P%, bounded shift, time-boxed window |
| щаблі-removal **Q5** (community-ownership trigger replacing Майстер щабель) | Part 3 — transfer to CODEOWNERS contributors, gated on "healthy organism" (skeleton + living users) |
| constitution-governance Expansion (contributor path) | Part 3 — extends "5+ merged PRs"; distinguishes CODEOWNERS-entry (role) from governance-share (earned via trust-mechanic) |

## What this proposal does NOT do
- Does NOT edit any constitutional file. Article V quorum required for adoption.
- Does NOT set final numbers (cadence, X, N, P, immutable-core membership) — those are quorum
  decisions.
- Does NOT replace the trust model — it **reuses** it (the contributor governance-share applies
  the existing act-history mechanic; weights remain parameters-only, never actor trust).

## Open for the quorum session
1. Numbers: re-weighting cadence; bounded-shift X; minimum quorum N and P%; re-confirmation period.
2. Governance-share threshold for contributors (time + substance measure), distinct from
   CODEOWNERS entry.
3. Success-trigger thresholds: N active contributors; definition of "living user body".
4. The immutable-core list (which invariants are beyond ordinary vote).
5. Fork-right wording in the licence (the continuation guarantee).

## Next steps
1. Convene with the щаблі-removal proposal in the same Article V session (shared open questions).
2. If approved, the agreed mechanics are written into product-constitution.md Article III-B
   (weights), constitution-governance.md Expansion (transfer), and the licence (fork right).
3. Record outcome in decision-log.md as a DEC entry.
