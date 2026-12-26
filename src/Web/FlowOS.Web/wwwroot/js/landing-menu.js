// SPDX-License-Identifier: Apache-2.0
// #7688 layer 3/4 — the phone menu of the public bar (LandingPhoneMenu, D52-N4): ☰ opens a sheet from below with the section links (six on the boards, five until «Напрями» exists),
// «Увійти» and the language switch; ✕ (the same button), the scrim, Escape, a swipe down and a tap on a link close it.
//
// A plain delegated script and not a Blazor module for the reason studio-sheets.js is one: the public pages are static SSR and the
// visitor may never get a circuit (Instagram's in-app browser). The sheet is always in the page, closed `inert`; this script flips
// `data-open` and the CSS animates it. Inert on any page without a `[data-lp-menu]`.
(function () {
    'use strict';

    var CLOSE_SWIPE = 60; // px of downward travel — the same threshold as studio-sheets.js and sheet-swipe.js (component-canon §4d)
    var DESKTOP = window.matchMedia ? window.matchMedia('(min-width: 1024px)') : null;

    function layer() { return document.querySelector('[data-lp-menu]'); }

    function toggle() { return document.querySelector('[data-lp-menu-toggle]'); }

    function isOpen() { var l = layer(); return !!l && l.getAttribute('data-open') === 'true'; }

    // The layer turns `visibility: visible` a frame after `data-open` flips (an element that is not yet visible cannot take focus), so
    // the first focus() is a no-op. Ask again each frame until the sheet has it.
    function focusSheet(sheet, tries) {
        if (!sheet) return;
        sheet.focus({ preventScroll: true });
        if (document.activeElement !== sheet && tries > 0) {
            requestAnimationFrame(function () { if (isOpen()) focusSheet(sheet, tries - 1); });
        }
    }

    function setToggle(open) {
        var t = toggle();
        if (!t) return;
        t.setAttribute('aria-expanded', open ? 'true' : 'false');
        t.setAttribute('aria-label', t.getAttribute(open ? 'data-label-close' : 'data-label-open') || '');
    }

    function open() {
        var l = layer();
        if (!l || isOpen()) return;
        l.removeAttribute('inert');
        l.setAttribute('data-open', 'true');
        document.documentElement.classList.add('lp-menu-open');
        setToggle(true);
        focusSheet(l.querySelector('.lp-menu-sheet'), 12);
    }

    function close(returnFocus) {
        var l = layer();
        if (!l || !isOpen()) return;
        l.setAttribute('data-open', 'false');
        l.setAttribute('inert', '');
        var panel = l.querySelector('.lp-menu-sheet[data-full]');
        if (panel) panel.removeAttribute('data-full');
        document.documentElement.classList.remove('lp-menu-open');
        setToggle(false);
        if (returnFocus) { var t = toggle(); if (t) t.focus({ preventScroll: true }); }
    }

    // The elements Tab can land on while the sheet is open, in document order: the bar's ☰/✕ button first, then what is in the sheet that is
    // a link or a control and actually drawn.
    function tabStops(sheet) {
        var inSheet = Array.prototype.filter.call(
            sheet.querySelectorAll('a[href], button, input, select, textarea, summary, [tabindex]'),
            function (el) {
                return !el.disabled && el.getAttribute('tabindex') !== '-1' && !el.closest('[hidden], [inert]')
                    && (el.offsetWidth > 0 || el.offsetHeight > 0 || el.getClientRects().length > 0);
            });
        var t = toggle();
        return t ? [t].concat(inSheet) : inSheet;
    }

    document.addEventListener('click', function (e) {
        var t = e.target.closest ? e.target.closest('[data-lp-menu-toggle], [data-lp-menu-close], .lp-menu-item, .lp-menu-key') : null;
        if (!t) return;
        if (t.hasAttribute('data-lp-menu-toggle')) { isOpen() ? close(false) : open(); return; }
        // The scrim, a link or the key: close; a link then navigates as it would, so the focus is not sent back to ☰ (the page moves on).
        close(t.hasAttribute('data-lp-menu-close'));
    });

    document.addEventListener('keydown', function (e) {
        if (!isOpen()) return;
        if (e.key === 'Escape') { e.preventDefault(); close(true); return; }
        if (e.key !== 'Tab') return;
        var sheet = layer().querySelector('.lp-menu-sheet');
        if (!sheet) return;
        var stops = tabStops(sheet);
        if (stops.length === 0) { e.preventDefault(); sheet.focus({ preventScroll: true }); return; }
        var first = stops[0], last = stops[stops.length - 1], active = document.activeElement;
        if (active !== first && !sheet.contains(active)) {
            e.preventDefault();
            (e.shiftKey ? last : first).focus({ preventScroll: true });
        } else if (e.shiftKey && (active === first || active === sheet)) {
            e.preventDefault(); last.focus({ preventScroll: true });
        } else if (!e.shiftKey && active === last) {
            e.preventDefault(); first.focus({ preventScroll: true });
        }
    });

    // A swipe down on the sheet closes it (D52-N4), as every sheet does (component-canon §4d). Only a gesture that starts while the sheet is
    // scrolled to its top counts, so scrolling a long sheet back up is not a close.
    var startY = null;
    document.addEventListener('touchstart', function (e) {
        var sheet = e.target.closest ? e.target.closest('.lp-menu-sheet') : null;
        startY = sheet && sheet.scrollTop === 0 && e.touches.length === 1 ? e.touches[0].clientY : null;
        var follow = window.flowosSheetFollow;
        if (follow && sheet && e.touches.length === 1) follow.start(owner, sheet, '.lp-menu-handle', e.target, e.touches[0].clientX, e.touches[0].clientY, startY !== null);
    }, { passive: true });
    var owner = { close: function () { close(true); }, isOpen: function () { return isOpen(); } };
    document.addEventListener('touchmove', function (e) {
        var follow = window.flowosSheetFollow;
        if (!follow || !isOpen() || e.touches.length !== 1) return;
        var y = e.touches[0].clientY;
        if (startY !== null && y > startY && e.cancelable) e.preventDefault();
        follow.move(owner, e.touches[0].clientX, y);
    }, { passive: false });
    document.addEventListener('touchcancel', function () {
        startY = null;
        if (window.flowosSheetFollow) window.flowosSheetFollow.cancel(owner);
    }, { passive: true });
    document.addEventListener('touchend', function (e) {
        var t = e.changedTouches[0];
        if (window.flowosSheetFollow && isOpen() && window.flowosSheetFollow.end(owner, t.clientX, t.clientY)) { startY = null; return; }
        if (startY === null || !isOpen()) { startY = null; return; }
        var dy = e.changedTouches[0].clientY - startY;
        startY = null;
        if (dy > CLOSE_SWIPE) close(true);
    }, { passive: true });

    // Grown past a phone with the sheet open: the bar shows the same links, so the sheet has nothing left to say.
    if (DESKTOP && DESKTOP.addEventListener) DESKTOP.addEventListener('change', function (e) { if (e.matches) close(false); });
})();
