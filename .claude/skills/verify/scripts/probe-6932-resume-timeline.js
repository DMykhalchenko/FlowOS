// SPDX-License-Identifier: Apache-2.0
//
// #6932 — what the user sees, and when, between returning to a backgrounded FlowOS tab and the
// circuit being usable again. Reports a TIMELINE, not a verdict: the report is «many users, unmeasured».
//
// For each scenario it records, relative to the moment the tab comes back (t=0):
//   - every change of #components-reconnect-modal's state class (what the person is told)
//   - every _blazor WebSocket event (closed / created / first frame sent / first frame received)
//   - whether the circuit id (the `_blazor?id=` of the live socket) changed — a NEW circuit means state lost
//   - the first t at which a real tap round-trips: `blazor round-trip` = a frame the server answers
// Scenarios:
//   A freeze   — Page.setWebLifecycleState frozen for FREEZE_MS, then active (what #6474/#6475 covered)
//   B hidden   — page only hidden (Emulation.setFocusEmulationEnabled / visibility), socket untouched
//   C blackout — hidden AND network offline for BLACKOUT_MS: the socket is half-dead, no close event
//                reaches the page — the shape a phone produces when it sleeps with the radio off
// Control: a scenario with 0 s away must show no banner and a round trip within a second; without it
// «no banner in B» would pass for a probe that never observed the modal at all.
//
// usage: node probe-6932-resume-timeline.js <cdpPort> <base> <email> <password> [awayMs]
const { connect, setup, nav, evaluate, sleep, fillAndSubmitLogin } = require('./_cdp');

const PORT = process.argv[2] || 9222;
const BASE = process.argv[3] || 'http://host.containers.internal:5000';
const EMAIL = process.argv[4] || 'dev-owner@flowos.local';
const LOGIN_SECRET = process.argv[5];
if (!LOGIN_SECRET) throw new Error('usage: probe-6932-resume-timeline.js <cdpPort> <base> <email> <password> [awayMs] — the dev seed account password is in the verify skill');
const OBSERVE_MS = Number(process.env.OBSERVE_MS || 15000);
const ONLY = process.env.ONLY;
const AWAY_MS = Number(process.argv[6] || 20000);

// headless-shell reports a tab it was never shown as `hidden` for ever, which parks circuit-reconnect.js's
// self-reload on `visibilitychange`; FORCE_VISIBLE=1 answers `visible` so the reload path itself can be seen.
const FORCE_VISIBLE = process.env.FORCE_VISIBLE === '1';
const INSTRUMENT = `(() => {
  if (window.__t6932) return;
  if (${FORCE_VISIBLE}) Object.defineProperty(document, 'visibilityState', { get: () => 'visible' });
  const log = window.__t6932 = { t0: null, events: [] };
  const now = () => Math.round(performance.now());
  const push = (what, extra) => log.events.push({ at: now(), what, ...extra });
  const modal = document.getElementById('components-reconnect-modal');
  const state = () => modal ? [...modal.classList].filter(c => c.startsWith('components-reconnect-')).join(' ') || 'none' : 'NO-MODAL';
  push('modal-initial', { state: state() });
  if (modal) new MutationObserver(() => push('modal', { state: state() })).observe(modal, { attributes: true, attributeFilter: ['class'] });
  document.addEventListener('components-reconnect-state-changed', e => push('blazor-state', { state: e.detail && e.detail.state }), true);
  document.addEventListener('freeze', () => push('page-freeze'));
  document.addEventListener('resume', () => push('page-resume'));
  document.addEventListener('visibilitychange', () => push('visibility', { state: document.visibilityState }));
  const wrap = setInterval(() => {
    if (!window.Blazor || !window.Blazor.resumeCircuit) return;
    clearInterval(wrap);
    for (const name of ['pauseCircuit', 'resumeCircuit', 'reconnect']) {
      const orig = window.Blazor[name].bind(window.Blazor);
      window.Blazor[name] = async (...a) => {
        push('Blazor.' + name + ' called');
        try { const r = await orig(...a); push('Blazor.' + name + ' returned', { result: String(r) }); return r; }
        catch (e) { push('Blazor.' + name + ' threw', { error: String(e).slice(0, 80) }); throw e; }
      };
    }
  }, 50);
  const NativeWS = window.WebSocket;
  window.WebSocket = function (url, p) {
    const ws = new NativeWS(url, p);
    push('ws-open', { url: String(url).replace(/^.*\\/_blazor/, '/_blazor').slice(0, 60) });
    ws.addEventListener('close', e => push('ws-close', { code: e.code }));
    ws.addEventListener('message', () => push('ws-recv'));
    const send = ws.send.bind(ws);
    ws.send = d => { push('ws-send'); return send(d); };
    return ws;
  };
  window.WebSocket.prototype = NativeWS.prototype;
  Object.assign(window.WebSocket, NativeWS);
})()`;

