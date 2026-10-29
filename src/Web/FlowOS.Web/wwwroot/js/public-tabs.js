// SPDX-License-Identifier: Apache-2.0
// #9025 — the tabs of the public desk frame (`/s/{slug}?tab=…`, `/p/{slug}?tab=…`) are links, so that a tab is a place in the URL that can be
// shared and works before a circuit exists. A plain link click writes a history entry, so Back walked every tab the visitor had opened before
// it left the page. A tab is a view of the same page, not a step away from it: the click REPLACES the entry.
//
// A plain delegated script and not a Blazor handler for the reason public-back.js is one: the public pages are static SSR and the visitor
// may never get a circuit, and a C# click handler would not exist then. Inert on any page without a `.pub-desk-tab`.
//
// A click that asks for something else (a modifier key, a middle button, a link that opens elsewhere) is left to the browser, so «open in a new
// tab» still works. public-back.js listens in the capture phase and has already marked the click by the time this runs.
(function () {
    'use strict';

    document.addEventListener('click', function (e) {
        var target = e.target instanceof Element ? e.target : null;
        var link = target ? target.closest('a.pub-desk-tab[href]') : null;
        if (!link || e.defaultPrevented || e.button !== 0 || e.metaKey || e.ctrlKey || e.shiftKey || e.altKey) return;
        if (link.target && link.target !== '_self') return;
        if (link.hasAttribute('download') || link.origin !== window.location.origin) return;

        e.preventDefault();
        e.stopImmediatePropagation();
        if (window.Blazor && typeof window.Blazor.navigateTo === 'function') {
            window.Blazor.navigateTo(link.href, { replaceHistoryEntry: true });
        } else {
            window.location.replace(link.href);
        }
    });
})();
