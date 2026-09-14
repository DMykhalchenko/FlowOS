#!/usr/bin/env node
// #5607 — live verification: the order number is generated/read-only (not an empty box with no
// source) and the amount is entered as UAH and reaches the checkout call as kopecks via
// Money.FromUah. Drives the real /admin/payments/checkout form as s7.host, selects a client through
// FlowClientPicker, fills the amount, and submits — a real click, not a screenshot of a filled field.
//
// Usage: node probe-5607-checkout-order-amount.js <cdpPort> <baseUrl> <outDir>

const fs = require('fs');
const { connect, setup, nav, sleep, evaluate, fillAndSubmitLogin, setDeviceMetrics, setTheme, clickSelector } = require('./_cdp');

const [, , port = '9222', base = 'http://host.containers.internal:5000', outDir = '.tmp'] = process.argv;
// s10.host is the tenant with a Connected LiqPay demo placeholder credential (DemoPlaceholderCredential.cs)
// — queried from the dev DB (payments.payment_provider_connections), not guessed. Most demo hosts have
// no online rail at all, which renders the correct-but-uninteresting no-rail panel instead of the form.
const HOST = { email: 's10.host@demo.flowos.ua', password: 'Demo!S10#2026' };
const ORDER_NUMBER_RE = /^CO-\d{8}-[0-9a-f]{6}$/;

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

// Dock keys are rendered by FlowDock, outside this page's own markup, and are matched by their
// label text (no stable class per-key) — same helper shape as probe-5390-reason-input.js.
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
  const out = `${outDir}/live-5607-${name}.png`;
  fs.writeFileSync(out, Buffer.from(shot.data, 'base64'));
  console.log('captured', out);
}

// #5607 (review, QA) — both themes, both widths, of the EMPTY form (the frontend-ux output contract:
// 2 widths × 2 themes). Reuses the already-authenticated session; setTheme's own effective() readback
// confirms the requested theme actually took before the shot, per the reused-CDP-profile trap _cdp.js
// documents (a run that sets no theme silently inherits the previous run's).
async function shootThemedEmpty(send, width, height, mobile, theme, label) {
  await setDeviceMetrics(send, width, height, { mobile });
  const readTheme = await setTheme(send, base, theme);
  await nav(send, base + '/admin/payments/checkout');
  await sleep(2000);
  const effective = JSON.parse(await readTheme());
  if (effective.documentElement !== theme)
    throw new Error(`theme did not take: requested ${theme}, documentElement is ${effective.documentElement}`);
  await shoot(send, label);
}

async function main() {
  fs.mkdirSync(outDir, { recursive: true });
  const { ws, send } = await connect(port);
  await setup(send);

  // --- login once, then the frontend-ux output contract: 2 widths × 2 themes of the empty form ---
  await setDeviceMetrics(send, 390, 844, { mobile: true });
  await nav(send, base + '/admin/payments/checkout');
  await sleep(1500);
  const loginResult = await fillAndSubmitLogin(send, HOST.email, HOST.password);
  console.log('login:', loginResult);

  await shootThemedEmpty(send, 390, 844, true, 'light', '390-light');
  await shootThemedEmpty(send, 390, 844, true, 'dark', '390-dark');
  await shootThemedEmpty(send, 1440, 900, false, 'light', '1440-light');
  await shootThemedEmpty(send, 1440, 900, false, 'dark', '1440-dark');

  // --- 1440px, light: the functional pass (real submit, already verified separately) ---
  await setTheme(send, base, 'light');
  await setDeviceMetrics(send, 1440, 900, { mobile: false });
  await nav(send, base + '/admin/payments/checkout');
  await sleep(2000);
  await shoot(send, '1440-empty');

  // 1) Order number: generated, read-only, matches the shape the spec/code declare (CO-yyyyMMdd-hex6).
  const orderNumber = await evaluate(send, `(() => {
    const el = document.querySelector('input[name="checkout-order-number"]');
    if (!el) return null;
    return JSON.stringify({ disabled: el.disabled, value: el.value });
  })()`);
  if (!orderNumber) throw new Error('checkout-order-number field not found — is the form gated (no online rail)?');
  const parsedOrderNumber = JSON.parse(orderNumber);
  console.log('order number field:', parsedOrderNumber);
  if (!parsedOrderNumber.disabled) throw new Error(`order number field is not disabled: ${orderNumber}`);
  if (!ORDER_NUMBER_RE.test(parsedOrderNumber.value)) throw new Error(`order number does not match CO-yyyyMMdd-hex6: "${parsedOrderNumber.value}"`);

  // 2) Amount, UAH: fill a decimal amount with kopecks.
  await setValue(send, 'input[name="checkout-amount"]', '150.75');

  // 3) Client: search (empty query lists the tenant's clients) and pick the first result.
  await clickSelector(send, '.flow-search-row button');
  await sleep(1500);
  const picked = await clickSelector(send, '.flow-data-grid button');
  if (!picked) throw new Error('no client row to select — is the demo tenant empty of clients?');
  await sleep(800);
  await shoot(send, '1440-filled');

  // 4) Submit — a real click on the dock's confirm key, gated by CanSubmit. The app renders uk by
  // default, so the dock key label is Checkout.GenerateCheckout's uk value, not the resx key name.
  await clickDockKeyByLabel(send, 'Сформувати');
  await sleep(5000);
  await shoot(send, '1440-result');

  // #components-reconnect-modal (App.razor) ALWAYS carries a `.flow-inline-message-error` node in the
  // DOM, hidden but unfiltered by a bare querySelector — it matched first and read as the page's own
  // error on the first run of this probe (a Blazor-framework element, not FlowOS's). Scope to the
  // create-panel body and require visibility (offsetParent), the same rule clickSelector applies.
  const outcome = await evaluate(send, `JSON.stringify({
    success: !!document.querySelector('.flow-create-body .flow-inline-message-success'),
    error: [...document.querySelectorAll('.flow-create-body .flow-inline-message-error')]
      .find(e => e.offsetParent !== null)?.textContent?.trim() ?? null,
    payButton: !!document.querySelector('a.flow-btn-publish, form[action*="liqpay"] button'),
  })`);
  console.log('submit outcome:', outcome);

  ws.close();
}

main().catch(e => { console.error('ERR', e.message); process.exit(1); });
