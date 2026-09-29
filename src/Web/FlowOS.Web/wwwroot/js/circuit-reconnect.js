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
// #6622: `rejected` and `resume-failed` are terminal — the retry loop already gave up and the circuit
// is gone. Asking the user to tap «reload» when nothing on screen would be lost is pure friction, so a
// clean screen reloads itself and only a screen with typed-in input keeps the warning.
// "Dirty" means a trusted (real user) input/change event touched a still-attached field: a prefilled
// field the user never edited is not dirty, and script-dispatched events are ignored via isTrusted.
// The framework's state-changed CustomEvent does not bubble, hence the capture-phase listener below.
// Auto-reload is capped to one per 30s (sessionStorage) so a server that keeps rejecting the fresh
// circuit degrades to the banner instead of a reload loop.
const editedFields = new WeakSet();
const AUTO_RELOAD_KEY = 'flowos.circuit-auto-reload-at';
const AUTO_RELOAD_COOLDOWN_MS = 30000;
const FIELD_SELECTOR = 'input, textarea, select, [contenteditable]';

['input', 'change'].forEach(type => document.addEventListener(type, event => {
    if (event.isTrusted && event.target instanceof Element && event.target.matches(FIELD_SELECTOR)) {
        editedFields.add(event.target);
    }
}, true));

const hasUnsavedInput = () => Array.from(document.querySelectorAll(FIELD_SELECTOR))
    .some(field => editedFields.has(field));

const autoReloadIsCoolingDown = () => {
    try {
        const last = Number(sessionStorage.getItem(AUTO_RELOAD_KEY));
        return last > 0 && Date.now() - last < AUTO_RELOAD_COOLDOWN_MS;
    } catch {
        return true;
    }
};

const reloadIfClean = () => {
    if (hasUnsavedInput() || autoReloadIsCoolingDown()) {
        return;
    }
    if (document.visibilityState !== 'visible') {
        document.addEventListener('visibilitychange', reloadIfClean, { once: true });
        return;
    }
    try {
        sessionStorage.setItem(AUTO_RELOAD_KEY, String(Date.now()));
    } catch {
        return;
    }
    location.reload();
};

document.addEventListener('components-reconnect-state-changed', event => {
    const state = event.detail?.state;
    if (state === 'rejected' || state === 'resume-failed') {
        reloadIfClean();
    }
}, true);

document.addEventListener('DOMContentLoaded', () => {
    const retryButton = document.querySelector('.components-reconnect-retry-button');
    retryButton?.addEventListener('click', () => window.Blazor?.reconnect());

    document.querySelectorAll('.components-reconnect-reload-button')
        .forEach(button => button.addEventListener('click', () => location.reload()));
});
