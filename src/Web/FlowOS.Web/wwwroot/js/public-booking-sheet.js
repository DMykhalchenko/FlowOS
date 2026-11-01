// SPDX-License-Identifier: Apache-2.0
// #9246, #9247 (boards SpaceBook, SpaceBookSignedIn; D52-E2, board-authoring §5) — the booking sheet over `/p/{slug}?book=<slot>` is a place in the URL,
// and its open, its switch to another class and its close are plain links, each of which writes a history entry. Open, close, open another,
// close... left one entry apiece, so Back walked every sheet state the visitor had been through before it reached the page they came from.
//
// The rule: OPENING a sheet from the bare page pushes ONE entry (the link's own navigation, left alone), and Back undoes it. Everything else
// replaces — a switch to another class while a sheet stands, and a close that has no entry of ours to go back to (a shared `?book=` link).
// A close that DOES have our entry is the browser's own back, so «page → sheet → page» never piles up.
//
// A plain delegated script and not a Blazor handler for the reason public-tabs.js is one: the public pages are static SSR and the visitor may
// never get a circuit. Inert on any page without a `.bk-sheet-page`. A click that asks for something else (a modifier key, a middle button, a link
// that opens elsewhere) is left to the browser.
(function () {
    'use strict';

    var ownsEntry = false;

    function sheetOpen() { return document.querySelector('.bk-sheet-page') !== null; }

    function plainClick(e) {
        return !(e.defaultPrevented || e.button !== 0 || e.metaKey || e.ctrlKey || e.shiftKey || e.altKey);
    }

    function replaceWith(href) {
        if (window.Blazor && typeof window.Blazor.navigateTo === 'function') {
            window.Blazor.navigateTo(href, { replaceHistoryEntry: true });
        } else {
            window.location.replace(href);
        }
    }

    function closeTo(href) {
        if (ownsEntry) {
            ownsEntry = false;
            window.history.back();
        } else {
            replaceWith(href);
        }
    }

    function bookLink(link) {
        if (link.target && link.target !== '_self') return false;
        if (link.hasAttribute('download') || link.origin !== window.location.origin) return false;
        return link.pathname === window.location.pathname && new URL(link.href).searchParams.has('book');
    }

    document.addEventListener('click', function (e) {
        var target = e.target instanceof Element ? e.target : null;
        var link = target ? target.closest('a[href]') : null;
        if (!link || !plainClick(e)) return;

        if (link.classList.contains('bk-sheet-scrim') || link.classList.contains('bk-sheet-close')) {
            if (link.origin !== window.location.origin) return;
            e.preventDefault();
            e.stopImmediatePropagation();
            closeTo(link.href);
            return;
        }

        if (!bookLink(link)) return;
        if (sheetOpen()) {
            e.preventDefault();
            e.stopImmediatePropagation();
            replaceWith(link.href);
        } else {
            ownsEntry = true;
        }
    }, true);

    // #9247 — a swipe down closes the sheet (board-authoring §5, D52-E2: «swipe, scrim, Esc or system back»). Nothing wired it: the sheet is drawn by the
    // circuit, and sheet-swipe.js is a Blazor module BookingPage never imported. The recogniser is the one of studio-sheets.js — a dominantly-downward drag
    // of CLOSE_SWIPE that STARTED with the sheet scrolled to the top, acted on the MOVE and not the lift, because an in-app browser takes such a drag for
    // the page behind and ends it in `touchcancel` (#9203). It closes through the same path as the scrim, so history behaves the same.
    var CLOSE_SWIPE = 60;
    var armed = false, x0 = 0, y0 = 0;

    function touchSheet(target) {
        return target instanceof Element ? target.closest('.bk-sheet-page .bk-sheet') : null;
    }

    function dismiss() {
        var scrim = document.querySelector('.bk-sheet-page a.bk-sheet-scrim[href]');
        if (scrim) closeTo(scrim.href);
    }

    document.addEventListener('touchstart', function (e) {
        var sheet = touchSheet(e.target);
        var t = e.touches[0];
        armed = !!sheet && !!t && sheet.scrollTop <= 0 && !e.target.closest('[data-no-swipe]');
        if (t) { x0 = t.clientX; y0 = t.clientY; }
    }, { passive: true });

    document.addEventListener('touchmove', function (e) {
        if (!armed) return;
        var t = e.touches[0];
        if (!t) return;
        var dx = t.clientX - x0, dy = t.clientY - y0;
        if (dy > 0 && Math.abs(dy) > Math.abs(dx) && e.cancelable) e.preventDefault();
        if (dy >= CLOSE_SWIPE && Math.abs(dy) > Math.abs(dx)) {
            armed = false;
            dismiss();
        }
    }, { passive: false });

    document.addEventListener('touchend', function () { armed = false; }, { passive: true });
    document.addEventListener('touchcancel', function () { armed = false; }, { passive: true });

    window.addEventListener('popstate', function () { ownsEntry = false; });
})();
