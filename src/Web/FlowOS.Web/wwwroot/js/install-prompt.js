// SPDX-License-Identifier: Apache-2.0
// Install-prompt state + beforeinstallprompt capture + iOS-Safari instructional variant
// (docs/ui/components/InstallPrompt/spec.md, #3840/#3946).
// Mirrors consent.js / attribution.js: a first-party IIFE persisting to localStorage, exposing a small
// `window.flowosInstallPrompt` API. The banner MARKUP (both variant bodies) is rendered statically +
// localized by InstallPrompt.razor; this file owns only state, the deferred beforeinstallprompt event
// / iOS detection, variant selection, and dismissal/installed persistence. CSP-safe: no inline
// handlers, no inline styles.
(function () {
    var DISMISSED_KEY = 'flowos-install-dismissed';
    var INSTALLED_KEY = 'flowos-install-installed';
    var DISMISS_FLOOR_MS = 30 * 24 * 60 * 60 * 1000; // 30 days (DEC-299, #7543) — "not now", not "never again"

    var deferredEvent = null;
    var engaged = false;

    // iOS never fires beforeinstallprompt at all — no fallback, no timer, a structurally separate
    // trigger. Scoped to iOS Safari specifically: other iOS browsers (Chrome/Firefox/Edge-iOS) share
    // WebKit but have their own Share-sheet chrome, out of scope here (spec: "full stop" otherwise).
    // #3946 review fix — iPadOS 13+ sends a DESKTOP UA by default ("Macintosh...", no iPad/iPhone/iPod
    // token at all), so the UA regex alone misses every default-configuration iPad — the primary
    // device class this variant targets. The standard disambiguator from a real Mac: touch. A Mac
    // reports maxTouchPoints 0; an iPad masquerading as one still reports its real touch capability.
    var isIosSafari = (/iPad|iPhone|iPod/.test(navigator.userAgent) ||
        (navigator.platform === 'MacIntel' && navigator.maxTouchPoints > 1)) &&
        !/CriOS|FxiOS|EdgiOS/.test(navigator.userAgent);

    // navigator.standalone is iOS Safari's substitute for the (never-fired) appinstalled event.
    function isIosStandalone() {
        return isIosSafari && navigator.standalone === true;
    }

    // #3936 review fix (P2) — root is resolved FRESH on every call, never cached. The old `wire()`
    // queried it once at DOMContentLoaded; MainLayout (where this component lives) is not the first
    // paint on a login or public route, so on that path the node did not exist yet and root stayed
    // null forever. Even where it did exist at DOMContentLoaded, a shell → public → shell round trip
    // (AccountLayout/LandingLayout do not nest MainLayout) leaves the ORIGINAL node detached, and every
    // listener on it hangs silently on a corpse. Resolving fresh — and delegating clicks on `document`
    // rather than the cached node — makes a stale reference structurally impossible.
    function root() {
        return document.querySelector('[data-install-prompt]');
    }

    function isInstalled() {
        if (isIosStandalone()) {
            persistInstalled();
            return true;
        }
        try { return localStorage.getItem(INSTALLED_KEY) === 'true'; } catch { return false; }
    }

    function dismissedRecently() {
        try {
            var raw = localStorage.getItem(DISMISSED_KEY);
            if (!raw) return false;
            var at = parseInt(raw, 10);
            return !isNaN(at) && (Date.now() - at) < DISMISS_FLOOR_MS;
        } catch {
            return false;
        }
    }

    // Both bottom-anchored transient banners; rather than stack or reorder z-index against
    // CookieConsent, this one simply waits for a decided consent state (spec: "InstallPrompt §when it
    // shows"). window.flowosConsent may not exist yet at first check — a missing API reads as
    // "not decided" (never show), the safe default.
    function consentDecided() {
        try {
            return !!(window.flowosConsent && window.flowosConsent.get().decided);
        } catch {
            return false;
        }
    }

    function persistDismissed() {
        try { localStorage.setItem(DISMISSED_KEY, String(Date.now())); } catch { /* ignore */ }
    }

    function persistInstalled() {
        try { localStorage.setItem(INSTALLED_KEY, 'true'); } catch { /* ignore */ }
    }

    function maybeShow() {
        var el = root();
        if (!el || !engaged) return;
        // D52-X109 (#13771): the question after a booking is answered first; the sheet does not cover it.
        // Back from a checkout or the guest door the question is still being read, and the address says it is coming.
        if (document.querySelector('[data-after-booking-open]') || /[?&]booked=/.test((window.location && window.location.search) || '')) return;
        // Trigger 1: either a deferred beforeinstallprompt (Chromium) or plain iOS Safari (iOS never
        // fires that event at all — see isIosStandalone/isInstalled for the "already installed" half
        // of that trigger).
        var variant = deferredEvent ? 'chromium' : (isIosSafari ? 'ios' : null);
        if (!variant) return;
        if (isInstalled() || dismissedRecently() || !consentDecided()) return;

        var chromiumBody = el.querySelector('[data-install-variant-chromium]');
        var iosBody = el.querySelector('[data-install-variant-ios]');
        if (chromiumBody) chromiumBody.hidden = variant !== 'chromium';
        if (iosBody) iosBody.hidden = variant !== 'ios';
        el.hidden = false;
    }

    function hide() {
        var el = root();
        if (el) el.hidden = true;
    }

    // Chromium-family only. On iOS Safari this never fires — the iOS variant trigger in maybeShow()
    // is not a fallback for it, it is a separate static check. Anything else that fires neither
    // (not installable, already installed, iOS in a non-Safari shell) shows nothing, full stop.
    window.addEventListener('beforeinstallprompt', function (e) {
        e.preventDefault();
        deferredEvent = e;
        maybeShow();
    });

    window.addEventListener('appinstalled', function () {
        persistInstalled();
        hide();
        deferredEvent = null;
    });

    // Delegated on `document` — same reason as app.js's password-reveal/theme toggles: it survives
    // Blazor Server re-renders (a fresh `.ip` node after any re-render is still under `document`) and
    // works under CSP `script-src 'self'` (no inline handlers). This also replaces the old one-shot
    // `wire()` entirely: there is nothing left to (re-)attach per node, so a node created after
    // DOMContentLoaded — the common case, since MainLayout is not always the first paint — is live
    // from the moment it exists, with no re-init hook of any kind required.
    document.addEventListener('click', function (e) {
        if (e.target.closest('[data-install-accept]')) {
            if (!deferredEvent) { hide(); return; }
            var toPrompt = deferredEvent;
            deferredEvent = null;
            // beforeinstallprompt is one-shot: whatever userChoice comes back, the browser will not
            // fire it again this session, so the 14-day floor applies identically to accept and
            // decline — an accepted install is still caught permanently by isInstalled() via the
            // appinstalled listener above, so writing this here does not shorten a real install.
            persistDismissed();
            hide();
            toPrompt.prompt();
            return;
        }

        if (e.target.closest('[data-install-dismiss]')) {
            persistDismissed();
            hide();
        }
    });

    window.flowosInstallPrompt = {
        // Called by InstallPrompt.razor once the visitor has made >=2 in-app navigations this circuit AND has booked a class (#7543: never at the first sign-in).
        notifyEngagement: function () {
            engaged = true;
            maybeShow();
        }
    };
})();
