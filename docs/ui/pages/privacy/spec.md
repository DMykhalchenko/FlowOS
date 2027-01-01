# Legal document (`/privacy` · `/terms` · `/offer` · `/refund-policy`) — page spec

> **D38 (DEC-324, owner 2026-10-13):** one template for the four documents — «діє з», «Попередні», «Що змінилося», the table of contents; the announcement banner after #7558; no PDF.

> **D32 (DEC-293, owner 2026-10-13):** a legal document shows the version, the date of effect, «Що змінилося» and «Попередні»; the cookie banner has two equal keys and «Налаштувати».

| field | value |
|---|---|
| **Route** | `/privacy` · `/terms` · `/offer` · `/refund-policy` (one component, four `@page` directives) |
| **Page file** | `src/Web/FlowOS.Web.UI/Components/Pages/Public/LegalDocumentPage.razor` |
| **Layout** | `DocumentLayout` (#8389) — «‹ Назад» + wordmark, no site strip (boards `LegalDoc`, `LegalDesk`) |
| **Auth** | anon (`[AllowAnonymous]`) |
| **Archetype** | Public-Marketing (document render) — see [`../../archetypes.md`](../../archetypes.md) |
| **Board** | `canvas/LegalDoc.html`, `canvas/PrivacyNext.html`, `canvas/LegalDesk.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | TRC-PRIVACY-CONSENT-001 |
| **Status** | new (#3540) |

## Purpose

Serve the platform's legal documents — Privacy Policy and Terms of Service — as a reachable,
readable public surface.

This page exists because of a specific defect (#3540): the auth screen tells every registering user
*"By continuing, you accept the Terms and Privacy Policy"* while **no such document existed anywhere
in the product**, and the sentence was not even a link. Consent was collected against a document the
user could not read. The page is therefore not a marketing surface — it is the thing the consent
sentence points at, and its correctness obligation is that the documents are **reachable before
acceptance, not after**.

`docs/architecture/privacy-and-compliance.md` → *Third-Party Data Recipients* is explicit that it is
"where the obligation waits until there is copy to put it in, and whoever ships that surface takes
this text with them." This is that surface.

## Domain grounding

- Legal copy is **platform-owned content, not hard-coded in components**
  (`docs/ui/blueprints/privacy-consent-legal-ux.md` line 13). It is stored as a `LegalDocument`
  aggregate in the ContentHub module, not as a committed file and not as a resx string.
- It is **not** a `PlatformContentPage`. That aggregate is *actor*-scoped — addressed
  `/p/{ActorSlug}/pages/{PageSlug}` and requiring an owning `PlatformActorId` — and it carries no
  version or effective-date concept. A legal document is owned by the platform itself, is addressed
  at a stable top-level route, and must be versioned because consent is recorded against a version.
- Body is Markdown, rendered through the existing `ContentMarkdown.ToSafeHtml`
  (Markdig with `.DisableHtml()` + `HtmlSanitizer`) — the same sanitising path as Content Hub rich
  text. Raw HTML in the source is disabled; a legal document cannot inject markup.
- The route determines which document is resolved: `/privacy` → `PrivacyPolicy`,
  `/terms` → `TermsOfService`, `/offer` → `PublicOffer`, `/refund-policy` → `RefundPolicy` (#4160 —
  the acquirer-required documents naming FlowOS as seller of the subscription, distinct from
  `TermsOfService`, which describes studio-to-client payments, not the platform sale). Locale follows
  the request culture, falling back to the default locale when the requested one has no published
  document.

## Component inventory

Header (title + **version + effective date**) → sanitised Markdown body → sibling-document link.
No `AuthDock`, no action dock, no author chrome — this is a reading surface with no primary action
(the archetype question in `frontend-ux`: it is none of Feed/Form/Settings; it is a public document
render, the same shape as the Content Hub public routes).

## Switching off the sending to Meta (`/privacy` only)

DEC-456 item 7, #13976; boards `LegalDocAdConsent`, `LegalDocAdConsentWithdrawn`, `LegalDocAdConsentOneLeft` and their `LegalDesk…` pairs.
`AdPermissions.razor` stands at the head of the policy, above an announcement and «Що змінилося», and only in a browser where a sending
still waits. It is loaded after the first render: the key is the browser's own random number, and the prerendered policy is the same for everyone.

- One row per recipient: the name and the day until which the data is kept (Kyiv).
- «Вимкнути» deletes what waits at once and switches this recipient off in this browser, the same switch as in the window «Приватність і реклама»; its sentence takes the place of the row, the other rows stay. With nothing left the browser's key is deleted too.
- A failure is said in the block and the row stays. It is not behind the release flag: what was recorded can be taken back.

## Version and effective date are required, not decorative

`privacy-consent-legal-ux.md` → *Legal Access Points*: "Each document shows its effective date and
version." This is load-bearing rather than cosmetic:

- consent audit records "the **version** of the legal/policy text" (§ *Consent Audit Requirements*);
- a material version change **re-prompts** the user at next sign-in (§ *Terms & Privacy Acceptance*).

A document rendered without a visible version cannot be the thing a consent record points at. Both
values render from the aggregate — never a hard-coded literal in the component.

## «Нове у версії N» and «Попередні версії» (#7534, D32-L2 / D32-K-L2, boards `LegalDesk`, `LegalDoc`)

- **The plate.** Under the header, when the shown version has a `ChangeSummary` in the page's locale: a framed block, the heading «Нове у версії N» and the operator's text — encoded plain text, never markup. A first version has no summary, so no plate; a blank one draws none.
- **The line of earlier versions.** In the header under the version and date, when any version was in force before this one: «Попередні версії» and `vN · <date it took effect>` for each, newest first. Labels, not links: reading an old text is not part of this surface (the question is on #7534). Never a draft.
- **Where it comes from.** `PublicLegalDocumentDto.ChangeSummary` and `PreviousVersions` (layer 1, #11338); a version that follows another cannot be published without a summary in every locale.
- **Not here.** The two-column desktop layout of `LegalDesk` (the left column with the table of contents) is a separate piece of the page.

## The next version (#7558, DEC-324 / D38-L2, boards `PrivacyNext`, `LegalDeskNext`, `LegalDocNextOpen`, `LegalDeskNextOpen`)

- **The banner.** While a version is announced and not yet in force, the header carries under the version line an ochre plate: «Нова версія N діє з <date>.», «Що зміниться: <its ChangeSummary>» in the reader's language, the link «Прочитати версію N →», and under the plate «Погодитись можна при наступному записі — до <date> діє версія N−1.» Agreeing happens by booking (D28-B3/B4, layers 2–4 of #7558).
- **The announced text.** `?version=N` with the announced number opens that version before its date: its own title, body and table of contents, the line «Версія N · діє з <date>», «Інші: vN−1 чинна · …» (the version in force links back to the page), and in place of «Нове у версії» the neutral plate «Ця версія ще не діє. До <date> діє версія N−1. Чинна — версія N−1 ›». The page is `noindex`. Any other number, or none, serves the version in force; previous versions by number are #7534 (D52-X22).
- **Dates are Kyiv days.** Every date on the page, shown and in a `datetime` attribute, is read in `Europe/Kyiv`: a version takes effect at Kyiv midnight, which is the evening before in UTC.
- **Where it comes from.** `PublicLegalDocumentDto.Upcoming` (number, date, summary) and `InForceVersion` (set only on the announced version opened by number), from `GetPublishedLegalDocumentQuery(…, Version)`.

## Behaviour

1. Resolve `(Kind, Locale)` → the **published** document. Draft and archived documents are never
   served anonymously.
2. `null` → the not-published branch. This is a real state, not a 404 fabrication: a locale may
   legitimately have no published translation yet.
3. Body Markdown → `ContentMarkdown.ToSafeHtml`. Heading levels: the document title is the page's
   `<h1>`, so body headings start at `<h2>`.
4. The footer links to the sibling document — two independent pairs, not a four-way ring:
   `/privacy` ⇄ `/terms` ("how the platform treats you") and `/offer` ⇄ `/refund-policy` ("what
   buying a subscription means", #4160). A reader who arrived at one of a pair can reach the other
   without returning to the auth screen or the pricing disclosure block.
5. Once a document loads, a `<meta name="description">` names it (`{Document.Title} — FlowOS`) — the
   gap flagged in #3606, where this page carried `<PageTitle>` only, unlike every other public page.
   OG tags are not added: this page is not conversion-driving, so a rich social preview isn't worth
   the upkeep these static documents don't otherwise need.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | Skeleton reserving the exact final header + body dimensions (title line, meta line, body lines), `aria-busy="true"` + `sr-only` loading text. Zero layout shift. |
| empty data / not published | `role="status"`: localized "This document is not available yet" + "Back to home". Not a redirect to `/error/404` — that carries `AccountLayout` and a dashboard CTA, wrong for an anonymous reader (same reasoning as the Content Hub public routes). |
| error | `role="alert"`: localized "Something went wrong" + "Back to home". |

Other rows do not apply — anonymous, read-only, no mutations.

## Consent line linkage (the actual defect)

`Auth.Footer` in `PublicResource.resx` was a single flat sentence rendered as plain text at
`SignInPage.razor:121`. A single string cannot carry anchors, so it becomes a **composite format
string** with two placeholders, filled with real links and rendered via `MarkupString` — the idiom
already used by `TelegramSettingsBody.razor:119` for `TelegramSettings.ConnectIntro`.

**The link labels need their own resource keys, and this is a localization correctness point, not
boilerplate.** The Ukrainian sentence *"Продовжуючи, ви приймаєте Умови та Політику приватності"*
puts both document names in the **accusative** case, while the page titles are nominative
(*"Політика приватності"*). Reusing the page title as the inline link label produces grammatically
wrong Ukrainian. So `Auth.Footer.TermsLink` / `Auth.Footer.PrivacyLink` carry the inline label in the
case the sentence requires, separate from the document titles.

## Accessibility

- Links inside the consent sentence are real `<a>` elements — keyboard reachable, focus-visible,
  distinguishable by underline rather than colour alone.
- The document body is long-form prose: line length is bounded by the 640px reading shell, and
  headings form a correct `h1 → h2` outline for screen-reader navigation.
- Theme: `LandingLayout` defaults to washi light for anonymous visitors **but honours an explicit
  `ThemeCookie`** (#2398), and an authenticated visitor keeps their own theme (#1990). The page must
  pass AA contrast in **both** themes — the neighbouring public-content mockups that claim the
  landing surface is "always light, no dark toggle" are stale and must not be copied.

## Discrepancies / backlog

- **Authoring UI is not in this change.** The documents are platform content records, but no
  admin-facing editor for them exists yet (the only ContentHub editors are practitioner-scoped).

  Until one lands, the copy lives in `src/Web/FlowOS.Web/Legal/*.md` and a startup seeder
  **reconciles** the records to it: it publishes v1 when there is none, and when the text changes it
  **supersedes** the live version and publishes the next one. That reconcile is not a convenience — a
  published version is deliberately immutable, so a create-only seeder would have frozen v1 at the
  first boot that ever ran, leaving no way to amend a live legal document short of hand-written SQL.
  Editing the Markdown is therefore the amendment path until an editor exists.
- **The acceptance gate is not in this change.** `privacy-consent-legal-ux.md` requires an explicit
  unchecked acceptance checkbox at registration, a recorded accepted-version + timestamp, and a
  re-prompt on material version change. This page makes the documents *readable*; it does not yet
  make acceptance *explicit or recorded*. That is the blueprint's own separate follow-up task
  ("Add the Terms/Privacy acceptance gate and persist accepted version") and needs the consent audit
  record to exist first.
- **No universal public footer exists** (`components/CookieConsent/spec.md` lines 106-107 records
  this: the app shell is footer-less, and the only footer is one-off inline markup in `Home.razor`).
  The legal links therefore land on the auth screen and the landing footer, not in a shared footer.
  When a universal public footer lands, the legal links belong there too — the same note the cookie
  spec already makes about its own re-entry point.

- **SEO:** `<PageTitle>` + `<PublicPageMeta>` (description, canonical without query, `og:*` and the default share card; #8554); copy from `PublicResource`.
