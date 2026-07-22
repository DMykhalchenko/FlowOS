<!--
CONSOLIDATED — this file has been processed into docs/product/trust-mechanism-spec.md
(TRC-TRUST-MECH-SPEC-001). It is retained here as a historical record of how decisions
were reached. Do not edit.
-->

# Trust Mechanism — Resolutions (cont. 2): Slot as Pre-Signed Contract

Trace ID: TRC-TRUST-MECH-RES-002
Extends: trust-mechanism-resolutions.md (TRC-TRUST-MECH-RES-001), append-only.
Checked against trust-economy invariants. Develops the "assembled key" direction and
closes OPEN-K2.
Related: intent-commitment-event-spec.md, human-first model (Host facet).

---

## RESOLVED — The slot IS the pre-signed contract (closes OPEN-K2)

The Host performs several roles; two are load-bearing for the trust mechanism:
1. **Forms slots** — a slot is a **pre-signed contract**: the Host has already
   contributed their part by creating it (offering space-time on stated terms).
2. **Records attendees** — this is also the Host's **income**, which structurally
   aligns the Host's incentive with honest attendance recording (they record
   presence because it is their own accounting, not because they are coerced).

### The key assembles over a contract that already exists
Instead of "will an ad-hoc key assemble from unknown parts?", the slot is a contract
created in advance with defined participant-slots. The event simply **collects the
signatures onto an already-defined contract**:

- **Slot created** → Host's part is laid down (the pre-signed contract exists).
- **Teacher shows up at the Host place** → the teacher's part of the key is laid on.
- **Client is recorded** (Host marks presence — the Host's income) → the client's
  part is added.
- **Key complete** → the act is established → trust MAY move (moved only by the
  participants themselves, per their own optional parts).

This closes **OPEN-K2 (missing part / brittleness):** the contract is pre-defined, so
a non-contributed part is not "the key mysteriously failed" — it is a **recorded
non-fulfilment of a known contract**. If the teacher does not show, that is a fact of
the contract, on which a participant may (optionally) move trust.

## Constitutional precision (must hold in the mechanism)

- **Host manages only their own part, never the trust itself.** The Host's part
  carries the FACT "teacher present / not present", "client present" — proof of
  occurrence, NOT a judgment of quality. (Invariant 2/3: Host is a direct participant
  witnessing presence; the Host does not move the teacher↔student trust scales.)
- **Presence-fact ≠ quality-verdict** (holds OPEN-K1's split): the Host recording "client
  attended" assembles the *key of presence*; it does not assert the session was good.
  Trust movement remains each participant's separate optional act.
- **The Host's part is bidirectional FACT:** it confirms presence OR records
  non-attendance ("slot existed, teacher did not come"). Both are facts, not
  evaluations. A no-show becomes a recorded contract fact, on which the affected
  participant may optionally move trust — the system still does not judge (invariant 3).
- **Incentive alignment (design strength):** because recording attendance is the
  Host's income accounting, honest recording is aligned with the Host's own interest
  — the presence-part is reliable by incentive, not by enforcement.

## Net mechanism picture now
- **Slot = pre-signed contract** (Host's part laid at creation).
- **Event = signatures collected onto the contract** (teacher's part on arrival,
  client's part on recorded presence).
- **Key of presence assembled** = act occurred (or recorded non-fulfilment).
- **Trust movement** = separate, optional, per-participant weighted act (unchanged).
- **Host** = witness anchor + contract author; manages only their part; never judges
  pair-internal trust.

## Remaining OPEN (from K-series, still authoring)
- **OPEN-K1** — presence-key vs trust-movement kept separate: HELD (reaffirmed above).
- **OPEN-K3** — literal keypair crypto vs domain abstraction for "parts/signatures":
  still to decide. (Slot-as-contract leans toward signed parts on a contract
  aggregate — but whether keypairs are literal stays open.)
- **OPEN-K4** — online events (no physical Host anchor): deferred; physical model is
  the working baseline.
- **NEW OPEN-K5** — what exactly are the defined participant-slots on the contract
  (teacher + client(s) + host)? For a group class, is the "key" complete at quorum of
  clients, or per-client sub-acts? (Each client↔teacher pair likely its own trust
  sub-act; the contract holds many.) To author.
