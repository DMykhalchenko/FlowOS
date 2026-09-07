// SPDX-License-Identifier: Apache-2.0
// #5304 — the waiting step's poll. The Telegram door mints a code against THIS browser's cookie, the
// person then presses Start inside Telegram, and nothing about that reaches this tab: the webhook is a
// different request entirely. So the tab asks.
//
// Not a Blazor module and not a circuit timer, deliberately. The whole point of the page is to survive
// being backgrounded while the person switches to the Telegram app and back, and a circuit that drops
// in the meantime takes its own timer with it. A plain fetch loop has nothing to lose, and resumes on
// its own when the tab comes forward.
(function () {
    'use strict';

    var POLL_MS = 2000;

    function start() {
        var el = document.getElementById('tg-wait');
        if (!el) return;

        // One loop per element. `start` runs from DOMContentLoaded and again from `enhancedload`, and
        // two loops against one code would double the request rate for no extra answer.
        if (el.getAttribute('data-polling') === '1') return;
        el.setAttribute('data-polling', '1');

        var statusUrl = el.getAttribute('data-status-url');
        var completeUrl = el.getAttribute('data-complete-url');
        if (!statusUrl || !completeUrl) return;

        var stopped = false;

        function tick() {
            if (stopped) return;

            // `same-origin` credentials so the flowos-tg-signin cookie rides along — without it the
            // endpoint cannot tell this browser from any other and answers Dead, which would look
            // exactly like an expired code.
            fetch(statusUrl, { credentials: 'same-origin', headers: { 'Accept': 'application/json' } })
                .then(function (response) { return response.ok ? response.json() : null; })
                .then(function (status) {
                    if (stopped || !status) return schedule();

                    if (status.progress === 'Ready') {
                        stopped = true;
                        // A real navigation, not a fetch: only a top-level request can be handed a
                        // Set-Cookie the browser will keep as its session.
                        window.location.href = completeUrl;
                        return;
                    }

                    // Dead is not a reason to keep asking — the code is spent, expired, or was never
                    // this browser's. Say so: leaving «waiting» on screen for a code that will never
                    // resolve is the same silence #5304 was filed about, one step further in.
                    if (status.progress === 'Dead') {
                        stopped = true;
                        var dead = el.getAttribute('data-dead-text');
                        if (dead) el.textContent = dead;
                        return;
                    }

                    schedule();
                })
                // A blip is not an answer: a failed request tells us nothing about the code, so it
                // must not end the loop the way a Dead verdict does.
                .catch(schedule);
        }

        function schedule() {
            if (!stopped) window.setTimeout(tick, POLL_MS);
        }

        tick();
    }

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', start);
    } else {
        start();
    }

    // The door reaches this page by POST → 302 → GET, a full document load, so the line above is the
    // one that fires in practice. This is the cheap belt for any other way in; consent.js records that
    // `enhancedload` does not fire on every enhanced step, so it is a second chance, not the contract.
    document.addEventListener('enhancedload', start);
})();
