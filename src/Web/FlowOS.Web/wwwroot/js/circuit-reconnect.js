// SPDX-License-Identifier: Apache-2.0
// Wires the reconnect-modal buttons (#3897). Kept as a same-origin script rather than inline
// onclick because CSP's `script-src 'self'` (no `unsafe-inline`) blocks inline handlers outright, and
// both buttons must work with the Blazor circuit down or rejected — Blazor's own @onclick dispatch
// needs a live circuit to reach the server, which is exactly the state these buttons exist to recover
// from. window.Blazor is read only inside the click handler, not at script-load time, so it does not
// matter that blazor.web.js has not run yet when this file is parsed.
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

// #7236 — the modal ships EMPTY (App.razor keeps its strings in data-* attributes) so no reconnect
// text is part of the page for a crawler or AI reader. The panel for the current state is built when the
// framework reports that state and removed on `hide`; the per-state class names are unchanged, so the
// app.css rules that show a panel for its state apply as before. Text goes in via textContent.
const PANELS = {
    show: { tone: 'warning', text: 'show', button: null },
    // The framework reports `show` once, then `retrying` on every attempt, with the class list
    // `components-reconnect-show components-reconnect-retrying` — the same banner, not a new state.
    retrying: { tone: 'warning', text: 'show', button: null },
    failed: { tone: 'error', text: 'failed', button: ['retry', 'components-reconnect-retry-button'] },
    rejected: { tone: 'error', text: 'rejected', button: ['reload', 'components-reconnect-reload-button'] },
    'resume-failed': { tone: 'error', text: 'resume-failed', button: ['reload', 'components-reconnect-reload-button'] },
};

const renderModal = (state) => {
    const modal = document.getElementById('components-reconnect-modal');
    if (modal === null) {
        return;
    }
    const panel = PANELS[state];
    if (panel === undefined) {
        // Only the states that mean "nothing to say" clear the banner; a state this file does not know
        // leaves whatever is showing — wiping it on an unknown name is how `retrying` blanked it.
        if (state === 'hide' || state === 'paused') {
            modal.replaceChildren();
        }
        return;
    }
    modal.replaceChildren();
    const line = document.createElement('p');
    line.className = `flow-inline-message flow-inline-message-${panel.tone} components-reconnect-${panel.text}-text`;
    line.append(modal.dataset[toDatasetKey(`text-${panel.text}`)] ?? '');
    if (panel.button !== null) {
        const button = document.createElement('button');
        button.type = 'button';
        button.className = `flow-btn-link ${panel.button[1]}`;
        button.textContent = modal.dataset[toDatasetKey(`text-${panel.button[0]}`)] ?? '';
        line.append(' ', button);
    }
    modal.append(line);
};

const toDatasetKey = (name) => name.replace(/-([a-z])/g, (_, c) => c.toUpperCase());

document.addEventListener('components-reconnect-state-changed', event => {
    const state = event.detail?.state;
    if (typeof state === 'string') {
        renderModal(state);
    }
    if (state === 'rejected' || state === 'resume-failed') {
        reloadIfClean();
    }
}, true);

// Delegated: the buttons do not exist until a state builds them, and must work with the circuit down.
document.addEventListener('click', event => {
    const target = event.target instanceof Element ? event.target : null;
    if (target?.closest('.components-reconnect-retry-button')) {
        window.Blazor?.reconnect();
    } else if (target?.closest('.components-reconnect-reload-button')) {
        location.reload();
    }
});
