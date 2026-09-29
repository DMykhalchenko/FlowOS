#!/usr/bin/env node
// #6224 — RecordPaymentSheet's new event+roster payer mode: open the Payments cell's generic «Записати»
// trigger, switch the FlowSegmented toggle to "Event", and screenshot both the CRM-search default and
// the event+roster mode so the DoD's "verified against a live database with the actual action taken"
// bar is met by a real click, not a component test alone. Shoots mobile (390) and desktop (1440), both
// themes.
//
// Usage: node probe-6224-record-payment-event-mode.js <cdpPort> <baseUrl> <email> <password> <outDir>

const fs = require('fs');
const path = require('path');
const { connect, setup, nav, evaluate, sleep, clickSelector, fillAndSubmitLogin, passDisciplinesGate, setDeviceMetrics } = require('./_cdp.js');

const [, , port = '9222', baseUrl = 'http://host.containers.internal:5000',
  email = 's7.host@demo.flowos.ua', password = 'Demo!S7#2026', outDir = '.tmp/rps-6224'] = process.argv;

async function shot(send, file) {
  const { data } = await send('Page.captureScreenshot', { format: 'png' });
  fs.mkdirSync(outDir, { recursive: true });
  fs.writeFileSync(path.join(outDir, file), Buffer.from(data, 'base64'));
  console.log('captured', path.join(outDir, file));
}

async function openRecordSheet(send) {
  await nav(send, `${baseUrl}/me/feed`);
  await sleep(1500);

  // The «Фінанси» feed-group ring tab (host facet's Payments group) isn't the default landing tab.
  // FlowRing's tabs have no stable class hook exposed to text-based lookup, so match by visible text.
  const financeClicked = await evaluate(send, `(() => {
    const btn = [...document.querySelectorAll('button')].find(b => b.textContent.trim() === 'Фінанси');
    if (!btn) return false;
    const r = btn.getBoundingClientRect();
    return JSON.stringify({ x: r.left + r.width / 2, y: r.top + r.height / 2 });
  })()`);
  if (!financeClicked) throw new Error('«Фінанси» feed-group tab not found — is the host facet active?');
  const { x: fx, y: fy } = JSON.parse(financeClicked);
  await send('Input.dispatchMouseEvent', { type: 'mousePressed', x: fx, y: fy, button: 'left', clickCount: 1 });
  await send('Input.dispatchMouseEvent', { type: 'mouseReleased', x: fx, y: fy, button: 'left', clickCount: 1 });
  await sleep(1000);

  // The Payments cell's generic trigger («Записати») — always visible, per component-canon.
  const opened = await clickSelector(send, '.fd-pay button.asr');
  if (!opened) throw new Error('Payments «Записати» trigger not found — is the host facet active?');
  await sleep(800);

  const hasSheet = await evaluate(send, `!!document.querySelector('.rps-shell')`);
  if (!hasSheet) throw new Error('RecordPaymentSheet did not open');
}

async function run(send, w, h, theme, suffix) {
  await setDeviceMetrics(send, w, h);
  await evaluate(send, `localStorage.setItem('flowos-theme', ${JSON.stringify(theme)})`);
  await nav(send, `${baseUrl}/account/sign-in`);
  await fillAndSubmitLogin(send, email, password);
  await sleep(1500);
  await passDisciplinesGate(send);
  await sleep(1000);

  await openRecordSheet(send);
  await shot(send, `live-record-payment-crm-mode-${suffix}.png`);

  // FlowSegmented's second item — "Event" (Payments.PayerModeEvent). Scoped inside .rps-shell so
  // FeedPage's own toolbar segmented control (unrelated) is never the one clicked.
  const switched = await clickSelector(send, '.rps-shell .seg-item', 1);
  if (!switched) throw new Error('Payer-mode segmented toggle not found');
  await sleep(600);

  const hasSlotPicker = await evaluate(send, `!!document.querySelector('.rps-shell .flow-slot-picker')`);
  console.log(`[${suffix}] flow-slot-picker present:`, hasSlotPicker);
  await shot(send, `live-record-payment-event-mode-${suffix}.png`);
}

async function main() {
  const { ws, send } = await connect(port);
  try {
    await setup(send);
    await run(send, 390, 844, 'light', '390-light');
    await run(send, 390, 844, 'dark', '390-dark');
    await run(send, 1440, 900, 'light', '1440-light');
    await run(send, 1440, 900, 'dark', '1440-dark');
  } finally {
    ws.close();
  }
}

main().catch(err => { console.error(err); process.exit(1); });
