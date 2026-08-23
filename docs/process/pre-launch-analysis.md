# Pre-Launch Legal Analysis — Consistency, Required Documents, Track A/B Decisions

Trace ID: TRC-PRELAUNCH-001 (analysis companion to `pre-launch-groundwork.md`); relates TRC-FUNDING-001, TRC-CONSTITUTION-001
Status: ANALYSIS — doc/code consistency audit + required-documents list + Track A/B decision map, as of **June 2026**. **NOT legal/financial advice** — every legal-form, tax, and GDPR specific needs a qualified Ukrainian specialist. Findings are about *internal consistency* and *what to prepare*, not settled legal answers.
Source task: #1172. Parent: #1080.
Related:
- `pre-launch-groundwork.md` (TRC-PRELAUNCH-001) — the practical "ground" checklist this analyses.
- `funding-thesis.md` + `funding-options-research.md` (TRC-FUNDING-001) — two-contour structure, golden-share/ГО scoping, OQ1–OQ4.
- `product-constitution.md` (TRC-CONSTITUTION-001) — Article II (0% cut, bound rights), Article V (encode-into-structure).
- `settlement-and-entitlement-resolutions.md` (RES-S4-*) + `payment-patterns.md` — settlement contour, entitlement-as-state.
- `adr/0010-relationships-platform-context.md` — platform-scoped bound bond (rights realisation); `decision-log.md` DEC-022 (opaque refs).

---

## Method & scope

Audited the constitution, trust spec, trust-economy, settlement/entitlement resolutions,
payment-patterns, privacy/consent UX, and the GDPR endpoints (`GdprEndpoints.cs`) against four
principles: **two-contour structure, bound rights, 0% practitioner cut, and GDPR/data-protection**.
Outputs: (1) consistency gaps with severity, (2) the required legal-documents list with
FlowOS-specific content, (3) Track A/B open decisions mapped to existing decisions or flagged new.

**Severity key:** **BLOCKER** = must be resolved before commercial launch / taking money;
**ADVISORY** = should be fixed but does not block the income-contour launch.

---

## Part 1 — Consistency audit (gaps & contradictions)

