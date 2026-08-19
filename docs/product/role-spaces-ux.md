# Role Spaces (Workspaces) — UX form of the facet model

Trace ID: TRC-ROLE-SPACES-UX-001
Status: **Resolved and shipped (2026-07-01).** Extends role-as-activated-facet-ux-entry.md
(TRC-ROLE-FACET-UX-001) with the UX form. The "spaces are lenses over one identity"
model is decided (cited live in `docs/domain/decision-log.md` and
`docs/architecture/domain/practitioner-client-relationship-blueprint.md`) and the
facet-switch UI shipped (#1835/#1836/#1843/#1845). Kept as the source doc for this
terminology; do not treat as an open question.
Related: human-first-model-spec.md, trust-mechanism-resolution-relationship-storage.md,
trust-mechanism-spec.md (role-in-act rule).

---

## The UX form (owner)
The same person can be in the role of **student, teacher, host**. In the interface this
is represented as **separate spaces / workspaces**:
- The user is **one** identity.
- At any single moment **one space is active** (one role at a time).
- The user **switches freely** between spaces.

## Why "one space at a time" is a feature, not a limitation
One active space = one active role in the moment. This protects the **role-in-act**
distinction the trust mechanism depends on (one person = one role per act; the
presence-key assembles only if roles are filled by distinct persons):
- In the **student space**, the person relates to the system AS a student — their
  discipline feed, their teachers.
- In the **host space**, they relate AS a host — CRM, slots, teachers they collaborate
  with.
- One person, but at each moment one clear stance. This keeps roles from blurring.

If all roles were shown at once, the person would be "student+teacher+host"
simultaneously, dissolving the role clarity. Spaces keep the stance unambiguous.

## Spaces are representations over ONE identity + ONE trust (not separate accounts)
Critical: spaces are **views over shared, cross-cutting data**, not separate accounts
with separate data:
- **Identity, Довіра ledger, and relationships are shared/cross-cutting** — they belong
  to the one person, platform-scoped.
- The **active space determines through which facet the person currently views that
  shared data.**
- Switching space = the same relationships seen from a different angle: as a student
  you see "my teachers"; as a teacher you see "my students" — possibly edges to the
  **same people**, viewed through different facets.

This aligns with the relationship-storage resolution: the teacher↔student relationship
is a directed graph (two edges) on IPlatformOwned identity. A space is a lens on those
edges, not a new store.

## What this sets up for next session
- **Space switcher** as the top-level UX primitive (one identity, switch active space).
- **Each space = a facet's workspace:** student (discipline feed, achievements,
  teacher/host notifications), teacher (students, hosts, schedules), host (CRM, slots,
  teachers). Studio operations live in the **host space** (functions of the host facet,
  not a "studio org" over subordinate users).
- **Shared substrate:** identity + trust + relationships are one, beneath all spaces.
- A space a person hasn't activated yet is **activatable** (the student who decides to
  teach opens the teacher space) — activation flow shipped, self-serve/act-triggered, no
  tier/mastery gate (see resolved pointers below).

## Open — resolved and shipped (2026-08-19 update)
- **Space activation flow** — self-serve, act-triggered, no mastery gate:
  `architecture/authorization-model.md`'s "Activates when" column.
- **Student feed scope** — platform-wide across studios, shipped: `docs/ui/pages/me/feed/spec.md`'s
  cross-tenant Favorites follow-lens.
- **Old settings-ux role table (Instructor/Client under StudioOwner)** — reconciled:
  `ui/blueprints/settings-ux.md` now uses facet language throughout.
- **How authorization-model handles self-activated spaces vs tenant-granted roles** —
  answered: two orthogonal dimensions (facet identity, self-activated, trust-bearing;
  platform authorization roles, formally granted, no trust); there are no tenant-scoped
  authorization roles at all — legacy "Studio roles" are dissolved.

## Net
Spaces/workspaces = the UX form of activated facets. One identity, one active space at a
time, free switching. Spaces are lenses over shared identity + trust + relationships,
not separate accounts. Studio operations become the host space. Shipped — see the
resolved pointers above.
