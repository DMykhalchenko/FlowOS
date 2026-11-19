# New content page (`/practitioner/content/new`) — page spec

| field | value |
|---|---|
| **Route** | `/practitioner/content/new` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Practitioner/ContentHub/CreatePlatformContentPage.razor` |
| **Layout** | `PractitionerGateLayout` (folder default) |
| **Auth** | auth (gate) — `AuthorizationPolicies.Practitioner` |
| **Archetype** | Tenant-Mobile/Desktop — create form |
| **Mockup** | removed (#10828 layer 6) — the board is the only visual source, see [`board-index.md`](../../../../redesign/board-index.md) |
| **Эталон** | none dedicated |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

Creation form for a new content page: title, slug (auto-derived from title, hidden behind an edit-link toggle — see *Behaviour*), and the block-based body editor (`ContentBlockEditor`) rendered inline on this same page — the block drum is **not** deferred to the follow-on editor route. On success, navigates into the full editor (`/practitioner/content/{Id}`) to continue with SEO fields and publish lifecycle.

> Same #1867 rebuild caveat as `/practitioner/content` — this documents current behaviour, not the planned rebuild.
> **Corrected #6501** — this section previously described the page as "title + slug… navigates straight into the editor… to continue with blocks/SEO", which did not match `CreatePlatformContentPage.razor`: the component already renders `ContentBlockEditor` directly on this route (and saves any blocks via `UpdatePageAsync` immediately after `CreatePageAsync` succeeds), matching the reported screenshot. Pre-existing spec/code drift, unrelated to this task's own scope, corrected here rather than perpetuated.

## Component inventory

`EditForm`+`DataAnnotationsValidator` · `FlowForm`/`FlowField`/`FlowInput` (canon field family) · `ContentBlockEditor` (the block drum, rendered inline below the meta form — same component the `{Id}` editor uses) · the **shell** `FlowDock`, driven through `ShellDockState` (Закрити · Guide (disabled) · Створити) — the page draws no dock of its own (#5122).

## Behaviour

Title is a `FlowInput` inside one `FlowForm`. Typing the title auto-populates the slug (kebab-cased) until the user manually edits the slug field, after which auto-derivation stops (`_slugManuallyEdited`).

**Derivation now transliterates Cyrillic (#6501, found during live verification of this task, fixed alongside it).** The pre-existing `ToSlug` was a bare `[^a-z0-9]+` strip — every character of an all-Cyrillic Назва fails that pattern, so the "auto-generated via transliteration" behaviour the task's own owner report assumed was, for a Ukrainian-only title, silently deriving an **empty** slug (and, before #6501, presenting an empty always-visible field with no clue why). This task's own hint text ("the link will appear once you type a title") made the gap newly visible and newly misleading — a Cyrillic title now types into Назва and the hint keeps claiming the link hasn't appeared yet, forever. `DeriveSlug` now calls `FlowOS.Web.LearningPaths.LearningPathSlugs.Derive`, the same Cyrillic-to-Latin table `CreateLearningPathPage` already uses for the identical derive-a-slug-from-a-title job (that file's own header explains why it's a copy of `PractitionerSlug.Derive`'s table rather than a cross-module reference) — reused here rather than a third copy of the same map. Verified live: «Про мою практику йоги» → `pro-moiu-praktyku-iohy`.

**Slug field — hidden by default, manual-override toggle (#6501).** Owner report (screenshot of this route, 2026-09-28): the Адреса/slug field sat always-visible beside Назва, competing with it, when the auto-derived value is correct for the large majority of titles. Same shape as `CreateSlotPage`'s «змінити вручну» End-time override (component-canon §4a, #5844) — a computed-value hint line plus a `.flow-btn-link` (app.css) toggle, not a bordered/boxed control: the always-visible `FlowLineField` is replaced by a `Посилання: {slug}` hint (or a muted "the link will appear once you type a title" placeholder before any title is typed) followed inline by a **«редагувати посилання»** link-button. Tapping it swaps the hint for the real `FlowLineField`, next to a second link-button, **«автоматично»**, that reverses the toggle — mirroring `DisableManualEndOverride`, turning it back off (`DisableSlugOverride`) hands the value back to derivation immediately, discarding whatever the manual edit held, rather than leaving a stale manually-typed value behind a hint that no longer shows it. Editing the revealed field still drives the existing `OnSlugEdited`/`_slugManuallyEdited` tracking unchanged — DeriveSlug already writes `_model.Slug` directly (not through the field's own `@bind-Value:after`), so it keeps deriving silently while the hint is showing and stops the moment the user's own edit fires `OnSlugEdited`, exactly as it did when the field was always visible.

**Scope decision (#6501): this route only.** The sibling `/practitioner/content/{Id}` editor (`../[Id]/spec.md`) already has a *materially different* slug UX for an existing, possibly-already-public slug — a live "public URL will change" warning plus an explicit acknowledgement checkbox (`_slugChanged`/`_slugChangeAcknowledged`) — which this task does not touch. The tenant-admin equivalent (`/admin/content/new`, `CreateContentPage.razor`) has **no slug auto-derivation at all** (its `FlowLineField` for Slug carries no `DeriveSlug`-equivalent `@bind-Value:after`), so the reported problem — an auto-generated value the user rarely needs to touch — does not exist there in the same shape; collapsing an already-manual, always-blank-until-typed field would hide required input with nothing useful to show in its place. Left as a follow-up if the owner wants the admin route to gain auto-derivation first.

The create action is the shell dock's primary key, not an in-form submit button. A `DockKey` is a click handler, so the dock path does **not** go through `EditForm.OnValidSubmit` at all: the page holds its own `EditContext`, calls `Validate()` itself, and then calls `CreateAsync` directly — anything added to `OnValidSubmit` would silently never run on the path users actually take. `OnValidSubmit` survives for **implicit submission only** (Enter in a field), which needs a submit button inside the form; a visually-hidden one keeps that working now that the dock key lives outside it. The dock path also carries what a form submit gave for free: a re-entrancy guard and an explicit `StateHasChanged`, because a dock key fires outside this component's event context and nothing re-renders it otherwise (#5122); a caught `InvalidOperationException` is localized via `DomainErrorLocalizer` and shown inline; any other exception falls back to a generic message.

## Live preview card from 1024 px (D52-M2, #9665 layer 5)

The form is column 760 plus a reduced preview of the page at its right (an `aside` of the editor shell, `.ch-preview`; content `ContentPagePreview`, 360–420 px); below 1024 px there is no card. The card shows the page's name (grey «Нова сторінка» until typed), its address as `…/<slug>` (the owner part of the public path is elided: `/pages/<studio>/<slug>` for a space, `/p/<profile>/pages/<slug>` for a practitioner), the first three blocks that have something in them — a heading as a bold line, a text block as its first words without Markdown marks, a CTA as its label, a media block as its type in grey — and the note «Так сторінка виглядатиме на публічному сайті.» It is a preview of the CONTENT, not a rendering of the public template: no board draws the page itself. It follows every edit, including block edits (`ContentBlockEditor.BlocksChanged`). The Forbidden state has no card.

## Foot from 1024 px (D52-K1, #9682)

The editor's keys («Закрити» · «Створити») are the foot of the shell, and from 1024 px they follow K1 like every create form: «Закрити» (the first key) with its circle at the left edge of the form column, the main key «Створити» at the right edge — not on equal cells across the shell. There is no «Довідка» key: the disabled «coming soon» placeholder that stood between them was removed by the owner's decision (#9682). The edges are those of the fields (the meta form insets them by 16 px); the foot drops the panel's side padding. The shell is not a `FlowCreatePanel`, so the rule is stated in `CreatePlatformContentPage.razor.css` (the same one `app.css` holds for `.flow-create-view > .fpa`). The edit twin draws its keys in the dock and has no foot of this kind.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| forbidden (actor unresolved) | In-page `flow-state-panel` "Access unavailable", same soft-state pattern as the list page |
| validation failure | Per-field inline error under Title (always visible) and Slug (once revealed — see *Behaviour*); form stays editable |
| mutation failure (domain) | `flow-inline-message-error` above the submit button, localized |
| mutation in-flight | The shell dock's primary key relabels to "Creating…" and disables (`DockKey.Enabled`) |
| mutation success | Navigates directly to the new page's editor — no distinct success state on this page |

## Discrepancies / backlog

- Already uses the canon field family (`FlowForm`/`FlowField`/`FlowInput`) — this page is closer to the ratified §2 field language than most of the facet; no gap found here.
- ~~Generic catch-all error message ("An unexpected error occurred.") is in English while the rest of the facet's copy is Ukrainian.~~ **STALE (canon-rot sweep #2449)** — `CreatePlatformContentPage.razor:147` resolves it through `Shared["Common.UnexpectedError"]`, whose uk value is «Сталася неочікувана помилка. Спробуйте ще раз.» (`SharedResource.uk.resx`). It is localized like the rest of the facet.
- **Slug's own `Required` validation error has no rendered surface while the row is collapsed (#6501).** In practice this cannot be reached standalone — `DeriveSlug` populates `_model.Slug` the instant Title holds text, so a bare Slug failure only occurs together with Title's own (always-visible) required error, which already stops the user before they would ever reach a Slug-only failure. Noted rather than engineered around, since surfacing a validation message for a field the user has not been shown would be a stranger UX than the gap it closes.
