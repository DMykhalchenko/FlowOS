// SPDX-License-Identifier: Apache-2.0
// #8850 (D52-S8; boards PublicProfileBack, SpacePublicBack, DeskPublicBack, DeskSpacePublicBack, SpaceClassesBack, DeskSpaceClassesBack,
// PractitionersPhoneBack, PractitionersBack) — the «‹» on the left of a public page's header. It is in the markup of every public header,
// `hidden`, and this script shows it only when there is somewhere to go back to INSIDE FlowOS: an entry from Instagram, a search result or a
// shared link has none, and a standalone PWA has no browser back to fall back on.
//
// A plain delegated script and not a Blazor module for the reason landing-menu.js is one: the public pages are static SSR and the visitor
// may never get a circuit. Inert on any page without a `[data-pub-back]`.
//
// `document.referrer` cannot answer «did FlowOS send me here»: the app answers every page with `Referrer-Policy: no-referrer`, so it is empty
// on every load, from inside or outside. So the script asks the page BEFORE: a click on a same-origin link leaves a timestamp in
// sessionStorage, and the next document load within MARK_TTL consumes it. That is the answer for THIS history entry, and it is written into the
// entry's own `history.state` (`flowosBack`) so a reload, a bfcache restore and Back/Forward over it give the same answer later.
// A circuit's own navigation (Blazor's `_index` above 0, or an `enhancedload`) is a FlowOS page behind by construction.
//
// A cold entry — a typed address, a link from another site, the first launch of a standalone PWA — has no mark and shows no button.
// `history.length` of 1 (a link opened in a new tab) shows none either, whatever the mark says: there is nothing to go back to.
(function () {
    'use strict';

    var MARK_KEY = 'flowos.pubback.mark';
    var MARK_TTL = 30000; // ms from the click to the document load it caused — long enough for a slow phone connection
    var movedInDocument = false;

    function readMark() {
        try {
            var raw = window.sessionStorage.getItem(MARK_KEY);
            window.sessionStorage.removeItem(MARK_KEY);
            var at = raw === null ? NaN : Number(raw);
            return !isNaN(at) && Date.now() - at >= 0 && Date.now() - at < MARK_TTL;
        } catch {
            return false;
        }
    }

    function writeMark() {
        try {
            window.sessionStorage.setItem(MARK_KEY, String(Date.now()));
        } catch {
            // Storage blocked (private mode, an embedded browser): the button stays hidden, which is the safe side.
        }
    }

    function entryFlag() {
        var state = window.history.state;
        return state && typeof state.flowosBack === 'boolean' ? state.flowosBack : null;
    }

    function remember(back) {
        try {
            window.history.replaceState(Object.assign({}, window.history.state || {}, { flowosBack: back }), '');
        } catch {
            // replaceState refused: the answer is still held in `loadBack` for this document.
        }
    }

    // Decided once per document load, before anything else can navigate: the mark belongs to this load.
    var loadBack = (function () {
        var existing = entryFlag();
        var marked = readMark();
        if (existing !== null) return existing;
        var state = window.history.state;
        var circuitBehind = !!state && typeof state._index === 'number' && state._index > 0;
        var back = (marked && window.history.length > 1) || circuitBehind;
        remember(back);
        return back;
    })();

    function canGoBack() {
        var flag = entryFlag();
        if (flag !== null) return flag;
        var state = window.history.state;
        if (state && typeof state._index === 'number' && state._index > 0) return true;
        return movedInDocument || loadBack;
    }

    function reveal() {
        var buttons = document.querySelectorAll('[data-pub-back]');
        if (!buttons.length) return;
        var show = canGoBack();
        for (var i = 0; i < buttons.length; i++) {
            buttons[i].hidden = !show;
        }
    }

    document.addEventListener('click', function (e) {
        var target = e.target instanceof Element ? e.target : null;
        if (!target) return;

        var back = target.closest('[data-pub-back]');
        if (back) {
            if (back.hidden) return;
            e.preventDefault();
            window.history.back();
            return;
        }

        var link = target.closest('a[href]');
        if (!link || e.defaultPrevented || e.button !== 0 || e.metaKey || e.ctrlKey || e.shiftKey || e.altKey) return;
        if (link.target && link.target !== '_self') return;
        if (link.hasAttribute('download') || link.origin !== window.location.origin) return;
        writeMark();
    }, true);

    // A page the circuit renders after the document loaded brings a fresh, hidden button: look again when the DOM changes, and when the
    // history moves under it. `reveal` only writes `hidden`, which is an attribute, so it does not retrigger itself.
    var scheduled = false;
    function schedule() {
        if (scheduled) return;
        scheduled = true;
        requestAnimationFrame(function () { scheduled = false; reveal(); });
    }

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', reveal);
    } else {
        reveal();
    }
    document.addEventListener('enhancedload', function () { movedInDocument = true; reveal(); });
    window.addEventListener('popstate', schedule);
    window.addEventListener('pageshow', schedule);
    new MutationObserver(function (mutations) {
        for (var i = 0; i < mutations.length; i++) {
            if (mutations[i].addedNodes.length) { schedule(); return; }
        }
    }).observe(document.documentElement, { childList: true, subtree: true });
})();
