// SPDX-License-Identifier: Apache-2.0
// #7263 — a booking that ends on the studio's page after a widget hand-off records where it came from.
// A fresh browser (no cookie, no stored first touch) lands on the booking page by the URL the hand-off
// link now carries — utm_* plus fos_ref, the studio's site — and the probe reads what attribution.js
// stored. The visitor then signs in, returns to the class with a plain URL and presses the confirm key
// with a real click; the caller reads the booking row. The second landing, on another class with a bare
// URL, is the control: nothing stored, and that booking's row must carry no attribution.
// Usage: node probe-7263-handoff-attribution.js <cdpPort> <appBase> <email> <pass> <slotWithSource> <slotControl> [slug=demo-stand]
const { connect, setup, nav, sleep, evaluate, setDeviceMetrics, fillAndSubmitLogin, clickSelector } = require('./_cdp.js');
const [port, app, email, pass, slotWithSource, slotControl, slug = 'demo-stand'] = process.argv.slice(2);

const HAND_OFF = '?utm_source=instagram&utm_campaign=blogger_x&fos_ref=studio.example';
const stored = `JSON.stringify({ get: window.flowosAttribution ? window.flowosAttribution.get() : 'NO SCRIPT', cookie: decodeURIComponent((document.cookie.match(/flowos-attribution=([^;]*)/) || [])[1] || '') || null })`;
const verdict = `(document.querySelector('.bk-success-box, .bk-error, [role=alert]')?.textContent ?? 'NO VERDICT').replace(/\\s+/g, ' ').trim().slice(0, 120)`;

(async () => {
  const { ws, send } = await connect(Number(port));
  await setup(send);
  await setDeviceMetrics(send, 390, 844, { mobile: true });

  const book = async (label, slot, query) => {
    await send('Network.clearBrowserCookies');
    await send('Storage.clearDataForOrigin', { origin: new URL(app).origin, storageTypes: 'local_storage,cookies' });
    await nav(send, `${app}/s/${slug}/book/${slot}${query}`); await sleep(1500);
    console.log(label, 'landing stored', await evaluate(send, stored));
    await nav(send, `${app}/account/sign-in`); await sleep(1500);
    await fillAndSubmitLogin(send, email, pass);
    await nav(send, `${app}/s/${slug}/book/${slot}`); await sleep(4000);
    console.log(label, 'at confirm    ', await evaluate(send, stored));
    if (!await clickSelector(send, '.bk-confirm-btn')) throw new Error(label + ': no confirm key');
    await sleep(5000);
    console.log(label, 'verdict       ', await evaluate(send, verdict));
  };

  await book('hand-off', slotWithSource, HAND_OFF);
  await book('control ', slotControl, '');
  ws.close();
})().catch(e => { console.error('PROBE ERROR', e); process.exit(1); });
