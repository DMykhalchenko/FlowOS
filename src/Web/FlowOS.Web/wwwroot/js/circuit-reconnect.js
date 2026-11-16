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
// #7504 / DEC-285 (D29-C1, C2, K2, K3, K8, K9; boards ConnLost, ConnOffline): a lost circuit is a thin BAND under the header, not a card —
// after a short delay (a drop shorter than that shows nothing), «Немає звʼязку» or, only when `navigator.onLine === false`, «Немає інтернету»; the screen stays readable but
// muted, and nothing on it can be activated while the band shows. No modal and no «Reload»: the manual «Оновити» exists only while the automatic reload cools down (30 s).
// Blazor Server queues no action while the channel is down, so the band promises none and claims no offline data (D29-K1).
const editedFields = new WeakSet();
const AUTO_RELOAD_KEY = 'flowos.circuit-auto-reload-at';
const AUTO_RELOAD_COOLDOWN_MS = 30000;
const FIELD_SELECTOR = 'input, textarea, select, [contenteditable]';
// D29-K9 — the delay before the band, a constant (1–2 s by the decision; to be refined by the telemetry of #7239).
const BAND_DELAY_MS = 1500;
const BAND_EVENT = 'flowos-reconnect-band';

['input', 'change'].forEach(type => document.addEventListener(type, event => {
    if (event.isTrusted && event.target instanceof Element && event.target.matches(FIELD_SELECTOR)) {
        editedFields.add(event.target);
    }
}, true));

// #7505 — an edited field whose text is already in the draft store (draft-store.js) loses nothing on a reload, so it does not keep the warning.
const draftIsWritten = field => !!(window.flowosDrafts && window.flowosDrafts.isProtected(field));

const hasUnsavedInput = () => Array.from(document.querySelectorAll(FIELD_SELECTOR))
    .some(field => editedFields.has(field) && !draftIsWritten(field));

const autoReloadIsCoolingDown = () => {
    try {
        const last = Number(sessionStorage.getItem(AUTO_RELOAD_KEY));
        return last > 0 && Date.now() - last < AUTO_RELOAD_COOLDOWN_MS;
    } catch {
        return true;
    }
};

// Says what became of the attempt: 'reloading' (the page goes by itself), 'waiting' (a hidden tab reloads when it is seen), 'dirty' (typed input is kept — the explicit warning),
// 'cooldown' (a reload happened within 30 s — the manual key is offered).
const reloadIfClean = () => {
    if (hasUnsavedInput()) {
        return 'dirty';
    }
    if (autoReloadIsCoolingDown()) {
        return 'cooldown';
    }
    if (document.visibilityState !== 'visible') {
        document.addEventListener('visibilitychange', reloadIfClean, { once: true });
        return 'waiting';
    }
    try {
        sessionStorage.setItem(AUTO_RELOAD_KEY, String(Date.now()));
    } catch {
        return 'cooldown';
    }
    location.reload();
    return 'reloading';
};

// #7236 — the modal ships EMPTY (App.razor keeps its strings in data-* attributes) so no reconnect
// text is part of the page for a crawler or AI reader. The panel for the current state is built when the
// framework reports that state and removed on `hide`; the per-state class names are unchanged, so the
// app.css rules that show a panel for its state apply as before. Text goes in via textContent.
const PANELS = {
    // The terminal states that keep a warning: a screen with typed input is never reloaded without the person's say («Оновити»).
    rejected: { tone: 'error', text: 'rejected', button: ['reload', 'components-reconnect-reload-button'] },
    'resume-failed': { tone: 'error', text: 'resume-failed', button: ['reload', 'components-reconnect-reload-button'] },
};

const modalElement = () => document.getElementById('components-reconnect-modal');
const datum = (modal, name) => modal.dataset[toDatasetKey(`text-${name}`)] ?? '';
let bandTimer = null;
let bandState = null;

// The band sits under the header: its top is where the header ends (no header on a page, 0).
const placeBand = (modal) => {
    const header = document.querySelector('header');
    const rect = header?.getBoundingClientRect();
    const top = rect !== undefined && rect.height > 0 && rect.top <= 1 && rect.bottom < 160 ? Math.round(rect.bottom) : 0;
    document.documentElement.style.setProperty('--flow-band-top', `${top}px`);
    document.documentElement.style.setProperty('--flow-band-bottom', `${top + modal.firstElementChild.getBoundingClientRect().height}px`);
};

const setMuted = (muted) => document.documentElement.classList.toggle('flow-reconnecting', muted);

const announce = () => document.dispatchEvent(new CustomEvent(BAND_EVENT));

