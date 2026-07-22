# Trust Mechanism — Resolution: K3 as domain abstraction (+ Shamir analysis)

Trace ID: TRC-TRUST-MECH-RES-004
Extends: trust-mechanism-edge-cases.md, append-only.
Closes K3 at the architecture level; records why Shamir's Secret Sharing is NOT the fit.

---

## RESOLVED — K3: domain abstraction now, crypto as optional later layer

**Decision (owner):** K3 (proof of participation) is a **domain abstraction with
swappable implementation.** Crypto can be added later.

- Define a domain port — e.g. `IPresenceProof` — meaning "the required parts assembled,
  the act occurred," with named, distinct participant-roles (per the act-role rule).
- **First implementation:** the simplest that satisfies the edge tests — **mutual human
  confirmation** (participants confirm each other) with the **Host as witness anchor**
  when independent. Survives dead phone (Test 2) and host=participant (Test 3).
- **Crypto is an OPTIONAL later implementation** of the same port — added only if/when
  portability of proof beyond the platform is actually needed.
- Aligns with hard-rule #6 (minimal abstractions): the abstraction here carries real
  implementation variance (human / crypto), not speculative layering — so it earns its
  place.

Net: **domain port now; crypto implementation deferred as an option, not a foundation.**
(Edge tests already established crypto cannot be the base — a dead phone breaks any
device-dependent proof.)

---

## Shamir's Secret Sharing — analysed, NOT a fit

The "key assembled from participants' parts" image *sounds* like Shamir (a secret split
into N shares, reconstructable from K of N). It is the wrong tool — same metaphor,
different math.

**What Shamir actually does:** reconstruct a **pre-existing known secret** from shares,
trusting no single share. The secret exists before distribution; a dealer cuts it into
shares.

**Why it does not fit the presence-key:**

1. **There is no secret to reconstruct.** The presence-key does not hide a value to be
   recovered — it must **prove that N specific people participated in an act.** That is
   authentication / proof-of-participation, not secret-sharing. Wrong problem.

2. **No dealer.** Shamir needs someone who knows the secret and cuts shares. In this
   model no party holds a pre-known secret to distribute; participants *generate*
   confirmation by the fact of presence. If the system were the dealer, it would again
   become a central holder/judge — exactly what was avoided.

3. **The K-of-N threshold is an anti-feature here.** Shamir's point is that *any*
   subset (e.g. 3 of 5) reconstructs, and shares are **interchangeable/anonymous**
   within the threshold. But the act-role rule (Test 3) requires **specific, distinct,
   identified** participants (this teacher, this student, this host) — because trust
   moves between *named* people. Shamir deliberately erases share identity; this model
   depends on it. Opposite requirements.

4. **Shamir does not prove physical presence.** Even assembled, it proves "shares
   combined," not "bodies gathered in space." Dead phone, forwarded share to an absentee
   — same holes. Shamir is not bound to a physical moment; physicality is the whole
   point of the presence-key.

**What is actually the right crypto direction (IF/when a crypto layer is built):**
NOT secret-sharing but **identity-preserving signature aggregation** — each participant
signs "I participated in act X" with **their own** key; the proof is a set of signatures
from specific, identified participants (multi-signature / threshold signatures **that
retain who signed**). This preserves identity (needed for trust), proves participation
(not secret recovery), and aligns with "portable identity via keypairs" already in
trust-economy. Shamir hides *who*; this model must know *who*.

**Conclusion:** Shamir is elegant but solves "recover a shared secret from anonymous
shares with a threshold." Your problem is "prove participation of specific identified
people in a physical act." Recorded here so it is not revisited as a tempting option
later. If a crypto layer comes, look at aggregated/threshold **signatures with retained
identity**, not secret sharing.

## Open items updated
- K3: **architecture CLOSED** (domain port; human-confirmation impl first; crypto
  optional later; Shamir rejected with reason; signature-aggregation noted as the
  crypto direction if needed).
- Still open: K5 (group) + act-role rule together; Щаблі (GAP-5); Порука (GAP-4);
  kernel boundary (GAP-6); DEC-027 Proposed→Decided.
