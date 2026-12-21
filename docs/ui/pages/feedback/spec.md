# Feedback (`/feedback`) — page spec

> **D38 (DEC-328, owner 2026-10-13):** a type, a reply channel by who is signed in («Не треба» only for a signed-in person), the automatic screen and `TraceId`, a tick to hand over to a space only with a context.

| field | value |
|---|---|
| **Route** | `/feedback` |
| **Page file** | `src/Web/FlowOS.Web.UI/Components/Pages/Public/FeedbackPage.razor` |
| **Layout** | `LandingLayout` (banner: wordmark, nav, auth keys, `FlowLanguageSwitcher`) |
| **Auth** | anon (`@attribute [AllowAnonymous]`) |
| **Archetype** | Public-Marketing (form) — [`../ARCHETYPES.md`](../ARCHETYPES.md) |
| **Board** | `canvas/FeedbackForm.html`, `canvas/FeedbackSent.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | none — no эталон blueprint governs this surface; the nearest in-repo precedent is `docs/ui/components/ConversionForm/spec.md` (same §4a public-form adaptation, cited below) |
| **Status** | new (#4153) |

## Purpose

No feedback/contact-form route exists on the public surface (`/feedback` resolved to `/error/404` — verified live on prod 2026-08-17, #4153). This page gives an anonymous visitor a real, unauthenticated way to send feedback — a bug report, a suggestion, a reaction — without needing an account.

**Submission mechanism (owner decision, 2026-08-19, per #4153's DoD):** a real form posting to a rate-limited backend endpoint, mirroring the `ConversionForm` shape (`docs/ui/components/ConversionForm/spec.md`) rather than a `mailto:` link or a relay into the internal Telegram coordination chat. A `mailto:` link gives no in-app confirmation and depends on the visitor having a configured mail client; relaying into the team's Telegram chat mixes unmoderated public input into the internal CI/deploy alert stream. A persisted, rate-limited endpoint is consistent with the platform's existing public-write pattern and gives feedback an audit trail.

**This is explicitly not** the `ConversionForm`'s locale-density lead capture (`../../components/ConversionForm/spec.md`) — that form's whole point is capturing a *city*, keyed for platform expansion. Feedback has no locale key and makes no promise of a reply; it is a low-friction message box, not a lead form.

## Scope — platform-level, not per-tenant

Like `ConversionLead`, this is a **single shared platform-level** surface, not a per-tenant instance. The visitor is anonymous and the message is not addressed to any studio — it is platform feedback. The persisted record carries **no `TenantId`**.

## Archetype — §4a Form, adapted for a public standalone page

Same adaptation as `ConversionForm`: `component-canon.md` §4a's flat line-fields + foot action-dock, used standalone (no `ShellDock` — this page is outside the authenticated shell). This is the **second** public instance of the §4a adaptation (`ConversionForm` was the first); no new pattern is introduced.

## Component inventory

Public page (`[AllowAnonymous]`, mobile-first) · header (eyebrow · serif title · subtitle) · three flat line-fields — **Ім'я** (optional) · **Email** (**required** — #5604: an anonymous visitor has no other way to be reached, so the report is otherwise unanswerable) · **Повідомлення** (required, multi-line) · a standalone foot action «Надіслати» (take confirm). On success the form is replaced **in place** by a submitted state.

`FlowIcon` for the submit key's check glyph and the confirmation mark. The banner, skip link, `#lp-main` landmark and the public footer come from `LandingLayout` — this page renders no brand mark of its own (same rule as `/bring-flowos`, page-canon §8). The footer moved from `Home.razor` into the layout in #6975, so the `/feedback` entry it carries is now present on every public page (not just `/`) — the change that makes the feedback entry *findable in every shell*.

## Behaviour

