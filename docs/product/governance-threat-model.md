# Governance Threat Model — Sale/Drift vs. Seizure

Trace ID: TRC-GOVERNANCE-THREAT-MODEL-001

Owner ruling, 2026-08-31: the civic-organisation / golden-share / constitutional-CLA
thesis behind [Epic #1082](https://github.com/DMykhalchenko/FlowOS/issues/1082)
originated largely from a fear of **hostile seizure** of a successful product that
the constitution forbids selling. Seizure and sale/drift are two different threats,
conflated until now, and they need different answers. This doc records the split so
the governance-transfer work stops being justified by the wrong motive, and this
task decides nothing new — every measure below is either already shipped or already
named elsewhere; this is the first place they are read together as one threat model.

## The two threats

### Threat A — Sale / mission drift

The mission is amended one day under commercial pressure: a future owner (founder or
successor) decides the trust ledger, or the platform's zero-percent-cut, or the
open-source kernel, is worth more monetised than kept as promised.

**This is Article II territory** — II.1 (Довіра never sold), II.3 (never a percentage
cut), II.5 (kernel never proprietary), II.7 (mission never amended by commercial
pressure alone) — and it remains a real, long-term goal. The founder→community
governance transfer (Epic #1082), the civic-org legal entity, and the amendment
quorum in `docs/process/constitution-governance.md` are the correct machinery for
**this** threat: they make the mission harder to *drift* by spreading the power to
change it beyond one person's commercial incentive.

### Threat B — Hostile seizure

An outside actor (a bad-faith investor, a legal attack, a compromised key, a coerced
transfer) takes control of the platform, its data, or its domain by force or fraud,
regardless of what the constitution says.

**The governance structure defends this threat poorly, and may worsen it.** A sole
proprietorship has no shares, no statutory bodies, no membership register, and no
general assembly — there is nothing to forge, nothing to capture a majority of,
nothing to serve a hostile transfer order against. A civic organisation or a company
creates exactly those structures, and they are the classic attack surface for a
seizure: forge a membership vote, capture a board seat, coerce a signatory. **Solving
Threat A by standing up Threat B's own attack surface is not free** — it is a
trade-off that has to be made with eyes open, not assumed away because "governance"
sounds like one problem.

## Threat B is answered operationally, not legally

None of this needs a lawyer, and several measures already exist:

| Measure | Status | Owner |
|---|---|---|
| Apache-2.0 kernel — removes scarcity from the code, so a seizure captures nothing sellable | **Shipped** (Article II.5) — publishing sooner shrinks the window the code is a seizable asset | Danylo |
| No custody of client funds (settlement-as-fact, no escrow) | **Shipped** (#4322) — removes the most attractive seizure target by construction | Danylo |
| Self-service data export | **Shipped** (#4533, closed) — a seized instance is a shell if actors can leave with their own data | Danylo |
| Registered trademark | **In progress** (#1413) — the one asset a fork cannot take | Danylo |
| Custody separation — domain, DNS, tunnel, and object storage currently sit with one provider | **Missing** — needs splitting across providers/accounts so no single compromised credential hands over everything | Danylo |
| Out-of-jurisdiction public mirror | **Missing** — a copy of the kernel and its history reachable even if the primary host/domain is seized | Danylo |
| Backup keys held apart from hosting | **Missing** — recovery must not depend on the same custody that could be seized | Danylo |
| Rehearsed restore | **Missing** — an untested backup is not a mitigation | Danylo |

The four "Missing" rows are this doc's actionable output — tracked as follow-up
operational-security work under Epic #1082, not blocked on any legal or governance
decision.

## Restated question for the legal consult (#1411)

Earlier framing of the legal consult risked asking: *"how do we hand governance to a
community?"* — which pulls toward standing up member/board/assembly structures
(Threat B's attack surface) to solve what is actually Threat A. The question to put
to the lawyer instead:

> **What is the minimum legal structure needed so the mission cannot be rewritten
> under commercial pressure, without creating new seizure targets that don't exist
> today?**

That framing keeps the civic-org / golden-share / CLA options on the table for
Threat A, but asks the lawyer to weigh each one's Threat B cost explicitly, rather
than assuming more formal governance is strictly safer.

## Effect on Epic #1082

Epic #1082 ("Founder→community power transfer") remains scoped to **Threat A** —
mission drift under commercial pressure — and its rationale is **not** the fear of
hostile seizure; that fear is answered by the operational measures above, tracked
separately. The epic is otherwise unchanged: still deferred, still gated on the M8
civic-org legal entity and a validated G0 thesis.

## References

- [Epic #1082](https://github.com/DMykhalchenko/FlowOS/issues/1082) — founder→community transfer
- [#1411](https://github.com/DMykhalchenko/FlowOS/issues/1411) — legal/financial consult (ФОП vs company)
- [#1413](https://github.com/DMykhalchenko/FlowOS/issues/1413) — trademark + domain acquisition
- [#4322](https://github.com/DMykhalchenko/FlowOS/issues/4322) — settlement-as-fact, no platform custody of funds
- [#4533](https://github.com/DMykhalchenko/FlowOS/issues/4533) — self-service data export (closed)
- `docs/product/product-constitution.md` Articles II.5, II.7
- `docs/product/constitutional-mechanism-gap-map.md` — founder→community transfer mechanism status
