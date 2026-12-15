# Platform-Hardening Roadmap — State of the Load-Bearing Wall

Trace ID: TRC-HARDENING-ROADMAP-001
Status: Map of where the trust mechanism + Open Core stand after the hardening
sessions. NOT a task list (issues go in GitHub Projects) — a map of what is settled,
what is deliberately deferred, and what is empirically unverified. Read after cleanup.
Related: constitutional-mechanism-gap-map.md, trust-mechanism-spec.md, open-core
resolutions, design-method-bias-and-counterweights.md.
Sequenced into milestones: trust-hardening-milestones.md (TRC-TRUST-HARDENING-MILESTONES-001)
— turns this map's SETTLED/DEFERRED/UNVERIFIED items into the proposed M6–M9 phase.

---

## What is SETTLED (the wall stands)

### Trust mechanism (GAP-1/2/3 — the load-bearing wall)
- **Core loop:** act → immutable ledger → derived balance (invariant 6). DEC-017.
- **Act = convergence of three contributions:** Умови (Host, space) + Знання (Teacher) +
  Допитливість (Student — active seeking, recorded by presence, not payment; see
  trust-mutability-three-contributions.md v3 and trust-mechanism-spec.md §Act). Without
  any one, trust stays frozen.
- **Host = responsible person for the space** (owner OR renter; responsibility, not
  title). Witness anchor of occurrence; never judges the teacher↔student pair.
- **Trust on nature-matched edges:** student↔teacher (knowledge), student↔host &
  teacher↔host (space/conditions). NO student↔student edge (anti-gaming).
- **Group class:** N acts sharing host+teacher; per-student edges; teacher↔host once.
- **Slot = pre-signed contract;** presence-key assembles signatures onto it. Missing
  part = recorded non-fulfilment (not mysterious failure).
- **Presence-key ≠ quality verdict:** occurrence is recorded; trust movement is a
  separate, optional, per-participant act.
- **No duration tracking, ever.** Late/leave = matter between person and teacher.
- **Role-in-act rule:** one person = one role per act; key needs distinct persons
  across roles.
- **K3 (proof of participation):** domain port (`IPresenceProof`); first impl = mutual
  participant confirmation + host anchor; crypto optional later; Shamir rejected;
  crypto direction (if ever) = identity-preserving signature aggregation.
- **TrustRank removed** (transitive = invariant-2 violation + collusion vector).
- **Trust ≠ mastery:** Довіра measures **constancy** (volume + duration of kept word),
  not growth. Mastery is not measured by the ledger. Explains invariant 1 (no decay).
- **Weights (DEC-027, Decided at mechanism level):** neutral 1.0 until a community
  exists; multipliers (altruism/deception) activate under community governance,
  forward-only. Trust-delta implementation **unblocked**.

### Open Core (GAP-6 — resolved at principle level)
- **Kernel/Pro boundary:** GitLab-style — one repo, kernel Apache 2.0 (open forever,
  II.5), Pro in a dedicated directory under a separate commercial license. Kernel runs
  standalone. Migration to separate repos preserved for later (cheap given modular
  monolith).
- **CLA:** constitutional variant — rights collected BUT bound (kernel stays open;
  usable only within constitution; transferable only to the community civic org; never
  sold). Must be lawyer-drafted. Necessary from the first external contribution.

---

## What is DELIBERATELY DEFERRED (not forgotten — sequenced)

| Item | Why deferred | Unblocks when |
|---|---|---|
| **Governance transfer** (founder→community) | Trigger ratified (DEC-068, 2026-08-19 — dual-gate skeleton/flesh signal, Option C); needs Open Core legal contour first | Signal can be defined now but cannot fire until #1082's civic-org recipient entity exists — that gate is unaffected by ratification. |
| **Online events (K4)** | Physical-presence model is the working baseline; online has no physical host anchor | When physical model is validated and online demand is real. Needs separate proof-of-participation. |
| **Порука (guarantor)** | Standalone, holds nothing else up | Possible future, post-MVP. As co-signed risk, never balance transfer. |
| **Multipliers (altruism/deception weights)** | Community-governed; no community yet | When a community exists to govern them (forward-only). |
| **Crypto layer for K3** | Domain abstraction suffices now; crypto only for portability beyond platform | If/when proof must survive leaving the platform. Signature aggregation, not secret-sharing. |
| **Civic-org legal entity** | Post-MVP legal work | Before/at governance transfer. CLA's transfer target depends on it (open sub-question: future-entity clause now vs DCO bridge — lawyer call). |
| **Per-role ledger projection** | Authoring detail | Epic #452 (trust as teacher ≠ as student, single ledger). |

---

## What is UNVERIFIED (the thing no design can settle)

**The empirical question, flagged repeatedly across the work:**
- **How many teachers/students in Kyiv actually want out of the venue-power trap?**
  (market-thesis). Models cannot answer this. Talk to **three real people** — not
  personas. What would falsify the thesis? (If ten teachers say "the studio suits me
  fine," does the product change — or is it conviction-driven? Name it honestly.)
- This is the single highest-leverage next action that is NOT more design. Per
  design-method-bias-and-counterweights: models guard against bias *before* contact;
  they do not replace contact. Real people override models.

---

## Cleanup in flight (Claude Code, mechanical — see cleanup prompt)
- Consolidate resolution logs → trust-mechanism-spec (current truth); archive logs.
- Create real DEC-027 entry in decision-log.
- Sync licensing §3–5 (studio-centric) with §16 (practitioner-first, canonical);
  remove Щаблі reference; resolve duplicate licensing doc.
- Flag (not edit) constitution-governance.md dangling Щаблі trigger as a governance task.
- Update gap-map to reflect resolved GAPs.

---

## Suggested sequence for what's next (not prescriptive)
1. **Run the cleanup** (Claude Code) — get the repo to clean current-truth.
2. **Talk to three real people in Kyiv** — validate/falsify market-thesis. Highest
   leverage; everything downstream assumes the thesis holds.
3. **Then, when fresh:** governance transfer (the deferred major node) — but only after
   the legal contour (Open Core) is real and the thesis has empirical support, because
   transfer assumes there is a community worth transferring to.
4. **Act-taxonomy authoring** (Epic #452): role-in-act rule, walk-in/empty-Намір,
   per-role ledger projection — these are now well-bounded.

## Meta-note (from design-method guard)
Income vs meaning remains a personal decision to make calm and not alone (does the
project have to feed the family now, or can it mature without that pressure). And the
trudoholism gauge: return from curiosity, not from anxiety that it stalls without you.
The wall stands; it can wait.
