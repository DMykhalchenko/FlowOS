// Install-prompt state + beforeinstallprompt capture (docs/ui/components/InstallPrompt/spec.md, #3840).
// Mirrors consent.js / attribution.js: a first-party IIFE persisting to localStorage, exposing a small
// `window.flowosInstallPrompt` API. The banner MARKUP is rendered statically + localized by
// InstallPrompt.razor; this file owns only state, the deferred beforeinstallprompt event, and
// dismissal/installed persistence. CSP-safe: no inline handlers, no inline styles.
(function () {
    var DISMISSED_KEY = 'flowos-install-dismissed';
    var INSTALLED_KEY = 'flowos-install-installed';
    var DISMISS_FLOOR_MS = 14 * 24 * 60 * 60 * 1000; // 14 days — "not now", not "never again"

    var deferredEvent = null;
    var engaged = false;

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
        try { return localStorage.getItem(INSTALLED_KEY) === 'true'; } catch (e) { return false; }
    }

    function dismissedRecently() {
        try {
            var raw = localStorage.getItem(DISMISSED_KEY);
            if (!raw) return false;
            var at = parseInt(raw, 10);
            return !isNaN(at) && (Date.now() - at) < DISMISS_FLOOR_MS;
        } catch (e) {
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
        } catch (e) {
            return false;
        }
    }

    function persistDismissed() {
        try { localStorage.setItem(DISMISSED_KEY, String(Date.now())); } catch (e) { /* ignore */ }
    }

    function persistInstalled() {
        try { localStorage.setItem(INSTALLED_KEY, 'true'); } catch (e) { /* ignore */ }
    }

    function maybeShow() {
        var el = root();
        if (!el || !deferredEvent || !engaged) return;
        if (isInstalled() || dismissedRecently() || !consentDecided()) return;
        el.hidden = false;
    }

    function hide() {
        var el = root();
        if (el) el.hidden = true;
    }

    // Chromium-family only. If this never fires (Safari, not installable, already installed) the
    // banner never shows — full stop, no fallback UI.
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
        // Called by InstallPrompt.razor once the visitor has made >=2 in-app navigations this circuit.
        notifyEngagement: function () {
            engaged = true;
            maybeShow();
        }
    };
})();
