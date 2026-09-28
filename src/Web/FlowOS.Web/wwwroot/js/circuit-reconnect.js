// SPDX-License-Identifier: Apache-2.0
// Wires the reconnect-modal buttons (#3897). Kept as a same-origin script rather than inline
// onclick because CSP's `script-src 'self'` (no `unsafe-inline`) blocks inline handlers outright, and
// both buttons must work with the Blazor circuit down or rejected — Blazor's own @onclick dispatch
// needs a live circuit to reach the server, which is exactly the state these buttons exist to recover
// from. window.Blazor is read only inside the click handler, not at script-load time, so it does not
// matter that blazor.web.js has not run yet when this file is parsed.
// querySelectorAll, not querySelector: the `rejected` and `resume-failed` (#6475) panels each carry
// their own `.components-reconnect-reload-button` — a single querySelector would only ever bind the
// first one in document order, leaving the other's button dead.
document.addEventListener('DOMContentLoaded', () => {
    const retryButton = document.querySelector('.components-reconnect-retry-button');
    retryButton?.addEventListener('click', () => window.Blazor?.reconnect());

    document.querySelectorAll('.components-reconnect-reload-button')
        .forEach(button => button.addEventListener('click', () => location.reload()));
});
