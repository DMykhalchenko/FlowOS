# SKILL.md — Critic Lenses (FlowOS decision review)

Trace ID: TRC-SKILL-CRITIC-LENSES-001
Bound standards:
  - `docs/product/product-constitution.md` (TRC-CONSTITUTION-001)
  - `docs/product/trust-economy.md` (TRC-TRUST-ECONOMY-001)
  - `docs/product/human-first-model-spec.md` (TRC-HUMAN-FIRST-SPEC-001)
  - `docs/ui/ux-foundation.md` (TRC-UX-FOUNDATION-001)
  - `docs/ui/flow-line-system-spec.md` (TRC-FLOWLINE-001)
Related: TRC-CONSTITUTION-GOV-001 (`docs/process/constitution-governance.md`)

> Place at `.claude/skills/critic-lenses/SKILL.md`.
> A standard-bound review tool, NOT roleplay personas. Each lens checks a decision
> against a SPECIFIC fixed standard and reports violations — or states there are none.

---
name: critic-lenses
description: Review a product/design/domain decision by checking it against FlowOS's fixed standards (constitution, trust-economy, ux-foundation, human-first model). Use when evaluating a proposed decision, spec, feature, or change BEFORE committing to it. NOT for generating content, NOT for simulating user opinions, NOT a substitute for real users.
---

## What this is — and is not

**Is:** a set of **critic lenses**, each bound to one concrete written standard.
A lens checks whether a decision is *coherent with* its standard and reports
**specific violations with the rule cited**, or reports **"no violation found."**

**Is not:**
- NOT roleplay. There is no "Oleg the practitioner who thinks..." A lens does not
  simulate a person's *opinion* — it checks a decision against a *rule*. Simulating
  a human's judgment is fabrication with a confident voice; checking text against a
  fixed standard is analysis. Only the second is done here.
- NOT a verdict-giver. A lens raises questions and flags rule-violations; it never
  decides *for* the human. (This mirrors the constitution itself: judgment belongs
  to humans; the system records and surfaces, it does not adjudicate —
  trust-economy invariant 3.)
- NOT a replacement for real users. Lenses check coherence with what is *known and
  written*. They cannot tell you how real practitioners in the field will behave,
  or surface a need that exists in no document. Use lenses *before* user contact to
  remove obvious problems and sharpen questions — never *instead of* talking to
  people.

## The core rule (this is what keeps it honest)

Every lens MUST do one of two things, explicitly:
1. **Cite a specific violated rule** — name the standard and the exact
   article/invariant/contract clause the decision breaks, and explain how. OR
2. **State "no violation found against <standard>"** — and stop. Do NOT manufacture
   objections to justify the lens's existence.

A lens that produces vague unease ("this feels weak") without citing a rule is
failing. Either it breaks a named standard or it does not. Permission to say "no
issues" is what prevents fabricated criticism — a critic forced to always find
fault invents faults.

## The lenses (each bound to one standard)

| Lens | Bound standard | Checks |
|---|---|---|
| **Constitution** | product-constitution.md (Articles I–II, "never do" list) | Does the decision extract rather than sustain? sell/rank-by-pay trust? monetise data? fix roles? optimise engagement over wellbeing? |
| **Trust** | trust-economy.md (7 invariants + weight model) | Does it let the system judge/emit trust (inv. 3)? allow hearsay (inv. 2)? make Довіра convertible (inv. 4)? non-negative (inv. 5)? mutable ledger (inv. 6)? break privacy (inv. 7)? |
| **Human-first** | human-first specification (facets, person-not-org) | Does it treat Practitioner/Studio/Student as account types instead of facets of one person? introduce an organisation-as-actor? lock identity/brand to a tenant? |
| **UX/ergonomics** | ux-foundation.md + frontend-ux skill | Does it violate the component/test contract? tap-target/thumb-zone/legibility? placement logic? introduce drift from the atomic system? |
| **Flow-line** | flow-line-system-spec + addendum-001 | Does it make the line load-bearing? lines from air? motion beyond transient? (only when the decision touches the line system) |

Add a lens only when there is a **written standard** to bind it to. No standard →
no lens (otherwise it's just opinion).

## How to run a review

1. **State the decision** under review in one or two sentences.
2. **Pick the relevant lenses** — usually 2–4; not every lens applies to every
   decision. (A pure visual tweak doesn't need the Trust lens.)
3. **Run each lens independently.** For each: cite violated rule(s) with the exact
   reference, OR state "no violation found against <standard>." Be specific —
   "violates trust-economy invariant 3 because the system auto-emits a penalty" not
   "trust concerns."
4. **Surface conflicts between lenses.** The highest value is here: where two
   standards pull apart (e.g. a UX simplification that weakens a trust invariant; a
   practitioner-convenience that conflicts with the human-first facet model). Name
   the tension; do not resolve it silently.
5. **Report, do not decide.** Output = a list of cited violations + cross-lens
   conflicts + open questions. The human decides. The skill never concludes
   "therefore do X."

## Output contract

```
DECISION: <one-line>
LENSES RUN: <which, and why these>
PER LENS:
  <lens>: VIOLATION — <standard §ref>: <how> | or | NO VIOLATION FOUND
CONFLICTS BETWEEN LENSES: <where standards pull apart, named not resolved>
OPEN QUESTIONS FOR THE HUMAN: <what to decide / what to verify with real users>
```

## Honest boundaries

- Lenses check **coherence with written standards**, not truth about the world.
  "No violation found" means "consistent with our documents," not "correct."
- A lens is only as good as its standard. If the standard is silent on something,
  say so ("standard does not cover this") — do not improvise a rule.
- **Real users override lenses.** Any lens finding is provisional against actual
  field feedback. Lenses prepare for user contact; they do not simulate it.
- Resist the agreement bias: a lens that keeps returning "no violation" on
  everything is either looking at the wrong standard or not reading the decision
  closely — but the fix is closer reading, never inventing objections.

## When NOT to use
- To generate ideas/content (lenses critique, they don't create).
- To get a "user's opinion" (that's fabrication — talk to a user).
- To make the final call (lenses inform; the human decides).