| ID | Finding | Evidence | Severity | Recommended action |
|---|---|---|---|---|
| **G1** | ~~**"Possibly platform share" in future auto-split contradicts the 0%-cut.**~~ **RESOLVED (#4321, DEC-086).** Re-verified against the current tree, not just this doc: the scratch file this finding cited (`docs/process/_normalization/settlement-and-entitlement-resolutions.md`) was deleted in #1681 (2026-06-26), and the canonical `payment-patterns.md` RES-S4-4 section — which had already absorbed that file's content two days *before* this analysis was written (339f3093, 2026-06-15) — never carried the "possibly platform share" clause. The contradictory phrase does not exist in any tracked doc. DEC-086 now records the constraint explicitly (teacher/host shares only, platform income stays flat-rate) so it can't silently drift back in. | `payment-patterns.md` RES-S4-4 (now cites DEC-086); vs `product-constitution.md` II.3 | ~~BLOCKER~~ **RESOLVED** | Done — see DEC-086 in `decision-log.md`. |
| **G2** | **Self-service data export is promised in UX/legal copy but not implemented.** Only erase + erasure-status endpoints exist; no export endpoint. | `privacy-consent-legal-ux.md` (user can "request export … and deletion"); `GdprEndpoints.cs` (only `POST /erase/{clientId}`, `GET /erasure-status/{clientId}`) | **ADVISORY** (Art. 20) | Either ship the export endpoint before launch, **or** ensure launch ToS/Privacy do not assert self-service export (state it as available on request, fulfilled manually) until the backend follow-up lands. Don't over-promise. |
| **G3** | **Erasure is tenant-admin-only and CRM-client-scoped; the documented ledger-anonymisation (DEC-022) is not evidenced in the erase path.** A data subject's platform-scoped Довіра/`PlatformActorId` data isn't addressed by the endpoint. | `GdprEndpoints.cs` (admin-gated, flips CRM `IsErased`); DEC-022 (UUID→anonymous sentinel) documented but not in this endpoint | **BLOCKER** (GDPR Art. 17 completeness at commercial launch) | Before taking money: wire the **ledger-side anonymisation** (opaque-ref → sentinel per DEC-022) and a **data-subject-initiated** erasure route (not only tenant-admin CRM erase). Document the anonymise-not-delete basis (Recital 26) in the Privacy Policy. |
| **G4** | **"Wallet" terminology risk — but code is clean.** Docs warn "internal credit must not be a money balance." Verified: `Membership` holds `RemainingVisits` (int, a count/state); Payments has **no** stored money balance (only a transient LiqPay checkout amount). | `payment-patterns.md` / RES-S4 "wallet" caution; verified `Memberships.Domain/Aggregates/Membership.cs` (`RemainingVisits:int`), no balance field in Payments | **ADVISORY** (doc hygiene) | Entitlement-as-state **holds in code**. Fix the **doc terminology** ("wallet" → "credit/state/right") so it can't be misread as money-holding; keeps the money-transmitter line clean. |
| **G5** | **Online settlement is supported while online act-proof is deferred (K4).** Settlement allows online (LiqPay), but proof-of-participation for online sessions has no physical Host anchor and is deferred. | `payment-patterns.md` (online LiqPay flow); `trust-mechanism-spec.md` K4 ("online deferred") | **ADVISORY** | Terms must not imply online sessions carry the same trust/proof/settlement guarantees as physical ones. Scope launch to the physical-presence baseline, or state the online limitation. |
| **G6** | **The non-commercial rights-holder (ГО) does not legally exist yet** — "bound rights, non-saleable, pass to community" is currently a *design* commitment (constitution + ADR-0010 platform-scoping), binding on no incorporated entity. | `funding-thesis.md` (civic-org is a *precondition*); `product-constitution.md` V.3 ("encoded into … governing documents") | **ADVISORY** (known deferral) — but the **#1 structural precondition** | Not a blocker for launching the *income contour*, but the "bound rights" claim is not legally real until the ГО is formed and rights are assigned. ГО registration is now near-instant via Diia (see funding-options-research). Register early; defer the full steward/golden-share commercial wiring per OQ3. |
| Minor | DEC-024 (altruism multiplier) still `Open`; multipliers are neutral (=1.0) pre-community (DEC-027). | `decision-log.md` DEC-024 | Informational | No launch exposure; a future governance obligation, not a legal gap. |

**Net:** no contradiction *within* the constitution; **G1 is resolved** (DEC-086 — the phrase this
finding cited had already been removed from canonical docs before this analysis was written; it lived
only in a scratch file since deleted in #1681). The remaining blocker is (G3) a GDPR-execution gap
between documented strategy and wired code. Everything else is advisory hygiene or a known deferral (G6).

---

## Part 2 — Required legal documents (with FlowOS-specific content)

| Document | Purpose | FlowOS-specific must-contain | Owner |
|---|---|---|---|
| **Terms of Service** | The user↔platform contract | **0% practitioner cut** (income only from amplification tools, II.3); **bound rights** (core open-source, non-saleable — II.5/V); **settlement-as-fact** (platform records, never holds/escrows or adjudicates funds); **cancellation/refund are participants' decisions**, not system judgments (RES-S4-2); **Довіра is non-convertible** (not bought/sold/gifted); facet model. | Lawyer |
| **Privacy Policy (GDPR + UA data law)** | Lawful basis, rights, processing | Data held (CRM contacts, bookings); **opaque actor refs** (DEC-022); **erasure = anonymisation of the ledger identity** (Recital 26) + CRM-client erase; export status (don't over-promise — G2); consent model (essential vs analytics/marketing; integration consents — Telegram/Google/Meta); append-only consent audit. | Lawyer |
| **Cookie / Consent notice** | ePrivacy/consent surface | Essential vs analytics/marketing split; marketing opt-in **unchecked**; withdrawal as easy as grant. | Lawyer |
| **Payment, Refund & Cancellation Policy** | Money-contour user terms | **Online (LiqPay) vs offline (recorded fact)**; **no escrow/custody**; refund is a settlement-contour policy **decoupled from trust**; reschedule may yield a **non-transferable entitlement** ("one session owed"), not cash; **no platform %-cut** (DEC-086 — resolved); auto-split deferred; scope online-vs-physical trust/proof language per DEC-086's G5 note (`trust-mechanism-spec.md` K4). | Lawyer |
| **User / Community Agreement (acceptable use)** | Conduct + trust mechanism | Trust signals are human-emitted, **no automated penalties** (DEC-023); entitlement **non-transferable/non-tradeable** (RES-S4-3); anti-gaming norms. | Lawyer |
| **Data Processing terms / processor list** | GDPR processor relationships | LiqPay (payments), Google/Meta/Telegram integrations, hosting — DPAs / sub-processor disclosure; data-residency note. | Lawyer |
| **(Track B) ГО statute + inter-contour rights-licensing agreement** | Legal expression of the two contours | Statute encodes bound-rights (open, non-saleable, pass to community); licence from ГО (rights) → commercial entity (income contour); golden-share/steward equivalent (корпоративний договір + optional STAK overlay — see funding-options-research). | Specialist lawyer (IP + civic-org + steward-ownership) |

---

## Part 3 — Track A / Track B open decisions (mapped)

| Item | Track | Status | Mapped to / NEW | Action |
|---|---|---|---|---|
| **A1 — ФОП vs ТОВ** for the income contour | A | OPEN | funding-thesis **OQ1**; `funding-options-research.md` scopes **ТОВ** for steward-capital readiness (ФОП may need converting later) | Lawyer consult with the funding-thesis; pick form with the steward future in mind. |
| **A3/A7 — tax group + 2026 rates, РРО/ПРРО need** | A | EXTERNAL | n/a (accountant) | Accountant confirms ФОП 3rd-group rates (changed 1 Jan 2026) + РРО requirement. |
| **A6 — payment provider wiring (LiqPay)** | A | PARTLY DONE | RES-S4-1; `payment-patterns.md` | Connect commercial account to LiqPay; keep **settlement-as-fact / no-custody** (verify callback authenticity). |
| **DISC-014 — offline mode + teacher→host rent lane missing in payment-patterns** | A | OPEN (gap) | RES-S4-1 (rent lane), DISC-014 | Owner: is rent a sub-case of client→studio or a **third lane**? Extend payment-patterns with offline/recorded-fact mode. |
| **G1 — confirm split never includes a platform %-cut** | A | **DONE — DEC-086 (#4321)** | constitution II.3; RES-S4-4 | Recorded: platform income is flat-fee-only; `payment-patterns.md` cites DEC-086 explicitly. |
| **G3 — wire ledger-side erasure/anonymisation + data-subject route** | A | **NEW (impl gap)** | DEC-022; trust-economy GDPR § | Pre-launch GDPR work: implement the documented anonymisation on the platform ledger + a self-service erasure path. |
| **G2 — data export endpoint** | A | OPEN (follow-up) | privacy-consent-legal-ux (export = "follow-up backend task") | Ship export or scope terms to manual/on-request fulfilment. |
| **B1 — ГО registration** | B | DEFERRED (post-MVP) | funding-thesis **OQ3**; funding-options-research (online via Diia/model statute, ~30 min) | Register the ГО **early** (near-free, instant) to make the rights contour real; confirm model-statute vs bespoke statute for rights-holding. |
| **B2 — rights assignment/licensing + golden-share equivalent** | B | OPEN | funding-thesis **OQ2**; funding-options-research (корпоративний договір ст.7 + безвідклична довіреність ст.8 + charter veto; Dutch STAK overlay) | Specialist lawyer drafts the inter-contour licence + steward control mechanism. |
| **G6 — bound rights not yet legally binding** | B | OPEN (structural) | constitution V.3; funding-thesis precondition | Largest structural gap: until B1+B2 land, "bound rights" is design-only. Sequence per OQ3. |
| **D1 — G0 empirical validation** | D | OPEN | market-thesis G0 gate | Pass G0 (real conversations) before heavy irreversible legal-structure spend. |
| **C3 — e-signature path for the onboarding agreement** | C | **DECIDED (shape) / OPEN (account+doc)** | `decision-log.md` **DEC-087** (#4330) | Integration shape decided: Vchasno.ЕДО, operational via web UI now, API deferred. Blocked on A1 (business registration, so a Vchasno account can be opened) and on C3's ToS text existing to upload. |

---

## Summary & sequence

1. **G1 is resolved** (DEC-086, no platform %-cut, reaffirmed against constitution II.3). The remaining doc-level blocker is **G3** — plan the ledger anonymisation + data-subject erasure work into pre-launch GDPR follow-up (tracked separately; out of this epic's engineering scope).
2. **Income contour (Track A):** decide ФОП vs ТОВ with the steward future (OQ1); register + open the dedicated business account; tax group + РРО via accountant; LiqPay wired as settlement-as-fact.
3. **Legal documents (Part 2):** ToS, Privacy, Payment/Refund/Cancellation, Consent — drafted with the FlowOS-specific clauses; do not over-promise export (G2); scope online vs physical (G5).
4. **Rights contour (Track B):** register the ГО early via Diia (now near-instant) to make bound rights legally real (G6); specialist lawyer for the inter-contour licence + golden-share equivalent (OQ2).
5. **Gate:** pass **G0** before committing to the full irreversible legal-structure cost.

## What this analysis does NOT do
- Does **not** give legal/tax advice — all form/tax/GDPR specifics need a qualified UA specialist.
- Does **not** decide any open question — it maps them to existing decisions or flags them as new.
- Does **not** restate `pre-launch-groundwork.md` — it is the consistency/decision analysis layer on top of it.
