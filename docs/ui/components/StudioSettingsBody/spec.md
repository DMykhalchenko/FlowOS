# StudioSettingsBody — spec

| field | value |
|---|---|
| **Type** | `StudioSettingsBody` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/Settings/StudioSettingsBody.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §1 (lines, not boxes) · §1.3 (perspective & lines, not cards) · §2 (line field / chips / switch) · §4 (status, grouped actions) · §4a (editing surface — settings) |
| **Vocabulary** | Settings *(drum-cell body — the «Студія» category detail)* |
| **Related page** | [`../../pages/admin/settings/studio/spec.md`](../../pages/admin/settings/studio/spec.md) (`/admin/settings/studio` deep-link fallback host) |
| **Primitives** | [`FlowLineField`](../FlowLineField/spec.md) · [`DisciplineMultiSelect`](../DisciplineMultiSelect/spec.md) · Switch (§2) |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Issue** | #1976 (forms canon-alignment — Tier A first target) · parent #1612 |
| **Status** | **shipped** — the realignment this spec proposed landed in #1982 (Tier A) and was refined by #2186. Corrected 2026-07-11 (#2453 / canon-rot sweep #2449): until then this spec still read as a *pre-implementation proposal* and asked an implementer to delete code that no longer exists. |

The **studio business-profile settings body**: the controls-only detail rendered inside the §4a settings surface when the **«Студія»** category is active (and the `/admin/settings/studio` deep-link fallback). It **is** the flat / line canon today (`FlowLineField` + a line select + `DisciplineMultiSelect` (Dropdown mode) + a `role="switch"` provider row + section subtitles + per-field inline errors). This spec originally *proposed* that realignment away from a puffy-panel + boxed-input shape; the realignment shipped (#1982, refined #2186), and the prose below is kept only where it still describes the live component. **The «current non-canon elements to remove» list this spec used to carry is retired** — every element on it (`.flow-panel` cards, boxed `FlowField`, the raw checkbox grid, `flow-warning-list`, full-width stacked action buttons, the `flow-badge` provider pill, the single top-of-form validation banner, inline hint paragraphs) has **zero hits** in the component today, and its line numbers referred to a file that no longer exists at that size. Following it would have sent an implementer to delete code that is not there.

**Scope of this spec:** the visual/structural realignment only. The field set, the load/save clients (`IStudioSettingsClient`, `IDisciplineTaxonomyReader`, `IAuthenticationSchemeProvider`), the tenant resolution, and the domain error keys are **preserved** — nothing about *what* is edited changes, only *how* it is presented.

## Discrepancies / backlog

- ~~**Multiple independent saves vs one dock «Зберегти»**~~ — **DECIDED: independent saves. Every row commits itself (#2648).**

  This line used to read «decided in code: one `ShellDockState` dock (`OnSave: SaveAllAsync`)», and **that is how the bug survived**: the page canon (#2132) retired the dock from settings entirely, and this component spec ratified it anyway. Two canons, disagreeing — and the code obeyed the wrong one, for as long as nobody read both. A spec that contradicts the surface it lives on is not documentation; it is an argument the implementer cannot see.

  There is **no dock**. `ShellDockState` is not entered here. A text row saves on the change that leaves it, the timezone on selection, a discipline on toggle — the same instant-apply law the provider switches on this very body already followed.

- ~~**Providers: Switch vs enable/disable button**~~ — **decided in code**: instant-apply `role="switch"` rows, no confirm step. They were always the model the rest of the body should have followed.

- **EVERY write here has a net, not just the one #2708 remembered (#2715).** `SaveInfoAsync` went through `DomainAction`; `SaveDisciplinesAsync` had **no catch at all**, and `SetProviderAsync` had a `try/finally` with **no `catch`** — which is not protection, it resets the busy flag and lets the throw fly on. `SetDisciplinesWelcomedHandler` throws `place.discipline_unknown`, and this body **re-sends the whole selected set on every toggle**, so a discipline that was valid when the studio saved it and has since left the taxonomy took the page down on the next chip tapped. All three writes are netted now, and the rejection lands in the group-level `.ssb-msg--save`.

- **A rejection is shown, never crashed on — and the words are not this body's (#2708).** The save runs through `DomainAction`, the circuit's twin of `DomainProblemDetailsMiddleware`: it catches **every** domain code and localizes it with `DomainErrorLocalizer`, the same vocabulary the HTTP path has always used. Three codes are named here **only because each belongs to a different field** (phone, GBP url, timezone) and a rejection must land next to the input that caused it; everything else — today's rules and next month's — lands in the group-level message. This body does not invent its own error strings: #2648 added a duplicate resx entry for the phone before noticing the translated sentence already existed in the localizer, which is exactly the drift the shared net prevents.
- **«Disciplines welcomed» semantics** (a studio's welcomed set vs a practitioner's own disciplines) — still an open **product** question, not a code one.
- ~~**Crashes the whole page for a Host**~~ **FIXED (#2453).** `OnParametersSetAsync` → `LoadAsync` → `IStudioSettingsClient.GetAsync` ran concurrently with `/admin/settings`' own hard-gate query on the **same circuit-scoped EF DbContext**, and EF refuses two live operations on one context — so the page rendered «Something went wrong» for every Host, 100% of the time. The page now resolves the gate before mounting any body, and this component guards against re-entrant loads. **The hazard itself is not gone** — nothing stops two components sharing the circuit's DbContext; see #2454. Worth recording where this was found: a screenshot pass during the canon audit, not a grep — the markup and the specs both looked fine.

## Fields preserved (what the body carries)

The body carries controls and the subtitle that explains each section (#2648 — the Guide panel is retired). Every current field survives, regrouped as flat line-rows under quiet tonal section labels:

| Section (tonal hairline + label) | Fields | Control (canon §2) |
|---|---|---|
| **Completeness** | NAP missing-fields signal (Name / Street / City / Phone) | Status line — dot + text (§4), not a panel |
| **Логотип** (#4086) | The studio's brand mark — upload / replace / remove | **`FlowUpload`** (`CropShape.Square`, `TriggerContent` = the mark itself) + a text «Прибрати» affordance |
| **Галерея** (#5501) | The studio's own curated front-door photos — up to 12, one designated default | **`Gallery`** (`Editable="true"`, same own-mode drum `ProfileGalleryEditBody` uses) |
| **Business info** | Street address *(+ Places suggestions, #3519)* · City *(2-col row, + Places suggestions, locality-only, #3886)* · Phone (`tel`) · Timezone (`select`) | `FlowLineField` line-rows (city = `PlaceSuggestField`, #3886); Timezone = line **Select** (line + chevron, no box) |
| **Google Business Profile** | GBP URL (`url`) | `FlowLineField` line-row |
| **Booking cancellation** (#5621) | How many hours before a class start a client can still cancel their booking — one value per studio, no per-class-type or per-slot override. Default 4h. Applies to bookings already made, not only new ones — `Booking.Cancel` computes its deadline from the slot's own start time at the moment of cancellation, so there is no stored policy snapshot for a changed setting to leave stale. | `FlowLineField` line-row (numeric, own commit — not part of the business-info bundle) |
| **Соцмережі** (#5499) | The studio's own accounts elsewhere — one `url` line-row per network, in `SocialNetwork`'s canon order (`Instagram · Telegram · Facebook · TikTok · YouTube · Viber · Сайт`, same shared value object as `PractitionerProfile.SocialLinks` (#5514)). A row takes a handle (`@syntez`) or a full link and normalizes at the write; Viber and Сайт take a link only. An emptied row clears that network. Each row commits itself on the change that leaves it (§4a instant-apply, same as every other field on this body) — there is no batch here, unlike the practitioner editor's dock form, because this tab has no dock to batch into (#2648). A per-row refusal shows inline under that row (`ssb-field--err`), never in the group message: which network is wrong is the only thing the Host needs. | `FlowLineField` line-row, one per network |
| **Disciplines welcomed** | Multi-select of taxonomy disciplines the *space* welcomes, grouped by element | `DisciplineMultiSelect` (Dropdown mode) (flat chip wrap, element-colour signal, **no box, no checkbox grid**) |
| **Sign-in providers** | Google / Facebook enable-disable (each rendered only when its auth scheme is configured server-side) | **`AssistRow`** (§6a) — icon avatar · provider title · Enabled/Disabled detail · canon **Switch** (§2) as the trailing control |
| **Публічний календарний фід** (#4406) | Public iCal subscribe feed for the studio's published sessions — enable/regenerate/disable | One tonal-hairline group, the twin of the Telegram/Payments connect-disconnect shape (`docs/ui/pages/admin/settings/spec.md`, "one tonal-hairline group per provider") |

**Публічний календарний фід (#4406)** — wraps `PublicCalendarFeedSettingsBody` (shared with the practitioner instance, same convention as `PaymentsSettingsBody`'s `Tenant` param: set here, null on `/practitioner/settings`). Studio instance is Host-only (this whole page already is — no new policy). **Not connected:** the group renders its header + a one-line intro (what subscribing gives a viewer, per `ical-feed-blueprint.md` "Feed ownership") + one `AssistRow` (`calendar_month` icon · «Увімкнути публічний фід» title) whose trailing control is a text action, not a Switch — enabling here is not a toggle a viewer flips back and forth, it is an act that hands out a URL. **Connected:** status line-rows (`tsb-row`/`ps-row` shape) — Стан (Увімкнено), Посилання (the subscribe URL, truncated middle, monospace `<code>`) with a copy-icon inline action beside it — then two row-actions: **Оновити посилання** (regenerate) and **Вимкнути** (destructive). Regenerate is gated behind an inline warning line rendered above the action the instant it's pressed once (not a sheet — this is reversible by pressing it again, unlike Disable): «Наявні підписники отримають старі дані, доки не оновлять посилання вручну» (per the blueprint's rotation-invalidates-immediately rule) — a second press confirms. Disable is a destructive `flow-row-action` with no confirm sheet (§4a reserves the sheet for what repeating the action cannot undo — re-enabling issues a fresh token, which is one press, matching the Telegram Disconnect/`AssistRow` precedent, not a new pattern). The raw token is never shown standalone, only embedded in the full subscribe URL — nothing here ever renders `FeedTokenValue.Value` alone the way `PaymentsSettingsBody` never renders `ProviderCredential.CipherText` (INV-INT-007/008/009 mirror INV-PAY-010's shape: the DTO the body reads from carries no bare-token field, only the composed URL).

## API

Self-contained — no presentational parameters. State is loaded/saved internally.

| Parameter | Type | Purpose |
|---|---|---|
| `AuthenticationStateTask` | `[CascadingParameter] Task<AuthenticationState>?` | Resolves `TenantId` + actor (existing). |

No `RenderFragment` slots. The **drum** (category selector) is owned by the **shell**; the body renders inside the detail region only. **There is no contextual dock (#2648)** — settings has none (page-canon §5a), and this body's «Закрити · Guide · Зберегти» was the last one left on the page.

## Layout (canon §1.3 / §4a)

- **No `.flow-panel` cards.** Sections are separated by a **quiet tonal step + a single brush-stroke hairline** (`--line`, faded to the ends) with a small serif eyebrow label — never a raised rounded `--paper-1` plane per group (§1.3: "if you reach for a box, stop"). One flat column, not stacked cards.
- **Line fields, not boxed inputs.** Each text field is a `FlowLineField`: bottom line only, **floating label**, live grow-underline (`scaleX 0→1` from centre) on focus, input **≥ 16px** (no iOS auto-zoom), touch target ≥ 44px. Timezone is the line **Select** (line + chevron). **The Select's dropdown is a custom floating menu of canon-styled line-row items** (quiet tonal menu, hover/selected wash + ✓ on the active item) — **never a native `<select>`/`<option>`**, whose option list browsers render OS-default (unstyled). `FlowSelect` must render its own menu so the select-items carry canon styling.
- **Street address carries Places Autocomplete suggestions (#3519), and the field stays a line-field.** The suggestion list is an **accelerator, never a gate**: the row is a plain `FlowLineField` that saves the text it was given, and a studio whose address Google does not know saves it as free text exactly as before. There is no forced-select, no "pick from the list to continue", and no validation that the typed address resolve to a place.
  - **The menu is ours, not Google's.** Predictions render as `.ssb-opt` rows inside the same `.ssb-menu` the timezone select already uses (two-line: matched street, then locality) — the Maps JS API's own `.pac-container` dropdown is **never** attached. It appends itself to `document.body` with Google's stylesheet and would be the one unstyled OS-default control on a surface whose whole §2 law is that the *items* carry canon styling. Same reason the timezone select is not a native `<select>`; the reason has not changed just because the data now comes from Google.
  - **Selecting a suggestion fills three fields and saves once**: street, city, and the coordinate pair (`Latitude`/`Longitude`, new on `Tenant` — INV-TEN-004/005). The owner never sees or types a coordinate; it is a side effect of the choice, and no coordinate is ever shown as text.
  - **Typing over a chosen address clears its coordinates.** Once the text no longer describes the place the pin was captured for, stale coordinates are *worse* than none — they put the map and near-me search at an address the studio has stopped claiming, silently and with no way for the owner to see it. Free-text leaves coordinates null rather than guessing (#3519 AC), and editing away from a suggestion returns to that state.
  - **Attribution is required, not decorative — and it names whoever actually answered (#3529).** It sits as the menu's last row (`.ssb-menu-attr`): *Powered by Google* for the Google provider, *© Учасники OpenStreetMap* for Photon. Showing one provider's credit over another's data is a licensing misstatement, not a cosmetic slip, so the component derives it from the same switch that chose the backend rather than hardcoding a string.
  - **The provider is configurable, and the default needs no key (#3529).** `Geo:SuggestionProvider` selects the backend: **`photon`** (default — komoot's open-source geocoder over OpenStreetMap, no key, no account, no billing) or `google` (the Maps JS API, which additionally requires `GoogleMaps:BrowserApiKey`). Any other value switches the menu **off** rather than falling back — a typo must not silently send every keystroke to a service nobody chose. **Off, but no longer silent (#3534):** the value that was read is logged once (per distinct value, not once ever — a config corrected to a *second* wrong value would otherwise look fixed), because to the owner a typo and a deliberate switch-off are the same plain, working line-field. Nothing is shown to the owner; the log is for whoever is diagnosing. The provider decides three things and nothing else: which JS module is imported, which credit is rendered, and — **for `google` only** — which host the CSP opens. Every behaviour above is provider-independent by design.
- **The city row carries the same suggestion mechanism, LOCALITY-ONLY (#3886).** Extracted into a shared `PlaceSuggestField` component (`Components/Shared/PlaceSuggestField.razor`) — same JS modules, same provider switch, same "accelerator, never a gate" rule — but narrower than the street row: a city field has no house-number component, so a chosen suggestion applies **only** the resolved locality text. It never touches `Latitude`/`Longitude` or the street field; those stay owned exclusively by the street row's own selection. Any edit to the city (typed or picked) still clears stale coordinates, same as before #3886 — the coordinate pair describes the street pin, and a city that no longer matches it is exactly the "typing over a chosen address" case above. The street row itself is untouched by this extraction — it keeps its own hardened implementation (two-field + coordinate fill) rather than being rebuilt on the shared component.

  - **Since #3537 the default path runs SERVER-side.** `geo-suggest.js` calls our own `/geo/suggest` (authenticated, rate-limited per user, 6 h cache — **tenant-scoped until #4081**, when the third call site turned out to be a student, who holds no tenant claim and was therefore refused; the rate limit was always the per-user one, so the tenant claim was never the abuse control it read as); the browser makes **no** request to any geocoder, and the CSP opens **no** geocoder host at all — the `connect-src` entry #3529 added was removed, not left unused. `google` still runs in the browser, because its path is the Maps JS SDK executing in our origin and cannot be proxied without a server-side Places key that DEC-074 declined to buy; it therefore remains the only provider that widens the policy. What the component sees is unchanged: the same three exports, the same shapes, the same credit rule.
  - **A provider that cannot start costs the menu, never the surface (#3529).** A failed module import — a CSP that was never told about the provider, a 404, a dropped circuit — is swallowed and the row stays a working plain line-field. Before this it escaped `OnAfterRenderAsync` and took the whole «Студія» tab down, including the text field that never needed JavaScript. The catch is deliberately untyped: naming a list of exception types is precisely what killed this surface once already (#2708).
  - **The public Photon instance is fair-use, not an SLA.** `Geo:Photon:BaseUrl` is configurable so moving to a self-hosted or paid instance is a config change, not a code change. Since #3537 it is read server-side only and never reaches the browser — and because repeats are served from cache, the fair-use budget is now one quota we spend rather than one each visitor's browser spends independently.
  - The embedded **map** on the public studio page keeps its own separate gate — it is still `GoogleMaps:BrowserApiKey` and still `frame-src` only (#3518). A key set for the map does **not** authorise a Google script for the suggestions.
- **Логотип = a `FlowUpload` whose trigger IS the mark (#4086).** The row shows the studio's logo at
  56px — the size it renders at on both public surfaces, so what the owner sees here is what a visitor
  sees — or the generated initial disc when none is set, and pressing it opens the picker. This is
  `Profile.razor`'s avatar pattern (`TriggerContent` + `CropShape.Square` + `OnCropped`), reused rather
  than re-derived: it is the one place in the product where an image control's trigger is the image, and
  #2933 already paid for the two traps a hand-rolled copy re-derives (`InputFile`'s non-working
  `disabled`, and the crop the round mask makes mandatory).
  - **Square crop, round mask, `contain` fit.** The bytes stay square so the asset survives being shown
    unmasked later; the mark is fitted, never cropped to fill — a logo carries its own margins and
    `cover` would cut it. This is the one image on the surface that is authored artwork rather than a
    photograph, and it is the reason the hall photo's `CropShape.Wide` is not what this row uses.
  - **Removal is a quiet text affordance beside the mark, not a destructive button** — it returns the
    studio to the initial disc, which is a complete public rendering and not a hole. Rendered only when
    a logo is set. No confirmation step: §4a reserves the consequential-action sheet for what cannot be
    undone by repeating the action, and re-uploading is one press away.
  - **Instant-apply, like every other row here (§5a).** The upload commits on the crop's confirm; there
    is no dock and nothing to press afterwards. Success reuses the same **«Збережено»** confirmation the
    text rows show (#2943) — a row that changes an image with no acknowledgement reads as "nothing
    happened" for exactly the reason a text row did.
  - **Rejections land under the row**, through the same `DomainAction` net as every other write here
    (#2715): `tenant.logo_ref_required` for an empty ref, plus `FlowUpload`'s own `OnTooLarge` /
    `OnUnsupported` which are **not** domain codes and carry this surface's own localized copy.
- **Галерея = the shared `Gallery` component in own-mode (#5501)**, the same drum
  `ProfileGalleryEditBody` (Practitioner's «Профіль») already runs: up to 12 photos, add via
  `FlowUpload` (`CropShape.Free` — a gallery photo is whatever the studio framed, unlike the logo's
  forced square), remove per-tile, and one designated **default** (the ◆/◇ chip) — the tile the public
  drum opens centred on. Instant-apply, no dock: each add/remove/default-toggle commits on its own
  press, same as every other row on this body, and success/failure reuse this body's own
  «Збережено»/`.ssb-msg` vocabulary rather than `ProfileGalleryEditBody`'s standalone-page banner.
  Additive to the front door's per-hall photos (`docs/ui/pages/s/[Slug]/spec.md` → Gallery), not a
  replacement — a studio that photographed its rooms keeps those images and gains this curation on top.
- **Completeness = a status line** (§4): `--take` dot + «Все заповнено» when complete; `--ouchre` dot + text + a quiet list of the remaining fields when not. No подложка, no `.flow-panel`, no `flow-warning-list` box.
- **Disciplines welcomed = `DisciplineMultiSelect` (Dropdown mode)** (§2): a flat, logically-ordered chip wrap; each selected discipline tones in **its element colour** (`--wood/--fire/--earth/--metal/--water`) — colour is the only signal, the element is never labelled. Replaces the raw `<fieldset>` + `<input type="checkbox">` grid.
- **Providers = `AssistRow` rows** (§6a): each provider is an inline-action row on the shared row-law — icon avatar (`link`) · provider title · Enabled/Disabled detail line · a canon **Switch** as the **trailing** affordance (track tone `--paper-deep` off / `--take-lo` on; knob `--sumi-4 → --take`), replacing the chevron. Instant-apply. No enabled/disabled **pill badge** (status is colour + text, never a filled pill), no destructive full-width button.
- **There is no page-level action at all (#2648).** Each row IS its own action — settings saves inline (§5a). No dock, no **Зберегти**, no **Закрити**, and still **no stack of full-width `flow-form-actions` buttons**: the reason the body has no button row is that it needs none, not that its buttons live somewhere else.
- **Section subtitles, not a Guide panel (#2648).** The help text — timezone, GBP, disciplines — sits as a `.ssb-grp-sub` line under the head of the section it explains. It used to be hidden behind the dock's **Guide** key as a `--paper-2` strip; that key is gone with the dock, and help you must know to summon is help most people never read. A subtitle is the surface's own line-row law (title · subtitle), so nothing new was invented to hold it.

## Placement in the §4a settings surface

The body is the **detail of one drum cell**. The shell renders: the **category drum** on top (…· Безпека · Роль і студії · **Студія** · …, active cell centred, neighbours displaced + dimmed, wrap-around ±1) → **this body** below. **There is no dock beneath it (#2648)** — settings has none. This body must **not** render a page title, a header, or the drum — those belong to the shell. (Sub-sections within the body are hairline groups, not sub-drum cells; if the studio form grows, the drum — not this body — sub-blocks it.)

## Validation (§4a)

Per-field, **inline**: the erroring line-field shows its line + floating label in `--err` plus a message directly below it. The two current business-logic errors map to their own fields:

- `tenant.invalid_gbp_url` → inline on the **GBP URL** line-field.
- `tenant.invalid_timezone` → inline on the **Timezone** select.

This replaces the single top-of-form `flow-inline-message` banner that covered the whole section. **A rejection the surface cannot attribute to one field** (an unknown domain code) renders as `.ssb-msg--save` above the group — it belongs to the group, not to whichever input happened to be touched last (#2648).

**Save success is a quiet confirmation, not silence (#2943 — reverses the earlier "silence is the only signal" decision).** The owner reported on staging that a row that saves itself with *no* acknowledgement reads as «nothing saved / no way to save» — the absence of a `Зберегти` button and the absence of any "saved" signal compound into "did anything happen?". After a successful commit the group shows a brief **«Збережено»** using the shared `flow-inline-message flow-inline-message-success` affordance (the same one `PaymentsSettingsBody` already uses — one settings vocabulary, not a per-row invention), cleared at the start of the next save. This is **not** a return of the submit dock (§5a still forbids it): it reports a save that *already happened* on the change that left the row, it does not trigger one.

**Save-model reconciliation vs the edit-hall sheet (#2942, DoD of #2943).** The apparent inconsistency — this settings body auto-saves per row while `VenuesPage`'s edit-hall `.ven-sheet` (#2942) has an explicit «Зберегти» — is **by archetype, not a defect to unify away**: a **settings category** is §5a (a ring of inline-saving line-rows, no dock, each row commits itself — now with the quiet «Збережено» above), whereas an **edit FORM** is §4a (a create/edit surface that batches its fields and submits via a bottom action-dock). Two archetypes, one rule each; the fix for #2943 is the missing *legibility* of the auto-save, never converting either surface to the other's model.

## States

`loading` · `forbidden` · `default` · `field validation error` · `mutation pending` · `mutation success/failure` — all preserved from the current body.

- **Loading:** quiet line-skeletons that reserve the final row dimensions (zero layout shift) — upgrade from the current plain «Loading…» text (existing gap, page-spec §Required states).
- **Forbidden:** the access-unavailable message as a centred line block (tone, no `.flow-panel`).
- **Mutation pending:** provider Switches disable individually while toggling. Text rows have no pending state — they commit on the change that leaves them, and there is no key to disable (#2648).

## Composition

- **Composes:** `FlowLineField` (text/tel/url/select rows), `Gallery` (own-mode, #5501), `DisciplineMultiSelect` (Dropdown mode) (disciplines welcomed), Switch (§2, providers), status line (§4).
- **Composed by:** the §4a settings shell (the «Студія» drum cell), and the `/admin/settings/studio` deep-link fallback page.

## Discrepancies / backlog — current non-canon elements to remove (follow-up code PR)

Itemized against `StudioSettingsBody.razor` (current, 374 lines). These are what the code PR deletes:

- **`.flow-panel` puffy cards — remove all.** `StudioSettingsBody.razor:18` (forbidden/state panel), `:34` (Completeness), `:55` (Business info), `:88` (Google Business Profile), `:101` (Disciplines welcomed), `:140` (Sign-in providers). Replace with flat tonal-hairline section groups (§1.3).
- **Boxed `FlowField` → `FlowInput` / `FlowSelect`** (`:57`–`:97`) — replace with `FlowLineField` line-rows (bottom line, floating label, ≥16px). `FlowInput`/`FlowField` are the pre-canon boxed pair (`FlowInput` overlap tracked in [FlowLineField](../FlowLineField/spec.md) discrepancies, #1882).
- **Raw checkbox grid** (`:110`–`:121`, `<fieldset class="flow-fieldset-group">` + `<input type="checkbox">` + `flow-checkbox-label`) → `DisciplineMultiSelect` (Dropdown mode) (multi-select, element-colour signal, §2).
- **`flow-warning-list` completeness box** (`:46`–`:52`) → a status line (dot + text, §4).
- **Full-width / stacked action buttons** (`flow-form-actions` — «Save disciplines» + «Save studio settings», and the provider enable/disable buttons) → **gone entirely**: every row saves itself and providers are Switches (#2648). They were replaced by a dock in #1982, and the dock is retired too. (Forbidden: full-width single-action buttons, §4.)
- **Provider enabled/disabled `flow-badge` pill** (`:149`) → status is colour + text/dot, no filled pill (§4).
- **Single top-of-form validation banner** (`:29`–`:32`, `flow-inline-message`) → per-field inline validation (§4a).
- **Inline hint paragraphs** (`:83` timezone help, `:90` GBP intro, `:103` disciplines intro) → Guide panel (§4a — detail carries only controls).

## Open questions — flag for owner review

1. **Multiple independent saves vs one dock Зберегти.** The current body has **three** independent persistence actions: business-info+GBP save, a *separate* disciplines save, and provider toggles that persist immediately. The §4a dock exposes **one** Зберегти. Recommended: unify business-info + GBP + disciplines under the single dock Зберегти (persist all dirty sections together), and keep providers as **instant-apply Switches** (no save press). Needs owner ratification — an alternative is per-section save affordances, which §4a discourages.
2. **Providers: Switch vs enable/disable button.** Recommended canon control is the §2 **Switch** (instant-apply). The current destructive-styled enable/disable **button** implies a deliberate press. Confirm instant-apply is acceptable for enabling a sign-in provider (a security-adjacent toggle) or whether it should keep a confirm step (§4a consequential-action bottom-sheet).
3. **«Disciplines welcomed» is a distinct concept from a practitioner's own disciplines.** It selects what the *space* welcomes (practitioner-space matching), not a person's practice. `DisciplineMultiSelect` is the right *control*, but confirm the element-colour-only signal reads correctly for a "space welcomes" semantic (no per-chip label beyond the discipline name). Sibling route `/admin/settings/disciplines` now shares the same `DisciplineMultiSelect` component for the practitioner's own set (FlowOS#4104) — the component-track reconciliation this note used to flag is done; only the product-level naming-collision question above remains.
