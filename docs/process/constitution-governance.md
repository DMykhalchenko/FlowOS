# Constitution Governance

Trace ID: TRC-CONSTITUTION-GOV-001
Related: TRC-CONSTITUTION-001
Skills: `.claude/skills/critic-lenses/SKILL.md` (TRC-SKILL-CRITIC-LENSES-001) — standard-bound review against constitution, trust-economy, human-first, UX

---

## Purpose

Define the quorum and approval rules for amending the Product Constitution
(`docs/product/product-constitution.md`) and the foundational documents
that depend on it.

This document is itself constitution-owned. Changing it requires the same
quorum as changing the constitution.

---

## Constitution Owners

Constitution owners are the actors with standing to approve or block amendments.
They are listed in `.github/CODEOWNERS` under the constitution section.

### Current owners

| Owner | Role | Since |
|---|---|---|
| @DMykhalchenko | Founding author | 2026-06-05 |

### Expansion policy

As the platform community matures, constitution ownership expands to include
community representatives:

| Milestone | Eligibility for constitution ownership |
|---|---|
| **Dual-gate readiness signal** (DEC-068, 2026-08-19): skeleton axis — N independent act-earned CODEOWNERS + proven founder-independent delivery automation; **and** flesh axis — M practitioners with sustained Довіра constancy over a window. Thresholds (N, M, window) are set by the ratifying quorum when first reviewed, not fixed here. A crossed signal **does not itself transfer ownership** — it obliges the owners to convene a deliberative Article V quorum session, which makes the actual transfer decision. Superseded the "100 practitioners with Майстер щабель" trigger (void since RES-007 removed Щаблі; see `docs/process/governance-transfer-trigger-blueprint.md` Option C). | One or more elected practitioner representatives, per the convened session's decision |
| Platform reaches 10 studios with 12+ months Active collaboration | One elected studio representative |
| First external open-source contributor with 5+ merged PRs | One contributor representative |

**Timing (unchanged from the blueprint):** this trigger may be *defined* now but
cannot *fire* — i.e. the dual-gate signal cannot be evaluated as met — until the
Open Core civic-org legal entity (the transfer recipient) exists (epic #1082,
lawyer-gated, GAP-6).

Expansion is proposed via a PR to this file, requires approval from all existing
owners, and is recorded as a versioned change in git history.

---

## Amendment Rules

### What requires quorum

Any PR that modifies:
- `docs/product/product-constitution.md`
- `docs/product/product-constitution.uk.md` (the Ukrainian text)
- `docs/product/mission.md`
- `.github/CODEOWNERS` (the ownership list itself)
- This document

### Quorum definition

**Current phase (founding team):** 100% of listed owners must approve.
With a single owner, this means the owner must explicitly approve their own PR
via a second review pass — the act of opening a PR is not sufficient.

**Community phase (3+ owners):** Simple majority (⌈N/2⌉ + 1), minimum 2.

### What a valid amendment looks like

A valid constitutional amendment PR must include:

1. **The change itself** — specific, minimal, clearly scoped.
2. **Rationale** — documented explanation of why the change serves the people
   the platform exists for (not why it serves revenue).
3. **Impact assessment** — which articles or dependent documents are affected.
4. **Amendment log entry** — added to the Amendment History section below.

PRs that weaken, narrow, or remove Article II commitments
("What FlowOS will never do") require an elevated justification:
the PR description must explain why the removal *serves users better*,
not why it *removes a business constraint*.

### Language

The constitution is kept in two languages: `product-constitution.md` (English) and
`product-constitution.uk.md` (Ukrainian). **The English text governs**: where the two
differ, the English text is the one in force, and the difference is a defect of the
translation, fixed by the next amendment PR.

An amendment changes both texts in the same PR, so they never carry different
version numbers. A PR that only corrects the Ukrainian translation without changing
the meaning still goes through the quorum above, because the Ukrainian text is the
one most readers of the platform read.

---

## What CODEOWNERS Enforces Technically