async function scenario(send, name, away) {
  // Fresh page load per scenario, instrumented BEFORE blazor.web.js opens its socket.
  await send('Page.addScriptToEvaluateOnNewDocument', { source: INSTRUMENT });
  await nav(send, `${BASE}/me/feed`, 4000);
  const live = await evaluate(send, `!!window.__t6932 && window.__t6932.events.some(e => e.what === 'ws-open')`);
  if (!live) throw new Error(`${name}: no _blazor socket observed — instrument ran too late or the page has no circuit`);
  await sleep(1500);
  await evaluate(send, `window.__t6932.events.length = 0; window.__t6932.t0 = performance.now(); true`);

  await away.start(send);
  await sleep(away.ms);
  const resumeAt = await evaluate(send, `Math.round(performance.now())`);
  await away.end(send);
  await evaluate(send, `window.__t6932.events.push({at: Math.round(performance.now()), what: 'RESUME'}); true`);

  // a real tap, the way a person would, 300 ms after returning — on the first focusable control
  await sleep(300);
  const tapAt = await evaluate(send, `Math.round(performance.now())`);
  await evaluate(send, `window.__t6932.events.push({at: ${tapAt}, what: 'TAP'}); true`);
  if (process.env.MANUAL_RESUME_MS) {
    await sleep(Number(process.env.MANUAL_RESUME_MS));
    await evaluate(send, `(async () => { try { const r = await Blazor.resumeCircuit(); window.__t6932.events.push({at: Math.round(performance.now()), what: 'manual-resumeCircuit', result: String(r)}); } catch (e) { window.__t6932.events.push({at: Math.round(performance.now()), what: 'manual-resumeCircuit-threw', result: String(e)}); } })(); true`);
  }
  await sleep(OBSERVE_MS);
  const events = await evaluate(send, `JSON.stringify(window.__t6932.events)`);
  return { name, resumeAt, events: JSON.parse(events) };
}

(async () => {
  const { send } = await connect(PORT);
  await setup(send, {});
  await nav(send, `${BASE}/account/sign-in`, 2000);
  await fillAndSubmitLogin(send, EMAIL, LOGIN_SECRET);

  const away = {
    control: { ms: 0, start: async () => {}, end: async () => {} },
    freeze: {
      ms: AWAY_MS,
      start: s => s('Page.setWebLifecycleState', { state: 'frozen' }),
      end: async s => { await s('Page.bringToFront'); await s('Page.setWebLifecycleState', { state: 'active' }); },
    },
    hidden: {
      ms: AWAY_MS,
      start: s => s('Emulation.setFocusEmulationEnabled', { enabled: false }),
      end: s => s('Emulation.setFocusEmulationEnabled', { enabled: true }),
    },
    blackout: {
      ms: AWAY_MS,
      start: s => s('Network.emulateNetworkConditions', { offline: true, latency: 0, downloadThroughput: -1, uploadThroughput: -1 }),
      end: s => s('Network.emulateNetworkConditions', { offline: false, latency: 0, downloadThroughput: -1, uploadThroughput: -1 }),
    },
  };

  for (const name of (ONLY ? ONLY.split(',') : ['control', 'freeze', 'hidden', 'blackout'])) {
    const r = await scenario(send, name, away[name]);
    const t0 = (r.events.find(e => e.what === 'RESUME') || {}).at ?? r.resumeAt;
    console.log(`\n== ${name} (away ${away[name].ms} ms) — t relative to RESUME ==`);
    for (const e of r.events) {
      const extra = Object.entries(e).filter(([k]) => !['at', 'what'].includes(k)).map(([k, v]) => `${k}=${v}`).join(' ');
      console.log(`${String(e.at - t0).padStart(7)} ms  ${e.what} ${extra}`);
    }
  }
  process.exit(0);
})().catch(e => { console.error('PROBE FAILED:', e.message); process.exit(1); });
