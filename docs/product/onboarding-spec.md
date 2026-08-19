# Registration and Onboarding — Specification

Trace ID: TRC-ONBOARDING-001
Status: Settled at model level. Facet activation (Step 2 of the wizard below) shipped
(#1189, M5, `/activate`). Whether the rest of this wizard (Step 1 у-сін elements, Step 3
facet-specific questions) shipped as described here, or in a different shape, has not
been reconciled against the code the way `onboarding-first-run-blueprint.md` was for the
host side (#2854) — do not assume this doc is as-built without checking `/account/onboarding`
or its current equivalent first.
Related:
- human-first-model-spec.md (TRC-HUMAN-FIRST-SPEC-001) — source (§HF-2)
- personas-human-first.md (TRC-PERSONAS-HF-001) — persona model
- information-architecture-and-navigation.md (TRC-IA-NAV-001) — current-truth route model
  (the `information-architecture.md`/TRC-UX-IA-001 this doc originally cited is superseded)

---

## Principles

- **One entry for everyone.** The landing is identical regardless of intended facet.
  No "I'm a teacher / studio / client" split before registration.
- **Lightweight barrier.** Registration should require as little friction as possible.
  Phone-number based authentication is preferred over email+password.
- **Facet chosen by the person, not assigned by the system.**
- **Verification gates booking, not browsing.** A person may explore content without
  verified contact; booking a session requires a verified contact.
- **Irreversibility of facet records.** Once a Practitioner or Studio facet is started,
  the record can be paused but not deleted (immutable ledger principle).

---

## Registration flow

### Entry
Single `/` (or `/join`) landing. No role-split. Phone number (or email as fallback) is
the registration credential. OTP / magic-link preferred over passwords.

### Post-registration wizard
Immediately after successful registration (or on first sign-in), the user is guided through
a short wizard. The wizard is skippable but strongly encouraged.

**Step 1 — у-сін elements (practice interests)**
Which practice clusters interest you?
- Presented as the five element families (Wood / Fire / Earth / Metal / Water) with their
  associated discipline names visible (Vinyasa, Power yoga, Hatha, Pilates, Yin, etc.).
- Multi-select. Can select one or several.
- These selections drive the initial feed filtering (see HF-7 in human-first-model-spec.md).

**Step 2 — preferred facet**
How do you plan to use FlowOS primarily?
- Student — I'm looking for practices, teachers, and studios.
- Practitioner — I lead or teach practices.
- Studio — I provide a space for practices.
- "I'm not sure yet" routes to Student (lowest-friction default).
- All facets can be added later — this is just the starting point.

**Step 3 — facet-specific additional questions (optional)**
- Student: preferred location / distance? availability windows?
- Practitioner: disciplines? years of practice? do you have a regular studio?
- Studio: space type (yoga studio / gym / home / outdoor)? disciplines welcomed?
  capacity? city?
- All fields are optional here; can be completed later in profile settings.

### After wizard
User lands on a dashboard appropriate to their chosen facet:
- Student → discovery feed filtered by their selected elements.
- Practitioner → empty practitioner dashboard with a "complete your profile" prompt.
- Studio → empty studio dashboard with a "describe your space" prompt.

The facet switcher is visible in the shell at all times (top nav or sidebar). The user
can add or switch facets immediately after onboarding.

---

## Verification gate for booking

Contact verification is a prerequisite for booking a session. This may be:
- Phone number OTP confirmation (if not already done at registration).
- Email confirmation.

Until verified, the user may:
- Browse Studios and Practitioners.
- Express interest via the Feedback/expressed-demand mechanism.
- Complete their profile.

Until verified, the user may NOT:
- Book a session.
- Make a Commitment.
- Appear as a confirmed participant in any event.

---

## Facet activation after onboarding

Implemented in #1189 (M5). The `/activate` page lets any authenticated actor choose and
activate one or more facets:

- **Student** → provisions a `StudentProfile` via `ActivateStudentFacetCommand` (idempotent).
  Redirects to the student dashboard on success.
- **Teacher / Practitioner** → provisions a `PractitionerProfile` via
  `CreatePractitionerProfileCommand` (idempotent at the endpoint level). Redirects to
  `/practitioner/profile` on success.
- **Studio / Host** → triggers the existing studio-setup flow (`/account/create-studio`).

Invariants enforced at the activation layer (DEC-033, RES-007):
- Activation does not gate on mastery level or tier (RES-007 — Щаблі removed).
- Host Staff is not a selectable facet (anti-gaming invariant).
- Facet records are immutable once started — they can be suspended but not deleted (HF-1).

A user may return to `/activate` at any time to add additional facets without affecting
existing facet profiles.

---

## Auth/identity architecture note

The existing `Identity & Access` bounded context handles authentication. This spec does
not change its architecture. Points that may need adjustment:

- The wizard and onboarding flow live at `/account/onboarding` (or similar) under the
  existing auth surface.
- The facet switcher is a product-layer concern, not an auth-layer concern; the auth
  layer issues claims for activated facets.
- Phone-number auth: if not yet implemented, this is a separate auth story.
  The onboarding UX assumes it; fallback to email+password if phone auth is deferred.

---

## Open (authoring, not design)
- Specific field list for Step 3 additional questions (input for Epic #452 or M5 task).
- Exact wizard UI component (→ UI task, informed by UX archetypes and mobile-first rules).
- Phone auth implementation (→ auth task if not yet in scope).
