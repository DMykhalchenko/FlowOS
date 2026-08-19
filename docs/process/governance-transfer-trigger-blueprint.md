# Governance-Transfer-Trigger Blueprint — replacement for the void Щаблі trigger

Trace ID: TRC-GOV-TRANSFER-001
Parent epic: #1082 (M9 governance transfer / civic-org entity)
Issue: #1307
Related:
- `docs/process/constitution-governance.md` — the Expansion policy + Quorum rule this blueprint proposes to amend (amendment is **quorum-gated** — see §5).
- `docs/product/product-constitution.md` — Article II (invariants), III-B (weight quorum), V (amendment / legal-form-follows-constitution).
- `docs/product/trust-mechanism-spec.md` §RES-007 — the Щаблі removal that voids the current trigger.
- `docs/process/governance-proposal-ownership-model.md` — the "earned-like-trust" ownership + "healthy organism / Owen test" model.
- `docs/product/constitutional-mechanism-gap-map.md` — GAP-6 (Open Core / legal entity), щаблі-removal Q5 (this trigger), transfer-timing deferral.
- `docs/product/market-thesis.md` — founder intent ("give power back").

Status: **Ratified 2026-08-19 (Option C).** DEC-068 in `docs/domain/decision-log.md` is now
`Status: Decided`; `constitution-governance.md` §Expansion row 1 and `product-constitution.md`
Article III-B.2 were amended via Article V quorum in the same change (Amendment History 1.1). The
trigger is **defined but cannot fire** until #1082's Open Core civic-org recipient entity exists —
see §6. Thresholds (N, M, window) remain open, set by the ratifying quorum when first reviewed, not
fixed by this ratification. **Renumbered from DEC-067 to DEC-068 (#2302):** DEC-067 was independently
claimed the same week by the already-Decided `StoredPaymentMethod` entry in
`docs/domain/decision-log.md` (PR #2297, one day after this blueprint's PR #2218) — DEC ids are
hand-allocated by grepping for the next free number, and both PRs picked the same one. This side was
unratified at the time, so it renumbered; the Decided payments DEC-067 stays untouched to avoid
breaking its traceability.

---

## 1. The void trigger (what breaks and where)

Two constitutional gates are keyed to a stage that no longer exists:

1. **`constitution-governance.md` §Expansion policy, row 1:** *"Platform reaches 100 active
   practitioners with **Майстер щабель** → One elected practitioner representative"* — the
   point at which one elected practitioner joins the founder as a constitution owner (a step
   in founder→community power transfer).
2. **`product-constitution.md` Article III-B.2:** *"Changes to weight parameters require a
   quorum of actors who have reached **Майстер щабель** or above."*

Both name **Майстер щабель** — a stage of the Щаблі ladder.

**Why void:** RES-007 (`trust-mechanism-spec.md`) removed Щаблі **entirely** — *"Щаблі
(Намір→Учень→Практик→Майстер→Наставник) is removed."* Trust (Довіра) measures **constancy**
(a held horizontal line, absence of breaks), not **mastery** (an ascending curve). The ladder
was not relocated into a practice/discipline domain — it was deleted (owner decision
2026-06-15). Any gate keyed to "Майстер щабель" therefore has **no valid predicate**. The two
gates above are currently unsatisfiable and must be re-authored.

The sibling Expansion rows are **unaffected** and stay: *10 studios / 12+ months Active →
studio rep*; *external contributor with 5+ merged PRs → contributor rep*.

---

## 2. What the trigger must signal (the transfer model)

Founder→community transfer works by **expanding constitution ownership** (CODEOWNERS + quorum),
with ownership **earned like trust** (act-history over the construction), not by raw PR count.
The eventual recipient is an Open Core **civic-org legal entity** (lawyer-gated, GAP-6); per
Article V.3, *"the legal form follows the constitution; the constitution does not yield to the
legal form."* Founder intent (market-thesis): honest revenue comes from the side power is
**given back to** — the core is not saleable and passes to the community.

The replacement trigger must therefore signal **proven maturity to hold that power** — the
"healthy organism / Owen test" (ownership-model Part 3): transfer gates on demonstrated
autonomy from the founder, on **two axes at once**:

- **Skeleton** — structural autonomy: enough independent contributors earned into CODEOWNERS by
  act-history; delivery runs **without the founder** (self-deploy/CI automation proven);
  contributors are confirmed committed, not transient.
- **Flesh** — a living body: a real, sustained community of **Довіра-bearing users** (measured by
  ledger **constancy**, never tiers). Transfer must **never** fire on an empty-but-autonomous
  shell (skeleton without flesh) — nor on a lively user base with no autonomous stewards
  (flesh without skeleton).

---

## 3. Constraints on any replacement (non-negotiable)

1. **No seniority ladder.** The replacement must be *"a non-seniority signal of community
   maturity, or a deliberative decision without a metric trigger"* (gap-map) — never a
   reintroduced tier. It may key on **constancy** and **contributor autonomy**, never on
   attained "height/mastery."
2. **Trust-economy invariants hold** (Article II.1, III-B.3): trust is not purchasable and not a
   ranking signal; the founder's retained veto is only over Article I–II violations.
3. **Dual-gate** (skeleton **AND** flesh) — never one axis alone (§2).
4. **Amendment goes through quorum** (§5). This blueprint proposes; it does not edit the
   constitution.
5. **Timing:** transfer is **deferred until after the Open Core legal entity is established**
   (gap-map) — the trigger may be *defined* now but cannot *fire* before the civic-org recipient
   exists (#1082, lawyer-gated).

---

## 4. Options for the replacement trigger

| | **Option A — Deliberative, no metric** | **Option B — Non-seniority readiness signal (dual-gate)** | **Option C — Signal-prompts-deliberation (hybrid)** |
|---|---|---|---|
| **How it fires** | Founder initiates a quorum session that assesses skeleton+flesh maturity qualitatively; no computed trigger. | A computed readiness signal on both axes crosses thresholds → transfer is mandated. | The dual-gate signal (B) **opens a mandatory quorum session**; the quorum (A) makes the actual transfer decision. |
| **Skeleton measure** | Human judgment. | e.g. ≥ N independent CODEOWNERS earned by act-history + delivery-automation proven (self-deploy/CI without founder) + confirmed committed. | Same signal as B, advisory. |
| **Flesh measure** | Human judgment. | e.g. ≥ M practitioners with sustained Довіра **constancy** over a window (ledger constancy, not tiers). | Same signal as B, advisory. |
| **Pro** | Purest fit for "trust ≠ metric"; no gameable number; no new ladder. | A real forcing function against founder hoarding; objective, auditable. | Forces the founder to face the question (anti-hoard) **and** keeps the decision human/deliberative (anti-metric-tyranny). Honors both principles. |
| **Con** | No forcing function — relies on the founder to initiate; risks indefinite deferral (the hoarding failure mode power-return is meant to prevent). | Thresholds are judgment encoded as numbers; risk of gaming; a number deciding a trust question sits uneasily with the constitution's ethos. | Two mechanisms to maintain; thresholds still need setting (but only as a *prompt*, not the decision). |

**Recommendation: Option C.** It is the only option that satisfies **both** governing
principles at once — the "return power / don't hoard" ethos needs a forcing function (rules out
pure A), while "trust is constancy, not a computed score" resists letting a metric *make* a
constitutional transfer (rules out pure B). In C the signal is a **review prompt** that the
maturity conversation is due; the **transfer decision stays deliberative** (Article V quorum).
The signal's thresholds are deliberately modest and non-seniority (contributor-autonomy +
user-constancy), and — critically — a **passed signal cannot itself transfer power**; it can
only *oblige the owners to convene and decide*.

---

## 5. Amendment path (must not be bypassed)

Enacting any replacement requires amending `constitution-governance.md` (Expansion row 1) and
`product-constitution.md` (Article III-B.2). Per `constitution-governance.md` §Quorum
(which governs changes to itself):

> **Founding phase (single/founding owner):** **100% of listed owners must approve** — with a
> single owner, the owner must **explicitly approve their own PR via a second review pass**;
> opening the PR is not sufficient.
> **Community phase (3+ owners):** simple majority (⌈N/2⌉+1), minimum 2.

**This blueprint does not perform that amendment.** It supplies the proposed text and rationale
for the owner(s) to run through the quorum process. The III-B.2 weight-parameter quorum should be
re-keyed off the same non-seniority basis (e.g. the active Довіра-bearing participant base) rather
than a mastery stage — folded into the same amendment.

---

## 6. Sequencing

- **Done (this blueprint):** defined the trigger model, recommended Option C, supplied amendment text.
- **Quorum step (owner) — done 2026-08-19:** ratified the replacement (DEC-068) and amended the two
  constitution gates via the Article V process.
- **Deferred (blocked on #1082):** the trigger is defined but **cannot fire** until the
  Open Core civic-org legal entity (the transfer recipient) exists — lawyer-gated, GAP-6. The CLA
  (#1308) is the contributor-side predicate.

---

## 7. DEC-068 — ratified 2026-08-19

> **DEC-068 (Decided — ratified via Article V quorum, 2026-08-19):** Replace the void
> "100 practitioners with Майстер щабель" governance-transfer trigger with a **dual-gate
> non-seniority readiness signal that prompts a mandatory deliberative quorum** (Option C):
> the signal fires when **both** the skeleton axis (N independent act-earned CODEOWNERS +
> proven founder-independent delivery automation) **and** the flesh axis (M practitioners with
> sustained Довіра constancy) cross owner-set thresholds; the signal **obliges the owners to
> convene**, and the transfer itself is the deliberative quorum decision. Re-keyed the Article
> III-B.2 weight-parameter quorum off the same non-seniority participant base. Thresholds (N, M,
> windows) are **still open** — set by the ratifying quorum when first reviewed, not fixed at
> ratification. Trigger is defined now; it **cannot fire** until the Open Core civic-org recipient
> entity exists (#1082).
>
> - **Rationale:** the original trigger's predicate (Майстер щабель) was deleted by RES-007;
>   Option C is the only replacement honoring both "return power / don't hoard" (needs a forcing
>   prompt) and "trust = constancy, not a score" (transfer stays deliberative).
> - **Impacted docs (edited in this ratification):** `constitution-governance.md` §Expansion row 1;
>   `product-constitution.md` Article III-B.2. Both edited via the Article V quorum (Amendment
>   History 1.1).
> - **Status:** Proposed by #1307; ratified by owner 2026-08-19 (#4194).

**Ratified 2026-08-19.** DEC-068 is recorded as **Decided** in `docs/domain/decision-log.md`; the two
constitution edits were performed in the same quorum-approved change (PR closing #4194).
