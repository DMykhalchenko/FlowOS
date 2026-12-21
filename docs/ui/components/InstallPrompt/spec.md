# InstallPrompt — spec

> **D33 (DEC-299, owner 2026-10-13):** the sheet appears after the first booking, «Не зараз» is silent for 30 days (`localStorage`), `offline.html` promises neither a cache nor Wallet.

| field | value |
|---|---|
| **Type** | `InstallPrompt` |
| **Source** | `src/Web/FlowOS.Web.UI/Components/Shared/InstallPrompt.razor` (static markup) + `wwwroot/js/install-prompt.js` (state + `beforeinstallprompt` capture + iOS-Safari instructional variant) |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §13 — Install prompt (system surface) |
| **Vocabulary** | *(system surface — not Feed / Form / Settings; same kind as `CookieConsent` §12)* |
| **Board** | `canvas/InstallApp.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Status** | spec-done |
| **Blueprint** | [`../../blueprints/mobile-pwa-experience.md`](../../blueprints/mobile-pwa-experience.md) — PWA Install Experience |
| **Task** | #3840, blocked-by #3838 (manifest/installability) |

> **`offline.html` (#7543):** the page the service worker serves when a navigation finds no network says «Немає інтернету», that it opens by itself, and that bookings and payments are not lost — no promise of a cache, nothing about Wallet. It opens itself on the browser's `online` event. Its behaviour lives in `wwwroot/js/offline.js`, precached beside `theme.js`: the app's CSP is `script-src 'self'`, so an inline script or an `onclick` in the static page is refused and never runs (the English switch and the Retry key were exactly that before).

## What it is

An **unobtrusive, dismissible, bottom-anchored banner** offering to install FlowOS as a PWA, shown
only after a meaningful engagement signal — never on first paint, never blocking content. It is a
system surface, the same kind as `CookieConsent` (§12): not a Feed, not a Form, not a §4 modal.

## When it shows — the engagement signal (named explicitly, not left implicit)

The banner shows when **all** of the following hold:

1. Either (a) the browser has already fired `beforeinstallprompt` and `install-prompt.js`
   captured/deferred it (`event.preventDefault()`) — Chromium-family browsers only — **or** (b) the
   visitor is on iOS Safari, not already running standalone (`navigator.standalone !== true`): iOS
   never fires `beforeinstallprompt` at all, so this is a separate, statically-detected trigger, not a
   fallback timer on the Chromium path. Any other browser that fires neither — Safari on iOS in a
   non-Safari shell (Chrome/Firefox-iOS), a browser that judges the app not installable — shows
   nothing, full stop; the iOS-Safari case is the only non-Chromium trigger this component knows.
   **iPadOS detection is not UA-substring alone**: since iPadOS 13, Safari sends a *desktop* UA by
   default (no `iPad` token at all), so the detector also treats `platform === 'MacIntel' &&
   maxTouchPoints > 1` as iPad — the standard disambiguator from a real Mac, which reports 0 touch
   points.
2. The visitor has produced a **meaningful engagement signal**: at least **two distinct in-app
   navigations** (nav-dock destination switches or route changes) since the current circuit/session
   started. Tracked via `NavigationManager.LocationChanged` in `InstallPrompt.razor`, in-memory only —
   a hard reload resets the counter, because a reload is structurally a new first paint and re-earns
   nothing.
3. **The person has booked a class** (#7543, DEC-299 / D33): the second in-app navigation asks once, through `IStudentBookingClient.HasBookedAsync`, whether this person has any booking in any studio, and only then signals engagement — so the sheet is never shown at the first sign-in, only after the first booking. A read that fails leaves the sheet hidden.
4. The visitor has not dismissed the banner within the last **30 days**, and has not already installed
   (see Dismissal below).
5. `CookieConsent` has reached a **decided** state (`window.flowosConsent.get().decided === true`).
   The two are both bottom-anchored transient banners; rather than stack or reorder z-index between
   them, install-prompt simply waits — consent is legally prior and, in practice, is resolved before
   two navigations happen anyway.

This is a **conjunction**, not a timer: no `setTimeout`, no "N seconds on page." Time-on-page is not
engagement — a tab left open overnight is not a signal, two deliberate navigations are.

## iOS Safari variant — instructional, not actionable

iOS exposes no programmatic install API at all — there is no `.prompt()` to call, so trigger 1(b)
above renders a **different body**, not the same banner with a disabled button:

- Copy leads with the inline `share` FlowIcon (Small tier, 16–18px) then names the exact gesture:
  **Поділитися → «На екран Додому»** (Share → Add to Home Screen). No live element performs this for
  the visitor — iOS gives no API to trigger it, only to describe it.
- **One key, not two**: **«Зрозуміло»** (Got it), styled as the ghost key — there is nothing to
  accept, so no primary `--take` key exists in this variant. Acknowledging persists the same
  `flowos-install-dismissed` timestamp and 30-day floor as the Chromium path's «Не зараз» — one state
  machine, two trigger paths, not a parallel one.
- **"Already installed" substitute**: iOS never fires `appinstalled`. `install-prompt.js` instead
  checks `navigator.standalone === true` on load — the visitor is already running the installed
  PWA — and persists `flowos-install-installed: true` permanently, identically to the Chromium path's
  `appinstalled` listener.
- Everything else — engagement gate, consent-decided gate, placement, z-index, entrance animation —
  is shared, unmodified, with the Chromium variant. See `mockup.html` for the instructional layout.

## Dismissal

- The **«Не зараз»** key hides the banner for the current visit and persists a dismissal timestamp
  (`localStorage`, key `flowos-install-dismissed`). The banner does not re-show until 30 days have
  elapsed since that timestamp — not "never again": a visitor's context changes, and a permanent
  suppression would need its own re-entry point that nothing in this scope provides.
- If the browser fires `appinstalled` (or `getInstalledRelatedApps()` reports it), `install-prompt.js`
  persists `flowos-install-installed: true` and the banner never shows again — permanently, no 30-day
  reset. An installed visitor has nothing left to be prompted for.
- Accepting (**«Встановити»**) calls the deferred prompt's `.prompt()`, and whatever the resulting
  `userChoice` is, the banner hides — a declined install still consumes the browser's one-shot deferred
  event, so re-showing immediately would just re-ask against a `beforeinstallprompt` that will not fire
  again this session. The dismissal timestamp is written on decline too, so the 30-day floor applies
  identically to "not now" and "no thanks."
- The iOS Safari variant has no accept path (see below) — its single key writes the same dismissal
  timestamp as «Не зараз»/decline, so the 30-day floor is identical across every trigger.

## Layout

**Chromium path**: one line of copy (why install — offline + one-tap launch, in the visitor's
language) plus two keys, left→right: **«Встановити»** (primary, `--take`) and **«Не зараз»** (ghost).

**iOS Safari path**: one line of instructional copy naming the Share → Add-to-Home-Screen gesture
(inline Small-tier `share` FlowIcon) plus a single **«Зрозуміло»** ghost key — no primary key, nothing
to accept.

Both share the same visual family as `CookieConsent`'s collapsed notice — single row, no
manager/expansion state.

## Placement — bottom-anchored, above the dock, never over it

Same law as `CookieConsent` §12: the nav-dock is permanent and carries the primary action, so the
transient banner is the one that moves. `InstallPrompt` offsets by `--bottom-bar-h` exactly like
`CookieConsent`, and sits **below** it in z-order (`z-index: 39` vs. `CookieConsent`'s `40`) — moot in
practice per the consent-decided gate above, but ordered defensively rather than left undefined.

**Implementation note (#3936 review fix, P1; reproven for #3946):** the `display` that lays copy and
keys out in a row must never sit on any `[hidden]`-bearing element — an author `display` on that same
element beats the UA `[hidden]{display:none}` rule regardless of specificity. This bit twice: first on
the root (banner visible on first paint, neither key able to hide it), then again when the two variant
bodies were added — `data-install-variant-chromium`/`-ios` each carried `hidden` directly on the same
element as `.ip-body`'s `display:flex`, so both variants rendered stacked regardless of which was
"hidden" (caught live via a raw-CDP screenshot with an iOS-Safari UA override). The root and both
variant wrappers carry `hidden` and nothing else; `.ip-body` is a non-`hidden` child of each,
mirroring `CookieConsent`'s `.cc`, which likewise declares no `display` on its own root.

## API (the `.razor` half)

Static localized markup only (no `@rendermode`, no inline handlers — CSP), scoped `.razor.css`.
Mounted in `MainLayout.razor` — the authenticated shell, next to `FlowDock` — not document-level in
`App.razor` like `CookieConsent`: installability is meaningless on anonymous public/landing pages,
which never render the nav-dock this signal counts against, and `MainLayout` is where a
`NavigationManager` naturally scopes to the authenticated circuit the engagement count is about.

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| *(none)* | | | strings from `IStringLocalizer`; behaviour from `install-prompt.js` |

## States

`default` · `hover` · `focus-visible` · `press` on both keys, obeying the press/interaction law (§1).
Entrance: the same sanctioned slide-up as `CookieConsent` on first show; nothing animates at rest.

## Accessibility

`role="region"`, `aria-label` naming the install offer; every key (both Chromium-path keys, the single
iOS-path key) is a real `<button>` element, ≥44px touch target; AA contrast in both themes;
dismissible by keyboard (Tab to the dismiss/acknowledge key, Enter). The inline `share` FlowIcon in the
iOS copy is decorative (the surrounding text already names the action) — no separate `aria-label` on
the glyph itself.

## Wide-viewport placement (#4972)

At **`min-width: 768px`** (the desktop breakpoint already used for `AccountLayout`/`FlowCalendar`),
the banner stops spanning the width of the page and anchors instead as a **quiet corner card, near
the header** — `top` (below `.flow-header`, offset clear of its bottom hairline), `right`-anchored,
`width: min(360px, …)`. Below 768px it stays the full-width bottom-anchored band described above.

This is a **placement change only** — content, copy, keys, both variant bodies (Chromium/iOS), and
every gate (engagement count, consent-decided, 30-day dismissal floor) are byte-for-byte the same as
the narrow layout. The owner review that opened #4972 was reacting to a desktop card that was "the
largest thing on screen" on an otherwise-empty page — the fix is footprint, not a new control: no new
icon, no icon-only affordance, no popover. Inventing a compact icon-button variant was considered and
rejected for this task — there is no install/download glyph in the `FlowIcon` registry today, and
adding one is its own canon-reviewed decision, not a P4 task's to make silently.

A single CSS breakpoint switches both position and width; there is no JS branch on viewport, matching
`component-canon.md`'s "CSS breakpoint, never `if (IsMobile)`" rule (§6b, §page-canon "Responsive
disclosure").

See `mockup.html` → *desktop, quiet corner placement* for the exact panel.

## Out of scope

Web-push permission wiring is a **separate** system surface (#3841) with its own consent/quiet-hours
model — this component only ever asks about installation.
