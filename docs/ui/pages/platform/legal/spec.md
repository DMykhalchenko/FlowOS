# Legal document authoring (`/platform/legal`) — page spec

| field | value |
|---|---|
| **Route** | `/platform/legal` (list) · `/platform/legal/{Id:guid}` (version editor) |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Platform/Legal/LegalDocumentsPage.razor` · `LegalDocumentEditorPage.razor` |
| **Layout** | `MainLayout` |
| **Auth** | `[Authorize(Policy = AuthorizationPolicies.PlatformAdmin)]` — `PlatformOwner`/`PlatformAdmin` only, **never** `Host` |
| **Archetype** | Tenant-Desktop — web master-detail, list master + editor detail. **Not a feed** (below). See [`../../ARCHETYPES.md`](../../ARCHETYPES.md). |
| **Mockup** | [`mockup.html`](mockup.html) |
| **Эталон** | [`./mockup.html`](./mockup.html) (page-canon §8a — *Legal document*, *Content Hub management*) |
| **Status** | spec-done |

## Purpose

The in-product path to amend the Privacy Policy and the Terms of Service. Until #3567 the only way was
to edit `src/Web/FlowOS.Web/Legal/*.md` and redeploy — the startup seeder reconciles, supersedes the
live version and publishes the next — so amending a legal instrument required a deployment.

The reading surface for the same documents is [`/privacy` · `/terms`](../../privacy/spec.md). This is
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

Canon vocabulary ([`../../component-canon.md`](../../component-canon.md)): **Header** · **Feed** (as a
plain divided list, not projection cards) · **Editor/Form** (§4a). No **Plate**, no filter pills, no
Inspector.

- **List header** — «Юридичні документи» + muted sub-line naming the public routes (`/privacy · /terms`),
  because the author's mental model is *the page the reader sees*, not a database kind.
- **Two groups**, one per `LegalDocumentKind`, each a group heading + its versions newest first.
- **Flat divided rows**, one per version; hairline `--line` divider; no card border, no `flow-panel`.
- **Status pill** — `dot + text`: «Чернетка» (`--sumi-3`) · «Опубліковано» (`--take`) · «Замінено»
  (`--sumi-4`, reduced opacity). Text always present — never colour alone.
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
- **A field pair per locale** — «Заголовок» (line field) and «Текст» (a monospace `--num` textarea for
  Markdown). Locales come from `SupportedCultures`; a locale with no translation yet renders empty
  rather than being hidden, so adding one is not a separate discovery problem.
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

## Behaviour

- **Publish** supersedes the current version and publishes this one, in one ordered transaction
  (#3567). The one-published-version-per-kind rule is a partial unique index, so a failure here is
  never shown as a raw `DbUpdateException`: the refusals are the aggregate's dot-namespaced keys
  (`legal.translation_required`, `legal.effective_date_in_future`, `legal.invalid_status_transition`),
  each with its own message.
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
- **This slice must also REGISTER the handlers it calls.** #3567 ships
  `DraftLegalDocumentVersionHandler` · `SetLegalDocumentTranslationHandler` ·
  `PublishLegalDocumentHandler` · `GetLegalDocumentVersionsQueryHandler` as library code with unit
  tests, but deliberately **not** in DI: `OrphanedHandlerGuardTests` fails a handler registered and
  resolved by nobody, and it is right to — that shape claims to be wired while being unreachable, and
  no test or screenshot can see the difference because there is no button (#2559). The `AddScoped`
  lines belong in `ContentHubInfrastructureExtensions` **in the same change as these pages**. If this
  surface is ever abandoned, the handlers are deleted, not left registered.
- **Not yet in `sitemap.md`** — that file is generated from real `@page` directives, so the two routes
  land there in the PR that adds the pages, not in this spec-first one. Naming it here so the omission
  is a recorded step rather than something to notice later.
- **`Platform:Admins` grants only, never revokes** — taking the role away has no surface here, and is
  deliberately not a config-file operation (`docs/architecture/privacy-and-compliance.md` → *Who may
  amend a legal document*).
