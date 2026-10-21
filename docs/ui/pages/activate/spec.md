# Activate a role (`/activate`) — page spec

| field | value |
|---|---|
| **Route** | `/activate` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Account/ActivateFacetPage.razor` |
| **Layout** | AccountLayout |
| **Auth** | auth |
| **Archetype** | Public-Marketing (auth surface) — see [`../account/sign-in/spec.md`](../account/sign-in/spec.md) Discrepancies |
| **Board** | `canvas/FirstRun.html`, `canvas/BecomeTeacher.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | TRC-IA-NAV-001 (soft-gate role activation, page-canon §5) |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

Entry point for the **soft-gate role activation** flow (page-canon §5 "Role activation"): lets an already-onboarded user activate the Teacher facet and/or the Host facet. Each facet card is independently gated on whether the user already holds that role.

## Component inventory

Two `facet-card` panels (Teacher, Studio/Host) — plain bordered cards, not yet the canon feed-barrel/line-row vocabulary (see Discrepancies). No `AuthDock`; actions are inline per-card buttons/links.

**No language switcher and no theme toggle** (#3850). This page carried neither before — except `AccountLayout`'s shared top-right toggle, which #3850 removed from the layout (the wordmark is all the layout renders above the page now). It is not an omission: `/activate` is an **authenticated, focused, mid-flow** surface, the same shape as [`/onboarding/host`](../onboarding/host/spec.md), which has been deliberately toggle-free since owner ruling #2683 — and an authenticated visitor already carries their own stored theme and reaches the app shell's own controls the moment they leave here. The auth funnel's anonymous entry points compose [`AuthLangTheme`](../../components/AuthLangTheme/spec.md); this page does not.

## Behaviour

- Reads roles off the cascading `AuthenticationState` (`FlowOSRoles.Teacher` / `FlowOSRoles.Host`).
- **Teacher card:**
  - Not yet a teacher → "Activate" button, `POST /account/activate-teacher`.
  - Already a teacher → "already active" copy + link to `/practitioner/profile`.
- **Studio/Host card:**
  - Not yet a host → link to `/onboarding/host` (the full wizard, see [`../onboarding/host/spec.md`](../onboarding/host/spec.md)) — activating Host is a multi-step flow, not a single POST like Teacher.
  - Already a host → "already active" copy + link to `/admin/crm`.
- If both roles are already active, an "all set" message replaces the header copy (cards remain, each showing their "already active" variant).

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | Brief — role membership resolves from the cascading auth-state task, not a network fetch; no skeleton shown, likely imperceptible in practice. |

No other required-states rows apply — this page has no forms of its own (Teacher activation is a single POST with no fields; Host activation is deferred entirely to the onboarding wizard).

## Discrepancies / backlog

- `facet-card` markup uses bordered/boxed cards (`.facet-card`) — component-canon §0.3 forbids stacked rounded boxes/cards for grouped content ("lines + tone + perspective … if you reach for a box, stop"). Two role-choice cards is a small, bounded list, so the drift may be low-priority, but it's a direct canon violation as written.
- Teacher activation is instant (single POST, no confirmation/next-step feedback state — page-canon §8 "mutation pending"/"mutation success" rows aren't implemented: no disabled state during the POST, and success is only visible via a full page reload showing the "already active" variant).
- Host activation is asymmetric with Teacher (a full wizard vs. one click) — intentional per current onboarding design, not a defect, but worth noting for anyone building this page fresh from the spec alone.
