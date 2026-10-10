// SPDX-License-Identifier: Apache-2.0
// #7265 — a first touch that outlived its cookie still reaches a booking made through the scriptless
// guest door. A fresh browser lands on the booking page with a hand-off URL (the cookie is written: the
// control), the cookies alone are cleared, and the page is opened again by a bare URL — the cookie must be
// back. The visitor then books as a guest with real clicks: phone, name, the code read from the SMS
// stand-in's log, and the form POST to /public/book/register. The caller reads the booking row.
// Usage: SMS_LOG=<file> node probe-7265-attribution-cookie-restored.js <cdpPort> <appBase> <slotId> [slug=demo-stand]
const fs = require('fs');
const { connect, setup, nav, sleep, evaluate, setDeviceMetrics, clickSelector } = require('./_cdp.js');
const [port, app, slot, slug = 'demo-stand'] = process.argv.slice(2);

const page = `${app}/s/${slug}/book/${slot}`;
const state = `JSON.stringify({ get: window.flowosAttribution ? window.flowosAttribution.get() : 'NO SCRIPT', cookie: /(^|; )flowos-attribution=/.test(document.cookie) })`;
const type = (name, value) => `(() => { const el = document.querySelector("input[name='${name}']"); if (!el) return 'NO FIELD ${name}'; const set = Object.getOwnPropertyDescriptor(Object.getPrototypeOf(el), 'value').set; set.call(el, ${JSON.stringify(value)}); el.dispatchEvent(new Event('input', { bubbles: true })); el.dispatchEvent(new Event('change', { bubbles: true })); return 'typed'; })()`;

(async () => {
  const { ws, send } = await connect(Number(port));
  await setup(send);
  await setDeviceMetrics(send, 390, 844, { mobile: true });
  await send('Storage.clearDataForOrigin', { origin: new URL(app).origin, storageTypes: 'local_storage,cookies' });

  await nav(send, `${page}?utm_campaign=cookie_7265&fos_ref=studio.example`); await sleep(1500);
  console.log('fresh landing     ', await evaluate(send, state));
  await send('Network.clearBrowserCookies');
  await nav(send, page); await sleep(4000);
  console.log('cookies cleared   ', await evaluate(send, state));

  // The key can sit below the fold once the form grows; a real click needs it on screen.
  const press = async () => { await evaluate(send, `document.querySelector('.bk-confirm-btn').scrollIntoView({ block: 'center' })`); await sleep(300); if (!await clickSelector(send, '.bk-confirm-btn')) throw new Error('no confirm key'); };
  const phone = '+38067' + String(Date.now()).slice(-7);
  console.log('phone', await evaluate(send, type('phone', phone))); await sleep(400);
  await press(); await sleep(3500);
  console.log('name ', await evaluate(send, type('fullname', 'Cookie Probe'))); await sleep(400);
  await press(); await sleep(4000);
  const sms = fs.readFileSync(process.env.SMS_LOG, 'utf8').trim().split('\n').pop();
  if (!sms) throw new Error('no code was sent: ' + await evaluate(send, `[...document.querySelectorAll('.bk-shell input, .bk-shell p')].map(e => e.name ? e.name + '=' + e.value : e.textContent.trim()).join(' | ')`));
  const code = (JSON.parse(JSON.parse(sms).body).sms.text.match(/\d{4,8}/) || [])[0];
  console.log('code ', await evaluate(send, type('Code', code)), '| form posts to', await evaluate(send, `document.querySelector("input[name='Code']")?.form?.getAttribute('action') ?? null`)); await sleep(400);
  await press(); await sleep(6000);
  console.log('landed on         ', (await evaluate(send, 'location.pathname + location.search')).replace(/=[0-9a-f-]{36}/, '=<id>'));
  console.log('PHONE', phone);
  ws.close();
})().catch(e => { console.error('PROBE ERROR', e); process.exit(1); });
