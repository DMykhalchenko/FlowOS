# Role-as-Activated-Facet — UX Transformation Entry Point

Trace ID: TRC-ROLE-FACET-UX-001
Status: **Resolved and shipped (2026-07-01).** This was the owner's original framing
for the facet-activation direction; it is now decided (`personas-human-first.md`,
Active) and implemented — onboarding at `/activate` (DEC-033, #1189/M5) and the
header/settings facet-switch UI (#1835/#1836/#1843/#1845). Kept as the historical
source of the "roles are activated facets, not account types" concept; do not treat
as an open question.
Related: human-first-model-spec.md, personas-human-first.md, narrative-foundation-the-why.md,
market-thesis.md, settings-ux.md (carries OLD role model — to reconcile),
trust-mechanism-resolution-relationship-storage.md.

---

## Why this is being addressed now (owner)
Componentially the build is done well. The remaining gap is that **a person using the
product can change their representation (role) within it** — and the current MVP does
not express that. The MVP still centers one figure (the practitioner who inherited
studio functions); the platform is for people first, across the stages of their life.

## The core idea (owner, grounded in the narrative-foundation essay)
**One design, one person; "roles" are activated facets, not account types.**

From the essay: it could be one human at different life stages, sometimes combining
them. The goal is to help them at every stage:
- **Young students** → find their Teacher.
- **Teachers** → stop depending on venue owners and stop losing the connection to
  their students.
- **Venue owners (hosts)** → attract new talent, filling the time between peak load.

A person can **change their representation inside the product** while remaining one
identity:
- A **student** reaches the point of wanting to teach → becomes a **teacher in the
  system** while **still remaining a student**.
- A **teacher** starts renting a studio → gains the **studio representation** with its
  functions.
- Technically it is **the same design** — the representation (role) switches; the
  account does not.

## The key distinction (the one that sets the data model)
The owner's word is "role." The mechanically-important clarification (not a
terminology quibble):

| "Role" meaning | Mechanics | Verdict |
|---|---|---|
| Role-as-account-type (OLD) | Registered AS Instructor/Client; role fixed at creation; changing = new account or admin grant | This is what settings-ux currently encodes (StudioOwner→Instructor→Client). **Contradicts the essay.** |
| **Role-as-activated-facet (OWNER'S)** | One identity; roles are **modes the person opens as they grow**, held simultaneously; activating teaching = opening the teacher facet in oneself, still a student | **This is the model.** Role = what a person *activates*, not what they were *assigned*. |

So: **role here = self-activated representation, layered and switchable, over one
identity.** This is "one design" — identity is single; roles stack and switch.

## What this implies (to work next session — NOT yet decided)
1. **Three representations as facets, not user types:** Student, Teacher, Host(Studio).
   A person may hold several at once and switch the active one. (Consistent with
   human-first: Studio = a person in the host facet, activated when they take
   responsibility for a space.)
2. **The old tenant role hierarchy (Instructor/Client under StudioOwner) is what's
   outdated** — to be reconciled with facets. Studio operations (CRM, slots, billing)
   don't disappear; they become **functions of the host facet**, not functions of a
   "studio organization" above subordinate users.
3. **Student experience is the most NEW / least-built layer:** a feed of host/teacher
   events by the disciplines the student chose, their achievements, notifications from
   teachers/hosts. Currently "Client" is a passive "own account only" role — the
   active-student experience must be created.
4. **Likely platform vs tenant split (to confirm):** identity + trust + the
   teacher↔student relationship + the student's discipline feed are **platform-scoped**
   (cross-studio — this is literally "the student isn't locked to a studio" and "the
   teacher doesn't lose students"); studio **operations** (slots, CRM, contracts) stay
   tenant-scoped. The relationship-storage resolution already set the relationship as
   IPlatformOwned — the facet/feed model should align.

## Open questions for next session (bring answers)
- **Facet activation flow:** how does a student activate the teacher facet? Self-serve
  (just start), or is there a threshold/act? (Beware reintroducing tiers — trust ≠
  mastery; activation is not a mastery gate.)
- **Student feed scope:** platform-wide (all hosts/teachers in chosen disciplines,
  cross-studio) vs tenant-scoped. (market-thesis implies platform-wide.)
- **Reconciling settings-ux role table** with facets — is this a domain decision about
  identity/authorization first (not a pure UX task)?
- **Authorization model impact:** facets that a person self-activates vs roles granted
  within a tenant — how do these coexist in authorization-model.md?

## How to resume (memory note)
This long session is carrying earlier detail via summary, not verbatim. The TRUTH lives
in Drive, not in chat memory — these docs are the durable record. To continue cleanly:
**start a new chat in the same Project** (same Project memory + same Drive docs; nothing
to migrate). Open this file + platform-hardening-roadmap.md + trust-mechanism-spec.md as
the entry points. Then work the "open questions" above.

## Net
Role = self-activated facet over one identity (not account type). One design; Student /
Teacher / Host representations layer and switch as the person grows. Student experience
is the new layer (platform-scoped discipline feed). Old tenant role hierarchy to be
reconciled. Work next session, fresh context.
