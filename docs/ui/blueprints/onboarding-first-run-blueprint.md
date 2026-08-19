# Onboarding, Setup Wizard & First-Run Experience UX Blueprint

Trace ID: TRC-ONBOARDING-STUDIO-001
Related: TRC-UI-BLUEPRINT-001, TRC-UI-SYSTEM-001, TRC-PUBLIC-BOOKING-001
Depends on: personas-human-first.md, information-architecture-and-navigation.md (current-truth IA/nav; the `information-architecture.md` this blueprint originally cited is superseded — see its own banner), authentication-authorization.md, design-policy.md, archetypes.md
Issue: #333
Parent: #321

---

## ⚠ Reconciliation — 2026-07-16 (#2854)

A plan-first reconciliation against current code found this blueprint's centerpiece **superseded**. FlowOS did not build the `/admin/setup` model — it shipped a different onboarding. Read this before treating any phase below as buildable:

- **Phase 2 — the 9-step `/admin/setup` guided wizard is SUPERSEDED. Do NOT build it.** What shipped instead: a lightweight **4-step host wizard at `/onboarding/host`** (studio name → location → disciplines → first space) that provisions a **fully-active** tenant in one POST (`/account/complete-host-onboarding` → `ProvisionStudioForUserAsync`), landing at `/admin/crm`.
- **The tenant setup-state model was decided AGAINST.** `Tenant.Create` is **Active-on-create** (`TenantStatus` = {Active, Suspended, Deactivated}); there is no Draft/Configuring state and no setup-progress model. The blueprint's "single most important follow-up" (build the setup-state + activation-gating model) was not done — FlowOS committed the other direction: tenant is always Active, onboarding is UI/facet-driven. `TenantCreated` / `TenantSettingsConfigured` / `ConfigureTenantSettings` remain **unimplemented** (this part of the reality section below is still accurate).
- **Phase 1 — registration is identity-only, not tenant-coupled.** Every account starts a **Student**; becoming a host is a separate deliberate act, and a whole **facet-activation** subsystem (`/activate`, `ActivateFacetPage`) exists that this blueprint predates. `tenant-select` was never built.
- **Phase 3 — there is no `/admin/dashboard` first-run.** Home is the **feed** (`/me/feed`, feed-is-home #2230); there is no guided-empty-state dashboard and no resume-setup banner. The real first-run gate is the **disciplines hard-gate** (`ShellGateState.HardGateActive`) — which the blueprint never mentions and which gates **shell navigation**, not tenant activation.
- **Sample data** exists only server-side (`FLOWOS_SEED_PROFILE` = demo / dev-rich / reference-эталон); there is no in-product "add sample data" offer.

**Open product questions (for Smith — NOT scoped into build issues here):**
1. Should there be an **in-product "add sample data" offer** at first-run (opt-in, tenant-scoped, bulk-removable, via module commands)? Today only ops-side seed profiles exist.
2. Should a **new-host first-run nudge / "next steps"** surface exist after `/onboarding/host` lands the owner at an empty `/admin/crm`? Currently there is no guidance.

Everything below is retained as the historical UX record; treat the `/admin/setup`-wizard, setup-state, and `/admin/dashboard` sections as superseded per the above.

## Purpose

Define the UX for how a new studio becomes an operating FlowOS tenant: the
**registration** entry, **tenant creation**, the **guided setup wizard**, the
**first-run experience** after activation, and the **demo/sample data** strategy.

This blueprint defines *what each onboarding surface does, which states it has, and
how setup progress is tracked*. It does **not** define the visual system
(`archetypes.md`, `design-policy.md`), the tenant/identity domain
(`tenant-strategy.md`, `authentication-authorization.md`), or the product-level
journey narrative (`personas-and-workflow-journeys.md`). Where those overlap, this
doc links rather than restates.

Scope boundary: this is a documentation-first blueprint. It produces no
implementation code and no Figma file. Producing the Figma screens and the backing
setup-state model are derivable [follow-up tasks](#follow-up-implementation-tasks),
not part of this change — consistent with the prior UX blueprints (#320, #322, #443,
#589).

---

## Domain grounding (do not invent entities)

The onboarding *intent* is already documented; the supporting *implementation* is
partial. This blueprint must be honest about both so follow-up tasks are accurate.

### What is already documented (product intent)

- **Tenant Onboarding Lifecycle** — `docs/domain/workflows.md` §1 defines the
  happy path (registration accepted → tenant created → branding → membership baseline
  → schedule baseline → payment provider → activation), the state changes
  `StudioRegistration: Requested -> Approved` and `Tenant: Draft -> Configuring ->
  Active`, and the events `TenantCreated`, `TenantSettingsConfigured`,
  `TenantActivated`. It carries the open question: *which steps are mandatory for
  activation vs optional post-activation?*
- **Studio Setup Journey** — `docs/product/personas-human-first.md`
  ("Onboarding Journeys") defines the 10-step happy path, the Web UI path (Platform
  onboarding → Admin settings → Branding → Memberships → Classes and schedule →
  Payment settings → Public website preview), the Telegram constraint (notification /
  reminder only — *Telegram must not replace setup workflows*), and the recovery
  paths (tenant stays in setup state until required business data exists; payment can
  be deferred; branding can be postponed).
- **Routes** — `docs/product/information-architecture.md` (superseded, see its own banner)
  defined `/platform/onboarding` (platform-admin tenant onboarding/support workspace); **that
  route does not exist in code** (verified 2026-08-19, no matching `@page` in `src/Web`) —
  treat it as superseded along with the rest of this doc's Phase 1/2/3 content, not as a
  live route. The `/admin/settings/*` group (`branding`, `localization`, `integrations`,
  `team`) and the `/account/*` auth group are unaffected by this. `docs/ui/pages/account/tenant-unavailable/spec.md` defines `/account/tenant-unavailable` for
  the suspended / inactive / setup-incomplete states.

### What actually exists in code (implementation reality)

- **`Tenant`** aggregate (`src/Modules/Platform/.../Tenants/Tenant.cs`,
  `ITenantOwned` host context): fields `Name`, `Slug`, `Status`. Factory
  `Tenant.Create(TenantId, name, slug)` validates `tenant.name_required` /
  `tenant.slug_required`.
- **`TenantStatus`** enum has **only** `Active`, `Suspended`, `Deactivated` — and
  `Create` produces a tenant that is **`Active` immediately**. There is **no `Draft`
  / `Configuring` / setup state and no setup-progress tracking in the domain today.**
- Implemented tenant commands/events are lifecycle-only: `ActivateTenantCommand`,
  `SuspendTenantCommand`, `DeactivateTenantCommand` → `TenantActivated`,
  `TenantSuspended`, `TenantDeactivated`. The documented `TenantCreated` and
  `TenantSettingsConfigured` events are **not yet implemented**.

> **Blueprint stance.** The UX is designed against the documented *intent* (a tenant
> that begins in a setup state and is explicitly activated). The gap between that
> intent and the current `Active`-on-create implementation is the single most
> important follow-up: the setup-state + progress model must be built before the
> wizard can gate activation. Until then, the wizard is a *guided configuration over
> an already-active tenant*, and "completion" is a UI-derived readiness signal, not a
> domain state. This is called out at every step that depends on it.

### Modules and contracts the wizard composes (does not own)

The setup wizard is a **composition surface**. Each step drives an existing module's
command; the wizard owns sequencing, progress, and skip/defer policy only — never the
business rules.

| Setup concern | Owning module | Existing contract to drive | Source |
|---|---|---|---|
| Studio identity / settings | Platform | `Tenant` (Name, Slug); `ConfigureTenantSettings` (branding, localization, integrations, feature flags) — **partially modeled** | `tenant-strategy.md`, `docs/domain/commands-and-queries.md` |
| Membership offers | Memberships | `CreateMembershipCommand` (PlanName, Visits, validity) | `module-boundaries.md` |
| Services / class types | Scheduling | `ClassType` definition; `CreateScheduleSlotCommand` (Title, StartUtc, EndUtc, Capacity) | `scheduling-booking-blueprint.md` |
| Schedule / availability baseline | Scheduling | `CreateSchedule`, `OpenBookingForSlot`, `AssignInstructorToSlot` | `docs/domain/commands-and-queries.md` |
| Staff / instructor invitation | Practitioner | `InviteCollaborationCommand` (→ `StudioCollaboration`, status `Invited`); `CollaborationInvited` event | `src/Modules/Practitioner/.../Collaborations/StudioCollaboration.cs` |
| Payment provider | Payments / Integrations | LiqPay provider setup (deferrable) | `workflows.md` §1, `growth-and-external-integrations.md` |

> **Do not invent.** Where a contract above is marked *partially modeled* or appears
> only in `commands-and-queries.md` (e.g. `ConfigureTenantSettings`, `ClassType`
> creation), the wizard step links to the gap and the [follow-up
> tasks](#follow-up-implementation-tasks) include modeling it. The blueprint never
> assumes a command exists in code that does not.

---

## Personas and entry points

From `docs/product/personas-human-first.md`:

| Persona | Entry point | Role in onboarding |
|---|---|---|
| **PlatformAdmin** | `/platform/onboarding` | Reviews/approves studio registration, monitors tenant onboarding status, assists stuck tenants. Does **not** complete studio setup on the studio's behalf except for support. |
| **StudioOwner** | `/account/register` → `/admin` first-run | Primary driver of the setup wizard and first-run experience. |
| **StudioAdmin** | invitation → `/admin` | Can continue setup once invited; same wizard, scoped by permission. |

Telegram path is **reminder-only**: an optional "finish your setup" nudge or
activation confirmation. It must not host setup steps (`personas` §Onboarding,
`cross-channel-experience.md`).

---

## Onboarding journey map

Four phases, each a distinct surface with its own states:

```
  1. REGISTRATION            2. TENANT CREATION         3. SETUP WIZARD              4. FIRST-RUN
  ─────────────────          ──────────────────         ─────────────────            ────────────
  /account/register   ──▶    tenant provisioned   ──▶   /admin/setup (guided)  ──▶    /admin/dashboard
  identity created           in *setup* state           studio · schedule ·          activated tenant,
  (platform-scoped)          (intent; see gap)          services · staff ·           guided empty states,
                                                        integrations (opt.)          resume-setup affordance
        │                          │                          │                            │
        ▼                          ▼                          ▼                            ▼
  email verify,              tenant-select if           progress tracked,            sample-data offer,
  duplicate guard            multi-tenant user          steps skippable/             nudges until
                                                        deferrable                   readiness met
```

Activation (`TenantActivated`) is the boundary between phase 3 and a *fully* public
tenant. Per the documented recovery paths, a tenant may operate limited admin
workflows before every optional step is done; activation gates **public booking**.

---

## Phase 1 — Registration & tenant creation

Owned by `authentication-authorization.md`; summarized here for the onboarding seam.

| Surface | Route | Purpose | Key states |
|---|---|---|---|
| Register | `/account/register` | StudioOwner creates a platform-scoped identity. | default · validating · email-in-use · weak-password · success → verify |
| Verify email | `/account/verify-email` | Confirm address before tenant creation. | pending · verified · token-expired |
| Tenant select | `/account/tenant-select` | Multi-tenant user chooses which studio to enter. | single (auto) · multiple · none-yet |
| Tenant unavailable | `/account/tenant-unavailable` | Suspended / inactive / **setup-incomplete** landing with support link. | suspended · deactivated · setup-incomplete |

**Tenant creation.** On accepted registration the platform provisions a `Tenant`
(`Tenant.Create` with Name + Slug). Per intent the tenant should land in a **setup
state**; per current code it lands `Active`. The wizard treats "not yet activated for
public booking" as a UI-derived flag until the domain models it (see gap above).

**Boundaries.**
- Registration is **platform-scoped** — no `TenantId` yet; the first tenant-owned
  write happens only after the tenant exists and active tenant context is established.
- `Slug` is tenant-unique and URL-safe; collisions surface `tenant.slug_required` /
  uniqueness errors at the studio-identity step, not silently.

---

## Phase 2 — Setup wizard

> **⚠ SUPERSEDED — do not build (see Reconciliation banner).** The `/admin/setup` wizard was never built; onboarding shipped as the 4-step `/onboarding/host` wizard provisioning an active tenant in one POST. Kept as the historical UX record.

Route group: **`/admin/setup`** (guided shell), with each step deep-linkable
(`/admin/setup/{step}`) and also reachable from its canonical `/admin/settings/*`
home after onboarding. The wizard is the *guided ordering* over those settings pages,
not a parallel data store.

### Step model

Each step declares: **route**, **purpose**, **backing contract**, **required vs
optional for activation**, **skip/defer behavior**, **completion criterion**, and
**states**. Required-for-activation is provisional pending the `workflows.md` open
question and must be confirmed by the setup-state model task.

| # | Step | Route | Backing contract | For activation | Skip / defer |
|---|---|---|---|---|---|
| 1 | Studio identity | `/admin/setup/studio` | `Tenant` (Name, Slug) + `ConfigureTenantSettings` (branding baseline) | **Required** (minimum identity) | Branding detail deferrable; name/slug not |
| 2 | Localization | `/admin/setup/localization` | `ConfigureTenantSettings` (locale, timezone) | **Required** (timezone) | Locale defaults applied if skipped |
| 3 | Services / class types | `/admin/setup/services` | `ClassType` definition | Required for public booking | Deferrable; blocks schedule step until ≥1 exists |
| 4 | Schedule baseline | `/admin/setup/schedule` | `CreateSchedule`, `CreateScheduleSlotCommand`, `OpenBookingForSlot` | Required for public booking | Deferrable; depends on step 3 |
| 5 | Membership offers | `/admin/setup/memberships` | `CreateMembershipCommand` | Optional | Deferrable post-activation |
| 6 | Staff / instructors | `/admin/setup/team` | `InviteCollaborationCommand` → `StudioCollaboration` (`Invited`) | Optional | Deferrable; invitations resolve async |
| 7 | Payments | `/admin/setup/payments` | LiqPay provider setup | Optional (explicitly deferrable) | Deferrable; limited non-payment ops allowed |
| 8 | Integrations (optional) | `/admin/setup/integrations` | `ConfigureTenantSettings` (integrations) | Optional | Deferrable; see [optional integration onboarding](#optional-integration-onboarding) |
| 9 | Review & activate | `/admin/setup/review` | `ActivateTenantCommand` → `TenantActivated` | — | Activation blocked until required steps complete |

### Per-step states

Every step renders the design-system mandatory state set (`design-policy.md`
§Component Principles): **not-started · in-progress · saving · complete · skipped ·
error · permission-denied**. Conventions:

- **skipped** is a first-class, reversible state — a deferred step shows "Skipped —
  finish later" and stays in the resume list, never silently complete.
- **error** surfaces the domain error code verbatim-mapped to copy (e.g.
  `schedule.capacity_invalid`, `tenant.slug_required`, `studio_collaboration.*`), with
  the offending field highlighted — never a generic toast only.
- **permission-denied** appears when a StudioAdmin lacks rights for a step; the step
  is shown read-only with who-to-ask copy, not hidden (navigation visibility is not
  authorization — `README.md` Blueprint Rules).

### Step 6 detail — staff invitation

Inviting an instructor issues `InviteCollaborationCommand`, creating a
`StudioCollaboration` in status **`Invited`** and raising `CollaborationInvited`. The
wizard step shows the invitation as **pending** until the practitioner accepts
(`CollaborationActivated`) or declines — onboarding does **not** block on acceptance.
Invitee accepts via `/account/invitations/{token}`. Error copy maps
`studio_collaboration.not_invited` / `studio_collaboration.reason_code_required`.

### Step 9 detail — review & activate

The review step is the only place that calls `ActivateTenantCommand`. It must:
- list every step with its state and a jump-link to fix an incomplete required one;
- block the **Activate** action while any *required-for-activation* step is
  incomplete, with a checklist of what remains;
- on success show the `TenantActivated` confirmation and route to first-run
  (`/admin/dashboard`).

---

## Phase 3 — First-run experience

> **⚠ SUPERSEDED — see Reconciliation banner.** There is no `/admin/dashboard`; home is the feed (`/me/feed`, #2230) and the host wizard lands the owner at `/admin/crm`. No resume-setup banner exists. The real first-run gate is the disciplines hard-gate (`ShellGateState`). Whether a first-run nudge should exist is an open product question (banner).

After activation (or first sign-in into a still-configuring tenant), the StudioOwner
lands on `/admin/dashboard` (default workspace entry per `information-architecture.md`).
First-run differs from steady state by guided emptiness, not a separate page.

- **Guided empty states.** Each primary surface (schedule, clients, memberships)
  renders a purpose-built empty state with the single most useful next action — e.g.
  Schedule empty → "Add your first session" → `/admin/setup/schedule`; Clients empty →
  "Invite or import clients". Empty states reuse the design-system empty pattern, not
  ad-hoc copy.
- **Resume-setup affordance.** If any step is skipped/deferred, a persistent
  (dismissible) setup banner shows remaining steps and a progress indicator, linking
  back into `/admin/setup/{step}`. It disappears once readiness is met.
- **Public-website preview** is reachable from first-run (`personas` step 9) so the
  owner can see what clients will see before/after activation.
- **Telegram** may send a one-time activation confirmation or a setup-reminder nudge
  only.

---

## Progress tracking & completion states

The wizard needs a **setup readiness** signal: per-step completion + an aggregate
"ready to activate" / "fully configured" status.

> **Gap (must be modeled).** No setup-progress state exists in the domain today
> (`Tenant` is `Active`-on-create with no step tracking). Options for the follow-up
> task, in preference order:
> 1. **Domain-owned `TenantOnboarding` / setup-status value object** on the Platform
>    tenant context, raising `TenantSettingsConfigured` as steps complete and gating
>    `TenantActivated` — aligns with `workflows.md` intent. *Preferred.*
> 2. A Platform-module **read projection** that derives completion from existing data
>    (has ≥1 ClassType, has schedule slots, has settings) — no new write state, but
>    "skipped vs not-yet-done" is not distinguishable.
>
> The blueprint specifies the UX contract (steps, required flags, skip semantics); the
> chosen model must preserve: skip is reversible and distinct from complete; required
> steps gate activation; progress is tenant-scoped and never cached across tenants.

Aggregate states the UI must represent: **Not started · In setup (n/m steps) · Ready
to activate · Active (configuring) · Active (complete)**. The
`/account/tenant-unavailable` *setup-incomplete* variant and the `/platform/onboarding`
status column both read this same signal.

---

## Demo / sample data strategy

> **Gap.** No seed/sample/demo-data mechanism exists for application (tenant) data
> today; the only "seed" references are M1 test fixtures and the GitHub-backlog
> bootstrap. This is a genuine net-new capability.

UX contract for the follow-up:

- **Opt-in, never default.** Offer "Add sample data to explore" at first-run; a real
  studio must be able to start empty. Sample data must be clearly labeled and
  **bulk-removable in one action** before go-live.
- **Tenant-scoped and isolated.** All sample records are `ITenantOwned` under the
  active tenant; generation goes through the same module commands (no infrastructure
  back-door writes), so invariants hold.
- **Representative, minimal.** A few class types, a week of schedule slots, a sample
  membership, and 2–3 demo clients — enough to render every primary surface non-empty
  for the first-run tour, not a full dataset.
- **Removal is explicit and confirmed.** Destructive bulk-delete uses the
  design-system confirmation pattern tied to the affected resource count.

Open question: sample data via UI command replay vs a dedicated seeding service — to
be decided by the demo-data task with the Platform/domain owner.

---

## Optional integration onboarding

Integrations are **never required** to activate. The integrations step (and
`/admin/settings/integrations` afterwards) lists available providers (payments via
LiqPay, notifications/Telegram, calendar, etc. per
`growth-and-external-integrations.md`) with per-provider **not-connected · connecting ·
connected · error** states. Connect/disconnect is deferrable at any time; a deferred
integration never blocks the wizard. Provider-specific setup detail is owned by the
Integrations module docs, linked from the step.

---

## Wizard UX & component conventions

> **Gap.** No wizard/stepper component exists in the design system today (only
> `FlowSpinner`, `FlowLoadingScreen`, `FlowSkeleton`, and the Radzen-wrapped
> `Flow*` form controls). A `FlowStepper` (and a setup-shell layout) is a derivable
> component task.

The wizard composes existing primitives and tokens — it introduces no new visual
language:

- **Stepper / progress.** A `FlowStepper` showing ordered steps with state badges
  (complete / current / skipped / blocked), keyboard-navigable, with an aria-current
  step and a textual "Step n of m" for screen readers (`accessibility-responsive.md`).
- **Forms.** Each step uses the Radzen-wrapped controls (`FlowInput`, `FlowSelect`,
  `FlowDatePicker`, `FlowButton`, `FlowCard`, `FlowToast`) and the standard validation
  summary pattern; long option sets use searchable lists/selection pages, not
  dropdowns (`design-policy.md` §Component Principles).
- **Save & continue / Skip / Back.** Persist per step (no all-or-nothing submit) so a
  deferred or interrupted setup never loses entered data.
- **Tokens.** Feedback colors (`--color-feedback-success|warning|error|info`),
  surfaces, spacing, and typography from `design-policy.md`; product language stays
  canonical — *Studio*, *Class*, *Session*, *Membership*, *Visit*, *Settings*,
  *Integration*.
- **Loading.** Provider checks and saves use `FlowSpinner`/skeletons per
  `loading-and-progress-spec.md`; never block the whole wizard on one async step.

---

## States matrix (summary)

| Surface | States the UI must render |
|---|---|
| Registration | default · validating · email-in-use · weak-password · success · verify-pending · verify-expired |
| Tenant entry | single-tenant (auto) · multi-tenant select · none-yet · suspended · deactivated · setup-incomplete |
| Each wizard step | not-started · in-progress · saving · complete · skipped · error(code) · permission-denied |
| Review & activate | incomplete-required (blocked) · ready · activating · activated · activation-error |
| First-run | empty(guided) · partial(resume-setup banner) · sample-data offered · complete |
| Integrations | not-connected · connecting · connected · error |
| Platform onboarding (`/platform/onboarding`) | per-tenant: not-started · in-setup(n/m) · ready · active · stuck(needs-support) |

---

## Tenant isolation & security notes

- Registration is platform-scoped; every wizard write is tenant-owned and goes through
  `TenantScopeGuard.RequireTenant(...)` per `tenant-context.md`. No setup data is
  cached globally or across tenants.
- Navigation/visibility of steps is **not** authorization; deep-linked
  `/admin/setup/{step}` routes still enforce server-side policy
  (`README.md` Blueprint Rules).
- Activation (`ActivateTenantCommand`) is an audited platform-significant action;
  who-activated/when is captured via the existing tenant event actor fields.
- Sample-data generation and removal must respect the same tenant scope and policy as
  real data — no privileged back-door.
- Platform billing stays separate from studio client payment setup (AGENTS.md).

---

## Open questions

1. **Mandatory-for-activation set.** Carried from `workflows.md` §1 — confirm which
   steps gate `TenantActivated` vs are post-activation optional. Provisional set:
   studio identity + timezone + (services & schedule for public booking).
2. **Setup-state ownership.** Domain-owned `TenantOnboarding` value object vs derived
   read projection (see [progress tracking](#progress-tracking--completion-states)).
   Decide before building step gating.
3. **`ConfigureTenantSettings` / `ClassType` modeling.** Both appear in
   `commands-and-queries.md`/blueprints but are partially/not implemented — confirm
   shape before the studio-identity and services steps can be built.
4. **Demo data delivery.** Command-replay vs seeding service; default contents and
   removal UX scope.
5. **Registration approval.** Is `StudioRegistration: Requested -> Approved` manual
   (PlatformAdmin) or self-serve auto-approve for the single-studio MVP?

---

## Follow-up implementation tasks

Derivable from this blueprint (satisfies the issue's "follow-up tasks can be derived"
criterion). Each becomes a Task/Feature under #321; trace `TRC-ONBOARDING-001`.

1. **Model tenant setup state** — domain `TenantOnboarding`/setup-status on the
   Platform context, with `TenantCreated` (start in setup) and
   `TenantSettingsConfigured` events; gate `TenantActivated` on required steps.
   *(Hard prerequisite for gating; resolves open questions 1–2.)*
2. **Build the `/admin/setup` wizard shell** — `FlowStepper` component, setup layout,
   per-step routing, save/skip/back, progress, resume banner.
3. **Wire each step to its module contract** — studio identity, localization, services
   (`ClassType`), schedule baseline, memberships, staff invitation, payments,
   integrations — driving existing commands, no business logic in UI.
4. **Build registration → tenant-creation seam** — `/account/register` →
   verify → provision tenant in setup state → first wizard step.
5. **Build first-run experience** — guided empty states on primary surfaces, resume-
   setup affordance, public-website preview entry.
6. **Demo/sample data capability** — opt-in generator (via module commands) + labeled,
   one-action bulk removal; tenant-scoped.
7. **Platform onboarding workspace** — `/platform/onboarding` tenant status list
   reading the setup-readiness signal; support actions for stuck tenants.
8. **Optional integration onboarding** — provider list with per-provider connect/defer
   states under the integrations step and `/admin/settings/integrations`.
9. **Figma screens** — registration, each wizard step, review & activate, first-run
   dashboard, sample-data offer (per the design system).
