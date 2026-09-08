# Feedback (`/me/feedback`) — page spec

| field | value |
|---|---|
| **Route** | `/me/feedback` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Feedback/MeFeedbackPage.razor` |
| **Layout** | `MainLayout` (authenticated shell — header, ShellDock) |
| **Auth** | `[Authorize]` — any authenticated user, any facet |
| **Archetype** | Form — [`../../ARCHETYPES.md`](../../ARCHETYPES.md) §4a |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Эталон** | none — the nearest in-repo precedent is `docs/ui/pages/feedback/spec.md` (the anonymous/public instance of the same idea) and `docs/ui/components/ConversionForm/spec.md` (§4a public adaptation) |
| **Status** | new (#5404) |
| **Trace ID** | `TRC-UI-FEEDBACK-001` |

## Purpose

`docs/ui/pages/feedback/spec.md` gave an anonymous visitor a way to send feedback (#4153). It deliberately stays public and unauthenticated — it is reached from the marketing footer, not the app shell, and carries no in-app entry point. An authenticated user already inside the product had no equivalent: reaching feedback meant leaving the app shell entirely.

This page is the authenticated counterpart, reached from the new **«Зворотній зв'язок»** row in `FlowAccountMenu` (`../../components/FlowAccountMenu/spec.md`, #5404) — available to every signed-in user regardless of active facet. It is a **separate page**, not a redesign of the public one: the public `/feedback` form stays exactly as it is, for visitors with no account.

## Reuse — no backend or domain change

Submits through the same backend as the public form: `SubmitFeedbackCommand`/`SubmitFeedbackHandler` (`FlowOS.Modules.Platform.Application.Feedback`) via the same `/public/feedback` POST endpoint (`FeedbackEndpoints`). `FeedbackSubmission` stays exactly as designed — platform-global (`IPlatformGlobal`), actor-less, no `TenantId`, no link to the submitting account. **Prefilling the email field from the signed-in user's claims is a convenience only; the submission itself is not attributed to the account.** No new aggregate, no new invariant, no new domain event — this task is Web-layer only.

`FeedbackEndpoints.HandleFeedback`'s PRG redirect previously hardcoded `/feedback` as the return page. It now reads a `ReturnTo` hidden field, validated against a fixed two-entry allowlist (`/feedback`, `/me/feedback`) — never an open redirect, since this is a public, anonymous-callable POST endpoint. See `FeedbackEndpoints.cs`.

## Archetype — §4a Form, INSIDE the shell (not the public adaptation)

`component-canon.md` §4a's own precedent note is explicit: *"§4a's dock is shell-based; an unauthenticated page has no shell. [The public standalone-foot-action] adaptation is intentional and scoped to public §4a surfaces."* This page **is** inside the shell, so it uses the ordinary, non-adapted §4a shape: flat line-fields in the page body, and the confirm action lives in `ShellDockState`/`FlowDock` (Save key), not a page-local fixed footer button. This is the **third** instance of the §4a form idea across the app (public `ConversionForm`, public `/feedback`, and now this one) but the **first** of the three to use the ordinary shell-based dock rather than the public adaptation.

## Component inventory

Authenticated page (`[Authorize]`, mobile-first, rendered inside `MainLayout`) · page header (eyebrow · serif title · subtitle, same voice as the public page) · three flat line-fields — **Ім'я** (optional) · **Email** (optional, validated if given, **prefilled from the account's email claim when present**) · **Повідомлення** (required, multi-line) · the confirm action is the `FlowDock` Save key (label «Надіслати»), entered via `ShellDockState.Enter` on page load and exited on dispose — same idiom as `NewAccountProfilePage`'s dock-driven native-form submit (`Js.InvokeVoidAsync("flowosSubmitForm", <id>)`). On success the form is replaced **in place** by a submitted state, same as the public page.

`FlowIcon Name="feedback"` for the new menu row's icon (`FlowIcon.razor` registry — a new generic line-icon, not a role icon); `FlowIcon Name="check"` for the confirmation mark, matching the public page.

## Behaviour

- **Fields:** identical constraints to the public page — name optional, email optional (validated only if non-blank), message required, non-blank, capped length (`FeedbackSubmission.Max*Length`).
- **Email prefill:** on first render (not on a validation-error round-trip, where the submitted value already won), read `ClaimTypes.Email` from the authenticated principal and prefill the Email field if present. Convenience only — see *Reuse* above; nothing is persisted differently because of it.
- **Submit** posts through the same `/public/feedback` endpoint as the public page, with a hidden `ReturnTo=/me/feedback` field so the PRG redirect returns here (not to the marketing page) — see *Reuse* above.
- **Dock:** `ShellDockState.Enter(new DockContext(OnSave: <submit the native form>, SaveLabel: «Надіслати», OnClose: <navigate to /calendar>, CloseLabel: «Назад»))`, `SetCanSave(true)` unconditionally — same as `NewAccountProfilePage`: live client-side gating is not worth the added state here, and the server-side PRG error round-trip already covers the required-message case (identical UX contract to the public page, which also degrades gracefully with no JS).
- **Confirmation** is the same plain acknowledgement as the public page: the message was received, not a promise of a reply.
- **Progressive enhancement:** the underlying `<form>` is a real native `POST` with a PRG round-trip (`?done=1` / `?error=<fields>`, submitted values preserved on error) — identical mechanism to the public page. The Save key in the dock is additive convenience (it triggers the same native submit via `flowosSubmitForm`), not a replacement mechanism; the form still works if that interop call is unavailable, exactly as the underlying POST has always worked with no JS at all.
- **Facet-neutral route.** `/me/feedback` is a shared, account-level surface reachable from any facet — added to `MainLayout.ResolveFacetFromRoute`'s shared-surface exceptions (`/me/settings`, `/me/feed`, `/me/event`, `/me/notifications`) so opening it from the account menu never silently reconciles a Teacher/Host to Student (same class of bug as #2771/#2222).

## Required states

| State | Handling |
|---|---|
| `ready` | the form (header + fields + dock Save key) |
| `error` | server-side validation returns via the `error` query parameter; form re-renders with submitted `name`/`email`/`message` preserved, dock stays entered |
| `done` *(page-specific)* | `?done=1` → confirmation panel in place of the form; dock exits (nothing left to save) |

No `loading` (nothing is fetched on entry besides the claims-based email prefill, which is synchronous from the already-resolved auth state), no `empty`, no `permission-denied` (the page requires only `[Authorize]`, no facet-specific policy).

**Browser autofill is not a distinct state** — a field the browser fills from its own saved-address suggestions must render identically to `ready`'s default flat-underline look, not the browser's own autofill box (#5426: Chrome/Safari otherwise paint an opaque background over the field the moment a value is picked from the suggestion list, which reads as the field having lost its styling). `MeFeedbackPage.razor.css` neutralises this via `:-webkit-autofill`, the same fix `FlowLineField.razor.css` already ships.

## Accessibility & mobile (frontend-ux Step 4)

Same bar as the public page: ≤ ~560px column; body/input ≥ 16px (no iOS zoom); touch targets ≥ 44px; AA contrast in both themes (tokens only); status by text + colour, never colour alone; native `<input type="email">`. Verified at 390px and 1440px, both themes.

## Canon cross-reference

`FlowAccountMenu/spec.md` #5404 documents the menu row that links here. `component-canon.md` §4a's own text already anticipates this page's shape (see *Archetype* above) — no new canon section, an application of the existing one.

## What this page is NOT adding

- No new domain aggregate, invariant, or event — reuses `FeedbackSubmission`/`FeedbackSubmissionCaptured` unchanged.
- No account-attribution of the submission (no `PlatformActorId` link) — deliberately actor-less, matching the public form.
- No admin queue/inbox UI — out of scope here, same as the public page's own "not adding" list.
- No daemon-side Telegram alert or CLI read command — that is separate work, tracked as `flowos-ops#1944`, not part of this task.
