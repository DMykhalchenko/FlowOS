// SPDX-License-Identifier: Apache-2.0
// #7268 — the public booking page states a refusal it can already see instead of leaving it behind the
// Confirm key. Three passes, real clicks: (1) a guest whose phone keys an account that ALREADY holds this
// seat goes through phone and code, the door refuses the booking and the page it lands on says «Ви записані»
// with no Confirm key; (2) the class's own teacher, signed in, is told they teach it, with no Confirm key;
// (3) the control — the same signed-in teacher on nothing, i.e. a signed-in student on a class they have
// not booked still gets the Confirm key. Shots of (1) and (2) are written to <outDir>.
// Usage: SMS_LOG=<file> node probe-7268-refusal-stated-at-load.js <cdpPort> <appBase> <bookedPhone> <bookedSlot> <teacherEmail> <studentEmail> <pass> <freeSlot> <outDir> [slug=demo-stand]
const fs = require('fs');
const { connect, setup, nav, sleep, evaluate, setDeviceMetrics, clickSelector, fillAndSubmitLogin } = require('./_cdp.js');
const [port, app, bookedPhone, bookedSlot, teacherEmail, studentEmail, pass, freeSlot, outDir, slug = 'demo-stand'] = process.argv.slice(2);

const state = `JSON.stringify({ url: location.pathname + location.search.replace(/=[0-9a-f-]{36}/, '=<id>'), title: document.querySelector('.bk-success-title')?.textContent.trim() ?? null, box: document.querySelector('.bk-error-box')?.textContent.trim() ?? null, confirmKey: !!document.querySelector('.bk-confirm-btn'), conversion: [...document.querySelectorAll('[data-track-event]')].map(e => e.dataset.trackEvent) })`;
const type = (name, value) => `(() => { const el = document.querySelector("input[name='${name}']"); if (!el) return 'NO FIELD ${name}'; const set = Object.getOwnPropertyDescriptor(Object.getPrototypeOf(el), 'value').set; set.call(el, ${JSON.stringify(value)}); el.dispatchEvent(new Event('input', { bubbles: true })); el.dispatchEvent(new Event('change', { bubbles: true })); return 'typed'; })()`;

(async () => {
  fs.mkdirSync(outDir, { recursive: true });
  const { ws, send } = await connect(Number(port));
  await setup(send);
  const fresh = () => send('Storage.clearDataForOrigin', { origin: new URL(app).origin, storageTypes: 'local_storage,cookies' });
  const press = async () => { await evaluate(send, `document.querySelector('.bk-confirm-btn').scrollIntoView({ block: 'center' })`); await sleep(300); if (!await clickSelector(send, '.bk-confirm-btn')) throw new Error('no confirm key'); };
  const shot = async (name, w, h, mobile) => { await setDeviceMetrics(send, w, h, { mobile }); await sleep(600); const r = await send('Page.captureScreenshot', { format: 'png' }); fs.writeFileSync(`${outDir}/${name}.png`, Buffer.from(r.data, 'base64')); };
  const signIn = async (email) => { await fresh(); await nav(send, `${app}/account/sign-in`); await sleep(1500); await fillAndSubmitLogin(send, email, pass); };

  await setDeviceMetrics(send, 390, 844, { mobile: true });
  await fresh();
  await nav(send, `${app}/s/${slug}/book/${bookedSlot}`); await sleep(4000);
  console.log('guest phone  ', await evaluate(send, type('phone', bookedPhone))); await sleep(400);
  await press(); await sleep(4000);
  const sms = fs.readFileSync(process.env.SMS_LOG, 'utf8').trim().split('\n').pop();
  const code = (JSON.parse(JSON.parse(sms).body).sms.text.match(/\d{4,8}/) || [])[0];
  console.log('guest code   ', await evaluate(send, type('Code', code))); await sleep(400);
  await press(); await sleep(6000);
  console.log('1 booked     ', await evaluate(send, state));
  await shot('already-booked-390-light', 390, 844, true);
  await shot('already-booked-1440-light', 1440, 900, false);

  await signIn(teacherEmail);
  await nav(send, `${app}/s/${slug}/book/${freeSlot}`); await sleep(4500);
  console.log('2 teacher    ', await evaluate(send, state));
  await shot('own-class-1440-light', 1440, 900, false);
  await shot('own-class-390-light', 390, 844, true);

  await signIn(studentEmail);
  await nav(send, `${app}/s/${slug}/book/${freeSlot}`); await sleep(4500);
  console.log('3 control    ', await evaluate(send, state));
  ws.close();
})().catch(e => { console.error('PROBE ERROR', e); process.exit(1); });
