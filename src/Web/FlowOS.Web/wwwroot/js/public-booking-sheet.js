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
        var follow = window.flowosSheetFollow;
        if (follow && sheet && t && !e.target.closest('[data-no-swipe]')) follow.start(owner, sheet, '.bk-sheet-grip, .bk-sheet-title, .bk-sheet-sub', e.target, x0, y0, armed);
    }, { passive: true });

    document.addEventListener('touchmove', function (e) {
        var t = e.touches[0];
        if (!t) return;
        var dx = t.clientX - x0, dy = t.clientY - y0;
        if (armed && dy > 0 && Math.abs(dy) > Math.abs(dx) && e.cancelable) e.preventDefault();
        if (window.flowosSheetFollow && touchSheet(e.target) && window.flowosSheetFollow.move(owner, t.clientX, t.clientY)) return;
        if (!armed) return;
        if (dy >= CLOSE_SWIPE && Math.abs(dy) > Math.abs(dx)) {
            armed = false;
            dismiss();
        }
    }, { passive: false });

    var owner = { close: function () { dismiss(); }, isOpen: function () { return !!document.querySelector('.bk-sheet-page .bk-sheet'); } };

    document.addEventListener('touchend', function (e) {
        armed = false;
        var t = e.changedTouches[0];
        if (window.flowosSheetFollow && t) window.flowosSheetFollow.end(owner, t.clientX, t.clientY);
    }, { passive: true });
    document.addEventListener('touchcancel', function () {
        armed = false;
        if (window.flowosSheetFollow) window.flowosSheetFollow.cancel(owner);
    }, { passive: true });

    window.addEventListener('popstate', function () { ownsEntry = false; });

    // #8968 (D52-S3, D52-L2) — what a keyboard and a screen reader get from a sheet over a page. The sheet is `.bk-sheet-page` on /s/{Slug}/book and on
    // /p/{slug}?book, `.vlb-sheet-page` on /events/{id}/book.
    //  - Below 64rem the sheet covers the page, so the page beneath is `inert` (out of the tab order and of the reading order); from 64rem the page
    //    stays beside the sheet and live. The rule is `beneathIsInert`, a pure function, so a test runs the shipped file against both widths.
    //  - Esc closes the sheet to where the scrim leads: the scrim's own click, so history behaves as for a tap on it.
    //  - Tab stays inside the sheet; opening puts the focus on the sheet; closing returns it to the key that opened it (/s and /p, where the page
    //    beneath stays in the document — /events is a page of its own, and closing it is a navigation).
    //  - A dialog the page draws OVER the sheet from outside it (`data-over-booking-sheet`, #13976) is not beneath: it stays live, and while it is open the
    //    focus, Tab and Esc are its own.
    var DESKTOP_REM = 64;
    var PAGES = '.bk-sheet-page, .vlb-sheet-page';
    var SCRIMS = 'a.bk-sheet-scrim[href], a.vlb-sheet-scrim[href]';
    var OVER = 'data-over-booking-sheet';
    var OPENER_KEY = 'flowos.bookingSheetOpener';
    var inerted = [];
    var wasOpen = false;

    function beneathIsInert(open, width, rootPx) {
        return !!open && width < DESKTOP_REM * rootPx;
    }

    function rootPx() {
        var size = parseFloat(window.getComputedStyle(document.documentElement).fontSize);
        return size > 0 ? size : 16;
    }

    function dialogOver() { return document.querySelector('[' + OVER + '] [role="dialog"]') !== null; }

    function pageNow() { return document.querySelector(PAGES); }

    function applyInert(page) {
        inerted.forEach(function (el) { el.removeAttribute('inert'); });
        inerted = [];
        if (!page || !beneathIsInert(true, window.innerWidth, rootPx())) return;
        for (var node = page; node && node !== document.body && node.parentElement; node = node.parentElement) {
            Array.prototype.forEach.call(node.parentElement.children, function (sibling) {
                if (sibling === node || /^(SCRIPT|STYLE|LINK)$/.test(sibling.tagName) || sibling.hasAttribute('inert') || sibling.hasAttribute(OVER)) return;
                sibling.setAttribute('inert', '');
                inerted.push(sibling);
            });
        }
    }

    function sheetIn(page) { return page ? page.querySelector('.bk-sheet, .vlb-sheet') : null; }

    function visible(el) { return el.getClientRects().length > 0 && window.getComputedStyle(el).visibility !== 'hidden'; }

    function tabStops(sheet) {
        return Array.prototype.filter.call(
            sheet.querySelectorAll('a[href], button:not([disabled]), input:not([disabled]):not([type="hidden"]), select:not([disabled]), textarea:not([disabled]), [tabindex]:not([tabindex="-1"])'),
            visible);
    }

    function focusSheet(sheet) {
        if (!sheet.hasAttribute('tabindex')) sheet.setAttribute('tabindex', '-1');
        if (!sheet.contains(document.activeElement)) sheet.focus({ preventScroll: true });
    }

    function returnFocus() {
        var href = null;
        try { href = window.sessionStorage.getItem(OPENER_KEY); window.sessionStorage.removeItem(OPENER_KEY); } catch { href = null; }
        if (!href) return;
        var opener = Array.prototype.find.call(document.querySelectorAll('a[href]'), function (a) { return a.getAttribute('href') === href; });
        if (opener) opener.focus({ preventScroll: true });
    }

    function sync() {
        var page = pageNow();
        applyInert(page);
        if (page) {
            var sheet = sheetIn(page);
            if (sheet && !dialogOver()) focusSheet(sheet);
        } else if (wasOpen) {
            returnFocus();
        }
        wasOpen = !!page;
    }

    document.addEventListener('click', function (e) {
        var link = e.target instanceof Element ? e.target.closest('a[href]') : null;
        if (!link || !plainClick(e) || !bookLink(link)) return;
        try { window.sessionStorage.setItem(OPENER_KEY, link.getAttribute('href')); } catch { /* private mode: no focus return */ }
    }, true);

    document.addEventListener('keydown', function (e) {
        var page = pageNow();
        if (!page || e.defaultPrevented || dialogOver()) return;
        if (e.key === 'Escape') {
            // A dialog opened over the booking sheet (the sheet of ways to sign in) hears its own Escape; closing the sheet beneath it too
            // took the page away from the focus that had to come back to the control that opened the dialog (#3444).
            if (e.target && typeof e.target.closest === 'function' && e.target.closest('[role="dialog"]')) return;
            var scrim = page.querySelector(SCRIMS);
            if (scrim) { e.preventDefault(); scrim.click(); }
            return;
        }
        if (e.key !== 'Tab') return;
        var sheet = sheetIn(page);
        if (!sheet) return;
        var stops = tabStops(sheet);
        if (stops.length === 0) { e.preventDefault(); return; }
        var first = stops[0], last = stops[stops.length - 1], at = document.activeElement;
        if (!sheet.contains(at) || (at === sheet && !e.shiftKey)) {
            e.preventDefault();
            (e.shiftKey ? last : first).focus({ preventScroll: true });
        } else if (e.shiftKey && (at === first || at === sheet)) {
            e.preventDefault();
            last.focus({ preventScroll: true });
        } else if (!e.shiftKey && at === last) {
            e.preventDefault();
            first.focus({ preventScroll: true });
        }
    });

    window.addEventListener('resize', function () { applyInert(pageNow()); });
    if (typeof MutationObserver === 'function') new MutationObserver(sync).observe(document.documentElement, { childList: true, subtree: true });
    if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', sync); else sync();

    window.FlowOSBookingSheet = { beneathIsInert: beneathIsInert };
})();
