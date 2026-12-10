# FlowOS Product Constitution

Trace ID: TRC-CONSTITUTION-001
Related: TRC-MISSION-001, TRC-VISION-001, TRC-TRUST-ECONOMY-001

Version: 1.3
Status: Active
Adopted: 2026-06-05
Amended: 2026-12-10 — see constitution-governance.md §Amendment History (1.3:
Ukrainian text, governing language, outdated terms replaced; 1.2: III-B.1 links
the published weights; 1.1: Щаблі removal, DEC-068)

**English** · [Українська](product-constitution.uk.md) — the Ukrainian text is a
translation; where the two differ, this English text governs.

This document is versioned in the repository. Every amendment is a matter of
public record. Reverting or removing it is itself a public act visible to anyone
who has ever read it.

---

## Preamble

Beautiful ideas without practical foundation help no one. A product that cannot
sustain itself financially cannot sustain its mission either. This constitution
does not pretend otherwise.

What it does commit to is the distinction between two fundamentally different
relationships with money:

**Sustainability** — earning enough to keep the platform alive, the team paid,
and the mission executable. This is a precondition for everything else.

**Extraction** — optimising the product for revenue at the expense of the people
it serves. Turning users into the product. Monetising trust. Selling the signal.

The first is a responsibility. The second is a betrayal.
This document defines where that line is and commits FlowOS to staying on the
right side of it — in writing, in public, permanently.

---

## Article I — What FlowOS is for

FlowOS exists to give people tools for building stable, sustainable relationships
grounded in trust, intention, and personal responsibility.

A practitioner who uses FlowOS should be able to build real trust in their
work — earned through acts, portable, owned by them, not locked to any platform
or studio.

A studio that uses FlowOS should be able to attract practitioners and students
because it is genuinely good, not because it has paid for algorithmic advantage.

A student who uses FlowOS should be able to find practitioners worth trusting,
and be trusted in return when they have earned it.

The platform is the infrastructure. The value belongs to the people.

---

## Article II — What FlowOS will never do

These are unconditional. They are not subject to business model pressure,
investor requests, growth targets, or competitive dynamics.

**II.1 — The Довіра system will never be sold.**
Довіра in any form — its balance, the trust signals derived from it, and the
act history it is earned through — cannot be purchased, rented, advertised against, or made available
to third parties for any commercial purpose.

**II.2 — Actors will never be ranked by willingness to pay.**
Discovery and ranking are driven by **relevance** — discipline, place, time, and
existing relationship — never by paid placement. Довіра is deliberately *not* a
ranking input (DEC-035, DEC-102): making trust a discovery lever would turn it into a
shopping signal and re-functionalise the very thing II.1 refuses to sell.
A practitioner cannot buy visibility. A studio cannot buy top ranking.
Paid features improve operational capability; they do not purchase trust signals.

**II.3 — The platform will never extract a percentage of practitioner revenue.**
FlowOS earns through flat-rate access to organisational tools, not through
a cut of what practitioners earn from their work. A practitioner's income
is theirs. Zero percent cut. Permanently.

**II.4 — User data will never be sold or monetised through advertising.**
The platform does not run ads. It does not sell behavioural data.
It does not build targeting profiles. The data an actor creates on FlowOS
exists to serve that actor, not to serve advertisers.

**II.5 — The open-source kernel will never be made proprietary.**
The core tools — PractitionerProfile, PublicPage, ClientBase, the Довіра
ledger mechanics — are and will remain open source under a permissive licence.
Post-MVP commercial features may be proprietary. The foundation never will be.

**II.6 — The platform will never knowingly optimise for engagement over wellbeing.**
No dark patterns. No infinite scroll. No notification systems designed to
maximise time-on-platform rather than useful signal. No features whose primary
purpose is psychological retention rather than genuine value.

**II.7 — The mission will never be amended by commercial pressure alone.**
Changes to this constitution require a documented rationale, a public record,
and a clear explanation of why the change serves the people the platform
exists for — not why it serves revenue.

---

## Article III — The financial honesty clause

The platform charges for organisational and collaborative tools beyond the
open-source kernel. This is not a contradiction of the mission — it is
what makes the mission survivable.

