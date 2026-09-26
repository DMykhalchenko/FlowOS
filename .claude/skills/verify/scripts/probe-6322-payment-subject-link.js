// probe-6322-payment-subject-link.js — one-off probe for FlowOS#6322: as the stand host, opens the one
// booking-paid payment in «Оплати», reads PaymentDetail's «За що» row, REAL-clicks it, and asserts the class
// page (EventDetail) for that booking's slot opened. Shoots the sheet at 390/1440 × light/dark.
// Usage: node probe-6322-payment-subject-link.js <port> <base> <out> <expectedSlotId>
const fs = require('fs');
const path = require('path');
const { connect, setup, setTheme, nav, sleep, evaluate, clickSelector, fillAndSubmitLogin, setDeviceMetrics } = require('./_cdp');

const PORT = Number(process.argv[2] || 9222);
const BASE = process.argv[3] || 'http://host.containers.internal:5000';
const OUT = process.argv[4] || '.tmp';
const SLOT = process.argv[5];
const EMAIL = 'stand.host@demo.flowos.ua';
const PASS = 'Demo!Stand#2026';

async function openPaymentSheet(send) {
  await nav(send, `${BASE}/me/feed?group=payments`, 3500);
  if (await fillAndSubmitLogin(send, EMAIL, PASS) === 'ok') {
    await sleep(2000);
    await nav(send, `${BASE}/me/feed?group=payments`, 3500);
  }
  await evaluate(send, `[...document.querySelectorAll('button')].find(b => b.textContent.includes('Прийняти всі'))?.click()`);
  await sleep(400);
  for (let i = 0; i < 20 && !(await evaluate(send, `!!document.querySelector('.fd .fd-item .fc-open')`)); i++) await sleep(250);
  await clickSelector(send, '.fd .fd-item .fc-open');
  for (let i = 0; i < 12 && !(await evaluate(send, `!!document.querySelector('.pd-shell')`)); i++) await sleep(250);
  for (let i = 0; i < 20 && !(await evaluate(send, `!!document.querySelector('a.pd-row--link')`)); i++) await sleep(250);
  return JSON.parse(await evaluate(send, `JSON.stringify({
    sheet: !!document.querySelector('.pd-shell'),
    amount: document.querySelector('.pd-hero-title')?.textContent?.trim(),
    firstRow: document.querySelector('.pd-rows')?.firstElementChild?.textContent?.trim().replace(/\\s+/g, ' '),
    href: document.querySelector('a.pd-row--link')?.getAttribute('href'),
  })`));
}

(async () => {
  fs.mkdirSync(OUT, { recursive: true });
  const { send } = await connect(PORT);
  await setup(send);

  for (const [w, h, theme] of [[390, 844, 'light'], [390, 844, 'dark'], [1440, 900, 'light'], [1440, 900, 'dark']]) {
    const setter = await setTheme(send, BASE, theme);
    await setDeviceMetrics(send, w, h);
    await setter();
    const state = await openPaymentSheet(send);
    if (!state.sheet) throw new Error(`PaymentDetail did not open at ${w}-${theme}: ${JSON.stringify(state)}`);
    const shot = await send('Page.captureScreenshot', { format: 'png' });
    const out = path.join(OUT, `payment-subject-${w}-${theme}.png`);
    fs.writeFileSync(out, Buffer.from(shot.data, 'base64'));
    console.log(`${out} ${JSON.stringify(state)}`);
  }

  // The action itself: a real click on «За що», then where did it go.
  const state = await openPaymentSheet(send);
  if (!state.href) throw new Error(`no «За що» row: ${JSON.stringify(state)}`);
  await clickSelector(send, 'a.pd-row--link');
  let landed = {};
  for (let i = 0; i < 24; i++) {
    await sleep(250);
    landed = JSON.parse(await evaluate(send, `JSON.stringify({ url: location.pathname + location.search, eventDetail: !!document.querySelector('.ev-shell'), title: document.querySelector('.ev-hero-title')?.textContent?.trim() })`));
    if (landed.eventDetail) break;
  }
  console.log(`clicked «За що» → ${JSON.stringify(landed)}`);
  if (SLOT && landed.url !== `/me/event/${SLOT}`) throw new Error(`expected /me/event/${SLOT}`);
  if (!landed.eventDetail) throw new Error('EventDetail did not render');
  const shot = await send('Page.captureScreenshot', { format: 'png' });
  fs.writeFileSync(path.join(OUT, 'payment-subject-landed.png'), Buffer.from(shot.data, 'base64'));
  console.log('PASS');
  process.exit(0);
})().catch(e => { console.error(e); process.exit(1); });
