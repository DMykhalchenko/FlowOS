// SPDX-License-Identifier: Apache-2.0
// #5468 — LandingLayout's skip-to-content link moves FOCUS, not just the scroll position.
//
// Two framework behaviours combine to break the native path, and neither is visible in markup:
// Blazor intercepts a same-page hash click, calls preventDefault() and does nothing but
// `document.getElementById(id).scrollIntoView()` — so the browser's own fragment handling, which is
// what moves the sequential-focus-navigation starting point, never runs. Measured: after Enter on
// the link, document.activeElement was still the link itself and the next Tab landed back on the
// nav's wordmark, i.e. the skip link scrolled the page and skipped nothing.
//
// A plain delegated listener rather than an @onclick handler, for the same reason phone-format.js is
// one: the public pages are reached by anonymous visitors over static SSR with no circuit to call a
// Blazor handler from, and CSP `script-src 'self'` forbids the inline alternative.
(function () {
    document.addEventListener('click', function (e) {
        var link = e.target instanceof Element ? e.target.closest('a.lp-skip, a.flow-skip') : null;
        if (!link) return;

        var id = (link.getAttribute('href') || '').split('#')[1];
        var target = id ? document.getElementById(id) : null;
        if (!target) return;

        // The landmark is not natively focusable; tabindex="-1" on it is what makes this possible
        // without putting <main> into the tab order.
        target.focus();
        // Blazor's own handler scrolls, but only when it recognises the click as same-page — on a
        // static-SSR page with no circuit nothing does, so scroll here too. Both are idempotent.
        target.scrollIntoView();
    });
}());
