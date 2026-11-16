# Localization

Trace ID: TRC-LOCALIZATION-001

This document is the source of truth for the FlowOS localization architecture. The UI i18n
implementation tracked by epic [#942](https://github.com/DMykhalchenko/FlowOS/issues/942)
(**TRC-I18N-001**) realizes the UI-localization portion described here.

## Supported Languages

- Ukrainian (`uk`) — the **product default**: the culture an unresolved request falls back to (#2909,
  owner decision), and the language every outbound notification is written in (#4681).
- English (`en`) — the opt-in second language, and the **neutral `.resx` fallback** for any key a
  translated set is missing.

Default request culture and resource fallback are distinct concerns and this document named only the
second for a year: a `uk` request resolves the `.uk.resx` set and drops to the neutral English resource
per *missing key*, never wholesale.

Adding a language is a one-line change in `SupportedCultures`
(`src/Web/FlowOS.Web/Localization/SupportedCultures.cs`) plus its `.resx` set; the wiring is
culture-agnostic. (An earlier draft named `uk-UA` as default and `ru` as optional — superseded by epic
#942: EN/UK only. #942's own `en`-default was in turn superseded by #2909's owner decision above.)

## Strategy

- Domain returns error **codes** only — no localized text in the domain layer.
- Localization is applied in the UI / API / notification layers, keyed by stable identifiers.
- UI strings resolve through `IStringLocalizer`. Two resource tiers:
  - **`SharedResource`** — cross-cutting vocabulary reused across areas (common buttons, table
    headers, pagination, generic states/errors) and the app shell chrome (nav, header, error
    boundary). Keys are namespaced (`Common.*`, `Nav.*`, `Header.*`, `Table.*`, `Error.*`).
  - **Per-area resources** (e.g. `AdminResource`) — strings specific to one area, keyed by page
    (`Dashboard.*`, `ClientList.*`). Preferred over per-page `.resx` files to avoid resource sprawl
    across the area's many pages; reuse `SharedResource` for anything cross-cutting.
  Both resolve at `Resources/Localization/<Resource>.{culture}.resx`.

## UI mechanism (epic #942 / TRC-I18N-001)

Standard ASP.NET Core localization, wired in the Web composition root:

- `AddFlowOsLocalization()` (`Localization/LocalizationExtensions.cs`) registers
  `AddLocalization(ResourcesPath = "Resources")` and configures `RequestLocalizationOptions`.
- `app.UseFlowOsRequestLocalization()` activates the `RequestLocalization` middleware **after
  authentication**, so the user-setting culture provider can read the signed-in user's claim.

## Culture resolution order

Precedence, highest first (`ConfigureRequestLocalization`):

1. **User setting** — `UserSettingRequestCultureProvider` reads the `culture` claim of the
   authenticated user. Extension point for the persisted per-user setting (#1015); until then the
   claim is absent and resolution falls through.
2. **Cookie** — the standard `.AspNetCore.Culture` cookie (anonymous / pre-persistence), set by the
   language switcher.
3. **Default** — `uk`. An unsupported resolved culture also falls back here.

**`Accept-Language` is deliberately NOT a provider** (#2909): this is a Ukrainian-market product where
English is the opt-in second language, so an `en` browser must not silently override the default.

## Public surfaces: language in the URL (DEC-412)

On the public, indexable surfaces the language is part of the URL: Ukrainian at the root path, English
under `/en/`, no Russian. There the URL decides the culture, above the user setting and the cookie; the
switcher navigates to the other language's URL. Every published version carries `<html lang>`, a
self-referencing canonical and `hreflang` alternates (`uk`, `en` where the page's main text exists in
English, `x-default` → Ukrainian), and the sitemap lists the same alternates from the same builder. A
page whose main text is written in Ukrainian by a space or a teacher has no `/en/` version (301 to the
root). Russian appears only as alternative names of places (`alternateName`, one bracketed mention) from
one table in code. The order below still governs the signed-in application.

**Built (#10476).** `PublicLanguage` is the one place that knows which pages have an English version (`EnglishPaths`: the landing, `/pricing`, `/bring-flowos`, `/contacts`, `/feedback`, the four legal texts; `EnglishPrefixes`: `/classes`) — a new public page is Ukrainian-only until it is added there. `PublicLanguageMiddleware` runs before routing: `/en/…` moves the prefix to `PathBase` (so the router, static files, the circuit and `<base href>` need no second set of routes), and a page-like `/en/<path>` with no English version answers 301 to the root with its query; `PublicPathCultureProvider` makes the URL win over the user setting and the cookie, and is silent elsewhere. `PublicAlternateLinks` writes the `hreflang` set and `SitemapGenerator` the same set as `xhtml:link` (both from `PublicLanguage.Alternates`; an English page is its own `<url>`); the switcher posts to `/culture/set`, which returns to the same page in the chosen language. **Links inside a page (#10495).** An absolute root path leaves the English page for the Ukrainian one, so a link to a page that has an English version is written through `PublicLanguage.HrefIn(href, navigation)` — `/pricing` → `/en/pricing`, `/#lp-tools` → `/en#lp-tools`, query and fragment kept; a page with none, an external address and an address already under `/en` stay as written. The header and menu, the footer, the closing card of the landing, the direction tiles, the cookie notice, `/pricing`, `/contacts`, `/feedback`, `/bring-flowos` and the legal texts use it; a new link to a public page goes through it too (`EnglishLandingLinksTests` renders the English landing and finds no link to a Ukrainian address of a page with an English version). **Not yet:** the links inside the class catalogue pages (`/classes/…`: crumbs, filters, city and district pages) still write root paths; a space's `/s/…` and a teacher's `/p/…` stay Ukrainian-only until their text exists in English.

## Outside a request — outbound notifications (#4681)

A background worker has no request, so none of the chain above runs for it and
`CultureInfo.CurrentUICulture` is whatever the host process defaults to — on a container that ships no
`LANG`, that resolves every key from the neutral English resx. Until #4681 that made every
worker-dispatched email English, while the Ukrainian copy sat in `SharedResource.uk.resx` unselected.

- `NotificationCulture` (`Localization/NotificationCulture.cs`) applies the **last link of the same
  chain** — the recipient's culture when one is known, the product default otherwise — as an explicit
  scope. `EmailNotificationDispatchWorker.Render` and `DigestDispatchWorker.Render` render subject, body
  and HTML inside one such scope.
- A parameter **value** formatted at request time (a waitlist deadline, a next-charge date) uses
  `NotificationCulture.Of()` for the same reason: one string formatted in the process culture would be
  the single English line in an otherwise Ukrainian letter.
- **No per-recipient language exists yet** — nothing on `notification_requests`, and nothing on an
  account, carries one; that is #1015's job, and `NotificationCulture` takes a culture argument so it
  plugs in at one place. The Telegram and Messenger channels are the exception: their bindings carry a
  `LanguageCode` the platform told us, and those workers already address a recipient by it.

## Formatting

Dates, numbers, and currency render per the resolved `CurrentCulture`. Stored values never change;
only display formatting is culture-aware. Money formatting coordinates with the `Money` value object
(display only).

## Scope boundaries

- **In scope:** user-facing Blazor pages/components in `src/Web/FlowOS.Web`; domain-error and
  validation message display (#1018, reusing the existing `DomainErrorLocalizer`); the language
  switcher (#1015).
- **Out of scope (now):** languages beyond EN/UK; API/event/log/persisted-data localization;
  tenant-authored Content Hub / Learning Path content; per-tenant language sets; Telegram surfaces;
  RTL layout.

## Rules

- No localized text in the domain layer.
- Missing localization keys must be detectable (no missing-key fallback text visible in UK on covered pages).

Related: `docs/patterns/error-handling-localization-patterns.md` (TRC-PATTERN-ERROR-L10N-001).
