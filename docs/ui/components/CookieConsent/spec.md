# CookieConsent — spec

| field | value |
|---|---|
| **Type** | `CookieConsent` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/CookieConsent.razor` (static markup) + `wwwroot/js/consent.js` (state) |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §12 — Consent notice (system surface) |
| **Vocabulary** | *(system surface — not Feed / Form / Settings; a document-level notice)* |
| **Mockup** | `mockup.html` — **required** beside this spec |
| **Status** | spec-done |
| **Blueprint** | [`../../blueprints/privacy-consent-legal-ux.md`](../../blueprints/privacy-consent-legal-ux.md) — Cookie Consent UX |
| **Unblocks** | #2636 (consent-gated GTM/GA4 tag layer) — the Consent Mode default-denied gate reads this component's state |

## What it is

A **non-blocking, bottom-anchored consent notice** shown on first visit until the visitor makes a
choice. It is the missing prerequisite for the consent-gated analytics tag layer (#2636): the tag
layer's default-denied Consent Mode gate has nothing to gate on until a consent mechanism exists.

It is **not** a modal dialog (component-canon §4 reserves those for destructive/irreversible
confirmations), **not** a feed drill-in sheet (§6b — those are reached by drilling into a row and
exit with «Назад»), and **not** a settings surface. It is a fourth thing — a **system consent
notice** — so it gets its own canon section (§12) rather than being forced into one of the three
archetypes.

## Surfaces & lifecycle

- Rendered **document-level** (in `App.razor`, after `<Routes>`), so it appears on every surface —
  including anonymous **static-SSR** public pages (landing, storefront, `/bring-flowos`, booking)
  where no interactive circuit exists. State is therefore owned by a first-party JS IIFE
  (`consent.js`), mirroring `attribution.js` / `theme.js` — never a Blazor circuit dependency.
- **First visit** (no stored decision): the collapsed notice is shown.
- **After a decision**: hidden. Persisted in a cookie **and** localStorage (key `flowos-consent`), so
  a later page (JS or server) reads the same state.
- **Re-entry** (change your mind): `window.flowosConsent.open()` re-shows the manager. Two entry
  points call it — the `Home.razor` public footer link, and the authenticated Приватність settings
  row (`PrivacySettingsBody`). No third bespoke surface.

## Two states

1. **Collapsed notice** — one short line of copy + three keys, left→right:
   - **Прийняти всі** — primary key (`--take`). Grants analytics + marketing.
   - **Відхилити необов'язкові** — secondary key, **equal visual prominence** (no dark pattern —
     blueprint: "no asymmetric accept/reject prominence"). Grants essential only.
   - **Керувати** — ghost key. Expands to the manager.
2. **Category manager** — three rows, each `label · description · toggle`:
   - **Необхідні** (essential) — toggle **on and disabled** (strictly-necessary is never gated).
   - **Аналітика** (analytics) — toggle, **off by default** (never pre-checked).
   - **Маркетинг** (marketing) — toggle, **off by default**.
   - Footer: **Зберегти вибір** (primary) applies exactly the toggled set.

Category → tag-layer mapping (read by #2636): `analytics` → GA4/measurement tags;
`marketing` → advertising/remarketing tags; `essential` → always allowed (no third-party tag depends
on it today).

## Consent state contract (`window.flowosConsent`)

| Member | Returns / effect |
|---|---|
| `get()` | `{ essential: true, analytics: bool, marketing: bool, decided: bool }` — `decided:false` before any choice; defaults `analytics:false, marketing:false` |
| `open()` | Re-shows the manager (used by the footer link + settings row) |
| `accept(categories)` | Persists the given set, hides the notice, dispatches `flowos:consent-changed` |
| event `flowos:consent-changed` | `CustomEvent` on `window`, `detail` = the new state. The tag layer subscribes to upgrade Consent Mode; **default is denied**, so a page that loads before consent fires no gated tag |

## API (the `.razor` half)

The `.razor` component renders **static localized markup only** (no `@rendermode`); all interaction
is delegated to `consent.js` (CSP: no inline handlers, no inline styles — scoped `.razor.css`).

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| *(none)* | | | strings come from `IStringLocalizer`; behaviour from `consent.js` |

## States

`default` · `hover` · `focus-visible` · `press` · `disabled` (essential toggle) — obey the
press/interaction law (§1). Entrance: a single sanctioned slide-up on first show; nothing animates at
rest (respects `prefers-reduced-motion`).

## Accessibility

- `role="region"` + `aria-label` (e.g. "Згода на файли cookie"); **not** `role="dialog"` and **does
  not trap focus** — the page stays fully operable behind it (blueprint: "does not trap focus or
  block the page").
- Fully keyboard-operable; visible focus ring on every key/toggle; tab order follows visual order.
- Toggles are real `<button role="switch" aria-checked>` (or checkbox), announced to AT; the disabled
  essential toggle is `aria-disabled`.
- Status by text + control state, never colour alone. AA contrast both themes.
- Touch targets ≥ 44px; primary key 48px; pads `env(safe-area-inset-bottom)`.

## Composition

- **Composes:** FlowButton (keys), FlowCheckbox/switch (toggles), FlowIcon where a glyph is used.
- **Composed by:** `App.razor` (document-level mount). Re-entry callers: `Home.razor` footer,
  `PrivacySettingsBody.razor`.

## Discrepancies / backlog

- **No privacy-policy link in the notice yet** — the blueprint's Legal Access Points want the notice
  to link the Privacy Policy, but no `/legal|/privacy` route exists in FlowOS today. The notice copy
  is self-contained until a legal page lands; add the link then. Follow-up to be filed.
- The blueprint's **Consent Audit trail** (server-side append-only record of every grant/withdrawal:
  subject, type, value, policy version, channel, timestamp) is **deferred** — this pass is
  client-side state only. Follow-up issue to be filed.
- Re-entry on public non-landing surfaces (storefront/booking) currently relies on the settings row
  (auth) or the landing footer; a universal public footer does not exist in FlowOS (page-canon §1 —
  the app shell is footer-less). If a universal public footer lands later, add the link there too.
- **WCAG AA contrast fix (#3393)** — `.cc-key-primary` (**Прийняти всі**) carried `--ink-on-take` on
  plain `--take`, 3.7:1, below the 4.5:1 floor this spec's own "AA contrast both themes" line
  requires. Background moved to `--take-dark` (`= --take-hi`, already used for its hover state) —
  4.71:1 light / 8.11:1 dark. No new colour, no visual-language change.
