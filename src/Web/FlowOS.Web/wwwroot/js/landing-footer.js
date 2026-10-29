// SPDX-License-Identifier: Apache-2.0
// #9105 — the phone footer's link groups are an accordion (boards LandingPhoneFooter / LandingPhoneFooterOpen): one toggle per group, collapsed by default,
// each independent of the others. The CSS keys off `aria-expanded` on the toggle, so this script only flips that attribute.
//
// A plain delegated script and not a Blazor module for the reason landing-menu.js is one: the public pages are static SSR and the visitor may never get a
// circuit. From 768px the groups are not collapsible (the footer is a row there), so the toggles are marked expanded and taken out of the tab order; the
// state of a toggle on a phone is not remembered across the breakpoint.
(function () {
    'use strict';

    var WIDE = window.matchMedia ? window.matchMedia('(min-width: 768px)') : null;

    function toggles() { return document.querySelectorAll('[data-lp-footer-toggle]'); }

    // Idempotent, so it can run after every re-render: it forces the wide state and never touches a phone group's own open/closed state.
    function sync() {
        var wide = !!WIDE && WIDE.matches;
        Array.prototype.forEach.call(toggles(), function (t) {
            if (wide) {
                t.setAttribute('aria-expanded', 'true');
                t.setAttribute('tabindex', '-1');
            } else {
                t.removeAttribute('tabindex');
            }
        });
    }

    function collapseAll() {
        Array.prototype.forEach.call(toggles(), function (t) { t.setAttribute('aria-expanded', 'false'); });
    }

    document.addEventListener('click', function (e) {
        var t = e.target.closest ? e.target.closest('[data-lp-footer-toggle]') : null;
        if (!t || (WIDE && WIDE.matches)) return;
        t.setAttribute('aria-expanded', t.getAttribute('aria-expanded') === 'true' ? 'false' : 'true');
    });

    if (WIDE && WIDE.addEventListener) {
        WIDE.addEventListener('change', function () { if (!WIDE.matches) collapseAll(); sync(); });
    }
    // The script can run before the footer is parsed, and the circuit's first render replaces the footer's elements with the server's
    // (collapsed, tabbable) ones: sync again whenever the page's elements change, debounced.
    var queued = false;
    function resync() {
        if (queued) return;
        queued = true;
        setTimeout(function () { queued = false; sync(); }, 50);
    }
    if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', sync);
    else sync();
    new MutationObserver(resync).observe(document, { childList: true, subtree: true });
})();