const bandLine = (modal, state) => {
    const offline = navigator.onLine === false;
    const band = document.createElement('div');
    band.className = 'flow-conn-band';
    band.setAttribute('role', 'status');
    band.setAttribute('aria-live', 'polite');
    const dot = document.createElement('span');
    dot.className = 'flow-conn-dot';
    dot.setAttribute('aria-hidden', 'true');
    const text = document.createElement('span');
    text.className = 'flow-conn-text';
    const lead = document.createElement('b');
    lead.append(datum(modal, offline ? 'offline-lead' : 'band-lead'));
    const rest = document.createElement('span');
    rest.append(' ', datum(modal, offline ? 'offline-rest' : 'band-rest'));
    text.append(lead, rest);
    band.append(dot, text);
    if (state === 'failed') {
        // The retries are used up: the one honest key is «try again», which is not a reload.
        const retry = document.createElement('button');
        retry.type = 'button';
        retry.className = 'flow-btn-link components-reconnect-retry-button';
        retry.textContent = datum(modal, 'retry');
        band.append(retry);
    }
    return band;
};

const showBand = () => {
    bandTimer = null;
    const modal = modalElement();
    if (modal === null || bandState === null) {
        return;
    }
    modal.replaceChildren(bandLine(modal, bandState));
    placeBand(modal);
    setMuted(true);
    announce();
};

const refreshBand = () => {
    const modal = modalElement();
    if (modal !== null && modal.firstElementChild?.classList.contains('flow-conn-band') && bandState !== null) {
        modal.replaceChildren(bandLine(modal, bandState));
        placeBand(modal);
    }
};

const clearBand = () => {
    if (bandTimer !== null) {
        clearTimeout(bandTimer);
        bandTimer = null;
    }
    bandState = null;
    setMuted(false);
    modalElement()?.replaceChildren();
};

// The warning of a terminal state that keeps the screen (typed input) and the «could not refresh» line of the 30 s cooldown share one look: the band, with its key.
const terminalLine = (modal, text, buttonKey) => {
    const band = document.createElement('div');
    band.className = 'flow-conn-band';
    band.setAttribute('role', 'alert');
    const dot = document.createElement('span');
    dot.className = 'flow-conn-dot';
    dot.setAttribute('aria-hidden', 'true');
    const line = document.createElement('span');
    line.className = 'flow-conn-text';
    line.append(text);
    const button = document.createElement('button');
    button.type = 'button';
    button.className = 'flow-btn-link components-reconnect-reload-button';
    button.textContent = datum(modal, buttonKey);
    band.append(dot, line, button);
    return band;
};

const renderTerminal = (state, outcome) => {
    const modal = modalElement();
    if (modal === null) {
        return;
    }
    if (bandTimer !== null) {
        clearTimeout(bandTimer);
        bandTimer = null;
    }
    bandState = null;
    if (outcome === 'reloading' || outcome === 'waiting') {
        // The page reloads itself: no card, no key. The screen stays as it is until then.
        modal.replaceChildren();
        return;
    }
    const panel = PANELS[state];
    const text = outcome === 'cooldown' ? datum(modal, 'refresh-failed') : datum(modal, panel.text);
    modal.replaceChildren(terminalLine(modal, text, outcome === 'cooldown' ? 'refresh' : panel.button[0]));
    placeBand(modal);
    setMuted(false);
    announce();
};

const renderModal = (state) => {
    if (state === 'hide' || state === 'paused') {
        clearBand();
        return;
    }
    if (state === 'show' || state === 'retrying' || state === 'failed') {
        // `retrying` is the framework's per-attempt report of the same drop, not a new one.
        bandState = state;
        if (modalElement()?.firstElementChild !== null && modalElement()?.firstElementChild !== undefined) {
            refreshBand();
        } else if (bandTimer === null) {
            bandTimer = setTimeout(showBand, BAND_DELAY_MS);
        }
    }
    // A state this file does not know leaves whatever is showing — wiping it on an unknown name is how `retrying` once blanked it.
};

// While the band shows nothing on the page is a control: a click, Enter/Space and a form submit outside the band are stopped before they reach a handler that would only wait on a dead channel.
// Typing into an already focused field is not stopped (a typed letter still reaches the field's own handlers); the framework decides what becomes of it.
const bandIsUp = () => document.documentElement.classList.contains('flow-reconnecting');
const insideBand = (event) => event.target instanceof Element && event.target.closest('#components-reconnect-modal') !== null;
['click', 'submit'].forEach(type => document.addEventListener(type, event => {
    if (bandIsUp() && !insideBand(event)) {
        event.preventDefault();
        event.stopImmediatePropagation();
    }
}, true));
document.addEventListener('keydown', event => {
    if (bandIsUp() && !insideBand(event) && (event.key === 'Enter' || event.key === ' ')) {
        event.preventDefault();
        event.stopImmediatePropagation();
    }
}, true);

// «Немає інтернету» follows the browser's own answer, with no claim to precision (D29-K8).
['online', 'offline'].forEach(type => window.addEventListener(type, refreshBand));

const toDatasetKey = (name) => name.replace(/-([a-z])/g, (_, c) => c.toUpperCase());

document.addEventListener('components-reconnect-state-changed', event => {
    const state = event.detail?.state;
    if (state === 'rejected' || state === 'resume-failed') {
        renderTerminal(state, reloadIfClean());
    } else if (typeof state === 'string') {
        renderModal(state);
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
