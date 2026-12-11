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

    // Module-level, NOT a marker attribute on the element. `blazor.web.js` patches this page's DOM
    // back to the server's markup after load, so an attribute this script writes does not survive —
    // which made the first version's re-entrancy guard silently useless (#5304). The script is
    // re-evaluated on a real navigation, which is the only case where re-arming is correct.
    var armed = false;

    function sameOrigin(value) {
        if (!value) return null;
        try {
            var url = new URL(value, window.location.href);
            return url.origin === window.location.origin ? url.href : null;
        } catch {
            return null;
        }
    }

    function start() {
        var el = document.getElementById('tg-wait');
        if (!el) return;

        // One loop per document. `start` runs from DOMContentLoaded and again from `enhancedload`,
        // and two loops against one code would double the request rate for no extra answer.
        if (armed) return;
        armed = true;

        // #12621 — every address comes from this page's own markup, and is still followed only when it stays on this
        // origin: a navigation to an attribute's value is what an injected attribute would use, so a foreign or
        // `javascript:` address ends the loop instead of being followed.
        var statusUrl = sameOrigin(el.getAttribute('data-status-url'));
        var completeUrl = sameOrigin(el.getAttribute('data-complete-url'));
        var deadUrl = sameOrigin(el.getAttribute('data-dead-url'));
        if (!statusUrl || !completeUrl || !deadUrl) return;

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
                    // this browser's. Leaving «waiting» on screen for a code that will never resolve
                    // is the same silence #5304 was filed about, one step further in, so the person
                    // goes back to the door and is told.
                    //
                    // A NAVIGATION rather than a copy swap, and that is measured: `blazor.web.js`
                    // patches this statically-rendered DOM back to the server's markup after load, so
                    // the first version's `el.textContent = …` was silently reverted — the poll ran,
                    // the answer arrived, the page still said «Чекаємо на Telegram…».
                    if (status.progress === 'Dead') {
                        stopped = true;
                        window.location.href = deadUrl;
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
