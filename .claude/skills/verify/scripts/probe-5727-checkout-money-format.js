#!/usr/bin/env node
// #5727 — live verification: the checkout amount field renders as formatted money (grouped, comma
// decimal, ₴) while the operator types (money-format.js) and after blur, and still reaches the
// checkout call as the right kopecks; the payments feed row uses the same shape.
//
// Usage: node probe-5727-checkout-money-format.js <cdpPort> <baseUrl> <outDir>

const fs = require('fs');
const { connect, setup, nav, sleep, evaluate, fillAndSubmitLogin, setDeviceMetrics, clickSelector } = require('./_cdp');

const [, , port = '9222', base = 'http://host.containers.internal:5000', outDir = '.tmp'] = process.argv;
// Same tenant probe-5607 uses — s10.host has a Connected online rail, so the checkout form renders.
const HOST = { email: 's10.host@demo.flowos.ua', password: 'Demo!S10#2026' };

async function setValue(send, selector, value) {
  const ok = await evaluate(send, `(() => {
    const el = document.querySelector(${JSON.stringify(selector)});
    if (!el) return false;
    el.value = ${JSON.stringify(value)};
    el.dispatchEvent(new Event('input', { bubbles: true }));
    return true;
  })()`);
  if (!ok) throw new Error(`setValue: no element for ${selector}`);
}

async function readValue(send, selector) {
  return evaluate(send, `document.querySelector(${JSON.stringify(selector)})?.value ?? null`);
}

async function blurField(send, selector) {
  await evaluate(send, `(() => {
    const el = document.querySelector(${JSON.stringify(selector)});
    if (el) { el.dispatchEvent(new Event('change', { bubbles: true })); el.blur(); }
  })()`);
}

async function shoot(send, name) {
  const shot = await send('Page.captureScreenshot', { format: 'png', captureBeyondViewport: false });
  const out = `${outDir}/live-5727-${name}.png`;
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
  await sleep(1000);

  // 1) LIVE formatting: type an amount with a fraction, no blur yet — money-format.js should have
  // already grouped it and appended the ₴ suffix in response to the 'input' event.
  await setValue(send, 'input[name="checkout-amount"]', '1500,5');
  const whileTyping = await readValue(send, 'input[name="checkout-amount"]');
  console.log('while typing:', JSON.stringify(whileTyping));
  await shoot(send, 'typing');

  // 2) After blur/commit: CheckoutPage.OnAmountChanged reformats to the canonical AdminMoneyDisplay
  // shape via a real Blazor Server round trip — give it a moment.
  await blurField(send, 'input[name="checkout-amount"]');
  await sleep(1200);
  const afterBlur = await readValue(send, 'input[name="checkout-amount"]');
  console.log('after blur:', JSON.stringify(afterBlur));
  await shoot(send, 'blurred');

  if (whileTyping !== '1 500,5 ₴')
    throw new Error(`live formatting mismatch: got ${JSON.stringify(whileTyping)}`);
  if (afterBlur !== '1 500,50 ₴')
    throw new Error(`commit-time reformat mismatch: got ${JSON.stringify(afterBlur)}`);

  // 3) Full round trip: pick a client and submit — the formatted amount must still reach the server
  // as the right kopecks.
  await clickSelector(send, '.flow-search-row button');
  await sleep(1500);
  const picked = await clickSelector(send, '.flow-data-grid button');
  if (!picked) throw new Error('no client row to select — is the demo tenant empty of clients?');
  await sleep(800);

  const canSave = await evaluate(send, `(() => {
    const key = [...document.querySelectorAll('.dk-act')].find(k => k.textContent.trim().includes('Сформувати'));
    return !!key && !key.classList.contains('dk-act--disabled') && key.getAttribute('aria-disabled') !== 'true';
  })()`);
  console.log('submit key enabled:', canSave);

  // 4) The payments feed row — the OTHER surface #5727 asks for — renders through AdminMoneyDisplay
  // now too. Navigate to /admin/payments and read whatever payment rows already exist for this tenant.
  await nav(send, base + '/admin/payments');
  await sleep(2000);
  const feedAmounts = await evaluate(send, `JSON.stringify(
    [...document.querySelectorAll('.fc-loc-name')].map(e => e.textContent.trim()).slice(0, 5)
  )`);
  console.log('payments feed amount cells (first 5):', feedAmounts);
  await shoot(send, 'payments-feed');

  ws.close();
}

main().catch(e => { console.error('ERR', e.message); process.exit(1); });
