# Feedback (`/me/feedback`) — page spec

| field | value |
|---|---|
| **Route** | `/me/feedback` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Feedback/MeFeedbackPage.razor` → `src/Web/FlowOS.Web.UI/Components/Shared/MeFeedbackBody.razor`; in the app `src/App/FlowOS.App/Components/Pages/FeedbackPage.razor` over `/api/me/feedback` (#13942) |
| **Layout** | `MainLayout` (authenticated shell — header, ShellDock) |
| **Auth** | `[Authorize]` — any authenticated user, any facet |
| **Archetype** | Form — [`../../ARCHETYPES.md`](../../ARCHETYPES.md) §4a |
| **Board** | `canvas/FeedbackForm.html`, `canvas/FeedbackSent.html` — via [`board-index.md`](../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | none — the nearest in-repo precedent is `docs/ui/pages/feedback/spec.md` (the anonymous/public instance of the same idea) and `docs/ui/components/ConversionForm/spec.md` (§4a public adaptation) |
| **Status** | new (#5404) |
| **Trace ID** | `TRC-UI-FEEDBACK-001` |

## Purpose

`docs/ui/pages/feedback/spec.md` gave an anonymous visitor a way to send feedback (#4153). It deliberately stays public and unauthenticated — it is reached from the marketing footer, not the app shell, and carries no in-app entry point. An authenticated user already inside the product had no equivalent: reaching feedback meant leaving the app shell entirely.

This page is the authenticated counterpart, reached from the new **«Зворотній зв'язок»** row in `FlowAccountMenu` (`../../components/FlowAccountMenu/spec.md`, #5404) — available to every signed-in user regardless of active facet. It is a **separate page**, not a redesign of the public one: the public `/feedback` form stays exactly as it is, for visitors with no account.

## Reuse — shared backend, plus one opt-in reach-back (#6977)

Submits through the same backend as the public form: `SubmitFeedbackCommand`/`SubmitFeedbackHandler` (`FlowOS.Modules.Platform.Application.Feedback`) via the same `/public/feedback` POST endpoint (`FeedbackEndpoints`). `FeedbackSubmission` stays platform-global (`IPlatformGlobal`), with no `TenantId` and no ownership link to the submitting account — the submission is still platform triage data the submitter cannot read back, edit or delete.

**The one thing #6977 adds for a *signed-in* submitter: an explicit "notify me" opt-in.** When the box is ticked, the submission records the account's `PlatformActorId` in `FeedbackSubmission.SubmittedBy` (the nullable reach-back id, DEC-160/#6975) so the submitter can be told in-app as their feedback is addressed. This is a *forward reach-back reference* ("who to tell"), never ownership; left unticked, and for every anonymous visitor, `SubmittedBy` stays null exactly as before. Resolving name/email from the account for the admin-facing record is still convenience only (see *Identity resolution*).

`FeedbackEndpoints.HandleFeedback`'s PRG redirect previously hardcoded `/feedback` as the return page. It now reads a `ReturnTo` hidden field, validated against a fixed two-entry allowlist (`/feedback`, `/me/feedback`) — never an open redirect, since this is a public, anonymous-callable POST endpoint. See `FeedbackEndpoints.cs`.

## Archetype — §4a Form, INSIDE the shell (not the public adaptation)

`component-canon.md` §4a's own precedent note is explicit: *"§4a's dock is shell-based; an unauthenticated page has no shell. [The public standalone-foot-action] adaptation is intentional and scoped to public §4a surfaces."* This page **is** inside the shell, so it uses the ordinary, non-adapted §4a shape: flat line-fields in the page body, and the confirm action lives in `ShellDockState`/`FlowDock` (Save key), not a page-local fixed footer button. This is the **third** instance of the §4a form idea across the app (public `ConversionForm`, public `/feedback`, and now this one) but the **first** of the three to use the ordinary shell-based dock rather than the public adaptation.

## Component inventory

> **Desktop heads (#10079, boards DeskFeedbackForm / DeskFeedbackSent).** From 768 px the left column is «Відгук про FlowOS» · «Напишіть нам» (38 px) · the intro «Напишіть, що пішло не так або що б ви змінили. Ми читаємо кожен відгук.», and «Що сталося?» (30 px) opens the glass panel; after the send the left column is «Відгук надіслано» with «Ми повернемося з відповіддю там, де ви попросили.» and the panel starts with the mark and «Дякуємо, що написали». On a phone the head stays «Що сталося?». Each heading pair is one element per width (the other is `display:none`), so one `h1` is read.

> **Board FeedbackForm / FeedbackSent (#8303, DEC-328 / D38-F1, K-F1, K-F2).** This replaces the single-field form below: the eyebrow «Відгук про FlowOS» and the title «Що сталося?», no subtitle; the **type** first (chips «Помилка» · «Скарга» · «Ідея», «Помилка» ticked); the text in a 96px box; one context line «Екран: … · простір «…» — додамо самі», drawn only when the page that linked here passed `?screen=` / `?space=` (+ `spaceName=` for the label) and posted as hidden `screen` / `space`; **«Куди відповісти»** chips — «Telegram» only for an account with an active platform binding, «E-mail» only when the account has an address, «Не треба» always (the sender is signed in); the tick «Передати простору «…»» only when `space` came; one note on what is sent. The build and the `TraceId` are added on the server. The **#6977 «notify me» tick is gone** (owner, 2026-11-08: «убрать, как на доске»): an in-app status now reaches only a sender who chose Telegram. After the send the endpoint redirects with `n` (the number), `trace`, `ch` and `handed`, and the sent state shows «Дякуємо, що написали», the line by channel and the rows «Номер відгуку F-N», «Номер помилки», «Передамо простору» (the board says «Передано»; it is the operator who hands it over, layer 4 of #7586). **Sent screen, phone (#10238, board FeedbackSent):** the line by channel gets a second sentence when a space got the text — «Простір «…» вже отримав ваш текст — оплату й запис перевіряє він.» (the name travels as the hidden `spaceName`, echoed by the endpoint onto `?done=1&handed=1&spaceName=`); the app's header steps aside (`MainLayout` `flow-shell--sent`) and the page draws «‹ Актуальне» top left and the wordmark top right; the dock key is the arrow (`arrow-right`) with «Готово».

Authenticated page (`[Authorize]`, mobile-first, rendered inside `MainLayout`) · page header (eyebrow · serif title · subtitle, same voice as the public page) · **one** visible flat line-field — **Повідомлення** (required, multi-line) — plus a short informational line that a reply uses the account's own name/email; **Ім'я** and **Email** are never shown or asked for (#5604 — owner walkthrough finding: the form asked a signed-in person for data the account already has), only carried as hidden form fields resolved once from the account. **One visible checkbox — «Сповістити мене, коли ми розглянемо» (#6977)** — unchecked by default, posted as a `notifyMe` hidden-value toggle; when checked, the endpoint records the account's `PlatformActorId` in `FeedbackSubmission.SubmittedBy` so the submitter is told in-app as the feedback progresses (see *Status notifications* below). The confirm action is the `FlowDock` Save key (label «Надіслати»), entered via `ShellDockState.Enter` on page load and exited on dispose — same idiom as `NewAccountProfilePage`'s dock-driven native-form submit (`Js.InvokeVoidAsync("flowosSubmitForm", <id>)`). On success the form is replaced **in place** by a submitted state, same as the public page.

`FlowIcon Name="feedback"` for the new menu row's icon (`FlowIcon.razor` registry — a new generic line-icon, not a role icon); `FlowIcon Name="check"` for the confirmation mark, matching the public page.

## Behaviour

- **Fields:** message is the only field a person interacts with — required, non-blank, capped length (`FeedbackSubmission.MaxMessageLength`). Name and email travel as hidden fields, never edited.
- **Identity resolution (#5604):** on first render (not on a validation-error round-trip, where the server-echoed hidden values already won), resolve **Email** from `ClaimTypes.Email` on the authenticated principal, and **Name** from the account's own Student/Practitioner profile display name — the same Student-first, Practitioner-fallback order `LinkedClientIdentityResolver` already establishes for a first booking (every account has a Student profile, #4375, so this resolves for everyone with a display name set; blank otherwise). Convenience only — see *Reuse* above; nothing is persisted differently because of it, and neither field gates submission.
- **Submit** posts through the same `/public/feedback` endpoint as the public page, with a hidden `ReturnTo=/me/feedback` field so the PRG redirect returns here (not to the marketing page) — see *Reuse* above.
- **Dock:** `ShellDockState.Enter(new DockContext(OnSave: <submit the native form>, SaveLabel: «Надіслати», OnClose: <navigate to /calendar>, CloseLabel: «Назад»))`, `SetCanSave(true)` unconditionally — same as `NewAccountProfilePage`: live client-side gating is not worth the added state here, and the server-side PRG error round-trip already covers the required-message case (identical UX contract to the public page, which also degrades gracefully with no JS).
- **Confirmation** (#5748) states the message was received and that a reply goes to the account's own email — unlike the public page's conditional wording ("if you left an email"), a signed-in person's email is never optional here (see *Identity resolution* above), so the confirmation states the reply channel outright rather than hedging on whether one exists.
- **Progressive enhancement:** the underlying `<form>` is a real native `POST` with a PRG round-trip (`?done=1` / `?error=<fields>`, submitted values preserved on error) — identical mechanism to the public page. The Save key in the dock is additive convenience (it triggers the same native submit via `flowosSubmitForm`), not a replacement mechanism; the form still works if that interop call is unavailable, exactly as the underlying POST has always worked with no JS at all.
- **Facet-neutral route.** `/me/feedback` is a shared, account-level surface reachable from any facet — added to `MainLayout.ResolveFacetFromRoute`'s shared-surface exceptions (`/me/settings`, `/me/feed`, `/me/event`, `/me/notifications`) so opening it from the account menu never silently reconciles a Teacher/Host to Student (same class of bug as #2771/#2222).
- **Opt-in resolution (#6977).** The `notifyMe` toggle only has an effect for a signed-in caller: the endpoint reads the `platform_actor_id` claim and sets `SubmittedBy` to that actor. An anonymous visitor on the public `/feedback` page has no actor, so ticking has no effect there (and the public page does not render the control) — their channel would be email, which is a separate open question, not part of #6977.

## Status notifications (#6977)

An opt-in submitter (one who ticked «Сповістити мене») is notified **in-app only** as their feedback is addressed, driven by `FeedbackSubmission` domain events through the outbox — never a direct call from the operator surfaces:

| Moment | Event | In-app notification |
|---|---|---|
| received | `FeedbackSubmissionCaptured` | «Ми отримали ваш відгук» |
| taken into work | `FeedbackSubmissionStarted` | «Ваш відгук у роботі» |
| linked to an issue | `FeedbackIssueLinked` | «За вашим відгуком створено задачу» |
| resolved **without** a linked issue (answered / no change / declined — terminal today) | `FeedbackSubmissionResolvedWithoutIssue` | «Ваш відгук розглянуто» — then `MarkSubmitterNotified()` clears `SubmittedBy` |
| **released** — the submission's linked issue shipped in a published release window | `ReleaseNotePublished` (a `Releases` event, matched by `LinkedIssueNumber` ∈ `IssueNumbers`) | «За вашим відгуком випущено оновлення» — then `MarkSubmitterNotified()` clears `SubmittedBy` |

- **No contact → nothing happens, silently.** A submission with `SubmittedBy == null` (anonymous, or authenticated-but-did-not-opt-in) produces no notification and no error — the handler resolves no actor and returns.
- **The reach-back id is never in the event (DEC-160 minimisation).** The events above carry only the submission id. The outbox is never purged (ADR-0015), so an actor id copied into a payload would outlive `MarkSubmitterNotified()`'s clear forever; instead each handler resolves the actor from the aggregate at handle time (`GetFeedbackSubmitterActorQuery`). This also makes the aggregate the idempotency source — a late redelivery after the clear resolves no actor and self-suppresses.
- **The clear is delivery-confirmed and a domain method.** `MarkSubmitterNotified()` nulls `SubmittedBy` and is called by the resolved-without-issue handler *after* the notification is accepted — never an application field-poke (DEC-160, AC4). Because the clear is also the retry guard, a redelivered outbox row finds `SubmittedBy` already null and sends nothing twice.
- **Released is the terminal note for a linked-issue submission (the #6977 released leg).** A submission *with* a linked issue raises no event at Resolve and keeps `SubmittedBy` — the derived «released» signal is what finally tells the submitter and clears the id. That signal is `ReleaseNotePublished` (#6976, landed via #7002): when a release window is published it carries the window's FlowOS `IssueNumbers`, and `FeedbackReleasedSubmitterNotificationHandler` matches them against `FeedbackSubmission.LinkedIssueNumber`. Each matched submission is sent «За вашим відгуком випущено оновлення» in-app and, once reached, has `SubmittedBy` cleared through the same `MarkSubmitterNotified()` delivery-confirmed path as the resolved-without-issue note. The match is on the linked issue alone, **not** on the submission's queue status — "released" is derived from the issue shipping (#6969), so a fix whose feedback an operator never formally Resolved still reaches the submitter, and released is that submission's terminal note (resolved-without-issue cannot fire once an issue is linked), so clearing the id loses nothing. The opt-in gate stays single-sourced in `FeedbackSubmitterNotifier`: the handler matches by issue number only and the notifier resolves the reach-back actor from the aggregate (DEC-160), so a non-opted-in submission whose issue shipped is a silent no-op.
- **Classification.** The five keys are `Operational`/`Normal` in `NotificationTaxonomy` — addressed to the submitter and useful, but carrying no legal deadline, so an opted-in person may still mute platform pings (same family as `collaboration.invited`).

## In the app (#13942)

The app draws the same body at the same address. What differs:

- **Sending.** There is no form to post to, so the body gets `Send` and the report goes to `POST /api/me/feedback`. The server reads the name and the confirmed address from the token's person. The state stays in the query, so the sent screen is the same `?done=1&n=…`.
- **An empty message** is said under the field (`role="alert"`), and the field takes the focus (D45-V3) with the words in view over the keyboard. They go as soon as the message is not blank (D45-V1).
- **A failed send** keeps the text and shows the general plate above the keys with «Спробувати ще раз» (D45-V6, V7, `FlowGeneralError`).
- **«Назад»** steps back to where the form was opened. The sent screen takes the form's place in the history, and its key and «‹ Актуальне» lead to `/me/feed`.
- **The head of the app** steps aside for the sent screen on a phone, as the web's header does.

## Required states

| State | Handling |
|---|---|
| `ready` | the form (header + message field + reply-context hint + «Сповістити мене» opt-in checkbox + dock Save key) |
| `error` | server-side validation returns via the `error` query parameter; form re-renders with the hidden `name`/`email` and the submitted `message` preserved, dock stays entered |
| `done` *(page-specific)* | `?done=1` → confirmation panel in place of the form; dock exits (nothing left to save) |

No `loading` (the identity resolution on entry is a single synchronous-feeling profile read from the already-resolved auth state, not a visible fetch), no `empty`, no `permission-denied` (the page requires only `[Authorize]`, no facet-specific policy).

**Browser autofill no longer applies (#5604)** — name and email were the only fields a browser's saved-address suggestions could fill, and both are now hidden inputs a person never focuses. `MeFeedbackPage.razor.css`'s `:-webkit-autofill` override (#5426) was removed along with the visible fields; the message `<textarea>` was never autofill-eligible.

## Accessibility & mobile (frontend-ux Step 4)

Same bar as the public page: ≤ ~560px column; body/input ≥ 16px (no iOS zoom); touch targets ≥ 44px; AA contrast in both themes (tokens only); status by text + colour, never colour alone. Verified at 390px and 1440px, both themes.

## Canon cross-reference

`FlowAccountMenu/spec.md` #5404 documents the menu row that links here. `component-canon.md` §4a's own text already anticipates this page's shape (see *Archetype* above) — no new canon section, an application of the existing one.

## What this page is NOT adding

- No new aggregate. #6977 adds domain **events** (`FeedbackSubmissionStarted`, `FeedbackIssueLinked`, `FeedbackSubmissionResolvedWithoutIssue`) and one domain method (`MarkSubmitterNotified()`) on the existing `FeedbackSubmission`, plus the `SubmittedBy` reach-back id already added at the domain level by #6975 AC2 / DEC-160. No new aggregate, no new invariant.
- No *ownership* attribution of the submission. `SubmittedBy` is a forward reach-back id ("who to tell"), set only on explicit opt-in and cleared once the submitter has been told; the submission stays platform-global triage data the submitter cannot read back, edit or delete.
- **No email channel and no anonymous-submitter notification.** #6977 delivers in-app only, to opted-in authenticated submitters. Anonymous submitters (email channel) are an open question, deferred. The «released» notification for linked-issue submissions is now delivered (the #6977 released leg, consuming #6976's `ReleaseNotePublished`); it adds no new `FeedbackSubmission` event, only a consumer of the `Releases` event.
- No admin queue/inbox UI — out of scope here, same as the public page's own "not adding" list.
- No daemon-side Telegram alert or CLI read command — that is separate work, tracked as `flowos-ops#1944`, not part of this task.
