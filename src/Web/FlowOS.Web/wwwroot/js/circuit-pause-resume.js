// SPDX-License-Identifier: Apache-2.0
// Wires the browser's Page Lifecycle freeze/resume events to Blazor Server's built-in circuit
// pause/resume (#6475, follow-up to #6474). Traced against the actual shipped client
// (blazor.web.js, Microsoft.AspNetCore.App.Internal.Assets 10.0.8): the SignalR HubConnection
// already listens for `freeze` on `document`, but that listener only logs a warning — it never
// calls Blazor.pauseCircuit() itself. Left unwired, a frozen tab's WebSocket dies (observed
// within ~50ms of freeze — #6474) before the app ever pauses, so the drop is treated as an
// ordinary unplanned disconnect and goes through the plain reconnect() retry loop instead of the
// persisted-state resume path — which is what silently rebuilds a fresh circuit and discards
// in-progress UI state on unfreeze. Calling pauseCircuit() on freeze persists the circuit's
// render/application state server-side *before* the socket dies, so resumeCircuit() on unfreeze
// restores it instead of rebooting. window.Blazor is read only inside each handler, not at
// script-load time, matching circuit-reconnect.js — freeze can fire before blazor.web.js has run.
// #6932: the result of resumeCircuit()/reconnect() is NOT proof the circuit is back, and this file
// used to read neither. Measured (probe-6932-resume-timeline.js, Page.setWebLifecycleState
// frozen → active): the socket dies on freeze before the pause reaches the server, and the browser
// delivers `resume` BEFORE the socket's close event. In that window resumeCircuit() resolves false
// (the server never saw the pause) and reconnect() resolves TRUE against the already-dead socket;
// the close (1006) lands a millisecond later and the framework, still in its `paused` state, starts
// no retry. The modal stays `paused` (display:none by design) and the page sits dead with no banner
// and no new socket — 75 s observed, until the user reloads by hand.
// So health is read from the one signal the framework itself keeps honest: it removes `paused` and
// adds `hide` only when a connection is really up again. Each attempt is judged by that, a failing
// one is retried once the pending close has been processed, the person is shown «reconnecting»
// while it goes on (a hidden banner during a multi-second wait was half the complaint), and an
// exhausted loop is put in the `resume-failed` state, which circuit-reconnect.js already answers with
// a self-reload on a clean screen (#6622) or a visible warning on a dirty one. A reconnect the server
// REFUSES (false, not a throw or a timeout) means the circuit is gone for good: no retry can bring it
// back, so that goes straight to the failed state instead of waiting out the remaining attempts.
const ATTEMPT_DELAYS_MS = [0, 1500, 3000, 6000];
const SETTLE_MS = 1200;
const ATTEMPT_TIMEOUT_MS = 8000;
const MODAL_STATE_CLASSES = ['show', 'retrying', 'paused', 'hide', 'failed', 'rejected', 'resume-failed']
    .map(state => `components-reconnect-${state}`);
const UNHEALTHY_CLASSES = MODAL_STATE_CLASSES.filter(cls => !cls.endsWith('-hide'));

const sleep = ms => new Promise(resolve => setTimeout(resolve, ms));

const withTimeout = (promise, ms) => Promise.race([
    promise,
    new Promise((_, reject) => setTimeout(() => reject(new Error('resume timed out')), ms)),
]);

const modal = () => document.getElementById('components-reconnect-modal');

const circuitLooksUp = () => {
    const element = modal();
    return element === null || !UNHEALTHY_CLASSES.some(cls => element.classList.contains(cls));
};

const setModalState = (state) => {
    const element = modal();
    if (element === null) {
        return;
    }
    element.classList.remove(...MODAL_STATE_CLASSES);
    element.classList.add(`components-reconnect-${state}`);
    element.dispatchEvent(new CustomEvent('components-reconnect-state-changed', { detail: { state } }));
};

let restoring = false;
let freezeCount = 0;

const restoreCircuit = async () => {
    if (restoring || !window.Blazor) {
        return;
    }
    restoring = true;
    const startedAtFreeze = freezeCount;
    try {
        for (const delay of ATTEMPT_DELAYS_MS) {
            await sleep(delay);
            try {
                const outcome = await withTimeout(
                    window.Blazor.resumeCircuit().then(resumed => resumed || window.Blazor.reconnect()),
                    ATTEMPT_TIMEOUT_MS);
                if (outcome === false) {
                    break;
                }
            } catch {
            }
            await sleep(SETTLE_MS);
            if (circuitLooksUp() || freezeCount !== startedAtFreeze) {
                return;
            }
            if (!modal()?.classList.contains('components-reconnect-show')) {
                setModalState('show');
            }
        }
        setModalState('resume-failed');
    } finally {
        restoring = false;
    }
};

document.addEventListener('freeze', () => {
    freezeCount++;
    window.Blazor?.pauseCircuit().catch(() => {});
});
document.addEventListener('resume', restoreCircuit);
