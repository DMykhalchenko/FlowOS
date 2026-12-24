# StudioSettingsBody — spec

| field | value |
|---|---|
| **Type** | `StudioSettingsBody` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/Settings/StudioSettingsBody.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §1 (lines, not boxes) · §1.3 (perspective & lines, not cards) · §2 (line field / chips / switch) · §4 (status, grouped actions) · §4a (editing surface — settings) |
| **Vocabulary** | Settings *(drum-cell body — the «Студія» category detail)* |
| **Related page** | [`../../pages/admin/settings/studio/spec.md`](../../pages/admin/settings/studio/spec.md) (`/admin/settings/studio` deep-link fallback host) |
| **Primitives** | [`FlowLineField`](../FlowLineField/spec.md) · [`AddressMapPicker`](../AddressMapPicker/spec.md) · [`SocialLinks`](../SocialLinks/spec.md) · Switch (§2) |
| **Board** | `canvas/SpacePage.html`, `canvas/Policies.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Issue** | #1976 (forms canon-alignment — Tier A first target) · parent #1612 |
| **Status** | **#7060 (epic #6941, T-I) re-orders and trims this body — see *«Профіль простору» rebuild (#7060)* below; where it contradicts a bullet further down, the #7060 section wins.** Earlier: **shipped** — the realignment this spec proposed landed in #1982 (Tier A) and was refined by #2186. Corrected 2026-07-11 (#2453 / canon-rot sweep #2449): until then this spec still read as a *pre-implementation proposal* and asked an implementer to delete code that no longer exists. |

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

The body carries controls only — no subtitle or help caption under a field (#2648 retired the Guide panel; #7060 / page-canon §5b rule 2 retired the subtitles that replaced it). Every current field survives, regrouped as flat line-rows under quiet tonal section labels:

| Section (tonal hairline + label) | Fields | Control (canon §2) |
|---|---|---|
| **Логотип** (#4086) | The studio's brand mark — upload / replace / remove | **`FlowUpload`** (`CropShape.Square`, `TriggerContent` = the mark itself) + a text «Прибрати» affordance |
| **Про простір** (#5447) | The studio's description for the public front door | `FlowTextarea`, label «Опис» (not the heading's own word — §5b rule 1) |
| **Галерея** (#5501, #7444, D52-P7) | The studio's own curated front-door photos — up to 12, **an ordered list whose FIRST photo is the cover** (DEC-177; there is no separate default) | **One row «Галерея  5 з 12 ›»** under the accent block that opens **`SpaceGallerySheet`** (a sheet; a panel from 1024; boards `SpaceEditGallery`, `DeskSpaceEditGallery`): `GalleryTileGrid`, «Додати» tile with the limit hint, drag / arrow keys, × «Прибрати», ★ on the first. A removal and the order are staged and written by «Зберегти»; a new photo is written when its crop is confirmed (the first one is framed 16:9, the rest freely). No row «Обкладинка» and no inline section. |
| **Місцезнаходження** (#7060, D52-P8) | **«Адреса»** — one row that opens `SpaceAddressSheet` (street, «Уточнення», city; Places suggestions #3519 and a trailing map pin live in the sheet) · Timezone | Row `.ssb-prof-row` (title «Адреса», second line «вулиця · уточнення»); the sheet = `SpaceFieldSheet` with three `FlowLineField`s, the street one with a `Trailing` `AddressMapPicker` (`IconOnly`); Timezone = line **Select** (line + chevron, no box). Street, city, clarification and pin are ONE value, one `ChangeAddressAsync` (one command, one transaction) written by «Зберегти» |
| **Контакти** (#7060) | Phone (`tel`) · Google Business link (`url`) | `FlowLineField` line-rows; the heading names the group, the labels name the roles («Телефон», «Google Business») |
| **Соцмережі** (#5499) | The studio's own accounts elsewhere — one `url` line-row per network, now rendered by the shared **`SocialLinks`** component (#7051 — brand keys + the one open editor; validation before the commit, copy on a set network; see [`SocialLinks/spec.md`](../SocialLinks/spec.md)). Same canon order, same value object as `PractitionerProfile.SocialLinks` (#5514). Each change commits itself; a refusal the backend adds later reverts the row and lands in the group-level message. | **`SocialLinks`** |
| **Sign-in providers** | Google / Facebook enable-disable (each rendered only when its auth scheme is configured server-side) | **`AssistRow`** (§6a) — icon avatar · provider title · Enabled/Disabled detail · canon **Switch** (§2) as the trailing control |
| **Публікація власних подій** (#4406, #7060) | Public iCal subscribe feed for the studio's published sessions — enable/regenerate/disable. **Framed as publishing the studio's own events** (heading + the one Detail line on the not-connected row), not as a calendar file format | One tonal-hairline group, the twin of the Telegram/Payments connect-disconnect shape |

**Публікація власних подій (#4406, #7060)** — wraps `PublicCalendarFeedSettingsBody` (shared with the practitioner instance, same convention as `PaymentsSettingsBody`'s `Tenant` param: set here, null on `/practitioner/settings`). Studio instance is Host-only (this whole page already is — no new policy). **Not connected:** the group renders its header + a one-line intro (what subscribing gives a viewer, per `ical-feed-blueprint.md` "Feed ownership") + one `AssistRow` (`calendar_month` icon · «Увімкнути публічний фід» title) whose trailing control is a text action, not a Switch — enabling here is not a toggle a viewer flips back and forth, it is an act that hands out a URL. **Connected:** status line-rows (`tsb-row`/`ps-row` shape) — Стан (Увімкнено), Посилання (the subscribe URL, truncated middle, monospace `<code>`) with a copy-icon inline action beside it — then two row-actions: **Оновити посилання** (regenerate) and **Вимкнути** (destructive). Regenerate is gated behind an inline warning line rendered above the action the instant it's pressed once (not a sheet — this is reversible by pressing it again, unlike Disable): «Наявні підписники отримають старі дані, доки не оновлять посилання вручну» (per the blueprint's rotation-invalidates-immediately rule) — a second press confirms. Disable is a destructive `flow-row-action` with no confirm sheet (§4a reserves the sheet for what repeating the action cannot undo — re-enabling issues a fresh token, which is one press, matching the Telegram Disconnect/`AssistRow` precedent, not a new pattern). The raw token is never shown standalone, only embedded in the full subscribe URL — nothing here ever renders `FeedTokenValue.Value` alone the way `PaymentsSettingsBody` never renders `ProviderCredential.CipherText` (INV-INT-007/008/009 mirror INV-PAY-010's shape: the DTO the body reads from carries no bare-token field, only the composed URL).


## «Профіль простору» rebuild (#7060, epic #6941 T-I — owner design review 2026-10-06)

Gated by #7050 (page-canon §5b) and #7051 (`SocialLinks`). Six changes, each the fix for something the owner saw:

1. **Order.** Identity first, then where and how to reach, then the rest: Логотип · Про простір · Галерея · **Місцезнаходження** · **Контакти** · Соцмережі · Вхід через провайдерів · Публікація власних подій. Phone, description, gallery and the Google Business link used to sit under «Інформація про бізнес» / as afterthoughts below the social rows; they are now groups of the same level as the logo. (Reading of «підняти … до рівня логотипа» — flagged as an open question in the PR.)
2. **ONE address — a row and a sheet (D52-P8, owner 09.11 20:00).** The address is one row «Адреса» («вулиця · уточнення» under the title) that opens `SpaceAddressSheet` (board `SpaceEditAddress`): «Вулиця і будинок» (suggestions + the trailing map pin), «Уточнення» (≤ `Tenant.MaxAddressNoteLength` = 60 characters, hint «Поверх, двір, вхід.») and «Місто, район» (`PlaceSuggestField`, locality-only). The single composed line «вулиця, місто» and its split-on-the-last-comma rule are **gone** — three fields say what the line used to guess.
   - **One value, one command.** Street, city, clarification and the pin are staged in the sheet and written by «Зберегти» in a single `IStudioSettingsClient.ChangeAddressAsync` → `ChangeStudioAddressCommand` → `Tenant.ChangeAddress` (one transaction, one `StudioSettingsUpdated`): there is never a state with a new street over an old clarification. «Зберегти» is dead until something changed; «Скасувати» throws the draft away. `UpdateStudioSettings` does not touch the clarification.
   - **Stored shape** (`StreetAddress`, `AddressLocality`, `AddressNote`, `Latitude`/`Longitude` on `Tenant`; INV-TEN-004/005 — a pin without a street is refused).
   - **Typed text still saves with no coordinates, and editing the street by hand still clears them** (#3519). A suggestion or a pin only FILLS the fields; nothing is written until «Зберегти». Blanking the street also blanks the city.
   - **The map pin is an accelerator, never a gate (#3519).** The trailing 44px `location-pin` icon on the street field opens the existing `AddressMapPicker` sheet (`docs/ui/components/AddressMapPicker/spec.md`). A confirmed point is kept together with a street; the street is proposed from the point only while the field is empty or still holds an earlier pick (typed text is never overwritten), and a point with no street at all is not kept — a note says what completes it.
   - **Provider off / unrecognised** (#3529/#3534): the street is a plain field and the pin still opens; an unrecognised `Geo:SuggestionProvider` logs once per distinct value when the sheet opens.
3. **`SocialLinks`** — already swapped in by #7051; this change only places it.
4. **Public feed = «Публікація власних подій».** The group is renamed and its not-connected row carries the single Detail line explaining that visitors can subscribe from their own calendar — kept as a Detail, not a paragraph, because enabling hands out a public URL (§5b rule 2's «choosing the row needs it» case). Same component on the practitioner's `public-feed` category, so both read alike.
5. **No help comments (§5b rule 2).** Every `.ssb-grp-sub` caption goes: logo help, timezone help, GBP intro, about intro + length hint, gallery intro. Rejections stay inline (§Validation); the «Збережено» confirmation stays (#2943 — it reports a commit, it does not explain a control). The about field's bound is no longer announced beside it; a value over the limit is refused by the domain (`tenant.about_too_long`) and the sentence naming the limit appears inline **under that field**, only then — a refusal, not a caption. Labels no longer repeat their group heading (rule 1): «Про простір» → «Опис», «Профіль Google Business» → heading «Контакти», label «Google Business».
6. **Disciplines are not edited here any more.** The «Дисципліни, які приймає простір» group is removed from this body; the welcomed set is edited in exactly one place, its own category «Простір → Дисципліни» (`docs/ui/pages/admin/settings/disciplines/spec.md`, `AdminDisciplinesSettingsBody`). Nothing about the gate changes: `AdminDisciplineGateState` and the `IStudioSettingsClient` get/set methods are untouched; this body simply stops being a second editor of the same data. (Retires the #2715 note's «SaveDisciplinesAsync» net together with the code it covered.)

## API

Self-contained — no presentational parameters. State is loaded/saved internally.

| Parameter | Type | Purpose |
|---|---|---|
| `AuthenticationStateTask` | `[CascadingParameter] Task<AuthenticationState>?` | Resolves `TenantId` + actor (existing). |

No `RenderFragment` slots. The **drum** (category selector) is owned by the **shell**; the body renders inside the detail region only. **There is no contextual dock (#2648)** — settings has none (page-canon §5a), and this body's «Закрити · Guide · Зберегти» was the last one left on the page.

## Layout (canon §1.3 / §4a)

- **No `.flow-panel` cards.** Sections are separated by **space and a small serif eyebrow label** — **no hairline after the heading** (#7088: the field underlines already draw a line per row, and a rule under each of eight headings doubled them) — never a raised rounded `--paper-1` plane per group (§1.3: "if you reach for a box, stop"). One flat column, not stacked cards.
- **Line fields, not boxed inputs.** Each text field is a `FlowLineField`: bottom line only, **floating label**, live grow-underline (`scaleX 0→1` from centre) on focus, input **≥ 16px** (no iOS auto-zoom), touch target ≥ 44px. Timezone is the line **Select** (line + chevron). **The Select's dropdown is a custom floating menu of canon-styled line-row items** (quiet tonal menu, hover/selected wash + ✓ on the active item) — **never a native `<select>`/`<option>`**, whose option list browsers render OS-default (unstyled). `FlowSelect` must render its own menu so the select-items carry canon styling.
- **The address field (street + city as ONE line since #7060) carries Places Autocomplete suggestions (#3519), and the field stays a line-field.** The suggestion list is an **accelerator, never a gate**: the row is a plain `FlowLineField` that saves the text it was given, and a studio whose address Google does not know saves it as free text exactly as before. There is no forced-select, no "pick from the list to continue", and no validation that the typed address resolve to a place.
  - **The menu is ours, not Google's.** Predictions render as `.ssb-opt` rows inside the same `.ssb-menu` the timezone select already uses (two-line: matched street, then locality) — the Maps JS API's own `.pac-container` dropdown is **never** attached. It appends itself to `document.body` with Google's stylesheet and would be the one unstyled OS-default control on a surface whose whole §2 law is that the *items* carry canon styling. Same reason the timezone select is not a native `<select>`; the reason has not changed just because the data now comes from Google.
  - **Selecting a suggestion fills three fields and saves once**: street, city, and the coordinate pair (`Latitude`/`Longitude`, new on `Tenant` — INV-TEN-004/005). The owner never sees or types a coordinate; it is a side effect of the choice, and no coordinate is ever shown as text.
  - **Typing over a chosen address clears its coordinates.** Once the text no longer describes the place the pin was captured for, stale coordinates are *worse* than none — they put the map and near-me search at an address the studio has stopped claiming, silently and with no way for the owner to see it. Free-text leaves coordinates null rather than guessing (#3519 AC), and editing away from a suggestion returns to that state.
  - **Attribution is required, not decorative — and it names whoever actually answered (#3529).** It sits as the menu's last row (`.ssb-menu-attr`): *Powered by Google* for the Google provider, *© Учасники OpenStreetMap* for Photon. Showing one provider's credit over another's data is a licensing misstatement, not a cosmetic slip, so the component derives it from the same switch that chose the backend rather than hardcoding a string.
  - **The provider is configurable, and the default needs no key (#3529).** `Geo:SuggestionProvider` selects the backend: **`photon`** (default — komoot's open-source geocoder over OpenStreetMap, no key, no account, no billing) or `google` (the Maps JS API, which additionally requires `GoogleMaps:BrowserApiKey`). Any other value switches the menu **off** rather than falling back — a typo must not silently send every keystroke to a service nobody chose. **Off, but no longer silent (#3534):** the value that was read is logged once (per distinct value, not once ever — a config corrected to a *second* wrong value would otherwise look fixed), because to the owner a typo and a deliberate switch-off are the same plain, working line-field. Nothing is shown to the owner; the log is for whoever is diagnosing. The provider decides three things and nothing else: which JS module is imported, which credit is rendered, and — **for `google` only** — which host the CSP opens. Every behaviour above is provider-independent by design.
- **RETIRED by #7060 — there is no separate city row any more.** (Was: the city row carries the same suggestion mechanism, LOCALITY-ONLY (#3886).) `PlaceSuggestField` stays as the shared component `PersonalInfoSettingsBody` uses; what follows describes it as it was: Extracted into a shared `PlaceSuggestField` component (`Components/Shared/PlaceSuggestField.razor`) — same JS modules, same provider switch, same "accelerator, never a gate" rule — but narrower than the street row: a city field has no house-number component, so a chosen suggestion applies **only** the resolved locality text. It never touches `Latitude`/`Longitude` or the street field; those stay owned exclusively by the street row's own selection. Any edit to the city (typed or picked) still clears stale coordinates, same as before #3886 — the coordinate pair describes the street pin, and a city that no longer matches it is exactly the "typing over a chosen address" case above. The street row itself is untouched by this extraction — it keeps its own hardened implementation (two-field + coordinate fill) rather than being rebuilt on the shared component.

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
- **Галерея = a row and a sheet (#7444, D52-P7(3), supersedes the inline own-mode `Gallery` section of #5501).** `SpaceGallerySheet` mirrors `ProfileGalleryEditBody` (the practitioner's gallery): the working copy of the order, removals staged, «Зберегти» writes removals then `ReorderGalleryAsync`; the first photo is the cover, so `StudioSettingsDto` carries no default ref and the front door reads `GalleryRefs[0]`. Additive to the front door's per-hall photos (`docs/ui/pages/s/[Slug]/spec.md` → Gallery), not a replacement.
- ~~**Completeness = a status line** (§4): `--take` dot + «Все заповнено» when complete; `--ouchre` dot + text + a quiet list of the remaining fields when not.~~ **REMOVED (#7160)** — see *Layout (#7160)*: no completeness banner. No подложка, no `.flow-panel`, no `flow-warning-list` box still holds.
- ~~**Disciplines welcomed = `DisciplineMultiSelect`**~~ — **removed by #7060** (see *rebuild* item 6): one editor, in its own category.
- **Providers = `AssistRow` rows** (§6a): each provider is an inline-action row on the shared row-law — icon avatar (`link`) · provider title · Enabled/Disabled detail line · a canon **Switch** as the **trailing** affordance (track tone `--paper-deep` off / `--take-lo` on; knob `--sumi-4 → --take`), replacing the chevron. Instant-apply. No enabled/disabled **pill badge** (status is colour + text, never a filled pill), no destructive full-width button.
- **There is no page-level action at all (#2648).** Each row IS its own action — settings saves inline (§5a). No dock, no **Зберегти**, no **Закрити**, and still **no stack of full-width `flow-form-actions` buttons**: the reason the body has no button row is that it needs none, not that its buttons live somewhere else.
- ~~**Section subtitles, not a Guide panel (#2648).**~~ — **reversed by #7060 for this body** (page-canon §5b rule 2): no help caption under a field. The help the dock's Guide key used to carry is gone with the explanation it restated; a rejection explains itself inline.

## Layout (#7160, epic #6941 — on the model of `PersonalInfoSettingsBody`)

Owner review 2026-10-07: the studio page is rebuilt in the grammar the user's profile page settled on
(#7115/#7141/#7145 — see [`PersonalInfoSettingsBody` → Layout](../PersonalInfoSettingsBody/spec.md)). **Where this
section contradicts the order table and the #7060 order above, this section wins**; every field, save path and
error key is unchanged. This is a layout and grammar change, not new fields.

| Zone | Content |
|---|---|
| **Identity block** | **Logo cell** (left): the studio mark, **112 px** desktop / **80 px** mobile, keeping the squircle mask (the more constraining of the two public masks, #4086); **«Прибрати»** quiet text key under it, only when a logo exists. **Name → address** column to its right, top-aligned: the studio name (read-only, below) then the single address line with its Places menu and trailing map pin (#7060). |
| **Below, full width** | **About** (textarea, label «Опис», the length limit in the **placeholder**, no group heading) · **«Посилання на соцмережі»** + `SocialLinks` |
| **Gallery** | **Галерея** keeps its eyebrow and sits directly under the socials (owner, 2026-10-07: under the description or the socials block) |
| **Details** | **Телефон** · **Google Business** as plain flat line-rows with no group heading |
| **Own groups, heading kept** | **Вхід через провайдерів** · **Публікація власних подій** — each is its own control family |
| **Last** | **Часовий пояс** (line Select) · **«Посилання на сторінку студії»** + the full `/s/{slug}` URL + 44 px copy key + «Відкрити» (the profile's `pinf-url` shape) — moved to the very bottom of the page (owner, 2026-10-07) |

- **No divider anywhere between the zones** (the profile removed its hairline in #7145); the row gap separates them.
- **No group headings for Логотип · Про простір · Місцезнаходження · Контакти · Соцмережі** — the control or its
  floated label says what it is. Their `StudioSettings.*Heading` keys are deleted (uk + en).
- **The studio name is read-only here — an open question, not a decision.** `IStudioSettingsClient` has no write
  for the name (`UpdateAsync` takes address, phone, GBP, about, timezone; there is no rename), so the block shows
  it as a disabled line-field rather than inventing a domain command. If the owner wants it editable from this page
  it needs a rename on the `Tenant` aggregate (domain change, its own issue); the line-field is already in place for it.
- **Address and timezone stay ONE atomic commit (§5b rule 4)** even though they sit at opposite ends of the page (the timezone is last):
  the address commit reads the current timezone and the timezone commit reads the current address, exactly as
  today, so moving the controls apart changes nothing about what is saved.
- **Mobile (390 px) — mobile-first.** Logo 80 px keeps the left column; name and address stack in the right column
  at the logo's level (`"logo name" / "logo address"`); every zone below runs full width. `min-width: 560px`
  restores the 112 px logo and widens the gap (24 px; 20 px below).
- **No completeness banner (owner, 2026-10-07: long small-print hints are removed — nobody reads them and they only add load).** The «Заповніть такі поля, щоб покращити видимість у локальному пошуку: …» line and its «Все заповнено» twin are gone, with `NapMissingFields` and the six keys behind them. The fields themselves still say what is missing: an empty row is an empty row. Nothing else was reading the NAP check, so there is no replacement signal.
- **No helper paragraphs under fields.** The about field's length limit lives in its placeholder («До N символів»);
  the bound still speaks as an error only when exceeded (`_aboutError`).
- **Field rhythm.** Inside this body the floated label sits closer to the value, as on the profile (label→text gap
  cut by ~6 px on line fields, ~4 px on the textarea); the 44 px touch floor is unchanged.
- **Parallel markup, not a shared component (decision, #7160).** The identity block and the URL row are written here in parallel with `PersonalInfoSettingsBody` (`ssb-*` vs `pinf-*`) rather than extracted: the two differ in what sits beside the mark (a read-only name here, an editable one there) and extraction would reopen the profile page in a change about the studio. A shared `CopyableUrl` (markup + `copyText` + the confirmation timer) is the natural follow-up if a third page needs it; until then a fix to one must be mirrored in the other.
- **Public link.** Needs the studio slug (`IStudioSettingsClient.GetSlugAsync`); when the studio has none yet the
  row is not rendered (nothing to link to). Copy goes through `js/social-links.js` `copyText` like the profile; when
  the Clipboard API is unavailable the URL is selectable, which is the fallback.

## Width and lines (#7088 — owner, after #7060 shipped)

- **The column is capped at 640px, left-aligned** (`.ssb { max-width: 640px }`; component-canon §2 «forms ≤ 640px, no full-width inputs on desktop», §5b rule 3). On the 1440px pane the line-fields were 990px wide — a slab, not a form. Below 640px nothing changes: the column is the pane.
- **Lines carry meaning or they go.** Kept: the one bottom line of each field (it IS the field) and the line under the status header. Removed: the hairline after every group heading, the vertical dividers between the `SocialLinks` keys (spacing separates them; the open key is already marked), and the hairlines between the public-feed status rows.

## Placement in the §4a settings surface

The body is the **detail of one drum cell**. The shell renders: the **category drum** on top (…· Безпека · Роль і студії · **Студія** · …, active cell centred, neighbours displaced + dimmed, wrap-around ±1) → **this body** below. **There is no dock beneath it (#2648)** — settings has none. This body must **not** render a page title, a header, or the drum — those belong to the shell. (Sub-sections within the body are hairline groups, not sub-drum cells; if the studio form grows, the drum — not this body — sub-blocks it.)

## Validation (§4a)

Per-field, **inline**: the erroring line-field shows its line + floating label in `--err` plus a message directly below it. The two current business-logic errors map to their own fields:

- `tenant.invalid_gbp_url` → inline on the **GBP URL** line-field.
- `tenant.invalid_timezone` → inline on the **Timezone** select.
- `tenant.about_too_long` → inline on the **Опис** field, naming the limit (#7060 — it replaces the permanent length hint that used to sit under the field).

This replaces the single top-of-form `flow-inline-message` banner that covered the whole section. **A rejection the surface cannot attribute to one field** (an unknown domain code) renders as `.ssb-msg--save` above the group — it belongs to the group, not to whichever input happened to be touched last (#2648).

**Save success is a quiet confirmation, not silence (#2943 — reverses the earlier "silence is the only signal" decision).** The owner reported on staging that a row that saves itself with *no* acknowledgement reads as «nothing saved / no way to save» — the absence of a `Зберегти` button and the absence of any "saved" signal compound into "did anything happen?". After a successful commit the group shows a brief **«Збережено»** using the shared `flow-inline-message flow-inline-message-success` affordance (the same one `PaymentsSettingsBody` already uses — one settings vocabulary, not a per-row invention), cleared at the start of the next save. This is **not** a return of the submit dock (§5a still forbids it): it reports a save that *already happened* on the change that left the row, it does not trigger one.

**Save-model reconciliation vs the edit-hall sheet (#2942, DoD of #2943).** The apparent inconsistency — this settings body auto-saves per row while `VenuesPage`'s edit-hall `.ven-sheet` (#2942) has an explicit «Зберегти» — is **by archetype, not a defect to unify away**: a **settings category** is §5a (a ring of inline-saving line-rows, no dock, each row commits itself — now with the quiet «Збережено» above), whereas an **edit FORM** is §4a (a create/edit surface that batches its fields and submits via a bottom action-dock). Two archetypes, one rule each; the fix for #2943 is the missing *legibility* of the auto-save, never converting either surface to the other's model.

## States

`loading` · `forbidden` · `default` · `field validation error` · `mutation pending` · `mutation success/failure` — all preserved from the current body.

- **Loading:** quiet line-skeletons that reserve the final row dimensions (zero layout shift) — upgrade from the current plain «Loading…» text (existing gap, page-spec §Required states).
- **Forbidden:** the access-unavailable message as a centred line block (tone, no `.flow-panel`).
- **Mutation pending:** provider Switches disable individually while toggling. Text rows have no pending state — they commit on the change that leaves them, and there is no key to disable (#2648).

## Composition

- **Composes:** `FlowLineField` (text/tel/url/select rows), `Gallery` (own-mode, #5501), `AddressMapPicker` (trailing, #7060), `SocialLinks` (#7051), Switch (§2, providers), status line (§4).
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
3. ~~**«Disciplines welcomed» is a distinct concept — RESOLVED by #7060: the field leaves this body; the category keeps it.**~~ Original note: **«Disciplines welcomed» is a distinct concept from a practitioner's own disciplines.** It selects what the *space* welcomes (practitioner-space matching), not a person's practice. `DisciplineMultiSelect` is the right *control*, but confirm the element-colour-only signal reads correctly for a "space welcomes" semantic (no per-chip label beyond the discipline name). Sibling route `/admin/settings/disciplines` now shares the same `DisciplineMultiSelect` component for the practitioner's own set (FlowOS#4104) — the component-track reconciliation this note used to flag is done; only the product-level naming-collision question above remains.

## The accent block (#7444, layer 1/3 — D52-P4, boards SpacePage / SpacePageBad)

The body opens with `SpaceAccentBlock`: the preview of the space's «Записатися» key (a card with the place and the name, the key filled with the accent), «Акцент» — six ready colours as `role="radio"` named by the colour and «Свій» (the native colour picker laid over the word) — and the row «Контраст кнопки · 4,8 · AA». A ready colour saves itself on the pick (#2648) and the page says «Збережено». A colour the text of the key cannot be read on (under AA, 4.5 : 1 — `TenantAccent`) shows the red value («4,1 · замало»), the reason under the row and the key faded; it is never sent, and the domain refuses it again. The ratio is floored to one decimal, never rounded up. The colour is data and an inline style is refused (CSP, #602): the fill is an SVG `fill=`, the ink a class (`--accent-ink-light` / `--accent-ink-dark`). The rest of the screen (the rows of the board, the cover, «Під назвою», «Переглянути») follows in layers 2 and 3.


## «Профіль»: a row per field, a sheet per row (D52-P4 / D52-P6 / D52-P7, #7444 layer 2a)

Between the preview of the «Записатися» key and the accent, `StudioSettingsBody` draws the group «Профіль» (the board `SpacePage`): the rows **Назва** (the name as the value), **Логотип** (the mark at the right) and **Опис** (its first words), each with «›». A row opens `SpaceFieldSheet` — a `FlowSheet` whose foot is the shell dock's two round keys, ✕ «Скасувати» and the main ✓ «Зберегти» (D52-K3/K5), disabled until the draft differs from what is saved.

- **Назва** (`SpaceEditName`): `IStudioSettingsClient.RenameAsync` → `RenameTenantCommand`. Only the name changes; the slug, and with it `/s/{slug}` and every QR, stays (D52-P6). Blank or over `Tenant.MaxNameLength` is refused by the aggregate and shown in the sheet.
- **Логотип** (`SpaceEditLogo`): a single photo is saved the moment its crop is accepted, and the only key is ✓ «Готово» (D52-P7). «Завантажити інше» and «Прибрати» act at once.
- **Опис** (`SpaceEditAbout`): saved with the sheet's «Зберегти» through the same group save as before (`SetAboutAsync`, blank clears).

The address row is the sheet of layer 2d (D52-P8); phone, Google Business and the social links join «Контакти і соцмережі» there; the time zone, the public calendar and the sign-in toggles leave this body in layer 2c (D52-P6).

**Layer 2b (#7444).** The row **«Контакти і соцмережі»** (below the address line, above the gallery) opens `SpaceFieldSheet` with the phone, the Google Business link and `SocialLinks` (board `SpaceEditSocial`). The phone and the link are saved with «Зберегти» through the group save; each network commits itself, as before (#5499/#7051). The row's value is the phone and the networks that are set. **«Переглянути»** is the page's one action in the phone dock's «Дії» column (`ShellActionsState`) and leads to the public page of the space. The address line is still inline (layer 2b-2: its sheet needs the Places module restarted when the sheet opens); the time zone, the public calendar and the sign-in toggles move out in layer 2c.

**Layer 2d (#7444, D52-P8).** The inline address field is replaced by the row **«Адреса»** and `SpaceAddressSheet` (board `SpaceEditAddress`); the suggestion menu, the map pin and the provider warning moved into the sheet unchanged in behaviour. The domain gained `Tenant.ChangeAddress` — the address as one value with its «Уточнення» — and the web client `ChangeAddressAsync`; the earlier stand-alone note setter is gone. Display of the clarification on the public lines and in the reminders is layers 3–4.

**Layer 3 (#7444, D52-P8).** «Уточнення» is shown where the space's address is shown, after the address via « · » (`FlowOS.Web.Geo.SpaceAddress`; blank adds nothing): the «Адреса» row of «Про простір» (`/s/{slug}`), the second line of the «Умови» sheet («Поділ · 2 поверх», board `SpaceCond`), the booked «Де» line and the follower's place line of the event for the student (`EventStudent`, `BookedSheet`), «Мої записи», the hall search and the alarm card's address. Not in a route or map query, nor in structured data (JSON-LD): a floor is for a person walking in, not for a geocoder. `/b/{token}` (board `BookingLink`) shows the street only and is unchanged.

## «Що є в приміщенні» (#12637, board `SpaceConditions`)

A row between «Галерея» and «Адреса», drawn for a Host holder only (owner and administrators): the marked names and «N позначено».
It opens `/settings?active=space-profile&open=conditions` — `SpaceConditionsSettingsBody`, inside the same settings surface,
back «‹ Профіль і сторінка».

- Groups follow the amenity catalogue; «Світло й безпека» is first («видно першим») with «Черга відключень» under it, shown only
  when the power-schedule flag is on and the locality has queues.
- A tap saves the whole set at once; one save at a time. A failed save keeps the previous state and says so.
- Hours, queue, metro, own condition and «Під назвою на сторінці» reuse the sheets of the add-premises wizard and its commands.
- An own condition is removed by tapping its chip.
- The «Укриття» chip is always there and opens the sheet «Під час тривоги» (boards `SpaceConditionsShelterSheet`, `…Empty`): the
  fields of the wizard's step 4, rules drawn as radio rows. «Готово» stores them; an empty «Укриття» takes the shelter away;
  «Готово» waits for minutes 0–30 and, for «Пауза й укриття», a threshold 1–240.
- Not a Host holder: no editor (the forbidden state).
