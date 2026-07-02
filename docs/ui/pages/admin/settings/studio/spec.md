# Studio settings (`/admin/settings/studio`) — page spec

| field | value |
|---|---|
| **Route** | `/admin/settings/studio` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Admin/Settings/StudioSettingsPage.razor` |
| **Layout** | `AdminDisciplineGateLayout` (folder default — no chrome of its own, nests `MainLayout`; redirects to `/admin/settings/disciplines` only if the discipline gate is active for the tenant) |
| **Auth** | staff (`[Authorize(Policy = StudioStaff)]`, inherited) |
| **Archetype** | Admin |
| **Mockup** | `./mockup.html` |
| **Эталон** | TRC-SHELL-001 |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

Studio business-profile settings: address/phone/timezone, Google Business Profile link, which disciplines the *space* welcomes (practitioner-space matching — distinct from a person's own disciplines), and social sign-in provider toggles (Google/Facebook), shown only when a provider is actually configured server-side.

## Component inventory

`flow-admin-page` header shell. `FlowForm`/`FlowField`/`FlowInput`/`FlowSelect` for the business-info and GBP forms. `FlowButton` for save actions and provider toggles. A completeness checklist (`flow-warning-list`) computed client-side from required fields. The disciplines-welcomed block is **raw HTML** (`<fieldset>`/`<input type="checkbox">`), not a canon component — see Discrepancies.

## Behaviour

- On load: resolves tenant from the auth claim; if none, shows the forbidden panel. Otherwise fetches `StudioSettingsDto` + the welcomed-disciplines list.
- Business info (street, city, phone, timezone) and GBP URL save independently from disciplines (two separate `FlowButton` actions, two separate result messages).
- Save re-fetches (`LoadAsync`) on success so the completeness checklist reflects the new state.
- Disciplines-welcomed: checkboxes grouped by taxonomy element (`--wood/--fire/--earth/--metal/--water`), saved via its own button/message pair, independent of the business-info save.
- Social providers: a row per configured provider (Google/Facebook — only rendered if the auth scheme is actually registered server-side, so a disabled provider never shows a dead toggle) with an enable/disable `FlowButton` (destructive style when enabled).

## Required states (page-canon §8)

| State | Present? | How |
|---|---|---|
| initial loading | ✅ | Plain `"Loading…"` text (`_settings is null`) — not a skeleton. |
| forbidden (403) | ✅ | `_forbidden` panel when tenant can't be resolved from the auth claim. |
| validation failure | ✅ | Two named business-logic errors surfaced inline: `tenant.invalid_gbp_url`, `tenant.invalid_timezone`. No per-field inline errors — a single top-of-section message covers the whole business-info form. |
| mutation pending | ✅ | `_isLoading` / `_isDisciplinesSaving` / `_isProviderSaving` each disable their own trigger button independently. |
| mutation success | ✅ | Inline `flow-inline-message-success`, separate message per sub-form (business info vs disciplines vs provider toggle). |
| mutation failure | ✅ | Inline `flow-inline-message-error`; generic catch-all message for anything not one of the two named business errors. |
| background refresh | ✅ | `LoadAsync()` re-runs after every successful save, updating the completeness checklist without a full-page reload. |
| empty data | partial | The completeness checklist itself *is* the empty-state signal (lists which fields are still missing) — not a separate blank-state render. |

## Discrepancies / backlog

- **Two parallel "disciplines" UIs.** This page's "Disciplines Welcomed" section is a raw checkbox grid (`<input type="checkbox">` + `<label>`), while the canon discipline-selection component is `DisciplinePicker` (flat chip wrap, colour-only signal, no per-chip fill — component-canon §2). `/admin/settings/disciplines` (this facet's sibling route) uses the shared `DisciplineGate`/chip pattern for the *practitioner's own* disciplines. This page selects disciplines the *studio space* welcomes — a different concept, but rendered with a pre-canon control. Worth reconciling onto `DisciplinePicker` once that component has its own spec (component-track, not this facet).
- Loading state is plain text, no skeleton — same gap already flagged across the #1872 facet.
- Three independent save actions (business info, disciplines, providers) each with their own message — no single "unsaved changes" affordance ties them together; acceptable given they're logically separate settings, flagging only for awareness.
