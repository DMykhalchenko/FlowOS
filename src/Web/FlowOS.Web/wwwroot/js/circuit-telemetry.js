// SPDX-License-Identifier: Apache-2.0
// #7239 — reports each reconnect "episode" so the share of sessions that see the banner, and how long
// they wait, is a number instead of a complaint. An episode opens on the first non-`hide` state and ends
// on `hide` (recovered) or a terminal state (rejected / resume-failed). Nothing identifying is sent:
// outcome, a foreground duration, and three booleans.
// The clock is the time the person had the app IN VIEW: it restarts when the page becomes visible, so a
// five-minute stay in another app is not counted as five minutes of waiting.
// #7243: a half-dead socket (a phone that slept with the radio off) raises no close event, so no episode
// opens at all. On return to the app a tiny interop call is timed over the circuit; one that is slow to
// answer is reported as `unanswered` with how long it took. If the framework opens an episode meanwhile,
// that path owns the report and the probe stays silent so nothing is counted twice.
// Listens in the capture phase on document for the same reason circuit-reconnect.js does — the
// framework's state-changed CustomEvent does not bubble.
const REPORT_URL = '/api/telemetry/circuit';
// #7504 — the band appears after a delay and not on a sub-second drop, so «the banner was shown» is what circuit-reconnect.js says it drew (the `flowos-reconnect-band` event), not the state names.
const TELEMETRY_BAND_EVENT = 'flowos-reconnect-band';
const TERMINAL = { 'rejected': 'rejected', 'resume-failed': 'resume-failed' };

const PROBE_METHOD = 'FlowOS.CircuitProbe';
const PROBE_ASSEMBLY = 'FlowOS.Web';
const PROBE_SLOW_MS = 3000;
const PROBE_MIN_ABSENCE_MS = 5000;

let episode = null;
let probing = false;
let hiddenAt = null;

const isStandalone = () => window.matchMedia?.('(display-mode: standalone)').matches === true
    || navigator.standalone === true;

const post = (report) => {
    try {
        const body = new Blob([JSON.stringify(report)], { type: 'application/json' });
        if (!navigator.sendBeacon?.(REPORT_URL, body)) {
            fetch(REPORT_URL, { method: 'POST', body, keepalive: true }).catch(() => {});
        }
    } catch {
        // best-effort: telemetry must never throw into the page
    }
};

const send = (outcome) => {
    const report = {
        outcome,
        durationMs: Math.round(performance.now() - episode.clockStart),
        bannerShown: episode.bannerShown,
        standalone: isStandalone(),
        startedHidden: episode.startedHidden,
    };
    episode = null;
    post(report);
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
    if (state in TERMINAL) {
        send(TERMINAL[state]);
    }
}, true);

document.addEventListener(TELEMETRY_BAND_EVENT, () => {
    if (episode !== null && document.visibilityState === 'visible') {
        episode.bannerShown = true;
    }
});

const probe = () => {
    const invoke = window.DotNet?.invokeMethodAsync;
    if (probing || episode !== null || typeof invoke !== 'function') {
        return;
    }
    probing = true;
    const start = performance.now();
    let slow = false;
    const timer = setTimeout(() => { slow = true; }, PROBE_SLOW_MS);
    const finish = (answered) => {
        clearTimeout(timer);
        probing = false;
        if (answered && slow && episode === null) {
            post({
                outcome: 'unanswered',
                durationMs: Math.round(performance.now() - start),
                bannerShown: false,
                standalone: isStandalone(),
                startedHidden: false,
            });
        }
    };
    try {
        window.DotNet.invokeMethodAsync(PROBE_ASSEMBLY, PROBE_METHOD).then(
            () => finish(true), () => finish(false));
    } catch {
        finish(false);
    }
};

document.addEventListener('visibilitychange', () => {
    if (document.visibilityState === 'hidden') {
        hiddenAt = performance.now();
        return;
    }
    if (episode !== null) {
        episode.clockStart = performance.now();
    }
    const away = hiddenAt === null ? 0 : performance.now() - hiddenAt;
    hiddenAt = null;
    if (away >= PROBE_MIN_ABSENCE_MS) {
        probe();
    }
});

window.addEventListener('online', probe);
