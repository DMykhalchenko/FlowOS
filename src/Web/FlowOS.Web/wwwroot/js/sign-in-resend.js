// SPDX-License-Identifier: Apache-2.0
// D32-A5 — the code step's «Надіслати ще раз»: ticks the remaining seconds down and opens the key.
// The server is the clock (the sealed cookie, and the resend endpoint refuses a too-early post); this
// only makes the wait visible. No data-* marker is written back: blazor.web.js patches the DOM.
(function () {
    'use strict';

    var timer = 0;

    function clock(s) {
        return Math.floor(s / 60) + ':' + ('0' + (s % 60)).slice(-2);
    }

    function start() {
        var form = document.getElementById('auth-resend');
        if (!form || timer) return;
        var left = parseInt(form.getAttribute('data-remaining') || '0', 10);
        if (!(left > 0)) return;
        var key = form.querySelector('button');
        var wait = form.querySelector('[data-resend-wait]');
        var prefix = wait ? wait.textContent.replace(/\d+:\d\d\s*$/, '') : '';
        timer = window.setInterval(function () {
            left -= 1;
            if (left <= 0) {
                window.clearInterval(timer);
                timer = 0;
                if (key) key.disabled = false;
                if (wait) wait.textContent = '';
                return;
            }
            if (wait) wait.textContent = prefix + clock(left);
        }, 1000);
    }

    document.addEventListener('DOMContentLoaded', start);
    document.addEventListener('enhancedload', start);
    if (document.readyState !== 'loading') start();
})();
