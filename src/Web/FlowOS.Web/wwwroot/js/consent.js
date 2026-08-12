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

    // The policy version a decision was given under. Bumping it re-asks EVERY visitor, which is the only
    // honest option when a policy changes: a stored `decided:true` says what someone agreed to, and after
    // the text changes it no longer says that. It is also the lever for invalidating decisions that were
    // never really made — #3623 covered the save dock with this banner, so a host pressing «Створити слот»
    // pressed «Прийняти всі», and nothing distinguishes those records from a genuine accept-all.
    //
    // 1 → 2 (#3630) invalidates every decision taken before that fix shipped.
    //
    // KEEP IN SYNC: .claude/skills/verify/claims.js seeds a decided state at CONSENT_SEED_VERSION so the
    // banner does not sit over the dock for every claim. A bump here without one there re-breaks the whole
    // harness — the claim `consent-version-bump-actually-re-asks` asserts the two match, so the drift
    // fails loudly instead of quietly eating dock clicks.
    var VERSION = 2;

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

    // A decision is only valid for the version it was given under, so the version is COMPARED here —
    // before normalize(), which stamps the current VERSION onto whatever it is handed and would erase the
    // very difference being tested. That erasure is why the field used to be inert: it was written on
    // every save and read by nobody, so bumping VERSION invalidated nothing and the notice never
    // re-appeared (#3630). A lever that looks like it works and does nothing is worse than no lever —
    // the next privacy-policy change would have used it and silently kept the old consents.
    //
    // A state stored before versioning existed carries no `v` at all, so it is rejected too. That is
    // correct: an unknown version is not the current one, and re-asking is the safe direction.
    function acceptedForThisVersion(raw) {
        if (!raw || typeof raw !== 'object' || raw.v !== VERSION) return null;
        return normalize(raw);
    }

    function readStored() {
        try {
            var raw = localStorage.getItem(STORAGE_KEY);
            if (raw) return acceptedForThisVersion(JSON.parse(raw));
        } catch (e) { /* fall through to cookie */ }
        try {
            var match = document.cookie.match(/(?:^|;\s*)flowos-consent=([^;]+)/);
            if (match) return acceptedForThisVersion(JSON.parse(decodeURIComponent(match[1])));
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

    // Publish the band the notice occupies, measured from the VIEWPORT BOTTOM (its height plus its own
    // bottom offset), into --consent-band-h. It is the mirror of --bottom-bar-h (radzen-theme.css): that
    // token lets the notice yield to a fixed bottom BAR, this one lets a surface yield to the NOTICE.
    //
    // It exists because yielding to bars was only half the collision (#3930). A surface whose content
    // cannot scroll has no way to move out from under the notice: AccountLayout centres its card in
    // 100dvh, so at 390x844 the EN|UA switcher hit-tested to `.cc-copy` on forgot-password,
    // reset-password AND sign-in — 100% covered, unpressable until consent was answered. The control a
    // visitor who cannot read the page needs first was behind a notice written in the language they may
    // not read.
    //
    // MEASURED, not estimated, unlike --bottom-bar-h's static terms: this height is not a constant —
    // locale, copy wrapping and the expanded manager all change it, and a static estimate re-breaks the
    // fix silently in whichever language it was not measured in. Set via CSSOM (not a style attribute),
    // which CSP does not gate.
    var bandRaf = 0;
    function publishBand() {
        bandRaf = 0;
        var band = 0;
        if (root && !root.hidden) {
            var r = root.getBoundingClientRect();
            // A DISMISSED notice stays in the DOM at 0x0 (#3623/#3624) — measure a non-zero rect, never
            // element presence, or a hidden banner reserves space nothing occupies.
            if (r.height > 0) band = Math.max(0, Math.ceil(window.innerHeight - r.top));
        }
        document.documentElement.style.setProperty('--consent-band-h', band + 'px');
    }

    function scheduleBand() {
        if (bandRaf) return;
        bandRaf = window.requestAnimationFrame ? window.requestAnimationFrame(publishBand) : setTimeout(publishBand, 16);
    }

    function show(showManager) {
        if (!root) return;
        root.hidden = false;
        if (notice) notice.hidden = !!showManager;
        if (manager) manager.hidden = !showManager;
        if (showManager) reflectToggles();
        scheduleBand();
    }

    function hide() {
        if (root) root.hidden = true;
        scheduleBand();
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

        // The band changes without any click of ours: «Керувати» swaps the collapsed notice for the
        // taller manager, a rotation or an on-screen keyboard changes innerHeight, and a late webfont
        // reflows the copy. Observe the element rather than re-publishing at each call site.
        if (window.ResizeObserver) new ResizeObserver(scheduleBand).observe(root);
        window.addEventListener('resize', scheduleBand);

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
