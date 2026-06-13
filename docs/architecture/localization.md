# Localization

Trace ID: TRC-LOCALIZATION-001

This document is the source of truth for the FlowOS localization architecture. The UI i18n
implementation tracked by epic [#942](https://github.com/DMykhalchenko/FlowOS/issues/942)
(**TRC-I18N-001**) realizes the UI-localization portion described here.

## Supported Languages

- English (`en`) — **default** and resource fallback.
- Ukrainian (`uk`) — first-class second language.

Adding a language is a one-line change in `SupportedCultures`
(`src/Web/FlowOS.Web/Localization/SupportedCultures.cs`) plus its `.resx` set; the wiring is
culture-agnostic. (An earlier draft named `uk-UA` as default and `ru` as optional — superseded by the
epic #942 decision above: `en` default, EN/UK only.)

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
2. **Cookie** — the standard `.AspNetCore.Culture` cookie (anonymous / pre-persistence).
3. **`Accept-Language`** — the browser header.
4. **Default** — `en`. An unsupported resolved culture also falls back here.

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
