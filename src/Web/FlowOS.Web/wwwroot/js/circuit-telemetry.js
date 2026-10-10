// SPDX-License-Identifier: Apache-2.0
// #7239 — reports each reconnect "episode" so the share of sessions that see the banner, and how long
// they wait, is a number instead of a complaint. An episode opens on the first non-`hide` state and ends
// on `hide` (recovered) or a terminal state (rejected / resume-failed). Nothing identifying is sent:
// outcome, a foreground duration, and three booleans.
// The clock is the time the person had the app IN VIEW: it restarts when the page becomes visible, so a
// five-minute stay in another app is not counted as five minutes of waiting.
// Listens in the capture phase on document for the same reason circuit-reconnect.js does — the
// framework's state-changed CustomEvent does not bubble.
const REPORT_URL = '/api/telemetry/circuit';
const VISIBLE_STATES = ['show', 'retrying', 'failed'];
const TERMINAL = { 'rejected': 'rejected', 'resume-failed': 'resume-failed' };

let episode = null;

const send = (outcome) => {
    const report = {
        outcome,
        durationMs: Math.round(performance.now() - episode.clockStart),
        bannerShown: episode.bannerShown,
        standalone: window.matchMedia?.('(display-mode: standalone)').matches === true
            || navigator.standalone === true,
        startedHidden: episode.startedHidden,
    };
    episode = null;
    try {
        const body = new Blob([JSON.stringify(report)], { type: 'application/json' });
        if (!navigator.sendBeacon?.(REPORT_URL, body)) {
            fetch(REPORT_URL, { method: 'POST', body, keepalive: true }).catch(() => {});
        }
    } catch {
    }
};

document.addEventListener('components-reconnect-state-changed', event => {
    const state = event.detail?.state;
    if (typeof state !== 'string') {
        return;
    }
    if (state === 'hide') {
        if (episode !== null) {
            send('recovered');
        }
        return;
    }
    if (episode === null) {
        episode = {
            clockStart: performance.now(),
            bannerShown: false,
            startedHidden: document.visibilityState !== 'visible',
        };
    }
    if (VISIBLE_STATES.includes(state) && document.visibilityState === 'visible') {
        episode.bannerShown = true;
    }
    if (state in TERMINAL) {
        send(TERMINAL[state]);
    }
}, true);

document.addEventListener('visibilitychange', () => {
    if (episode !== null && document.visibilityState === 'visible') {
        episode.clockStart = performance.now();
    }
});
