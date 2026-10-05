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

Authenticated page (`[Authorize]`, mobile-first, rendered inside `MainLayout`) · page header (eyebrow · serif title · subtitle, same voice as the public page) · **one** visible flat line-field — **Повідомлення** (required, multi-line) — plus a short informational line that a reply uses the account's own name/email; **Ім'я** and **Email** are never shown or asked for (#5604 — owner walkthrough finding: the form asked a signed-in person for data the account already has), only carried as hidden form fields resolved once from the account. The confirm action is the `FlowDock` Save key (label «Надіслати»), entered via `ShellDockState.Enter` on page load and exited on dispose — same idiom as `NewAccountProfilePage`'s dock-driven native-form submit (`Js.InvokeVoidAsync("flowosSubmitForm", <id>)`). On success the form is replaced **in place** by a submitted state, same as the public page.

`FlowIcon Name="feedback"` for the new menu row's icon (`FlowIcon.razor` registry — a new generic line-icon, not a role icon); `FlowIcon Name="check"` for the confirmation mark, matching the public page.

## Behaviour

- **Fields:** message is the only field a person interacts with — required, non-blank, capped length (`FeedbackSubmission.MaxMessageLength`). Name and email travel as hidden fields, never edited.
- **Identity resolution (#5604):** on first render (not on a validation-error round-trip, where the server-echoed hidden values already won), resolve **Email** from `ClaimTypes.Email` on the authenticated principal, and **Name** from the account's own Student/Practitioner profile display name — the same Student-first, Practitioner-fallback order `LinkedClientIdentityResolver` already establishes for a first booking (every account has a Student profile, #4375, so this resolves for everyone with a display name set; blank otherwise). Convenience only — see *Reuse* above; nothing is persisted differently because of it, and neither field gates submission.
- **Submit** posts through the same `/public/feedback` endpoint as the public page, with a hidden `ReturnTo=/me/feedback` field so the PRG redirect returns here (not to the marketing page) — see *Reuse* above.
- **Dock:** `ShellDockState.Enter(new DockContext(OnSave: <submit the native form>, SaveLabel: «Надіслати», OnClose: <navigate to /calendar>, CloseLabel: «Назад»))`, `SetCanSave(true)` unconditionally — same as `NewAccountProfilePage`: live client-side gating is not worth the added state here, and the server-side PRG error round-trip already covers the required-message case (identical UX contract to the public page, which also degrades gracefully with no JS).
- **Confirmation** (#5748) states the message was received and that a reply goes to the account's own email — unlike the public page's conditional wording ("if you left an email"), a signed-in person's email is never optional here (see *Identity resolution* above), so the confirmation states the reply channel outright rather than hedging on whether one exists.
- **Progressive enhancement:** the underlying `<form>` is a real native `POST` with a PRG round-trip (`?done=1` / `?error=<fields>`, submitted values preserved on error) — identical mechanism to the public page. The Save key in the dock is additive convenience (it triggers the same native submit via `flowosSubmitForm`), not a replacement mechanism; the form still works if that interop call is unavailable, exactly as the underlying POST has always worked with no JS at all.
- **Facet-neutral route.** `/me/feedback` is a shared, account-level surface reachable from any facet — added to `MainLayout.ResolveFacetFromRoute`'s shared-surface exceptions (`/me/settings`, `/me/feed`, `/me/event`, `/me/notifications`) so opening it from the account menu never silently reconciles a Teacher/Host to Student (same class of bug as #2771/#2222).

## Required states

| State | Handling |
|---|---|
| `ready` | the form (header + message field + reply-context hint + dock Save key) |
| `error` | server-side validation returns via the `error` query parameter; form re-renders with the hidden `name`/`email` and the submitted `message` preserved, dock stays entered |
| `done` *(page-specific)* | `?done=1` → confirmation panel in place of the form; dock exits (nothing left to save) |

No `loading` (the identity resolution on entry is a single synchronous-feeling profile read from the already-resolved auth state, not a visible fetch), no `empty`, no `permission-denied` (the page requires only `[Authorize]`, no facet-specific policy).

**Browser autofill no longer applies (#5604)** — name and email were the only fields a browser's saved-address suggestions could fill, and both are now hidden inputs a person never focuses. `MeFeedbackPage.razor.css`'s `:-webkit-autofill` override (#5426) was removed along with the visible fields; the message `<textarea>` was never autofill-eligible.

## Accessibility & mobile (frontend-ux Step 4)

Same bar as the public page: ≤ ~560px column; body/input ≥ 16px (no iOS zoom); touch targets ≥ 44px; AA contrast in both themes (tokens only); status by text + colour, never colour alone. Verified at 390px and 1440px, both themes.

## Canon cross-reference

`FlowAccountMenu/spec.md` #5404 documents the menu row that links here. `component-canon.md` §4a's own text already anticipates this page's shape (see *Archetype* above) — no new canon section, an application of the existing one.

## What this page is NOT adding

- No new domain aggregate, invariant, or event — reuses `FeedbackSubmission`/`FeedbackSubmissionCaptured` unchanged. **(#6975 AC2 / DEC-160 later added a nullable `SubmittedBy` reach-back id to `FeedbackSubmission` at the DOMAIN level; this page does not populate it — the opt-in control that would set it arrives with #6977.)**
- No account-attribution of the submission by *this page* — it stays actor-less, matching the public form. The domain now *permits* an opt-in reach-back id (`SubmittedBy`, DEC-160), but it is set only when a submitter explicitly opts in to be notified, which is #6977's opt-in control, not this page.
- No admin queue/inbox UI — out of scope here, same as the public page's own "not adding" list.
- No daemon-side Telegram alert or CLI read command — that is separate work, tracked as `flowos-ops#1944`, not part of this task.
