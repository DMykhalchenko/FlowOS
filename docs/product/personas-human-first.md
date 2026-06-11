# Personas — Human-First Model

Trace ID: TRC-PERSONAS-HF-001
Status: Active. Supersedes personas-and-workflow-journeys.md (TRC-UX-JOURNEYS-001).
Related:
- human-first-model-spec.md (TRC-HUMAN-FIRST-SPEC-001) — model source
- trust-economy.md (TRC-TRUST-ECONOMY-001) — Довіра mechanics
- information-architecture.md (TRC-UX-IA-001) — surface/route model

---

## Model: facets, not account types

A person on FlowOS is not assigned to a persona. They hold one or more **facets**:

| Facet | Code term | Meaning |
|---|---|---|
| Student | `Student` | A person seeking knowledge, booking practices, building consistency. |
| Practitioner | `Practitioner` | A person whose knowledge is applicable and worth transmitting; runs sessions. |
| Studio | `Studio` | A person who provides a physical or virtual space for practice. |

**One account = one person.** A person may hold all three facets simultaneously. Switching
between facets is done via a shell-level switcher. Identity, brand, and Довіра belong to the
person and are visible across all their facets.

---

## Facet: Student

**Who:** Any person on the platform who is not yet, or is not currently acting as, a
Practitioner or Studio. This is the entry facet for new registrations.

**Primary motivation:** discover practices, find reliable Practitioners and Studios, book
sessions, build their own Довіра through consistent participation.

**Dashboard:** Studios and Practitioners relevant to their interested у-сін elements and
disciplines. Slots and upcoming sessions.

**Key actions:**
- Browse Practitioners and Studios by element/discipline.
- Book a session (requires verified contact).
- Express interest in a slot that is full or does not exist yet (expressed-demand via Feedback).
- Receive notifications from Practitioners they follow.
- Activate Practitioner or Studio facet when ready.

**Довіра:** earned through attendance consistency, on-time booking, low no-show rate,
and participation acts. Acts as an access credential: high-trust Students get attention
from high-trust Practitioners.

---

## Facet: Practitioner

**Who:** A person with a discipline they practise and can transmit. May be a yoga teacher,
pilates coach, movement facilitator, meditation guide, martial arts instructor, or similar.
Previously called "Teacher" in older docs.

**Primary motivation:** be discoverable, find suitable spaces, build a track record (Довіра),
attract and retain Students, declare and fulfil Intents (Намір).

**Dashboard:** suitable Studios + Students connected to them. Filtered by element/discipline.

**Key actions:**
- Maintain a public profile: disciplines, bio, availability, у-сін elements.
- Specify place expectations (capacity, noise, accessibility) — matched against Studios.
- Publish Content Hub posts (blog); subscribers notified on updates.
- Declare Intent (Намір) — e.g. "running a session at X, looking for a Studio of type Y."
- Confirm Commitment when matched with a Studio and Students.
- Mark occurrence (session ran / did not run).
- Receive and respond to optional trust-signal acts from participants.

**Public surface:** `PractitionerPublicPage` at their FlowOS slug — independent of any Studio.

**Довіра:** earned through session completion, student attendance, reliable scheduling,
and altruistic acts (substitutions, community sessions).

---

## Facet: Studio

**Who:** A person who provides a space — their own studio, rented venue, or virtual room.
Previously represented as the "Studio" org-actor in the old model. Now: **a human, not an
organisation**. Subjectivity and Довіра always rest with this person.

**Primary motivation:** make the space visible and usable by Practitioners and Students;
build the Studio's own Довіра through reliable space provision and good collaboration.

**Dashboard:** Practitioners suitable for the space + students connected to it.

**Key actions:**
- Describe the space: rules, capacity, noise, accessibility, disciplines welcomed — see
  place-characteristics-schema.md.
- Publish regular slots that Practitioners can claim.
- Declare Intent (Намір) — e.g. "I need a Practitioner for a Thursday evening slot."
- Confirm Commitment when a Practitioner and Students align.
- Grant access to human helpers (delegates) for day-to-day operations.
  Delegates act under the Studio human's trust; Довіра for the space stays with the Studio.
- Publish Content Hub posts (blog/announcements); subscribers notified.

**Public surface:** Studio public landing page (separate from the Practitioner page of the
same person, if they hold both facets).

**Довіра:** earned through reliable space provision, on-time schedule publication, quality
Practitioner endorsements (Порука), and altruistic space provision.

**Former studio-internal roles:**
- **Instructor** → is a Practitioner facet, not a Studio-internal role.
- **StudioAdmin / Receptionist** → delegated human helpers with granted access to the Studio
  facet operations. Not primary personas on the platform; their actions are attributable to
  them as persons, but trust for the space stays with the Studio human.

---

## Platform roles (operational, not personas)

These are not primary product personas. They operate the FlowOS platform itself.

| Role | Meaning |
|---|---|
| PlatformAdmin | Provisions and supports SaaS tenants; cross-tenant operational access. |
| PlatformOwner | Governance and billing. |
| SupportAdmin | Tenant support; read-only cross-tenant view. |

Platform-level roles do not hold Довіра. They are infrastructure operators.

---

## Onboarding entry point

All users enter through a single landing regardless of intended facet. After lightweight
registration (phone-number preferred), a wizard captures у-сін interests, preferred facet,
and optional additional questions. See `docs/product/onboarding-spec.md`.

---

## Key differences from the superseded studio-centric model

| Old model (studio-centric) | Human-first model |
|---|---|
| StudioOwner / StudioAdmin / Receptionist / Instructor / Client — separate account types | Student / Practitioner / Studio — facets of one person |
| Studio = a business / organization-actor with staff | Studio = a human with a space; staff are delegated helpers |
| Teacher and studio are distinct "parties" | Practitioner and Studio may be the same person |
| Client separate from teacher/studio identity | Student is a facet of the same person who may also be Practitioner/Studio |
| Primary persona = StudioOwner | Primary entry = single landing, facet chosen in wizard |
| Instructor is a studio role | Instructor = Practitioner facet |
| Separate "teacher public page" | Each facet (Practitioner, Studio) has its own public surface |
