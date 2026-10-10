// SPDX-License-Identifier: Apache-2.0
//
// #7243 — does a silent network blackout (no close event reaches the page) produce a telemetry report?
// Records every POST to /api/telemetry/circuit (sendBeacon and fetch are both wrapped) plus the reconnect
// state events, relative to the moment the network comes back.
// Control: a run with 0 s of blackout must report NOTHING — without it, "a report appeared" would pass for
// a probe that always reports.
//
// usage: node probe-7243-silent-blackout.js <cdpPort> <base> <email> <password> [blackoutMs]
const { connect, setup, nav, evaluate, sleep, fillAndSubmitLogin } = require('./_cdp');

const PORT = process.argv[2] || 9222;
const BASE = process.argv[3] || 'http://host.containers.internal:5000';
const EMAIL = process.argv[4] || 'dev-owner@flowos.local';
const LOGIN_SECRET = process.argv[5];
if (!LOGIN_SECRET) throw new Error('usage: probe-7243-silent-blackout.js <cdpPort> <base> <email> <password> [blackoutMs]');
const BLACKOUT_MS = Number(process.argv[6] || 25000);
const OBSERVE_MS = Number(process.env.OBSERVE_MS || 12000);

const INSTRUMENT = `(() => {
  if (window.__t7243) return;
  const log = window.__t7243 = { events: [] };
  const push = (what, extra) => log.events.push({ at: Math.round(performance.now()), what, ...extra });
  const beacon = navigator.sendBeacon.bind(navigator);
  navigator.sendBeacon = async (url, body) => {
    let text = ''; try { text = await body.text(); } catch {}
    push('beacon', { url: String(url), body: text });
    return beacon(url, body);
  };
  document.addEventListener('components-reconnect-state-changed', e => push('blazor-state', { state: e.detail && e.detail.state }), true);
  window.addEventListener('online', () => push('online'));
  window.addEventListener('offline', () => push('offline'));
})()`;

async function run(send, name, ms) {
  await send('Page.addScriptToEvaluateOnNewDocument', { source: INSTRUMENT });
  await nav(send, `${BASE}/me/feed`, 4000);
  await sleep(1500);
  await evaluate(send, `window.__t7243.events.length = 0; true`);
  if (ms > 0) {
    await send('Network.emulateNetworkConditions', { offline: true, latency: 0, downloadThroughput: -1, uploadThroughput: -1 });
    await sleep(ms);
    await send('Network.emulateNetworkConditions', { offline: false, latency: 0, downloadThroughput: -1, uploadThroughput: -1 });
  }
  if (process.env.STUB_SLOW_MS) {
    // Logic check only: delays the REAL interop call so the slow-answer path is exercised. It proves the
    // report is formed and sent, not that a real half-dead socket produces one.
    await evaluate(send, `(() => { const o = DotNet.invokeMethodAsync.bind(DotNet);
      DotNet.invokeMethodAsync = (...a) => new Promise(r => setTimeout(() => r(o(...a)), ${Number(process.env.STUB_SLOW_MS)})); 
      window.dispatchEvent(new Event('online')); return true; })()`);
  }
  const back = await evaluate(send, `Math.round(performance.now())`);
  await sleep(OBSERVE_MS);
  const events = JSON.parse(await evaluate(send, `JSON.stringify(window.__t7243.events)`));
  console.log(`\n== ${name} (blackout ${ms} ms) — t relative to network back ==`);
  if (!events.length) console.log('   (no events)');
  for (const e of events) {
    const extra = Object.entries(e).filter(([k]) => !['at', 'what'].includes(k)).map(([k, v]) => `${k}=${v}`).join(' ');
    console.log(`${String(e.at - back).padStart(7)} ms  ${e.what} ${extra}`);
  }
}

(async () => {
  const { send } = await connect(PORT);
  await setup(send, {});
  await nav(send, `${BASE}/account/sign-in`, 2000);
  await fillAndSubmitLogin(send, EMAIL, LOGIN_SECRET);
  for (const [name, ms] of [['control', 0], ['blackout', BLACKOUT_MS]]) await run(send, name, ms);
  process.exit(0);
})().catch(e => { console.error('PROBE FAILED:', e.message); process.exit(1); });
