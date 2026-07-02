# Host onboarding (`/onboarding/host`) — page spec

| field | value |
|---|---|
| **Route** | `/onboarding/host` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Onboarding/HostOnboardingPage.razor` |
| **Layout** | AccountLayout |
| **Auth** | auth |
| **Archetype** | Public-Marketing (auth surface) — see [`../../account/sign-in/spec.md`](../../account/sign-in/spec.md) Discrepancies |
| **Mockup** | *(none yet)* |
| **Эталон** | TRC-ONBOARDING-001 (page-canon §5) |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

Note this page name is slightly misleading relative to page-canon §5: it is **not** the first-run hard-gate wizard (that lives on the settings surface, discipline-first). This is the multi-step flow that provisions a **new tenant** (studio/place) for a Teacher activating the Host facet — reached from `/activate`'s Studio card (see [`../../activate/spec.md`](../../activate/spec.md)). It is a genuine step-wizard, distinct from the drum/category-based onboarding gate the rest of page-canon §5 describes; treat it as an intentional exception, not evidence the gate pattern was abandoned.

## Domain grounding

- Gated on the **Teacher** role — `OnInitializedAsync` redirects a non-Teacher to `/me/settings`.
- Already-provisioned users (a `tenant_id` claim already present) are redirected to `/admin/crm` — this page cannot be revisited to edit an existing tenant.
- Completion posts to `/account/complete-host-onboarding`, which is the actual tenant-provisioning boundary (server-side, out of this page's scope).

## Component inventory

Plain text inputs (`.ob-text-input`, not `FlowLineField`) and plain checkboxes (`.ob-checkbox-input`, not the canon Checkbox rule — `accent-color: --take`, native chrome) grouped in `.ob-group` blocks · **`AuthDock`** per step (Back/Use-my-name · Next/Submit, the confirm key lit).

## Behaviour — 3-step linear wizard (client-side `_step` int, no URL/query reflection)

| Step | Content | Dock left | Dock right |
|---|---|---|---|
| 1 | Studio name (free text) | "Use my name" (prefills from the signed-in user's email local-part) | "Next" (disabled until non-empty) |
| 2 | Street address · City (both optional) | "Back" → step 1 | "Next" (always enabled) |
| 3 | Discipline picker (checkbox grid grouped by taxonomy `Element`) | "Back" → step 2 | "Open my studio" — submits the real form (`POST /account/complete-host-onboarding`) carrying all three steps' values as hidden fields |

No client-side validation on step 3 requiring at least one discipline — an empty selection can be submitted (server-side enforcement, if any, is out of this page's scope).

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | Guard redirects (non-Teacher / already-provisioned) run in `OnInitializedAsync` before any step renders — a user who doesn't belong here never sees the wizard flash. |
| validation failure | Step 1 has a client-side non-empty gate on Next (disabled button, no message); steps 2–3 have none. |
| mutation pending | Not implemented — the final "Open my studio" submit has no disabled/loading state during the POST. |

Other rows (empty data, partial failure, forbidden, tenant missing, background refresh) don't apply — this is a linear client-held form, not a data surface.

## Discrepancies / backlog

- Uses the **discipline-picker checkbox grid** pattern (`.ob-option`/`.ob-checkbox-input`) rather than the canon `DisciplinePicker` chip component described in component-canon §2 ("Chips … for disciplines … each selected discipline tones in its у-сін element colour … the element itself is never labelled"). This page renders a conventional checked/unchecked list instead — likely predates the chip-picker canon, or is a distinct code path from the settings-surface `DisciplinePicker`. Worth reconciling so there's one discipline-selection component, not two.
- Step 1's "studio name" free-text and steps 2's address fields use plain `.ob-text-input`, not `FlowLineField` — same drift as most of the rest of this facet.
- No progress indicator across the 3 steps (no "1 of 3", no drum/dots) — a user has no sense of how much is left, which the editing-surface canon (component-canon §4a) addresses via the drum-of-blocks pattern with a ✓ per filled block; this page instead hides step count entirely.
