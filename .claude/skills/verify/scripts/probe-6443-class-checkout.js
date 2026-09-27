#!/usr/bin/env node
// #6443 — live verification: pick a client, pick a class via the new FlowClassCheckoutPicker, confirm the
// amount pre-fills from the class's price (still editable), submit, and confirm the checkout bound to
// that class rather than falling back to the free-amount path. A real click, not a screenshot.
//
// Usage: node probe-6443-class-checkout.js <cdpPort> <baseUrl> <outDir>

const fs = require('fs');
const { connect, setup, nav, sleep, evaluate, fillAndSubmitLogin, setDeviceMetrics, clickSelector } = require('./_cdp');

const [, , port = '9222', base = 'http://host.containers.internal:5000', outDir = '.tmp'] = process.argv;
// stand.host: the guaranteed-bookable stand (DemoBookableStandScenario) — LiqPay Connected via a
// placeholder credential, and its classes are topped up from today on every boot, so this never ages out
// the way an arbitrary demo host's schedule can. See .claude/skills/verify/SKILL.md's login table.
const HOST = { email: 'stand.host@demo.flowos.ua', password: 'Demo!Stand#2026' };

async function setValue(send, selector, value) {
  const ok = await evaluate(send, `(() => {
    const el = document.querySelector(${JSON.stringify(selector)});
    if (!el) return false;
    el.value = ${JSON.stringify(value)};
    el.dispatchEvent(new Event('input', { bubbles: true }));
    el.dispatchEvent(new Event('change', { bubbles: true }));
    return true;
  })()`);
  if (!ok) throw new Error(`setValue: no element for ${selector}`);
}

async function clickDockKeyByLabel(send, label) {
  const found = await evaluate(send, `(() => {
    const keys = [...document.querySelectorAll('.dk-act')];
    const el = keys.find(k => k.textContent.trim().includes(${JSON.stringify(label)}));
    if (!el) return '';
    const b = el.getBoundingClientRect();
    return JSON.stringify({ x: b.left + b.width / 2, y: b.top + b.height / 2 });
  })()`);
  if (!found) throw new Error(`dock key not found: "${label}"`);
  const { x, y } = JSON.parse(found);
  await send('Input.dispatchMouseEvent', { type: 'mousePressed', x, y, button: 'left', clickCount: 1 });
  await send('Input.dispatchMouseEvent', { type: 'mouseReleased', x, y, button: 'left', clickCount: 1 });
}

async function shoot(send, name) {
  const shot = await send('Page.captureScreenshot', { format: 'png', captureBeyondViewport: false });
  const out = `${outDir}/live-6443-${name}.png`;
  fs.writeFileSync(out, Buffer.from(shot.data, 'base64'));
  console.log('captured', out);
}

async function main() {
  fs.mkdirSync(outDir, { recursive: true });
  const { ws, send } = await connect(port);
  await setup(send);

  await setDeviceMetrics(send, 1440, 900, { mobile: false });
  await nav(send, base + '/admin/payments/checkout');
  await sleep(1500);
  const loginResult = await fillAndSubmitLogin(send, HOST.email, HOST.password);
  console.log('login:', loginResult);
  await nav(send, base + '/admin/payments/checkout');
  await sleep(2000);

  // The cookie-consent banner (CookieConsent.razor) can overlap the class picker's rows at their
  // on-screen coordinates; clickSelector dispatches a REAL mouse event there, which the browser routes
  // to whatever is topmost — the banner, not the row underneath it — so it must be dismissed first.
  const dismissedConsent = await clickSelector(send, '[data-cc-accept-all]');
  console.log('dismissed cookie consent:', dismissedConsent);
  await sleep(500);
  await shoot(send, '1-empty');

  // 1) Client: search by name (deterministic — stand.payer is the guaranteed usable-for-online-checkout
  // account per the skill's own login table). FlowClientPicker supplies an ItemTemplate (component-canon
  // §6184 washi list-rows), so its results render as `.fep-results .fep-result-btn`, NOT `.flow-data-grid`
  // — the one `.flow-data-grid` on this page belongs to FlowClassCheckoutPicker (Columns, no ItemTemplate).
  // Conflating the two was the exact bug this comment is here to prevent a repeat of.
  await setValue(send, 'input[name=client-picker-search]', 'stand.payer');
  await clickSelector(send, '.flow-search-row button');
  await sleep(1500);
  const pickedClient = await clickSelector(send, '.fep-results .fep-result-btn');
  if (!pickedClient) throw new Error('no client row to select — is "stand.payer" not a client of demo-stand?');
  await sleep(800);

  // 2) Class: FlowClassCheckoutPicker auto-loads (Load mode, no search click needed) — its own
  // `.flow-data-grid` is now unambiguous, since the client picker never uses that class. Rows sort
  // ascending by start time and the window runs -14/+60 days, so the FIRST rows are in the past — pick a
  // row whose "When" cell names a month other than "вер." (September, "today") to land on a FUTURE
  // occurrence and exercise the success path, not the not-yet-conducted-in-the-past refusal.
  const futureRowCoords = await evaluate(send, `(() => {
    const grid = document.querySelector('.flow-class-checkout-picker .flow-data-grid');
    if (!grid) return '';
    const rows = [...grid.querySelectorAll('tbody tr')].filter(r => r.offsetParent !== null);
    const row = rows.find(r => !r.textContent.includes('вер.')) ?? rows[rows.length - 1];
    const btn = row?.querySelector('button');
    if (!btn) return '';
    btn.scrollIntoView({ block: 'center' });
    const b = btn.getBoundingClientRect();
    return JSON.stringify({ x: b.left + b.width / 2, y: b.top + b.height / 2, when: row.textContent.trim() });
  })()`);
  if (!futureRowCoords) throw new Error('no class row to select — does demo-stand have a BookingOpen occurrence in the -14/+60 day window?');
  const { x: fx, y: fy, when } = JSON.parse(futureRowCoords);
  console.log('picking class row:', when);
  await send('Input.dispatchMouseEvent', { type: 'mousePressed', x: fx, y: fy, button: 'left', clickCount: 1 });
  await send('Input.dispatchMouseEvent', { type: 'mouseReleased', x: fx, y: fy, button: 'left', clickCount: 1 });
  await sleep(800);

  // 3) The amount must have pre-filled from the class's price (still editable) — before any submit.
  const preFilled = await evaluate(send, `document.querySelector('input[name="checkout-amount"]')?.value ?? null`);
  console.log('amount after picking class:', preFilled);
  if (!preFilled || preFilled === '0' ) throw new Error(`amount did not pre-fill from the class price: "${preFilled}"`);

  await shoot(send, '2-class-picked');

  // 4) Submit — a real click on the dock's confirm key.
  await clickDockKeyByLabel(send, 'Створити посилання');
  await sleep(5000);
  await shoot(send, '3-result');

  const outcome = await evaluate(send, `JSON.stringify({
    success: !!document.querySelector('.flow-create-body .flow-inline-message-success'),
    error: [...document.querySelectorAll('.flow-create-body .flow-inline-message-error')]
      .find(e => e.offsetParent !== null)?.textContent?.trim() ?? null,
    payButton: !!document.querySelector('a.flow-btn-publish, form[action*="liqpay"] button'),
    successMessage: document.querySelector('.flow-create-body .flow-inline-message-success')?.textContent?.trim() ?? null,
  })`);
  console.log('submit outcome:', outcome);

  ws.close();
}

main().catch(e => { console.error('ERR', e.message); process.exit(1); });
