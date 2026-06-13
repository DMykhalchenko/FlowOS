# Trust Mechanism — Edge-Case Tests (K3 + act-roles)

Trace ID: TRC-TRUST-MECH-EDGE-001
Extends: trust-mechanism-spec.md (TRC-TRUST-MECH-SPEC-001), append-only.
Purpose: three owner-supplied boundary scenarios stress-tested against the mechanism
(slot = pre-signed contract, presence-key, host = witness, K3 proof-of-participation).
Each names what breaks and the trust-economy impact. Checked against trust-economy
invariants 2 (shared act) and 3 (system has no subjectivity).

---

## Test 1 — Walk-in: person arrives unbooked, right before the session

**Against current model:** the presence-key assembles on a slot = pre-signed contract
with NAMED participant-slots. A walk-in is not in the contract → no slot for their part.

**What breaks / resolves:**
- The contract must support **late participant addition**: the Host (witness) adds the
  walk-in at session start — the same act of recording presence used for booked
  participants. Constitutionally clean (Host's act, Host's income).
- The walk-in's **Намір stage collapses**: they declared no prior intent; they commit
  by presence directly. Intent→Commitment two-stage shortcuts to Commitment-on-arrival.

**Trust-economy impact (real):**
- No "broken Намір" is possible for a walk-in (they promised nothing in advance) — only
  the post-act optional weighted signal applies. Clean: a walk-in carries less
  forward-looking trust weight, full post-hoc signal.
- **New sub-case for the act taxonomy:** a participant whose Намір stage is empty
  (commit-on-presence). Not a violation — a documented variant. (Epic #452 authoring.)

---

## Test 2 — Dead / absent phone

**This kills any device-dependent K3.** If the presence-key requires the participant's
phone (enter code, scan QR, BLE), a person without a working phone **cannot contribute
their part** — yet they physically participated. They would be wrongly excluded from an
act that actually happened.

**What this forces (a requirement, not a preference):**
- **Proof of presence must NOT depend on the participant's device.**
- The always-present carrier of presence is the **Host as human witness**. The Host
  records presence (booked, walk-in, phone or no phone) — their act, their income,
  their part of the key.
- A participant's phone may be an **optional additional** confirmation (counter-mark),
  **never a required link.** No phone → presence rests on Host's witness + (optional)
  other participants' confirmation.

**Trust-economy impact:**
- Confirms **Host-witness is load-bearing; devices are auxiliary.** This reverses the
  BLE-beacon impulse entirely: a device cannot be the basis, because Test 2 breaks it.
  The human host survives a dead battery; the beacon does not.
- Reinforces invariant 2 framing: participation is proven by human witness/participants,
  not by proximity to hardware.

---

## Test 3 — One person: rents the studio, teaches in it, AND learns from another teacher

**Tests the human-first facets** (one Person, facets Practitioner/Student/Host active
at once) and exposes a sharp rule.

**What breaks / resolves:**
- **Ledger: one per Person, not per facet** (per the facets diagram — identity + Довіра
  at Person level). OPEN refined: acts carry **facet/role context**, and the derived
  balance may **project differently per role** (trust as teacher ≠ trust as student),
  but the carrier (ledger) is one. Trust is domain/role-contextual; the human is single.
- **Conflict of witness when host = participant.** Can the person, as Host, witness an
  act in which they participate as Student? No — their "I confirm I was present" is
  self-report, not witness. A presence-key part from the host is only meaningful if the
  host is **independent of the pair** being witnessed.

**Trust-economy impact (significant — crystallises a rule):**
- **Role-in-act is sharper than facet-of-person.** In a single act a person occupies
  **one role** (witness / teaching / learning). The presence-key assembles only if
  **roles are filled by DIFFERENT people** — otherwise witness collapses into
  self-confirmation (violates the independence behind invariants 2/3).
- **Rule:** one act → one person → one role; the key requires distinct persons across
  roles.
- Concretely for Test 3: when he is the Student learning from a visiting teacher in his
  own studio, the **host-witness role cannot be filled by himself.** Resolution: use
  **mutual participant confirmation** — the teacher confirms the student's presence, the
  student confirms the teacher's; OR the visiting teacher holds the witness role for
  that act. He cannot witness his own participation.

**This is why mutual participant confirmation (K3 variant 4) is strong:** it survives
Test 2 (no device dependency) AND Test 3 (no single-witness independence problem),
because participants confirm each other — independent of hardware and of any one
person holding two roles.

---

## Net effect on K3 (proof of participation)

The three tests converge on a clear direction:
- **Device-independent** (Test 2): cannot require participant phones.
- **Role-independent** (Test 3): cannot rely on a single witness who may also be a
  participant.
- **Open to late entry** (Test 1): contract admits commit-on-presence.

→ **Leading K3 candidate: mutual participant confirmation as the base, Host-witness as
the default/anchor when the host is independent, device codes (QR/rotating) as optional
strengthening — never as the required link.** The presence-key is fundamentally a
**human cross-confirmation**, hardware is garnish.

This also feeds OPEN-K5 (group class): mutual confirmation in a group = each
teacher↔student pair confirms within the class; the slot contract holds many pairs.
Test 3 + K5 should be resolved together.

## Open items updated
- K3: direction set (mutual confirmation base, host-anchor, optional device). Literal
  crypto still open — but now clearly NOT the foundation; at most an optional portable
  proof layer.
- NEW: act-role rule (one person, one role per act; distinct persons across roles) →
  author into act taxonomy / intent-commitment-event-spec (Epic #452).
- NEW: walk-in / empty-Намір sub-case → author into act taxonomy.
- NEW: per-role projection of a single Person ledger → trust-economy authoring question.
- K5 (group) to be resolved with Test 3 (mutual confirmation scales to pairs).
