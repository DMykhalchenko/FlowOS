// SPDX-License-Identifier: Apache-2.0
// #9246 (boards SpaceBook, SpaceBookSignedIn; D52-E2, board-authoring §5) — the booking sheet over `/p/{slug}?book=<slot>` is a place in the URL,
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
            if (ownsEntry) {
                ownsEntry = false;
                window.history.back();
            } else {
                replaceWith(link.href);
            }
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

    window.addEventListener('popstate', function () { ownsEntry = false; });
})();