GitHub enforces CODEOWNERS review requirements when:
- Branch protection requires "Review from Code Owners" is enabled
- The PR modifies a file matched by a CODEOWNERS rule

This means:
- A PR modifying `product-constitution.md` cannot be merged without
  approval from every listed owner in that file's rule.
- The same applies to `CODEOWNERS` itself — the list cannot be changed
  without approval from all current owners.

This is a technical guarantee layered on top of the moral commitment.
The moral commitment (`product-constitution.md §Article V`) is the primary
constraint; the technical enforcement makes accidental or rushed amendments
structurally harder.

---

## Amendment History

| Version | Date | Change | Rationale | Approved by |
|---|---|---|---|---|
| 1.0 | 2026-06-05 | Initial adoption | Platform founding | @DMykhalchenko |
| 1.1 | 2026-08-19 | Щаблі removal (RES-007) left a void trigger in three places: `product-constitution.md` Article III-B.2 (weight-parameter quorum), this file's Expansion policy row 1, and `trust-economy.md` §"Trust Milestones — Щаблі" (described the removed mechanism as live). Ratifies **DEC-068**: re-key Article III-B.2 off the active Довіра-bearing participant base (non-seniority); replace the Expansion-policy trigger with the dual-gate skeleton/flesh readiness signal (Option C, `governance-transfer-trigger-blueprint.md`) that obliges a deliberative quorum rather than firing automatically; archive `trust-economy.md` §Щаблі (Option A, `governance-proposal-щаблі-removal.md`). GDPR-portability (DEC-026, orphaned by this removal) is deliberately deferred as a separate tracked post-MVP task, not silently dropped. | Owner ruling 2026-08-19: "Щаблі is a rudiment, remove it" — mastery is not relocated, only removed; two prior proposals for the same articles (`governance-proposal-щаблі-removal.md` T6-5, `governance-transfer-trigger-blueprint.md` #1307) disagreed on the Expansion-trigger replacement — owner selected the blueprint's Option C over the simpler retire-without-replacement text | @DMykhalchenko |
| 1.2 | 2026-12-10 | Article III-B.1 gains one sentence linking `docs/product/trust-weights.md` (with its Ukrainian twin): the values in force, what each means, their changelog. No rule changes. | III-B.1 promised publication, but the values lived only in `config/trust/weights.neutral-v1.json` with no explanation; a reader of the article could not find them. The page also states openly that III-B.4's prior community review did not happen (#12542 item 6). Impact: III-B.1 only; `TrustWeightsPublishedGuardTests` keeps the page equal to the file. | @DMykhalchenko (PR #12576, approved 2026-12-10) |
| 1.3 | 2026-12-10 | A Ukrainian text (`product-constitution.uk.md`), and §Language here: the English text governs, an amendment changes both. Four outdated terms replaced in the English text: Article I «a real professional reputation» → «real trust in their work — earned through acts»; II.1 «Trust signals, reputation scores, milestone credentials, and act history» → «Довіра in any form — its balance, the trust signals derived from it, and the act history it is earned through»; III-B preamble «milestone thresholds» → «every other weight in the published configuration»; VI «every credential they earned» → «all the Довіра they earned». | Most people the platform serves read Ukrainian, and the open-core release (#12542 item 4) publishes the text. «Reputation scores» and «milestone credentials» named things that no longer exist (Щаблі removed, DEC-068), so II.1 read as a narrower list than it means; «Довіра in any form» keeps every protected thing in scope and does not narrow II.1. Impact: Articles I, II.1, III-B preamble, VI; no rule changes; CODEOWNERS gains the Ukrainian file. | @DMykhalchenko (PR #12578, approved 2026-12-10) |

---

## Relationship to CODEOWNERS

`.github/CODEOWNERS` is the technical implementation of this document's
ownership rules. The two must stay in sync. If you add an owner here,
add them to CODEOWNERS in the same commit.

CODEOWNERS governs all files in the repository, not just constitution files.
This document governs only the constitutional amendment process specifically.
