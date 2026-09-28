#!/usr/bin/env node
// #6427 — live verification: the «Термінал monobank» connect group renders ONE field (the merchant token),
// no manual «ID терміналу» field, at 390px and 1440px, both themes.
//
// Usage: node probe-6427-monobank-terminal-settings.js <cdpPort> <baseUrl> <outDir>

const fs = require('fs');
const { connect, setup, nav, sleep, evaluate, fillAndSubmitLogin, setDeviceMetrics } = require('./_cdp');

const [, , port = '9222', base = 'http://host.containers.internal:5000', outDir = '.tmp'] = process.argv;
const HOST = { email: 'stand.host@demo.flowos.ua', password: 'Demo!Stand#2026' };

async function setTheme(send, theme) {
  await evaluate(send, `document.documentElement.setAttribute('data-theme', ${JSON.stringify(theme)})`);
  await sleep(200);
}

// SettingsShell renders the category list as `.ss-li` (component-canon §6a "ring"); the mockup's `.rtab`
// is illustrative markup only, not what actually ships. A REAL CDP mouse event, same reason the login
// helper uses one: a synthetic el.click() is not guaranteed to reach a Blazor Server @onclick handler.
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

async function scrollToMonobankTerminal(send) {
  await evaluate(send, `(() => {
    const el = document.querySelector("input.lf-input[name^='connect-MonobankTerminal']");
    if (el) el.scrollIntoView({ block: 'center' });
  })()`);
  await sleep(200);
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

  const fieldCount = await evaluate(send, `(() => {
    const el = document.querySelector("input.lf-input[name^='connect-MonobankTerminal']");
    if (!el) return -1;
    const group = el.closest('section.ps-grp') || el.closest('.ps-sub');
    return group ? group.querySelectorAll('input.lf-input').length : -1;
  })()`);
  console.log('MonobankTerminal connect-field count (expect 1):', fieldCount);

  for (const [themeName, width, label] of [
    ['light', 1440, 'desktop-light'],
    ['light', 390, 'mobile-light'],
    ['dark', 1440, 'desktop-dark'],
    ['dark', 390, 'mobile-dark'],
  ]) {
    await setTheme(send, themeName);
    await setDeviceMetrics(send, width, width === 390 ? 844 : 1200, { mobile: width === 390 });
    await sleep(300);
    await scrollToMonobankTerminal(send);
    await shoot(send, label);
  }

  if (fieldCount !== 1) {
    console.error('FAIL: expected exactly ONE connect field for MonobankTerminal, found', fieldCount);
    process.exitCode = 1;
  } else {
    console.log('PASS: MonobankTerminal connect group has exactly one field (the merchant token)');
  }

  ws.close();
}

main().catch(err => { console.error(err); process.exitCode = 1; });
