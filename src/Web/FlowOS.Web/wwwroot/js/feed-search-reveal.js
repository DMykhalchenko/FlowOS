// SPDX-License-Identifier: Apache-2.0
// TRC-FEED-PROJECTION-001 — reveal the feed search toolbar only once the feed is scrolled (Smith 2026-07-07).
// The .ftb toolbar is collapsed (max-height:0) by default; scrolling the feed adds .feed-scrolled to the
// .me-feed shell, which slides the search open, and removes it back at the top so the search folds away.
// Mirrors landing-reveal.js: plain listener, re-inits on blazor:navigated (Blazor Server SPA nav).
(function () {
    var THRESHOLD = 8;
    var scroller = null;
    var shell = null;
    var handler = null;

    function findScroller(el) {
        var n = el ? el.parentElement : null;
        while (n && n !== document.body) {
            var oy = getComputedStyle(n).overflowY;
            if (oy === 'auto' || oy === 'scroll') return n;
            n = n.parentElement;
        }
        return document.querySelector('main.flow-content') || document.scrollingElement;
    }

    function update() {
        if (!shell || !scroller) return;
        shell.classList.toggle('feed-scrolled', scroller.scrollTop > THRESHOLD);
    }

    function init() {
        var next = document.querySelector('.me-feed');
        if (handler && scroller) scroller.removeEventListener('scroll', handler);
        shell = next;
        if (!shell) return;
        scroller = findScroller(shell);
        if (!scroller) return;
        handler = update;
        scroller.addEventListener('scroll', handler, { passive: true });
        update();
    }

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', init);
    } else {
        init();
    }
    document.addEventListener('blazor:navigated', init);
}());
