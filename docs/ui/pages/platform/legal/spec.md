# Legal document authoring (`/platform/legal`) — page spec

> **D34 (DEC-304, owner 2026-10-13):** an announcement 14 days ahead with a deferred activation, `ChangeSummary`, both locales to publish.

| field | value |
|---|---|
| **Route** | `/platform/legal` (list) · `/platform/legal/{Id:guid}` (version editor) |
| **Page file** | `src/Web/FlowOS.Web.UI/Components/Pages/Platform/Legal/LegalDocumentsPage.razor` · `LegalDocumentEditorPage.razor` |
| **Layout** | `MainLayout` |
| **Auth** | `[Authorize]` + an in-page `AuthorizationPolicies.PlatformAdmin` check — `PlatformOwner`/`PlatformAdmin` only, **never** `Host`. Not a route attribute; see below |
| **Archetype** | Tenant-Desktop — web master-detail, list master + editor detail. **Not a feed** (below). See [`../../ARCHETYPES.md`](../../ARCHETYPES.md). |
| **Board** | `canvas/PlatformLegal.html` — via [`board-index.md`](../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | `./mockup.html` (page-canon §8a — *Legal document*, *Content Hub management*) |
| **Status** | spec-done |

## Purpose

The in-product path to amend the Privacy Policy and the Terms of Service. Until #3567 the only way was
to edit `src/Web/FlowOS.Web/Legal/*.md` and redeploy — the startup seeder reconciles, supersedes the
live version and publishes the next — so amending a legal instrument required a deployment.

The reading surface for the same documents is [`/privacy` · `/terms` · `/offer` · `/refund-policy`](../../privacy/spec.md). This is
its authoring twin, and the two must never disagree about what a version *is*.

## Why this is not a feed cell

page-canon §6 folds every `/admin/*` management **list** into a feed cell, by archetype and not by
audience. This surface is the case §6 reserves for stating a reason instead:

- **There is no shell to put the cell in.** A feed cell is a role-scoped cell in the Стрічка ring, and
  the ring is built from **facets** (Стрічка · Календар · Профіль). `PlatformAdmin` is deliberately not
  a facet — it is authorization, not a hat, and `FlowOSUser` refuses to *wear* it (#2583,
  `FlowOSUserTests`). A platform administrator signed in as a Host would see this cell in the **Host's**
  ring, which says the studio owns the platform's policy — the exact confusion DEC-075 exists to
  prevent.
- **It is a ledger, not a stream.** A feed item carries a *next move* and surfaces *when relevant*. Two
  documents, each with a short list of immutable past versions, has neither: nothing becomes relevant,
  and the next move on a superseded version is nothing at all.

The closest sibling in canon is **Content Hub management** (page-canon §8a — "Web master-detail. Not a
feed."), and this follows its shape deliberately. The difference that matters is stated below.

## Component inventory

Canon vocabulary ([`../../../component-canon.md`](../../../component-canon.md)): **Header** · **Feed** (as a
plain divided list, not projection cards) · **Editor/Form** (§4a). No **Plate**, no filter pills, no
Inspector.

- **List header** — «Юридичні документи» + muted sub-line naming the public routes
  (`/privacy · /terms · /offer · /refund-policy`),
  because the author's mental model is *the page the reader sees*, not a database kind.
- **One group per `LegalDocumentKind`**, each a group heading + its versions newest first. `LicenceContract`
  (#6035) is the one kind with no public route — it is read only through the signing flow, never at an
  anonymous URL — so it groups under the same heading pattern, but the sub-line above still names only
  the four public routes rather than claiming a fifth that doesn't exist.
- **Flat divided rows**, one per version; hairline `--line` divider; no card border, no `flow-panel`.
- **Status pill** — `dot + text`. **The DOT carries the colour; the text is always `--sumi-2`.**
  «Чернетка» (`--sumi-3` dot) · «Опубліковано» (`--take` dot) · «Замінено» (`--sumi-4` dot). Text
  always present — never colour alone.

  **The mockup already had this right and this prose did not** — `.pill` was `--sumi-2` with only
  `.dot` tinted, while the sentence here read as though the word took the colour. I implemented the
  prose. Canon's own rule applies: where an эталон disagrees with the text, the эталон wins, and this
  is what that rule is for. What the live pass added is the *number*, and the row-opacity half, which
  neither carried. This spec said the *text* took those colours, plus a row opacity, until it measured:
  «Замінено» came out at **1.55:1** in light and 1.71:1 in dark, against AA's 4.5. Measured against
  this page's background, only `--sumi` (11.18 / 13.94) and `--sumi-2` (5.99 / 7.25) clear AA at this
  size — `--sumi-3` is 2.96 / 3.78, `--sumi-4` is 1.78 / 2.04, and even `--take` is 3.60 in light
  (the #3393 reading, one level up). **"Never colour alone" is not satisfied by text nobody can
  read**, so tinting the word was defeating the rule it was written to serve. Version, effective date
  and the locale list take `--sumi-2` for the same reason — the spec calls them load-bearing. Only the
  `/privacy · /terms · /offer · /refund-policy` sub-line stays `--sumi-3`: it is a decorative route
  hint, not a value.
- **Create affordance** — «+ Нова версія», a quiet inline link under each group, shown **only when that
  kind has no open draft** (the command refuses a second one: `legal.draft_already_exists`).

### Row anatomy

```
[ v3 · Опубліковано ·  чинна з 3 серпня 2026            uk · en   › ]
[ v2 · Замінено                                         uk · en     ]
```

Version and effective date are **load-bearing, not decoration** — consent is recorded against a version
(page-canon §8a). The locale list is shown because Publish refuses a version with no translation, so
"which languages exist" is the author's actual blocker.

A **superseded row is still a link.** It opens read-only. Hiding it would make "what did this person
agree to" unanswerable from the product, which is the entire reason the aggregate versions at all.

## The editor (`/platform/legal/{Id:guid}`)

A **form** (component-canon §4a): flat line-fields under a header, actions on a bottom action-dock.
Never a full-width button, never a bordered card.

- **Header** — kind + `v{N}` + status pill.
- **A field pair per locale** — «Заголовок» (line field) and «Текст» (a **monospace** textarea for
  Markdown — `--font-family-mono`, **not** `--num`: `--num` is `'Zen Kaku Gothic Antique'`, a numeral
  face, and is not fixed-width. This spec said `--num` until the live pass measured the computed font;
  the mockup reads as monospace only because it redefines `--num` locally in its own `.stage`). Locales come from `SupportedCultures`; a locale with no translation yet renders empty
  rather than being hidden, so adding one is not a separate discovery problem.
- **«Що змінилося» per locale** (#7534, D32-K-L2, board `PlatformLegal`) — a third field under the pair: a textarea of at most 2000
  characters, committed on blur with the title and the body beside it, the hint «Бачать усі на сторінці документа». It is the plate
  «Нове у версії N» of the public page in that locale. A version that follows another cannot be published unless **every** locale has
  it (`legal.change_summary_required`, shown as a sentence, never the key); the first version needs none. On a published version it is read-only like the rest. A summary needs its
  title first, as the body does.
- **Both languages to publish** (#7557, DEC-304 item 4, board `PlatformLegal`, row «Мови») — `LegalDocument.RequiredLocales` is `uk` and `en`. The editor shows «Мови · UA готово · EN немає» (the missing one in `--rose-ink`) with «без EN опублікувати не можна» under it, and the publish key stays inactive until both translations are saved, whatever the reason says; the aggregate refuses a publish without them as `legal.locale_missing`.
- **Dock** — «Опублікувати» as the single primary key; «Зберегти» is **not** a key: each locale field
  commits on blur, like a settings row, because a half-written legal document is a normal intermediate
  state and losing it to a forgotten Save is not.

### The one thing this surface must say that Content Hub does not

Content Hub edits a **live** page and warns about it ("edit-live notice, no draft-of-published"). Here
the rule is inverted, and the inversion is the whole design:

> **A published version is immutable.** Editing text somebody has already consented to would silently
> rewrite what they agreed to. So a published version's fields are **read-only** — not disabled-looking
> and secretly writable, and not absent: the text stays fully readable, because reading it is the
> point.

Amending is therefore always «+ Нова версія» → edit the draft → «Опублікувати», which supersedes the
current one. The editor states this in one line above the fields when the version is published, rather
than leaving the author to discover it by finding the fields inert.

## Required states

`loading` · `empty` · `ready` · `error` · `permission-denied` — page-canon §8.

- **empty** — a platform with no versions at all. Real, and not only in a fresh clone: the seeder
  degrades to no-document rather than taking down a boot. Copy names the consequence («`/privacy`
  зараз показує "документ недоступний"»), because an empty list here means the public surface is
  already degraded, and that is not something to leave the author to infer.
- **permission-denied** — a signed-in Host reaching the route. Says the platform, not the studio, owns
  these documents; links back to `/me/feed`. It must not read as an error the user can fix.

  **This is why the policy is not a route attribute.** A `[Authorize(Policy = …)]` that fails falls
  through `Routes.razor` → `NotAuthorized` → `RedirectToSignIn`, which navigates an
  authenticated-but-unauthorized user to `/error/403` — the page never renders, so the state above is
  unreachable, and what the Host actually sees is a generic error. The two requirements were mutually
  exclusive under the current router, found while implementing rather than while writing this spec.
  So the page carries `[Authorize]` (signed in) and evaluates `AuthorizationPolicies.PlatformAdmin`
  in `OnInitializedAsync` through `IClientPermissionCheck`, which wraps the **same**
  `IAuthorizationService` that backs every route attribute (#2723) — one interpretation of the policy,
  not a second hand-rolled copy — and gates every data call, not just the render.

## Behaviour

- **Publish** supersedes the current version and publishes this one, in one ordered transaction
  (#3567). The one-published-version-per-kind rule is a partial unique index, so a failure here is
  never shown as a raw `DbUpdateException`: the refusals are the aggregate's dot-namespaced keys
  (`legal.translation_required`, `legal.locale_missing`, `legal.effective_date_in_future`, `legal.invalid_status_transition`),
  each with its own message.
- **A version announced ahead** (#7558, DEC-304 item 3; boards `PlatformLegal`, `PlatformLegalAnnounced`) — `Publish` with a date of effect at least 14 days ahead
  (`LegalDocument.MinimumAnnouncement`) makes the version **Announced**: readable, not yet in force, the one in force is **not** superseded. Only a
  version that follows another can wait (`legal.effective_date_in_future` for a first one, `legal.effective_date_too_soon` under 14 days), and
  one waits at a time per kind (`legal.announcement_pending`, partial unique index `uq_legal_documents_kind_announced`). At its date
  `LegalDocumentActivationWorker` (every 10 minutes) supersedes the version in force and makes the announced one Published, in the same two ordered
  saves as a publish. The editor of a version that follows another has the row «Набуде чинності», a date field whose earliest day is the first Kyiv
  midnight at least 14 days ahead: empty publishes at once, a date announces. A legal date is a day in Kyiv (`Europe/Kyiv`), whatever the operator's
  clock says; a first version is never offered a date. An announced version carries the pill «Оголошено» in the list and the editor, and its editor is
  read-only with the row «Набуде чинності · <date> · до цієї дати діє vN−1 · далі — автоматично» and no reason or publish key.
- **Responsive** — narrow: single pane, a row navigates to the editor and «Назад» returns. Wide: the
  same navigate-away shape as `/practitioner/content` (#1959 Q3 = A), not a side-by-side pane.
- **Data** — `GetLegalDocumentVersionsQuery` per kind; the editor addresses one version by id.

## Discrepancies / backlog

- **No preview.** The author writes Markdown and sees it rendered only after publishing, at `/privacy`.
  A preview would render through the same `ContentMarkdown.ToSafeHtml` the public page uses; deferred
  rather than approximated, because a preview that sanitises differently from the real page is worse
  than none — it would show the author something the reader never gets.
- **No consent-audit view.** The blueprint's audit trail (who consented to which version, when) is
  still deferred (`components/CookieConsent/spec.md`), so this surface can say a version is superseded
  but not how many people accepted it.
- ~~**This slice must also REGISTER the handlers it calls.**~~ **Done** — the four `AddScoped` lines
  landed in `ContentHubInfrastructureExtensions` in the same change as these pages. Kept below because
  the reasoning governs what happens if this surface is ever retired: the registrations go with it.
  #3567 ships
  `DraftLegalDocumentVersionHandler` · `SetLegalDocumentTranslationHandler` ·
  `PublishLegalDocumentHandler` · `GetLegalDocumentVersionsQueryHandler` as library code with unit
  tests, but deliberately **not** in DI: `OrphanedHandlerGuardTests` fails a handler registered and
  resolved by nobody, and it is right to — that shape claims to be wired while being unreachable, and
  no test or screenshot can see the difference because there is no button (#2559). The `AddScoped`
  lines belong in `ContentHubInfrastructureExtensions` **in the same change as these pages**. If this
  surface is ever abandoned, the handlers are deleted, not left registered.
- ~~**Not yet in `sitemap.md`**~~ **Done** — both routes are recorded under a new *Platform* section,
  along with the in-page-gate note. The recorded step was taken.
- **`Platform:Admins` grants only, never revokes** — taking the role away has no surface here, and is
  deliberately not a config-file operation (`docs/architecture/privacy-and-compliance.md` → *Who may
  amend a legal document*).
