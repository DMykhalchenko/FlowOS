# CookieConsent — spec

> **D40 (DEC-331, owner 2026-10-13):** the notice is shown by route — only on the public marketing routes where GTM can run; not in the app, on `/s`, `/p`, in the booking, the widget or `/embed/*`.

> **Meta and this notice (DEC-456 item 7, #13976):** a visitor who came by a Meta ad finds the switch «Реклама простору в Meta» behind the link «Приватність і реклама» on the public page and in the form (boards `canvas/AdPrivacy.html`, `canvas/SpacePublicAdLink.html`, `canvas/SpaceBookAdConsent.html`). A refusal of marketing made in this notice counts there: nothing is sent and the link is not shown. This notice still does not appear on `/s`, `/p` and in the booking. A refusal made after a booking also deletes what still waits to be sent: `consent.js` posts to `/public/ads/refuse` when the browser has the ad visitor key, and asks again on the next page if that failed.

> **The app carries the manager (#11335, owner 2026-12-01):** a choice made on a marketing page rides into the app — measured on staging, after «Дозволити все» on `/` the container loads in `/me/feed` and `_ga` stays — so on app routes the same markup is mounted as the manager alone (`ManagerOnly`, `data-cc-manager-only`): it never shows the notice by itself and opens only from a `[data-cc-open]` row, so the «Cookie» row of the settings can open it and a person can withdraw a consent given elsewhere. Without a configured container it is not mounted (nothing to ask).

| field | value |
|---|---|
| **Type** | `CookieConsent` |
| **Source** | `src/Web/FlowOS.Web.UI/Components/Shared/CookieConsent.razor` (static markup) + `wwwroot/js/consent.js` (state) |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §12 — Consent notice (system surface) |
| **Vocabulary** | *(system surface — not Feed / Form / Settings; a document-level notice)* |
| **Board** | `canvas/CookieBanner.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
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
- **It yields to any fixed bottom action bar, it never overlays one (#3623, #3636).** The notice and a
  bottom bar are both bottom-anchored fixed chrome, so wherever one is mounted they occupy the same
  band. A bottom bar is permanent (the shell's nav dock, or the auth screen's sign-in/register/socials
  dock) and carries the surface's primary actions — on a create/edit form (§4a) that includes **Save**;
  the notice is transient and disappears on the first decision. So the notice moves: **any** surface
  that mounts a fixed bottom bar marks its root `.flow-bottom-bar` and publishes its own footprint into
  the shared `--bottom-bar-h` token (`max()` of every registered bar — `radzen-theme.css`); the notice
  reads that one token and sits above it, offset by an 8px gap. This is a rule, not a per-surface
  selector: the first fix (#3623) was keyed to `body:has(.dock-wrap)` alone, so the auth screen's
  `.auth-dock` — a bottom bar with no `.dock-wrap` — kept the old 12px floor and covered
  Вхід/Зареєструватися/Соцмережі on every viewport (#3636). Public surfaces mount no bottom bar and
  keep the 12px floor. Being *above* the bar rather than merely *behind* it is the point — a higher
  `z-index` alone left the bar unclickable and a host aiming for Save (or a visitor aiming for
  Зареєструватися) pressed a consent key instead, recording a choice they never made.
- **And a surface that cannot scroll yields to IT (#3930).** Yielding to bottom bars was only half the
  collision. A scrolling page needs nothing — its content moves out from under fixed chrome — but a
  surface that centres its content in `100dvh` cannot, and `html, body` are `overflow: hidden` globally
  (the app shell owns its scroll zones), so anything the notice covers there is not "below the fold", it
  is unreachable. Measured at 390×844 with consent unanswered: the EN|UA language switcher was **100%
  covered on `/account/sign-in`, `/account/register`, `/account/forgot-password` and
  `/account/reset-password`**, `elementFromPoint` at its centre returning `.cc-copy` — so the one control
  a visitor who cannot read the page needs first sat behind a notice written in a language they may not
  read. So the band the notice occupies is expressed as two terms a surface can add up: **`--consent-h`**, its
  height, written live by `consent.js`, and **`--consent-floor`**, where its bottom edge sits — one token
  that `CookieConsent.razor.css` positions itself with and a reserving surface reads
  (`AccountLayout.razor.css`). Four things this fixes only because they are stated this way round:
  - **Measured, not estimated.** Unlike `--bottom-bar-h`'s static terms this height is not a constant —
    locale, copy wrapping and the expanded manager all change it, and an estimate re-breaks the fix
    silently in whichever language nobody measured.
  - **JS owns the height, CSS owns the position.** The floor flips with `body:has(.flow-bottom-bar)`, so it
    changes on an enhanced navigation (landing → sign-in) with **no size change** — a `ResizeObserver`
    never fires, and measured live, neither does `enhancedload` nor `blazor:navigated`. A JS-published
    band read 279px there while the true band was 356px. Only the height is published, and only the
    height is what an observer reliably sees.
  - **The reserving surface also owns a scroll zone**, so an over-tall combination (the register variant
    at 390px is 871px against 844px) scrolls instead of being clipped by the global `overflow: hidden`.
  - **Only a surface that needs it reserves it.** The desktop card (≥768px) deliberately does **not**:
    measured at 1440×900, every EN|UA key and every dock key already hit-tests to itself there, and
    padding that card moved the *static* `.auth-dock` into the notice instead of lifting content off it.
    Reserve against a measured hit-test failure, never against a rectangle overlap — the container-level
    overlap that suggested a desktop defect was the utility row's empty half.
- **First visit** (no stored decision): the collapsed notice is shown.
- **After a decision**: hidden. Persisted in a cookie **and** localStorage (key `flowos-consent`), so
  a later page (JS or server) reads the same state.
- **Re-entry** (change your mind): `window.flowosConsent.open()` re-shows the manager. Two entry
  points call it — the `Home.razor` public footer link, and the authenticated Приватність settings
  row (`PrivacySettingsBody`). No third bespoke surface. The settings row needs the manager mounted in the app (above); on `none` routes there is no manager and no tag.

## Two states

1. **Collapsed notice** — one short line of copy, a **Privacy Policy link**, then three keys, left→right:
   - **Політика приватності** — a plain in-flow link to `/privacy`, rendered directly after the
     copy sentence and **before** the keys, because a consent asked before the document is reachable
     is a consent asked in the dark (blueprint → Legal Access Points; #3552). Same-tab, no
     `target="_blank"`, matching the two access points #3540 shipped (`Home.razor` footer, auth
     screen). Navigating away is safe: no decision is stored, so the notice re-shows on return.
     `/terms` is deliberately **not** a second key here — the cookie notice's own subject is the
     privacy document, and `/privacy` carries a sibling link to `/terms` one hop on.
   - **Лише потрібні** and **Дозволити все** (D32-L1 / DEC-293, #7533, board `CookieBanner`) — two keys of
     **one weight**: the same rule styles both (48 px pill, 1 px line, transparent, 14/700), neither is lit,
     neither is pre-selected (blueprint: "no asymmetric accept/reject prominence"). «Лише потрібні» stands
     first and grants essential only; «Дозволити все» grants analytics + marketing.
   - A row of two links under the keys: **Налаштувати** (a button, 13/600 `--take-ink`; expands to the
     manager — analytics, marketing) and **Політика приватності**. The notice is shown only where the GTM
     container (`Analytics:Gtm:ContainerId`) is configured; without it the banner is absent and no tag loads.
2. **Category manager** — title, the same **Privacy Policy link**, then three rows, each
   `label · description · toggle`. The link is repeated here rather than shared, because the manager
   is also reached by **re-entry** (`window.flowosConsent.open()` from the footer or the Приватність
   settings row), where the collapsed notice is never rendered — a link only in the notice would be
   unreachable on exactly the path a returning visitor uses to change their mind (#3552):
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
| `v` (policy version) | The version a decision was given under. A stored state whose `v` differs from the current `VERSION` — including one written before versioning existed, which carries none — is **rejected on read**, so the visitor is asked again. This is the re-consent lever: bump `VERSION` in `consent.js` when the policy text changes, or when recorded decisions are known to be untrue. |

**A bump re-asks everyone, and that is the intended semantics, not a side effect.** A stored
`decided: true` says what someone agreed to; once the text changes it no longer says that, and nothing
in the state distinguishes a considered accept-all from one that was not. #3623 is the worked example:
the notice covered the save dock, so a host pressing «Створити слот» pressed «Прийняти всі», and those
records are indistinguishable from genuine ones — so #3630 bumped `1 → 2` and asked everyone rather
than guess which was which.

Until #3630 the field was **written on every save and compared by nobody**: `normalize()` stamped the
current `VERSION` onto whatever it read, erasing the difference, so a bump invalidated nothing. Worth
naming because the failure mode is invisible — a lever that looks like it works is reached for at the
next policy change and quietly keeps the old consents, where a missing lever would at least be noticed.
`.claude/skills/verify/scripts/claims.js` seeds a decided state at `CONSENT_SEED_VERSION` and must be bumped
in the same change; the `consent-version-bump-actually-re-asks` claim asserts the two agree.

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

- ~~**No privacy-policy link in the notice yet**~~ — **resolved (#3552).** The route the original
  entry was waiting on landed with #3540, so the notice and the manager both link `/privacy` (above).
  The gap outlived its cause by one issue: the blocker was recorded, the unblocking was not, and
  nothing re-read this line when `/privacy` shipped.
- The blueprint's **Consent Audit trail** (server-side append-only record of every grant/withdrawal:
  subject, type, value, policy version, channel, timestamp) is **deferred** — this pass is
  client-side state only. Follow-up issue to be filed.
- Re-entry on public non-landing surfaces (storefront/booking) currently relies on the settings row
  (auth) or the landing footer; a universal public footer does not exist in FlowOS (page-canon §1 —
  the app shell is footer-less). If a universal public footer lands later, add the link there too.
- **Two equal keys (#7533, D32-L1).** The notice's «Прийняти всі» primary and the ghost «Керувати» are gone from
  the collapsed notice; `.cc-key-primary` now belongs only to the manager's «Зберегти вибір». The history below
  describes the keys as they were.
- **WCAG AA contrast fix (#3393)** — `.cc-key-primary` (**Прийняти всі**) carried `--ink-on-take` on
  plain `--take`, 3.7:1, below the 4.5:1 floor this spec's own "AA contrast both themes" line
  requires. Background moved to `--take-dark` (`= --take-hi`, already used for its hover state) —
  4.71:1 light / 8.11:1 dark. No new colour, no visual-language change.
- **Shared fill tokens (#6672, `component-canon.md` §3a)** — `.cc-key-primary` now reads
  `--take-glass` / `--take-glass-ink` / `--take-glass-hover`, the set it shares with the landing's filled
  primary. The resting colour is unchanged (`--take-glass` = `--take-hi`). The hover changes: it used
  to resolve to `--take-hi`, its own resting value, so the key had no visible hover. It now lightens
  toward `--paper-1` (label 5.69:1 light / 6.28:1 dark).
- **Tinted glass (#6688, `component-canon.md` §3a)** — `.cc-key-primary` follows the landing primary onto
  green-tinted glass: `--take-glass` is now `--take-hi` at 78% over a `blur(10px)` backdrop, hover 88%. It
  sits on the notice's own `--paper-1` panel, and measured there the label holds 6.22:1 light / 5.50:1
  dark at rest and 5.50:1 / 6.60:1 on hover. **«Відхилити необов'язкові» is unchanged** (`.cc-key`,
  `--paper-2` with a line). Equal prominence is kept: both keys are the same size and both are plated,
  and they differ in colour only, which is what separated them before this change as well.
