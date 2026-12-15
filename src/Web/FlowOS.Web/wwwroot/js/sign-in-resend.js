// SPDX-License-Identifier: Apache-2.0
// D32-A5 — the code step's «Надіслати ще раз»: ticks the remaining seconds down and opens the key.
// The server is the clock (the sealed cookie, and the resend endpoint refuses a too-early post); this
// only makes the wait visible. No data-* marker is written back: blazor.web.js patches the DOM.
//
// #12909 — nothing is held from page load. The app renders interactive: the form present at
// DOMContentLoaded is the prerendered one, and the circuit replaces it. Each second the form is looked
// up again, and a form not seen before starts its own count.
(function () {
    'use strict';

    var form = null, stamp = null, left = 0, prefix = '';

    function clock(s) {
        return Math.floor(s / 60) + ':' + ('0' + (s % 60)).slice(-2);
    }

    function tick() {
        var found = document.getElementById('auth-resend');
        if (!found) { form = null; return; }
        var remaining = found.getAttribute('data-remaining');
        var wait = found.querySelector('[data-resend-wait]');
        if (found !== form || remaining !== stamp) {
            form = found;
            stamp = remaining;
            left = parseInt(remaining || '0', 10);
            prefix = wait ? wait.textContent.replace(/\d+:\d\d\s*$/, '') : '';
            return;
        }
        if (!(left > 0)) return;
        left -= 1;
        if (left === 0) {
            var key = found.querySelector('button');
            if (key) key.disabled = false;
            if (wait) wait.textContent = '';
            return;
        }
        if (wait) wait.textContent = prefix + clock(left);
    }

    window.setInterval(tick, 1000);
})();
