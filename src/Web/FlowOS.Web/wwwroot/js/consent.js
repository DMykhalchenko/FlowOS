// Cookie-consent state + banner controller (docs/ui/components/CookieConsent/spec.md, #3340).
// First-party only, no third-party script: this is the PREREQUISITE the consent-gated analytics tag
// layer (#2636) reads — the tag layer subscribes to `flowos:consent-changed` and upgrades Consent
// Mode only after an explicit grant. Default is DENIED, so a page that loads before a decision fires
// no gated tag.
//
// Mirrors attribution.js / theme.js: an IIFE persisting to localStorage AND a cookie mirror (so a
// server-side reader can see the choice too), exposing a small `window.flowosConsent` API. The banner
// MARKUP is rendered statically + localized by CookieConsent.razor; this file owns only state,
// show/hide, the category toggles, and the change event. CSP-safe: no inline handlers, no inline
// styles — listeners are wired here, classes toggled here.
(function () {
    var STORAGE_KEY = 'flowos-consent';
    var COOKIE_NAME = 'flowos-consent';
    var VERSION = 1;

    function denied() {
        return { essential: true, analytics: false, marketing: false, decided: false, v: VERSION };
    }

    function normalize(raw) {
        if (!raw || typeof raw !== 'object') return null;
        return {
            essential: true,
            analytics: raw.analytics === true,
            marketing: raw.marketing === true,
            decided: raw.decided === true,
            v: VERSION
        };
    }

    function readStored() {
        try {
            var raw = localStorage.getItem(STORAGE_KEY);
            if (raw) return normalize(JSON.parse(raw));
        } catch (e) { /* fall through to cookie */ }
        try {
            var match = document.cookie.match(/(?:^|;\s*)flowos-consent=([^;]+)/);
            if (match) return normalize(JSON.parse(decodeURIComponent(match[1])));
        } catch (e) { /* ignore */ }
        return null;
    }

    function persist(state) {
        try {
            localStorage.setItem(STORAGE_KEY, JSON.stringify(state));
        } catch (e) {
            // Storage unavailable (private mode / quota) — the cookie mirror still carries the choice.
        }
        document.cookie = COOKIE_NAME + '=' + encodeURIComponent(JSON.stringify(state)) +
            '; Path=/; Max-Age=15552000; SameSite=Lax';
    }

    var state = readStored() || denied();

    function commit(next) {
        state = normalize(next);
        state.decided = true;
        persist(state);
        hide();
        try {
            window.dispatchEvent(new CustomEvent('flowos:consent-changed', { detail: state }));
        } catch (e) { /* CustomEvent unsupported — the persisted state is still authoritative */ }
    }

    // ── Banner DOM wiring ─────────────────────────────────────────────────────
    var root, notice, manager;

    function el(sel) { return root ? root.querySelector(sel) : null; }

    function show(showManager) {
        if (!root) return;
        root.hidden = false;
        if (notice) notice.hidden = !!showManager;
        if (manager) manager.hidden = !showManager;
        if (showManager) reflectToggles();
    }

    function hide() {
        if (root) root.hidden = true;
    }

    function toggleValue(name) {
        var t = el('[data-cc-toggle="' + name + '"]');
        return t ? t.getAttribute('aria-checked') === 'true' : false;
    }

    function setToggle(name, on) {
        var t = el('[data-cc-toggle="' + name + '"]');
        if (!t) return;
        t.setAttribute('aria-checked', on ? 'true' : 'false');
        t.classList.toggle('on', on);
    }

    // Reflect the current stored state onto the manager's toggles (used when re-opening).
    function reflectToggles() {
        setToggle('analytics', state.analytics);
        setToggle('marketing', state.marketing);
    }

    function onToggleClick(name) {
        setToggle(name, !toggleValue(name));
    }

    function wire() {
        // Re-entry: any element carrying [data-cc-open] (footer link, settings row) re-opens the
        // manager. Delegated on document so it survives Blazor enhanced-navigation DOM swaps.
        document.addEventListener('click', function (e) {
            var opener = e.target.closest && e.target.closest('[data-cc-open]');
            if (opener) {
                e.preventDefault();
                show(true);
            }
        });

        root = document.querySelector('[data-cookie-consent]');
        if (!root) return;
        notice = el('[data-cc-notice]');
        manager = el('[data-cc-manager]');

        var acceptAll = el('[data-cc-accept-all]');
        var reject = el('[data-cc-reject]');
        var manage = el('[data-cc-manage]');
        var save = el('[data-cc-save]');

        if (acceptAll) acceptAll.addEventListener('click', function () {
            commit({ analytics: true, marketing: true });
        });
        if (reject) reject.addEventListener('click', function () {
            commit({ analytics: false, marketing: false });
        });
        if (manage) manage.addEventListener('click', function () { show(true); });
        if (save) save.addEventListener('click', function () {
            commit({ analytics: toggleValue('analytics'), marketing: toggleValue('marketing') });
        });

        ['analytics', 'marketing'].forEach(function (name) {
            var t = el('[data-cc-toggle="' + name + '"]');
            if (t) t.addEventListener('click', function () { onToggleClick(name); });
        });

        // First visit → collapsed notice; an existing decision keeps it hidden.
        if (!state.decided) show(false);
    }

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', wire);
    } else {
        wire();
    }

    window.flowosConsent = {
        // Current consent state: { essential, analytics, marketing, decided, v }.
        get: function () { return { essential: true, analytics: state.analytics, marketing: state.marketing, decided: state.decided, v: state.v }; },
        // Re-open the manager so a visitor can change their mind (footer link / settings row).
        open: function () { show(true); },
        // Programmatic grant, e.g. { analytics: true, marketing: false }.
        accept: function (categories) { commit(categories || {}); }
    };
})();