- **Fields:** name (optional, free text), email (**required** — #5604 — validated for format), message (required, non-blank, capped length). No city/discipline/locale fields — feedback carries no locale key.
- **Submit** creates a **platform-owned `FeedbackSubmission`** record (name?, email, message, first-touch attribution if available, submitted-at). No dedupe: two genuine messages are two records, not a collision — unlike `ConversionLead`, there is no natural key (email is not unique-worthy here, even though it is now required).
- **Idempotency / abuse:** a public unauthenticated POST, guarded by a dedicated per-IP rate limiter (`"feedback"` policy, `RateLimiting:Feedback:{Enabled,PermitLimit,WindowMinutes}`), same shape as the `"conversion"` policy — default **5 requests / 10-minute window per IP**. A caller past the limit is redirected to `/error/429` before the handler runs; nothing is persisted.
- **What the endpoint takes beyond the three fields (DEC-328, #7586 layer 1).** Optional form keys `kind` (`Bug` · `Complaint` · `Idea`; `Duplicate` is the operator's and is refused), `screen` (≤ 200) and `replyChannel` (`Email`, or `None` for a signed-in person only; `Telegram` is refused until the check that it is bound exists). An absent key means *unspecified*, so the pages that do not ask yet keep posting as before; a value that is not the sender's own choice redirects to `?error=kind` / `?error=replyChannel`, never a silent fallback. Also optional `space` (a GUID: the space the form was opened about) and `handOver` (the sender's tick; only with a `space`, else `?error=handOver`) — #7586 layer 4. `Telegram` is accepted for a signed-in person with an active platform binding. The build and the `TraceId` are read on the server, not posted. Every submission gets a number (`FeedbackSubmission.Number`, an identity column) for the «Відгук надіслано» screen.
- **Confirmation** is a plain acknowledgement — not a locale-density promise like `ConversionForm`'s (there is nothing locale-specific to say back), but still concrete: it says the message was received, not merely "success."
- **Progressive enhancement, deliberately.** Same as `/bring-flowos`: a native `POST` with a PRG round-trip (`?done=1` / `?error=<fields>`, submitted values preserved on error). Works with no circuit and before hydration.

## Required states

Only three of the canon set apply — the page holds no data to load:

| State | Handling |
|---|---|
| `ready` | the form (`.fb-shell` → `.fb-head` + fields + `.fb-dock` submit key) |
| `error` | server-side validation returns via the `error` query parameter; form re-renders with submitted `name`/`email`/`message` preserved |
| `done` *(page-specific)* | `?done=1` → `.fb-done` confirmation panel, link back to `/` |

No `loading` (nothing is fetched on entry), no `empty` (nothing is listed), no `permission-denied` (anonymous by design). In-flight submit shows a spinner/disabled state on the submit key (no double-submit) — not a separate page state.

## Required states (frontend-ux Step 3 — full set, per-field)

| State | Handling |
|---|---|
| default / hover / focus-visible | line-field underline; focus grows the line to `--take` |
| active / disabled | submit disabled until message is non-empty and email parses (#5604 — both required) |
| loading | submit shows a spinner/«Надсилаємо…» while the POST is in flight (no double-submit) |
| validation failure | per-field inline (`--ouchre` line + message), never toast-only |
| submitted | form replaced in place by `.fb-done` |
| error-with-retry | a failed POST shows an inline error and keeps entered values so the visitor can retry |

## Accessibility & mobile (frontend-ux Step 4)

- ≤ ~560px column; body ≥ 16px (no iOS zoom); touch targets ≥ 44px; submit in the thumb-zone.
- AA contrast in **both** themes (tokens only — no hardcoded hex); status by text + colour, never colour alone.
- Native `<input type="email">`. No hover-only affordance.
- Verified at 390px and 1440px, both themes (screenshots in the PR).

## Canon cross-reference

Recorded in `component-canon.md` §4a as the **second** public instance of the Form archetype's standalone-foot-action adaptation (after `ConversionForm`) — no new §4a variant, same adaptation reused.

## What this page is NOT adding

- No dedupe key (message content is not deduplicated).
- No reply-guarantee copy beyond the plain acknowledgement — email is required (#5604) so a reply is now always possible, but the confirmation still doesn't promise a specific response.
- No admin queue/inbox UI in this task's scope — persistence and the rate-limited endpoint exist so the write path is safe, but a `PlatformAdmin` review surface is out of scope for #4153 and can follow the same shape as `ConversionLead`'s operator queue (#4076) if/when needed.
- **No `IOutboxEventHandler` for `FeedbackSubmissionCaptured` in this PR — tracked as #4171.** `ConversionLeadCaptured` shipped the same way in #2635 and sat with zero subscribers until #3727 — a real gap, but not one repeated silently here: this is a stated, deliberate scope cut (the row is safe in `platform.feedback_submissions` regardless of whether anyone is alerted), filed as a follow-up rather than left implicit. Wiring one requires the same email-template plumbing `ConversionLeadNotificationHandler` needed (`ConversionNotificationTemplateKeys`, `NotificationLabelResolver`, `EmailTemplateResolver`, `EmailLetterMoodMap`) — real scope, not a one-line addition, and out of proportion to a P3 task whose DoD does not ask for it. Because of this, `/feedback` is deliberately **excluded** from the sitemap for now (same reasoning `SitemapCoverageTests` already applies to `/bring-flowos` pending #3727) — advertising a public write path nobody reads yet would settle "should this stay public" by accident.

- **SEO:** `<PageTitle>` + `<PublicPageMeta>` (description, canonical without query, `og:*` and the default share card; #8554); copy from `PublicResource`.
