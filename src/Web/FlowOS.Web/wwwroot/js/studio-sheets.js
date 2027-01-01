// SPDX-License-Identifier: Apache-2.0
// #8471 — the phone sheets over the public studio page (`/s/{Slug}?sheet=sched|plans|cond[&day=…]`).
//
// Every sheet is always in the page (`.shs-layer`, closed ones `inert`), and the URL is its place: it is shareable and
// opens before any circuit is up. Without this script the sheet controls are plain `<a href>`s — a page load that reloads
// the document and, in an in-app browser where the Blazor script is not running (Instagram), throws the scroll back to the
// top. With it, opening, closing, the day strip, the back button, Escape and a swipe down all change state in place: the
// CSS animates it, nothing is requested, the page behind keeps its scroll.
//
// A plain delegated script and not a Blazor module for the reason skip-link.js is one: the public pages are static SSR and the
// visitor may never get a circuit. It listens in the CAPTURE phase and stops the click, so Blazor's enhanced navigation does
// not also fetch the link; on back/forward Blazor may still patch the page to the same server state, which is harmless.
(function () {
    'use strict';

    var STATE = 'flowosStudioSheet';
    var CLOSE_SWIPE = 60; // px of downward travel — the same threshold as sheet-swipe.js (component-canon §4d)

    // #13999 — in the app the router owns the history: an entry pushed past it makes its «back» count the steps wrong. There the address is changed through the router, the page draws the open sheet from it, and this script
    // keeps the gestures and the focus. The page of the app says so on the script: <script … data-routed>.
    var routed = !!document.currentScript && document.currentScript.hasAttribute('data-routed');

    var opener = null;

    function layers() { return document.querySelectorAll('.shs-layer'); }

    function layerFor(id) { return id ? document.querySelector('.shs-layer[data-sheet="' + id + '"]') : null; }

    // #13734 — a layer that is not drawn holds nothing: from 48rem the sheets are display:none (StudioSheetFrame), while a `?sheet=`
    // link still renders one open; counted as open it took every Tab, and every drag of a tablet.
    function openLayer() {
        var layer = document.querySelector('.shs-layer[data-open="true"]');
        // A class opened over the page lies above its sheets and takes the gestures (#13999).
        if (layer && layer.closest('[data-sheets-under]')) return null;
        var sheet = layer && layer.querySelector('.shs');
        return sheet && sheet.getClientRects().length > 0 ? layer : null;
    }

    // A link this script owns: same page, `?sheet=<a sheet that is in the page>`.
    function sheetOf(anchor) {
        var url;
        try { url = new URL(anchor.getAttribute('href'), location.href); } catch { return null; }
        if (url.origin !== location.origin || url.pathname !== location.pathname) return null;
        var id = url.searchParams.get('sheet');
        return layerFor(id) ? { id: id, day: url.searchParams.get('day'), url: url } : null;
    }

    function basePath() { return location.pathname; }

    // The layer turns `visibility: visible` a frame after `data-open` flips (it is hidden while closed, and an element that is
    // not yet visible cannot take focus), so the first focus() is a no-op. Ask again each frame until the sheet has it.
    function focusSheet(sheet, tries) {
        if (!sheet) return;
        sheet.focus({ preventScroll: true });
        if (document.activeElement !== sheet && tries > 0) {
            requestAnimationFrame(function () {
                if (openLayer() && openLayer().contains(sheet)) focusSheet(sheet, tries - 1);
            });
        }
    }

    function setOpen(id, returnFocusTo) {
        var wasOpen = openLayer();
        layers().forEach(function (layer) {
            var on = layer.getAttribute('data-sheet') === id;
            layer.setAttribute('data-open', on ? 'true' : 'false');
            if (on) layer.removeAttribute('inert'); else layer.setAttribute('inert', '');
            var panel = on ? null : layer.querySelector('.shs[data-full]');
            if (panel) panel.removeAttribute('data-full');
        });
        var now = layerFor(id);
        if (now && !wasOpen) {
            opener = returnFocusTo || document.activeElement;
            focusSheet(now.querySelector('.shs'), 12);
        } else if (!now && wasOpen) {
            if (opener && document.contains(opener) && typeof opener.focus === 'function') opener.focus({ preventScroll: true });
            opener = null;
        }
    }

    function selectDay(layer, iso) {
        if (!layer || !iso) return;
        var panel = document.getElementById('shs-panel-' + iso);
        if (!panel || !layer.contains(panel)) return;
        layer.querySelectorAll('[role="tabpanel"]').forEach(function (p) { p.hidden = p !== panel; });
        layer.querySelectorAll('a.shs-day').forEach(function (tab) {
            var on = tab.getAttribute('data-sheet-day') === iso;
            tab.classList.toggle('shs-day--on', on);
            tab.setAttribute('aria-selected', on ? 'true' : 'false');
        });
    }

    // A day chosen by a tap on its tab and by a swipe is the same act: the panel, the tab and the address move together.
    function goDay(layer, iso) {
        if (routed) { go(location.pathname + '?sheet=' + layer.getAttribute('data-sheet') + '&day=' + iso, true, openedHere()); return; }
        selectDay(layer, iso);
        history.replaceState(history.state, '', location.pathname + '?sheet=' + layer.getAttribute('data-sheet') + '&day=' + iso);
    }

    // #7603 (DEC-330, D39-G1) — a swipe left or right over the strip of days or the list of classes moves to the neighbouring
    // day; the tabs stay. A page gesture is only a dominantly horizontal drag of DAY_SWIPE, so the downward close and an
    // ordinary scroll are never taken for it (D15-W7). At the first or the last day it does nothing.
    var DAY_SWIPE = 60;

    function neighbourDay(isos, current, dx, dy) {
        if (Math.abs(dx) < DAY_SWIPE || Math.abs(dx) <= Math.abs(dy) * 1.5) return null;
        var i = isos.indexOf(current);
        if (i < 0) return null;
        var j = i + (dx < 0 ? 1 : -1);
        return j >= 0 && j < isos.length ? isos[j] : null;
    }

    window.flowosStudioSheetDays = { neighbour: neighbourDay };

    function go(address, replace, ours) {
        window.Blazor.navigateTo(address, { replaceHistoryEntry: replace, historyEntryState: ours ? STATE : undefined });
    }

    // The entry of an open sheet is ours when the page lies one step back.
    function openedHere() {
        return !!history.state && (routed ? history.state.userState === STATE : !!history.state[STATE]);
    }

    function open(target, from) {
        if (routed) { opener = from; go(target.url.pathname + target.url.search, false, true); return; }
        selectDay(layerFor(target.id), target.day);
        history.pushState((function () { var s = {}; s[STATE] = 1; return s; }()), '', target.url.pathname + target.url.search);
        setOpen(target.id, from);
    }

    function close() {
        if (!openLayer()) return;
        // An entry this script pushed is undone with the browser's own back, so the history does not pile up
        // «page → sheet → page»; a sheet the server rendered open (a shared link) has no entry of ours to go back to.
        if (openedHere()) {
            history.back();
        } else if (routed) {
            go(basePath(), true, false);
        } else {
            history.replaceState(history.state, '', basePath());
            setOpen(null);
        }
    }

    // Whatever the address bar says is the truth after back/forward.
    function sync() {
        var params = new URLSearchParams(location.search);
        var id = params.get('sheet');
        var layer = layerFor(id);
        if (layer) selectDay(layer, params.get('day'));
        setOpen(layer ? id : null);
    }

    document.addEventListener('click', function (e) {
        if (e.defaultPrevented || e.button !== 0 || e.metaKey || e.ctrlKey || e.shiftKey || e.altKey) return;
        var anchor = e.target instanceof Element ? e.target.closest('a[href]') : null;
        if (!anchor) return;

        if (anchor.classList.contains('shs-scrim')) {
            e.preventDefault(); e.stopPropagation();
            close();
            return;
        }

        if (anchor.classList.contains('shs-day')) {
            var layer = anchor.closest('.shs-layer');
            var iso = anchor.getAttribute('data-sheet-day');
            if (!layer || !iso) return;
            e.preventDefault(); e.stopPropagation();
            goDay(layer, iso);
            return;
        }

        var target = sheetOf(anchor);
        if (!target) return;
        e.preventDefault(); e.stopPropagation();
        if (openLayer() && routed) {
            go(target.url.pathname + target.url.search, true, openedHere());
        } else if (openLayer()) {
            selectDay(layerFor(target.id), target.day);
            history.replaceState(history.state, '', target.url.pathname + target.url.search);
            setOpen(target.id);
        } else {
            open(target, anchor);
        }
    }, true);

    if (routed) {
        // The page opened or closed a sheet: the focus goes into it, and back to what opened it.
        new MutationObserver(function () {
            // A sheet pulled to the full height is closed at its own one: the page does not own that mark.
            layers().forEach(function (layer) {
                var panel = layer.getAttribute('data-open') === 'true' ? null : layer.querySelector('.shs[data-full]');
                if (panel) panel.removeAttribute('data-full');
            });
            var now = openLayer();
            if (now && !now.contains(document.activeElement)) focusSheet(now.querySelector('.shs'), 12);
            else if (!now && opener) {
                if (document.contains(opener)) opener.focus({ preventScroll: true });
                opener = null;
            }
        }).observe(document.documentElement, { subtree: true, attributes: true, attributeFilter: ['data-open'] });
    } else {
        window.addEventListener('popstate', sync);
    }

    // The elements Tab can land on inside the open sheet, in document order — links and controls that are not disabled,
    // not taken out of the tab order and actually drawn (a closed day panel is `hidden`).
    function tabStops(sheet) {
        return Array.prototype.filter.call(
            sheet.querySelectorAll('a[href], button, input, select, textarea, summary, [tabindex]'),
            function (el) {
                return !el.disabled && el.getAttribute('tabindex') !== '-1' && !el.closest('[hidden], [inert]')
                    && (el.offsetWidth > 0 || el.offsetHeight > 0 || el.getClientRects().length > 0);
            });
    }

    // Focus stays inside the open sheet (aria-modal says so, and the page behind is not `inert`): Tab from the last stop
    // goes to the first, Shift+Tab from the first (or from the sheet itself) to the last, and a Tab that starts outside —
    // on the scrim link or the page behind — comes back in. Same plain delegated script as the rest, so it works before any circuit.
    document.addEventListener('keydown', function (e) {
        var layer = openLayer();
        if (!layer) return;
        if (e.key === 'Escape') { e.preventDefault(); close(); return; }
        if (e.key !== 'Tab') return;
        var sheet = layer.querySelector('.shs');
        if (!sheet) return;
        var stops = tabStops(sheet);
        if (stops.length === 0) { e.preventDefault(); sheet.focus({ preventScroll: true }); return; }
        var first = stops[0], last = stops[stops.length - 1], active = document.activeElement;
        if (!sheet.contains(active) || active === sheet) {
            e.preventDefault();
            (e.shiftKey ? last : first).focus({ preventScroll: true });
        } else if (e.shiftKey && active === first) {
            e.preventDefault(); last.focus({ preventScroll: true });
        } else if (!e.shiftKey && active === last) {
            e.preventDefault(); first.focus({ preventScroll: true });
        }
    });

    // Swipe down closes — the recogniser of sheet-swipe.js (a dominantly-downward drag of CLOSE_SWIPE that STARTED with the
    // sheet scrolled to the top), on touch events because the sheet scrolls and the browser's scroller cancels pointer events.
    //
    // #9203 — it closes ON THE MOVE, not on touchend. In Instagram's in-app browser a downward drag that begins at the top of the
    // sheet is taken by the page behind (the document scrolls, or rubber-bands) and the touch ends in `touchcancel`, never
    // `touchend`: a recogniser that waits for the finger to lift never fires. And while a sheet is up the page behind must not take
    // a drag the sheet cannot use: at the sheet's top a downward move, and at its bottom an upward one, would chain to the document
    // (overscroll-behavior and the `:has()` document lock are not honoured by older webviews), so those moves are cancelled; any move
    // outside the sheet (the scrim) is too. The listener is non-passive for exactly that.
    var armed = false, x0 = 0, y0 = 0, lastY = 0;

    function touchSheet(target) {
        return target instanceof Element ? target.closest('.shs-layer[data-open="true"] .shs') : null;
    }

    document.addEventListener('touchstart', function (e) {
        var sheet = touchSheet(e.target);
        var t = e.touches[0];
        armed = !!sheet && !!t && sheet.scrollTop <= 0;
        if (t) { x0 = t.clientX; y0 = t.clientY; lastY = t.clientY; }
        var follow = window.flowosSheetFollow;
        if (follow && sheet && t) follow.start(owner, sheet, '.shs-head', e.target, x0, y0, armed);
    }, { passive: true });

    document.addEventListener('touchmove', function (e) {
        if (!openLayer()) return;
        var t = e.touches[0];
        if (!t) return;
        var sheet = touchSheet(e.target);
        var movingDown = t.clientY > lastY;
        lastY = t.clientY;

        if (!sheet) {
            if (e.cancelable) e.preventDefault();
            return;
        }

        var atTop = sheet.scrollTop <= 0;
        var atBottom = sheet.scrollTop + sheet.clientHeight >= sheet.scrollHeight - 1;
        if (e.cancelable && ((atTop && movingDown) || (atBottom && !movingDown))) e.preventDefault();

        if (window.flowosSheetFollow && window.flowosSheetFollow.move(owner, t.clientX, t.clientY)) return;
        if (!armed) return;
        var dx = t.clientX - x0, dy = t.clientY - y0;
        if (dy >= CLOSE_SWIPE && Math.abs(dy) > Math.abs(dx)) {
            armed = false;
            close();
        }
    }, { passive: false });

    var owner = { close: function () { close(); }, isOpen: function () { return !!openLayer(); } };

    document.addEventListener('touchend', function (e) {
        armed = false;
        var t = e.changedTouches[0];
        if (window.flowosSheetFollow && t) window.flowosSheetFollow.end(owner, t.clientX, t.clientY);
    }, { passive: true });
    document.addEventListener('touchcancel', function () {
        armed = false;
        if (window.flowosSheetFollow) window.flowosSheetFollow.cancel(owner);
    }, { passive: true });

    var dayLayer = null, dx0 = 0, dy0 = 0;

    document.addEventListener('touchstart', function (e) {
        var t = e.touches[0];
        var from = e.target instanceof Element ? e.target : null;
        dayLayer = e.touches.length === 1 && t && from && !from.closest('[data-no-swipe], input, select, textarea')
            && from.closest('.shs-days, [role="tabpanel"]') ? from.closest('.shs-layer[data-open="true"]') : null;
        if (t) { dx0 = t.clientX; dy0 = t.clientY; }
    }, { passive: true });

    document.addEventListener('touchend', function (e) {
        var layer = dayLayer, t = e.changedTouches[0];
        dayLayer = null;
        if (!layer || !t) return;
        var tabs = Array.prototype.slice.call(layer.querySelectorAll('a.shs-day'));
        var on = tabs.filter(function (tab) { return tab.classList.contains('shs-day--on'); })[0];
        var iso = on ? neighbourDay(tabs.map(function (tab) { return tab.getAttribute('data-sheet-day'); }),
            on.getAttribute('data-sheet-day'), t.clientX - dx0, t.clientY - dy0) : null;
        if (iso) goDay(layer, iso);
    }, { passive: true });

    document.addEventListener('touchcancel', function () { dayLayer = null; }, { passive: true });
}());
