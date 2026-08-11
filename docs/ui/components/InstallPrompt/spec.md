# InstallPrompt — spec

| field | value |
|---|---|
| **Type** | `InstallPrompt` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/InstallPrompt.razor` (static markup) + `wwwroot/js/install-prompt.js` (state + `beforeinstallprompt` capture) |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §13 — Install prompt (system surface) |
| **Vocabulary** | *(system surface — not Feed / Form / Settings; same kind as `CookieConsent` §12)* |
| **Mockup** | `mockup.html` — **required** beside this spec |
| **Status** | spec-done |
| **Blueprint** | [`../../blueprints/mobile-pwa-experience.md`](../../blueprints/mobile-pwa-experience.md) — PWA Install Experience |
| **Task** | #3840, blocked-by #3838 (manifest/installability) |

## What it is

An **unobtrusive, dismissible, bottom-anchored banner** offering to install FlowOS as a PWA, shown
only after a meaningful engagement signal — never on first paint, never blocking content. It is a
system surface, the same kind as `CookieConsent` (§12): not a Feed, not a Form, not a §4 modal.

## When it shows — the engagement signal (named explicitly, not left implicit)

The banner shows when **all** of the following hold:

1. The browser has already fired `beforeinstallprompt` and `install-prompt.js` captured/deferred it
   (`event.preventDefault()`) — Chromium-family browsers only; if the event never fires (Safari,
   already installed, not installable) the banner never shows, full stop.
2. The visitor has produced a **meaningful engagement signal**: at least **two distinct in-app
   navigations** (nav-dock destination switches or route changes) since the current circuit/session
   started. Tracked via `NavigationManager.LocationChanged` in `InstallPrompt.razor`, in-memory only —
   a hard reload resets the counter, because a reload is structurally a new first paint and re-earns
   nothing.
3. The visitor has not dismissed the banner within the last **14 days**, and has not already installed
   (see Dismissal below).
4. `CookieConsent` has reached a **decided** state (`window.flowosConsent.get().decided === true`).
   The two are both bottom-anchored transient banners; rather than stack or reorder z-index between
   them, install-prompt simply waits — consent is legally prior and, in practice, is resolved before
   two navigations happen anyway.

This is a **conjunction**, not a timer: no `setTimeout`, no "N seconds on page." Time-on-page is not
engagement — a tab left open overnight is not a signal, two deliberate navigations are.

## Dismissal

- The **«Не зараз»** key hides the banner for the current visit and persists a dismissal timestamp
  (`localStorage`, key `flowos-install-dismissed`). The banner does not re-show until 14 days have
  elapsed since that timestamp — not "never again": a visitor's context changes, and a permanent
  suppression would need its own re-entry point that nothing in this scope provides.
- If the browser fires `appinstalled` (or `getInstalledRelatedApps()` reports it), `install-prompt.js`
  persists `flowos-install-installed: true` and the banner never shows again — permanently, no 14-day
  reset. An installed visitor has nothing left to be prompted for.
- Accepting (**«Встановити»**) calls the deferred prompt's `.prompt()`, and whatever the resulting
  `userChoice` is, the banner hides — a declined install still consumes the browser's one-shot deferred
  event, so re-showing immediately would just re-ask against a `beforeinstallprompt` that will not fire
  again this session. The dismissal timestamp is written on decline too, so the 14-day floor applies
  identically to "not now" and "no thanks."

## Layout

One line of copy (why install — offline + one-tap launch, in the visitor's language) plus two keys,
left→right: **«Встановити»** (primary, `--take`) and **«Не зараз»** (ghost). Same visual family as
`CookieConsent`'s collapsed notice — single row, no manager/expansion state, because there is only one
decision here, not three category toggles.

## Placement — bottom-anchored, above the dock, never over it

Same law as `CookieConsent` §12: the nav-dock is permanent and carries the primary action, so the
transient banner is the one that moves. `InstallPrompt` offsets by `--bottom-bar-h` exactly like
`CookieConsent`, and sits **below** it in z-order (`z-index: 39` vs. `CookieConsent`'s `40`) — moot in
practice per the consent-decided gate above, but ordered defensively rather than left undefined.

**Implementation note (#3936 review fix, P1):** the `display` that lays copy and keys out in a row
must never sit on the `[hidden]`-bearing root — an author `display` on that same element beats the UA
`[hidden]{display:none}` rule regardless of specificity, so the banner rendered on first paint on
every shell page with neither key able to hide it. A `.ip-body` wrapper inside the root carries the
flex row instead; the root itself declares no `display` at all, mirroring `CookieConsent`'s `.cc`.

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

`role="region"`, `aria-label` naming the install offer; both keys are real `<button>` elements,
≥44px touch target; AA contrast in both themes; dismissible by keyboard (Tab to «Не зараз», Enter).

## Out of scope

Web-push permission wiring is a **separate** system surface (#3841) with its own consent/quiet-hours
model — this component only ever asks about installation.
