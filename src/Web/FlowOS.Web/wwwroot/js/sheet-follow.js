// SPDX-License-Identifier: Apache-2.0
// #13556 — what the three public sheets (studio-sheets.js, public-booking-sheet.js, landing-menu.js) share: a sheet follows the
// finger while it is pulled down and goes back when let go short (D41-V3, D52-K18), and a pull up on its handle raises a sheet
// whose content overflows to the full screen (D39-G2, board MotionSheetFull). The rules are those of sheet-swipe.js; this one is a
// plain script because the public pages are static SSR and the visitor may never get a circuit. Each script keeps its own
// recogniser and asks this one first; without this file they close as before.
(function () {
    'use strict';

    var CLOSE = 60;       // px of downward travel that closes on release (D52-K18)
    var FLICK = 0.5;      // px per ms: a quick throw closes before CLOSE is reached
    var FLICK_MIN = 24;
    var SLOP = 8;         // px before the sheet starts to follow, so a tap moves nothing
    var RAISE = 40;       // px up on the handle that raises an overflowing sheet
    var BACK_MS = 200;
    var OUT_MS = 220;

    var drag = null;

    function releaseCloses(dy, speed) {
        return dy >= CLOSE || (dy >= FLICK_MIN && speed >= FLICK);
    }

    function phone() {
        return !!window.matchMedia && window.matchMedia('(max-width: 767px)').matches;
    }

    // #9203 — Instagram's (and Facebook's) in-app browser can take a downward drag for the page behind and end it in touchcancel:
    // there the scripts keep closing on the move, and nothing waits for a release that may not come.
    function inApp() {
        return /Instagram|FBAN|FBAV|FB_IAB/.test((window.navigator && window.navigator.userAgent) || '');
    }

    function calm() {
        return !!window.matchMedia && window.matchMedia('(prefers-reduced-motion: reduce)').matches;
    }

    function scrimOf(sheet) {
        var s = sheet.previousElementSibling;
        return s && /scrim/.test(s.className) ? s : null;
    }

    function paint(sheet, height, dy, ms) {
        var scrim = scrimOf(sheet), t = ms && !calm() ? ms : 0;
        sheet.style.transition = t ? 'transform ' + t + 'ms var(--ease-std)' : 'none';
        sheet.style.transform = 'translateY(' + dy + 'px)';
        if (scrim) {
            scrim.style.transition = t ? 'opacity ' + t + 'ms var(--ease-std)' : 'none';
            scrim.style.opacity = String(Math.max(0, 1 - dy / (height || 1)));
        }
    }

    function clear(sheet) {
        [sheet, scrimOf(sheet)].forEach(function (n) {
            if (n) n.style.transition = n.style.transform = n.style.opacity = '';
        });
    }

    // All three scripts are on every public page, so a gesture belongs to the one that started it: `owner` is that script's
    // { close, isOpen }, and the others' moves and releases are ignored. `head` is the selector of the sheet's handle and title;
    // `armed` is the caller's «the sheet stood at its top».
    function start(owner, sheet, head, target, x, y, armed) {
        if (drag && drag.leaving) return;
        drag = {
            owner: owner, sheet: sheet, x: x, y: y, armed: armed, height: 0, following: false, leaving: false,
            fromHead: !!(target && target.closest && target.closest(head)),
            trail: [{ y: y, at: Date.now() }]
        };
    }

    // True when the gesture is this file's: the caller must then not close on the move.
    function move(owner, x, y) {
        if (!drag || drag.owner !== owner || drag.leaving) return false;
        if (drag.sheet.hasAttribute('data-full')) return true;
        if (!phone() || inApp()) return false;
        drag.trail.push({ y: y, at: Date.now() });
        if (drag.trail.length > 4) drag.trail.shift();
        var dx = x - drag.x, dy = y - drag.y;
        if (!drag.following) {
            if (!drag.armed || dy < SLOP || dy <= Math.abs(dx)) return true;
            drag.following = true;
            drag.height = drag.sheet.offsetHeight;
        }
        paint(drag.sheet, drag.height, Math.max(0, dy), 0);
        return true;
    }

    // True when the release was handled here (followed, raised or lowered). `owner.close` closes the sheet the caller's way;
    // `owner.isOpen` says whether it is still up, so the inline styles are dropped only once it has left.
    function end(owner, x, y) {
        var d = drag;
        if (!d || d.owner !== owner || d.leaving) return false;
        drag = null;
        var dx = x - d.x, dy = y - d.y, vertical = Math.abs(dy) > Math.abs(dx);
        if (d.sheet.hasAttribute('data-full')) {
            if (d.armed && vertical && dy >= CLOSE) d.sheet.removeAttribute('data-full');
            return true;
        }
        if (!d.following) {
            // A raised sheet hides its scrim: where a pull down may never be released (in-app), none is raised.
            if (phone() && !inApp() && d.fromHead && vertical && dy <= -RAISE && d.sheet.scrollHeight > d.sheet.clientHeight) {
                d.sheet.setAttribute('data-full', '');
                d.sheet.scrollTop = 0;
                return true;
            }
            return phone() && !inApp();
        }
        var first = d.trail[0];
        var speed = first ? (y - first.y) / Math.max(1, Date.now() - first.at) : 0;
        if (!releaseCloses(Math.max(0, dy), speed)) {
            paint(d.sheet, d.height, 0, BACK_MS);
            // A second touch may have started in the meantime: the styles stay only while that one is moving this sheet.
            window.setTimeout(function () { if (!drag || drag.sheet !== d.sheet || !drag.following) clear(d.sheet); }, BACK_MS);
            return true;
        }
        d.leaving = true;
        drag = d;
        paint(d.sheet, d.height, d.height, OUT_MS);
        window.setTimeout(function () {
            owner.close();
            var frames = 90;
            (function settle() {
                if (owner.isOpen() && --frames > 0) { window.requestAnimationFrame(settle); return; }
                drag = null;
                clear(d.sheet);
            }());
        }, calm() ? 0 : OUT_MS);
        return true;
    }

    // A drag the browser took away: decided on what the finger had travelled, so a long pull still closes (#9203).
    function cancel(owner) {
        if (!drag || drag.owner !== owner || drag.leaving) return;
        var last = drag.trail[drag.trail.length - 1];
        if (drag.following && last) end(owner, drag.x, last.y); else drag = null;
    }

    window.flowosSheetFollow = { releaseCloses: releaseCloses, start: start, move: move, end: end, cancel: cancel };
}());
