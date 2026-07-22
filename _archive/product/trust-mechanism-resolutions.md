<!--
CONSOLIDATED — this file has been processed into docs/product/trust-mechanism-spec.md
(TRC-TRUST-MECH-SPEC-001). It is retained here as a historical record of how decisions
were reached. Do not edit.
-->

# Trust Mechanism — Resolutions (Rank, Host, Proof-of-Participation)

Trace ID: TRC-TRUST-MECH-RES-001
Status: Append-only resolution log for the Довіра mechanism (GAP-1/2/3 of the
mechanism-gap map). Decisions made with owner, checked against trust-economy
invariants. Details marked OPEN are authoring work, not re-decisions.
Related: trust-economy.md (7 invariants), constitutional-mechanism-gap-map.md,
trust-model-drafts-framing.md, intent-commitment-event-spec.md.

---

## RESOLVED — TrustRank: REMOVED

After working the conflict: TrustRank in its PageRank/transitive form **imports
third-party influence** (an actor's rank depends on the rank of those who trust them,
recursively) which **violates invariant 2 (no hearsay)** AND is the very structure
that enables collusion-ring gaming. Mitigations (decay d=0.85, ring detection) are an
arms race, not a defense.

Decision: **TrustRank (transitive/network rank) is removed.**
- "Who gave it matters more than how much" is preserved differently: the weight of a
  signal from actor A derives from **A's own act-derived standing** (Довіра from acts
  A personally participated in) — NOT from a recursive graph of who trusts A.
- This keeps anti-corruption (manufactured crowd-trust can't outweigh a genuinely
  reliable participant) while honoring invariant 2 by construction: only direct
  participants ever influence a signal; no transitive third parties.
- Anti-gaming becomes structural, not a detector: to inflate standing you need real
  participated acts with real people, not a ring of mutual grants.

## RESOLVED — Host = witness anchor (variant 1), NOT judge

The Host's core value is the **physical space** — they make the teacher↔student
meeting real, bodily, witnessed. Therefore:
- **Host is a DIRECT PARTICIPANT** in the act (provided the space, witnessed
  presence) — so the Host contributing to proof-of-occurrence is constitutionally
  clean (invariant 2 satisfied: participant, not third party).
- **Host witnesses the FACT** ("this meeting physically happened here, both present")
  — proof of occurrence (GAP-3). The Host does **NOT** judge the quality of the
  teacher↔student relationship and does **NOT** move the trust scales inside that
  pair (that would be invariant 2/3 hearsay — explicitly rejected).
- Trust within the teacher↔student pair is still moved only by **those two**, each
  via their own optional weighted act.
- Anti-gaming bonus: physical-witness requirement means you cannot inflate trust with
  fictional meetings — the Host's part is needed to prove a body actually gathered.

## DIRECTION — "Single key assembled from participants' parts" (proof of participation)

Owner's image: a joint event assembles a **single key** to the trust mechanisms,
built from parts issued to each participant — the act unlocks only when the parts
combine. This is the proof-of-participation mechanism for GAP-3.

Why it fits:
- Proof of occurrence becomes **structural**, not a system judgment (invariant 3 safe
  — the system checks whether the key assembled, it does not decide the meeting was
  "good").
- Cannot fabricate an act alone: no other participants' parts → no key → no act → no
  trust. Anti-gaming by design (requires real other people).
- Host fits cleanly: the Host **holds one required part** (the space/presence part);
  without it, a physical act does not assemble — the witness-anchor expressed as a
  mechanism.

### OPEN details (authoring, must be worked — do not skip)
- **OPEN-K1 — Two different keys, do not merge:**
  - *Key of presence/occurrence* — assembled from participants' parts (incl. Host's
    part) → proves the act HAPPENED.
  - *Movement of trust* — the post-event weighted act — stays **optional and
    individual** (each participant alone; ignoring = no delta, per prior resolution).
  The single key proves the act occurred; it must NOT force everyone to move trust.
  Trust movement is each participant's separate, optional part. Presence-key = "it
  happened"; it is not "the verdict".
- **OPEN-K2 — Missing part / quorum:** if a participant fails to contribute their
  part (left early, forgot), does the key fail entirely, or is there a quorum of
  parts? Define so the mechanism isn't brittle to one non-contributor.
- **OPEN-K3 — Literal crypto vs domain abstraction:** is "key" literal cryptography
  (each actor keypair signs; act valid at N signatures — aligns with trust-economy's
  portable-identity-via-keypairs) or a domain abstraction (signed precommitments
  combine)? Decide so we don't build crypto-theatre where a domain aggregate suffices.
- **OPEN-K4 — Online events:** the physical-presence model REQUIRES the Host's
  presence-part as anchor. Online events have no physical Host anchor → need a
  separate proof-of-participation mechanism. Owner's current position: **only the
  physical-presence model is considered working for now**; online is worked
  separately later. Do not design online prematurely.

## Net state of the trust mechanism so far
- act → ledger → derived balance (invariant 6): KEEP (from drafts, compatible).
- weights: additive × multiplier, community-governed (existing trust-economy model);
  TrustRank removed as a weight source.
- proof of participation: the "assembled key" direction (GAP-3), parts from direct
  participants incl. Host as physical witness.
- Host: witness anchor (proves occurrence), never judge of pair-internal trust.
- online: deferred; physical-presence model is the working baseline.

## Still ahead (per gap map)
- GAP-2 weights detail (slot act-types into multiplier table — Epic #452).
- GAP-5 Щаблі (derive from act-standing; unblocks governance transfer).
- GAP-4 Порука (co-signed risk, NOT balance transfer).
- GAP-6 kernel boundary (licensing).
- OPEN-K1..K4 above.
