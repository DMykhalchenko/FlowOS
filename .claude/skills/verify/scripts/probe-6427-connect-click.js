#!/usr/bin/env node
// #6427 — a REAL click on Connect for «Термінал monobank» with a bogus token, against the real
// dotnet process (not mocked): proves ConnectMonobankTerminalHandler is actually wired end-to-end
// through DI and reaches monobank's real terminal/list, not just that the button exists.
//
// Usage: node probe-6427-connect-click.js <cdpPort> <baseUrl> <outDir>

const fs = require('fs');
const { connect, setup, nav, sleep, evaluate, fillAndSubmitLogin, setDeviceMetrics } = require('./_cdp');

const [, , port = '9222', base = 'http://host.containers.internal:5000', outDir = '.tmp'] = process.argv;
const HOST = { email: 'stand.host@demo.flowos.ua', password: 'Demo!Stand#2026' };

async function selectPaymentsTab(send) {
  const found = await evaluate(send, `(() => {
    const el = [...document.querySelectorAll('.ss-li')].find(t => t.textContent.trim() === 'Платіжна система');
    if (!el) return '';
    const b = el.getBoundingClientRect();
    return JSON.stringify({ x: b.left + b.width / 2, y: b.top + b.height / 2 });
  })()`);
  if (!found) return false;
  const { x, y } = JSON.parse(found);
  await send('Input.dispatchMouseEvent', { type: 'mousePressed', x, y, button: 'left', clickCount: 1 });
  await send('Input.dispatchMouseEvent', { type: 'mouseReleased', x, y, button: 'left', clickCount: 1 });
  return true;
}

async function setFieldValue(send, selector, value) {
  const ok = await evaluate(send, `(() => {
    const el = document.querySelector(${JSON.stringify(selector)});
    if (!el) return false;
    el.value = ${JSON.stringify(value)};
    el.dispatchEvent(new Event('input', { bubbles: true }));
    el.dispatchEvent(new Event('change', { bubbles: true }));
    return true;
  })()`);
  if (!ok) throw new Error(`setFieldValue: no element for ${selector}`);
}

async function clickConnect(send) {
  const found = await evaluate(send, `(() => {
    const field = document.querySelector("input.lf-input[name^='connect-MonobankTerminal']");
    const group = field.closest('section.ps-grp') || field.closest('.ps-sub');
    // Not-connected state has exactly one button (Connect) in this group.
    const btn = group.querySelector('.ps-actions button');
    if (!btn) return '';
    const b = btn.getBoundingClientRect();
    return JSON.stringify({ x: b.left + b.width / 2, y: b.top + b.height / 2 });
  })()`);
  if (!found) throw new Error('Connect button not found');
  const { x, y } = JSON.parse(found);
  await send('Input.dispatchMouseEvent', { type: 'mousePressed', x, y, button: 'left', clickCount: 1 });
  await send('Input.dispatchMouseEvent', { type: 'mouseReleased', x, y, button: 'left', clickCount: 1 });
}

async function shoot(send, name) {
  const shot = await send('Page.captureScreenshot', { format: 'png', captureBeyondViewport: false });
  const out = `${outDir}/live-6427-${name}.png`;
  fs.writeFileSync(out, Buffer.from(shot.data, 'base64'));
  console.log('captured', out);
}

async function main() {
  fs.mkdirSync(outDir, { recursive: true });
  const { ws, send } = await connect(port);
  await setup(send);

  await setDeviceMetrics(send, 1440, 1200, { mobile: false });
  await nav(send, base + '/admin/settings');
  await sleep(1000);
  const loginResult = await fillAndSubmitLogin(send, HOST.email, HOST.password);
  console.log('login:', loginResult);
  await nav(send, base + '/admin/settings');
  await sleep(1500);

  const tabClicked = await selectPaymentsTab(send);
  console.log('payments tab clicked:', tabClicked);
  await sleep(1000);

  await evaluate(send, `document.querySelector("input.lf-input[name^='connect-MonobankTerminal']").scrollIntoView({block:'center'})`);
  await sleep(200);
  await setFieldValue(send, "input.lf-input[name^='connect-MonobankTerminal']", 'uXbogus-token-that-monobank-will-reject-6427');
  await sleep(200);
  await shoot(send, 'connect-click-before');

  await clickConnect(send);
  // Real network round trip to monobank's terminal/list — give it real time.
  await sleep(4000);
  await evaluate(send, `document.querySelector("input.lf-input[name^='connect-MonobankTerminal']")?.scrollIntoView({block:'center'}) ?? document.querySelector('.ps-grp[aria-label*="monobank"]')?.scrollIntoView({block:'center'})`);
  await sleep(200);
  await shoot(send, 'connect-click-after');

  const outcome = await evaluate(send, `(() => {
    const msg = document.querySelector('.flow-inline-message-error');
    return msg ? msg.textContent.trim() : (document.body.innerText.includes('MT') ? 'connected (unexpected: a bogus token connected)' : 'no inline error found');
  })()`);
  console.log('outcome:', outcome);

  ws.close();
}

main().catch(err => { console.error(err); process.exitCode = 1; });
