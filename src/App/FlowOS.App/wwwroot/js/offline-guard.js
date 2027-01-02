// SPDX-License-Identifier: Apache-2.0
/* global document, window, Element -- the page of the web view */
// While the band «Немає інтернету» stands on the screen nothing under it can be pressed (board ConnOffline, D29-C2): the screen is still read and scrolled, and a text being typed goes on.
// On the window and in the capture phase, so it comes before every other listener of the page.
(function () {
    const bandIsUp = () => document.querySelector('.cb-band') !== null;
    const matches = (event, selector) => event.target instanceof Element && event.target.matches(selector);

    function stop(event) {
        event.preventDefault();
        event.stopImmediatePropagation();
    }

    // `mousedown` opens a list of choices and gives a field the focus.
    ['mousedown', 'click', 'submit'].forEach(type => window.addEventListener(type, event => {
        if (bandIsUp())
            stop(event);
    }, true));

    window.addEventListener('keydown', event => {
        if ((event.key !== 'Enter' && event.key !== ' ') || !bandIsUp())
            return;

        const writing = matches(event, 'textarea, [contenteditable]');
        if (event.key === ' ' && (writing || matches(event, 'input:not([type=checkbox]):not([type=radio])')))
            return;

        // Enter still breaks the line of a message; it does not send it.
        if (writing)
            event.stopImmediatePropagation();
        else
            stop(event);
    }, true);
})();
