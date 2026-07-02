# Practice qualities (`/practitioner/settings/practice`) — page spec

| field | value |
|---|---|
| **Route** | `/practitioner/settings/practice` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Practitioner/PracticeSettingsPage.razor` |
| **Layout** | `MainLayout` (overrides the folder's `PractitionerGateLayout` — read-only depth view, not gate-relevant) |
| **Auth** | auth (`[Authorize]` + `AuthorizationPolicies.Practitioner` from `_Imports.razor`) |
| **Archetype** | Tenant-Mobile/Desktop — read-only settings sub-view |
| **Mockup** | [`mockup.html`](mockup.html) |
| **Эталон** | page-canon §5a ("Довіра never shown publicly or numerically") — this is the private practitioner-only depth view, not public |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

A read-only, per-discipline "practice quality" depth view — two derived channels (Saturation, a filled/partial 5-step meter; Glow, a 5-dot meter) rehomed into settings when the legacy profile edit-form was retired. Code comment: "the hero itself never shows Довіра; this depth view lives behind settings."

## Component inventory

Plain `<div role="list">` rows, one per discipline, each with a name label and two 5-segment meters (`pq-step`/`pq-dot` spans). No `Flow*` primitives — hand-rolled markup.

## Behaviour

Resolves the actor's own practitioner profile and calls `GetPracticeQualitiesAsync`. Each discipline row's element colour (wood/fire/earth/metal/water) is derived from the actor's own profile disciplines (`_disciplineElements`), matching the "never labelled, colour is the only signal" discipline convention (component-canon §2). Entirely read-only — no mutation actions on this page.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | Plain `<p aria-busy="true">` text, no skeleton |
| no profile resolved | Loading flag simply clears with `_qualities` staying null — falls through to the empty-state branch below (no distinct forbidden/error UI) |
| empty data | `Profile.PracticeQualitiesNone` localized message when `_qualities` is null or has zero disciplines |
| populated | Per-discipline meter rows |

## Discrepancies / backlog

- Meters (`pq-step`, `pq-dot`) are custom spans, not a canon component — no `FlowMeter`/progress primitive exists yet in the component inventory; worth flagging to Zenbook's consolidation pass as a possible gap, not assumed to exist.
- "No profile resolved" and "zero disciplines" collapse into the same empty-state copy — a user who simply has no practitioner profile yet sees the same message as one who has a profile with no disciplines recorded, which may be confusing (the former shouldn't normally reach this gated route, but the code doesn't distinguish the two cases in its UI).
