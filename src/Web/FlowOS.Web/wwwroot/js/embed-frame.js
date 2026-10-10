// SPDX-License-Identifier: Apache-2.0
// #7251, ADR-0024 §7 — the framed booking page's half of the conversation with the loader on the studio's
// site (wwwroot/embed/v1/booking-door.js). Loaded only under /embed (App.razor). Plain script, no module:
// closing the sheet must work with the circuit down, exactly when the visitor most wants out.
//
// Everything is posted to ONE explicit origin — the host origin the server confirmed is on this studio's
// declared list (#bw-host[data-origin], rendered by BookingWidgetPage). Never '*'. With no confirmed host
// (the page opened on its own, or from an undeclared site) nothing is posted at all.
(function () {
    'use strict';

    var SOURCE = 'flowos-booking-door';

    function hostOrigin() {
        var marker = document.getElementById('bw-host');
        return (marker && marker.getAttribute('data-origin')) || null;
    }

    function post(message) {
        var origin = hostOrigin();
        if (!origin || window.parent === window) return false;
        message.source = SOURCE;
        window.parent.postMessage(message, origin);
        return true;
    }

    function close() { post({ type: 'close' }); }

    function sheet() { return document.querySelector('.bw-sheet'); }

    // "ready" tells the loader the frame rendered (a refused frame never says it); it is retried until the
    // host marker exists, because the marker arrives with the page's own render.
    var announced = false;
    function announce() {
        if (announced) return;
        if (post({ type: 'ready' })) {
            announced = true;
            post({ type: 'event', name: 'widget_open', detail: {} });
        }
    }
    var tries = 0;
    var timer = setInterval(function () { announce(); if (announced || ++tries > 100) clearInterval(timer); }, 100);

    // component-canon §4d: a sheet closes by a tap outside it, by Escape, and on a phone by a swipe down —
    // never by a button.
    document.addEventListener('click', function (event) {
        if (event.target instanceof Element && event.target.classList.contains('bw-scrim')) close();
    });

    document.addEventListener('keydown', function (event) {
        if (event.key === 'Escape') { close(); return; }
        if (event.key !== 'Tab') return;

        // The sheet is modal: Tab stays inside it while it is open.
        var root = sheet();
        if (!root) return;
        var stops = Array.prototype.filter.call(
            root.querySelectorAll('a[href], button:not([disabled]), input:not([disabled]), [tabindex]:not([tabindex="-1"])'),
            function (node) { return node.offsetParent !== null; });
        if (stops.length === 0) return;
        var first = stops[0];
        var last = stops[stops.length - 1];
        if (event.shiftKey && (document.activeElement === first || !root.contains(document.activeElement))) {
            event.preventDefault(); last.focus();
        } else if (!event.shiftKey && (document.activeElement === last || !root.contains(document.activeElement))) {
            event.preventDefault(); first.focus();
        }
    });

    var swipeStart = null;
    document.addEventListener('touchstart', function (event) {
        var root = sheet();
        var body = root && root.querySelector('.bw-body');
        var inside = root && event.target instanceof Node && root.contains(event.target);
        // Only a drag that starts with the sheet's content scrolled to its top is a dismissal.
        swipeStart = inside && (!body || body.scrollTop <= 0) ? event.touches[0].clientY : null;
    }, { passive: true });
    document.addEventListener('touchend', function (event) {
        if (swipeStart !== null && event.changedTouches[0].clientY - swipeStart >= 60) close();
        swipeStart = null;
    }, { passive: true });

    window.flowosEmbed = {
        // Called by the page (JS interop). `name` is one of the closed vocabulary; `detail` carries a
        // discipline name and a class start at most — never a phone, a name or an id.
        event: function (name, detail) { post({ type: 'event', name: name, detail: detail || {} }); },
        // Each step change moves focus to the step's title, so a screen reader announces where it is.
        focusTitle: function () {
            var title = document.getElementById('bw-title');
            if (title) title.focus({ preventScroll: true });
        }
    };
})();