The people who build this platform need to feed their families.
A product run on idealism alone does not last long enough to matter.
Financial sustainability is a precondition for mission continuity,
not a compromise of it.

The commitment is not "we will never earn money."
The commitment is: **every revenue source must be something users
would willingly pay for because it makes their work better —
never because it exploits the position we hold in their professional lives.**

When there is doubt about whether a monetisation decision crosses from
sustainability into extraction, `docs/product/mission.md` is the reference.
This constitution is the tiebreaker.

---

## Article III-B — Trust weight governance is a community prerogative

The numerical parameters of the trust system — act base deltas, multiplier values,
and every other weight in the published configuration — are **not set unilaterally by the platform**.

A platform that claims trust is participant-driven but sets the rules of trust
formation centrally contradicts itself. The weights that determine how much an
act is worth must be governed by the community of actors who earn and spend that
trust, not by the platform that benefits from operating it.

**III-B.1** — All act weight parameters are published openly in a versioned,
auditable configuration. No trust parameter is a hidden implementation detail.
The values in force, what each one means and their changelog:
[trust-weights.md](trust-weights.md).

**III-B.2** — Changes to weight parameters require a quorum drawn from the
active Довіра-bearing participant base — actors with sustained trust constancy
on the ledger — using the same governance mechanism as constitutional
amendments. This is a **non-seniority** basis: no named stage or tier gates
participation (see Amendment History 2026-08-19 — Щаблі removal, DEC-068).

**III-B.3** — The platform retains veto only over proposals that would violate
Articles I–II of this constitution (e.g. making Довіра purchasable, eliminating
the non-negative floor, allowing system-emitted trust deltas).

**III-B.4** — During the pre-community phase (before a sufficient active
Довіра-bearing participant base exists), the founding team proposes initial
values openly and publishes them for community review before activation. No
value is activated silently.

---

## Article IV — The positive-sum obligation

The platform is built on a positive-sum model: when one actor benefits through
a genuine act, the aggregate value in the system grows. This is not ideology —
it is how trust economies function.

The platform commits to protecting this property. Any feature, policy, or
business model decision that converts the platform into a zero-sum or
negative-sum environment — where one actor's gain requires another's loss,
or where the platform's gain requires users' loss — violates this constitution.

---

## Article V — Governance of this document

This constitution is a living document in the sense that it can be amended —
but amendment is not a light act.

**V.1** — All changes must be made via a pull request with a documented rationale
that explains how the change serves the people the platform exists for.
The technical enforcement mechanism is defined in `docs/process/constitution-governance.md`
and implemented via `.github/CODEOWNERS`. Every listed constitution owner must
approve before a constitutional amendment can merge.

**V.2** — No article may be weakened, narrowed, or removed to accommodate a
revenue opportunity, an investor requirement, or a growth target.

**V.3** — If a future legal structure (foundation, cooperative, benefit corporation)
is adopted, this constitution's commitments must be encoded into that structure's
governing documents. The legal form follows the constitution; the constitution
does not yield to the legal form.

**V.4** — If FlowOS is ever acquired, the acquiring party must publicly accept this
constitution as a binding condition of the acquisition, or the acquisition
must be declined. The mission is not a negotiable asset.

---

## Article VI — What success looks like

Success is not a valuation, a user count, or a revenue figure.

Success is a practitioner who built a ten-year career on this platform and
owns every relationship, every review, all the Довіра they earned —
independently of what happens to FlowOS the company.

Success is a student who found a teacher worth trusting and was trusted in return.

Success is a studio that became a place great practitioners chose because it
was genuinely good — not because it had the biggest marketing budget.

Success is the platform still running, still honest, still useful,
twenty years from now.

---

## References

- `docs/product/mission.md` — philosophical foundation (TRC-MISSION-001)
- `docs/product/vision.md` — platform vision and positioning (TRC-VISION-001)
- `docs/product/trust-economy.md` — Довіра mechanics (TRC-TRUST-ECONOMY-001)
- `docs/product/licensing-and-monetization.md` — revenue model detail
