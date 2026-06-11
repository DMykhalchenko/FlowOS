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
| Platform reaches 100 active practitioners with Майстер щабель | One elected practitioner representative |
| Platform reaches 10 studios with 12+ months Active collaboration | One elected studio representative |
| First external open-source contributor with 5+ merged PRs | One contributor representative |

Expansion is proposed via a PR to this file, requires approval from all existing
owners, and is recorded as a versioned change in git history.

---

## Amendment Rules

### What requires quorum

Any PR that modifies:
- `docs/product/product-constitution.md`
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

---

## Relationship to CODEOWNERS

`.github/CODEOWNERS` is the technical implementation of this document's
ownership rules. The two must stay in sync. If you add an owner here,
add them to CODEOWNERS in the same commit.

CODEOWNERS governs all files in the repository, not just constitution files.
This document governs only the constitutional amendment process specifically.
