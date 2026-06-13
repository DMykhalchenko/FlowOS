# Trust Mechanism — Resolution: Drop Щаблі & Порука; defer governance transfer

Trace ID: TRC-TRUST-MECH-RES-006
Extends: trust-mechanism resolutions, append-only.
Touches a constitutional document (constitution-governance.md) — flagged as a
governance task, NOT silently edited. Checked against market-thesis (rent-seeking) and
trust-economy invariant 1 (no time-based accrual as authority).

---

## RESOLVED — Remove Порука (for now)

Порука (guarantor endorsement) is removed from active design. It is a standalone
mechanism that holds nothing else up; the system is complete without it (acts, ledger,
edge-based trust work without it). Marked **possible future, not MVP** — not carried as
an open node.

## RESOLVED — Remove Щаблі as an accumulative tier ladder (named reason)

The objection is sharper than "speculative": **authority that depends on time-of-
registration is rent, not trust.**

- If a Майстер tier is reached by accumulation, and Довіра does not decay (acts only,
  invariant 1), then an early participant accrues more **simply by being here longer**,
  not by being better. Time-in-system becomes authority.
- This is exactly the rent-seeking imbalance diagnosed in market-thesis: the venue
  owner holds power by **occupying the position earlier**, not by creating value. An
  accumulative Щаблі ladder reintroduces the same rent — a "founding aristocracy" of
  the first-registered would capture governance weight by seniority.
- A product built **against** rent-seeking must not smuggle rent back in via tiers.

Decision: **remove the accumulative tier ladder** (Намір→Учень→Практик→Майстер→
Наставник as formal thresholds). 

Wider principle worth carrying (owner's instinct): **trust-that-influences-governance
must reflect current contribution / state, not history/seniority.** How Довіра
converts into influence must not reward duration. (To honour if/when governance is
revisited.)

## RESOLVED — Defer the governance transfer itself

constitution-governance.md triggered the founder→community power transfer on "100
practitioners with Майстер щабель" — which depended on Щаблі. With Щаблі removed, that
trigger is void. Rather than immediately design a replacement trigger:

**Decision: defer the governance transfer.** Resolve **Open Core first** (it defines
the legal/licensing contour — what asset is even being transferred and on what rights),
then return to how/when power transfers. Designing the transfer before the licensing
contour is set would be premature.

- constitution-governance.md's dependency on Щаблі is now a **dangling reference** →
  flagged as a **governance task**: either replace the trigger with a non-seniority
  signal of community maturity, or make the transfer a deliberative decision without a
  metric trigger. **Do NOT silently edit the constitutional governance doc** — route
  through governance when revisited.

## Note: duplicate licensing doc (rence-sync risk)
`licensing-and-monetization.md` exists in TWO locations with the same Trace ID
(TRC-PRODUCT-LICENSING-001): `docs/product/` and another folder. Before editing Open
Core, determine the canonical copy and reconcile/remove the duplicate, or trace breaks.

## Open items updated
- Порука: removed (possible future).
- Щаблі accumulative ladder: removed (rent-of-time reason).
- Governance transfer: **deferred** until after Open Core.
- Governance-doc dangling Щаблі reference: flagged as governance task (not edited).
- NEXT: **Open Core** (GAP-6 kernel boundary + licensing) — see separate work.
- Still open after Open Core: governance transfer trigger (non-seniority), DEC-027
  Proposed→Decided, per-role ledger projection, act-taxonomy authoring (Epic #452).
