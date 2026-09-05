# New content page (`/practitioner/content/new`) — page spec

| field | value |
|---|---|
| **Route** | `/practitioner/content/new` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Practitioner/ContentHub/CreatePlatformContentPage.razor` |
| **Layout** | `PractitionerGateLayout` (folder default) |
| **Auth** | auth (gate) — `AuthorizationPolicies.Practitioner` |
| **Archetype** | Tenant-Mobile/Desktop — create form |
| **Mockup** | [`mockup.html`](mockup.html) |
| **Эталон** | none dedicated |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

Minimal creation form for a new content page: title + slug, slug auto-derived from title until manually edited. On success, navigates straight into the editor (`/practitioner/content/{Id}`) to continue with blocks/SEO.

> Same #1867 rebuild caveat as `/practitioner/content` — this documents current behaviour, not the planned rebuild.

## Component inventory

`EditForm`+`DataAnnotationsValidator` · `FlowForm`/`FlowField`/`FlowInput` (canon field family) · the **shell** `FlowDock`, driven through `ShellDockState` (Закрити · Guide (disabled) · Створити) — the page draws no dock of its own (#5122).

## Behaviour

Title and Slug are two `FlowInput`s inside one `FlowForm`. Typing the title auto-populates the slug (kebab-cased) until the user manually edits the slug field, after which auto-derivation stops (`_slugManuallyEdited`). The create action is the shell dock's primary key, not an in-form submit button. A `DockKey` is a click handler, so the dock path does **not** go through `EditForm.OnValidSubmit` at all: the page holds its own `EditContext`, calls `Validate()` itself, and then calls `CreateAsync` directly — anything added to `OnValidSubmit` would silently never run on the path users actually take. `OnValidSubmit` survives for **implicit submission only** (Enter in a field), which needs a submit button inside the form; a visually-hidden one keeps that working now that the dock key lives outside it. The dock path also carries what a form submit gave for free: a re-entrancy guard and an explicit `StateHasChanged`, because a dock key fires outside this component's event context and nothing re-renders it otherwise (#5122); a caught `InvalidOperationException` is localized via `DomainErrorLocalizer` and shown inline; any other exception falls back to a generic message.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| forbidden (actor unresolved) | In-page `flow-state-panel` "Access unavailable", same soft-state pattern as the list page |
| validation failure | Per-field `ValidationMessage` under Title/Slug; form stays editable |
| mutation failure (domain) | `flow-inline-message-error` above the submit button, localized |
| mutation in-flight | The shell dock's primary key relabels to "Creating…" and disables (`DockKey.Enabled`) |
| mutation success | Navigates directly to the new page's editor — no distinct success state on this page |

## Discrepancies / backlog

- Already uses the canon field family (`FlowForm`/`FlowField`/`FlowInput`) — this page is closer to the ratified §2 field language than most of the facet; no gap found here.
- ~~Generic catch-all error message ("An unexpected error occurred.") is in English while the rest of the facet's copy is Ukrainian.~~ **STALE (canon-rot sweep #2449)** — `CreatePlatformContentPage.razor:147` resolves it through `Shared["Common.UnexpectedError"]`, whose uk value is «Сталася неочікувана помилка. Спробуйте ще раз.» (`SharedResource.uk.resx`). It is localized like the rest of the facet.
