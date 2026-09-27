// SPDX-License-Identifier: Apache-2.0
// #6406 — «Платіжна система» tab with the monobank terminal enabled (server started with
// MonobankTerminal__IntegratorId set): shoots 390/1440 × light/dark, then drives a REAL connect — first a
// malformed terminal id (must land as the inline error, nothing connected), then a valid pair (must connect).
// The DB row is checked separately (payments.payment_provider_connections, provider = 4).
// One-off verification probe, not part of any routine run.
const path = require('path');
const fs = require('fs');
const C = require('./_cdp.js');

const [, , portArg, baseArg, outArg, emailArg, passArg] = process.argv;
const PORT = Number(portArg || 9222);
const BASE = baseArg || 'http://host.containers.internal:5000';
const OUT = outArg || '.tmp/v6406';
const EMAIL = emailArg || 's7.host@demo.flowos.ua';
const PASS = passArg || 'Demo!S7#2026';
const ROUTE = '/admin/settings?active=payments';

const shot = async (send, name) => {
  const { data } = await send('Page.captureScreenshot', { format: 'png' });
  fs.mkdirSync(OUT, { recursive: true });
  fs.writeFileSync(path.join(OUT, name + '.png'), Buffer.from(data, 'base64'));
  console.log('captured ' + name + '.png');
};

const groupState = send => C.evaluate(send, `(() => {
  const labels = [...document.querySelectorAll('section.ps-grp')].map(s => s.getAttribute('aria-label'));
  const f = [...document.querySelectorAll("input.lf-input[name^='connect-MonobankTerminal']")];
  const g = f[0] && f[0].closest('section.ps-grp');
  return JSON.stringify({
    labels,
    fields: f.map(i => ({ name: i.name, type: i.type })),
    connected: !!g === false && labels.some(l => /monobank/i.test(l || '')),
    error: g ? (g.querySelector('.flow-inline-message-error') || {}).textContent || null : null,
  });
})()`);

// @bind inputs: set .value then dispatch input + change (a CDP click alone does not reach the handler).
const typeInto = (send, selector, value) => C.evaluate(send, `(() => {
  const el = document.querySelector(${JSON.stringify(selector)});
  if (!el) return 'missing';
  el.focus();
  el.value = ${JSON.stringify(value)};
  el.dispatchEvent(new Event('input', { bubbles: true }));
  el.dispatchEvent(new Event('change', { bubbles: true }));
  return 'ok';
})()`);

// Blazor Server ignores a synthetic el.click(): tag the group's enabled Connect button, then send a REAL
// mouse press/release at its centre through C.clickSelector.
const clickConnect = async send => {
  const tagged = await C.evaluate(send, `(() => {
    document.querySelectorAll('[data-probe-connect]').forEach(e => e.removeAttribute('data-probe-connect'));
    const f = document.querySelector("input.lf-input[name^='connect-MonobankTerminal']");
    const g = f && f.closest('section.ps-grp');
    const b = g && [...g.querySelectorAll('button')].find(x => !x.disabled && /Підключити|Під'єднати|Connect/.test(x.textContent));
    if (!b) return 'no-enabled-button';
    b.scrollIntoView({ block: 'center' });
    b.setAttribute('data-probe-connect', '1');
    return 'tagged';
  })()`);
  if (tagged !== 'tagged') return tagged;
  await C.sleep(300);
  return (await C.clickSelector(send, '[data-probe-connect]')) ? 'clicked' : 'not-visible';
};

(async () => {
  const { send } = await C.connect(PORT);
  await C.setup(send);

  for (const theme of ['light', 'dark']) {
    await C.setTheme(send, BASE, theme);
    await C.nav(send, BASE + '/me/feed', 2000);
    await C.fillAndSubmitLogin(send, EMAIL, PASS);
    await C.sleep(2500);
    for (const [w, h] of [[390, 844], [1440, 900]]) {
      await C.setDeviceMetrics(send, w, h, { mobile: w < 768 });
      await C.nav(send, BASE + ROUTE, 3000);
      // scroll the monobank group into view — the real scroller is main.flow-content, not the body
      await C.evaluate(send, `(() => { const f = document.querySelector("input.lf-input[name^='connect-MonobankTerminal']"); if (f) f.closest('section.ps-grp').scrollIntoView({block:'center'}); return 1; })()`);
      await C.sleep(600);
      console.log(`${theme} ${w}: ${await groupState(send)}`);
      await shot(send, `payments-${w}-${theme}`);
    }
    await send('Network.clearBrowserCookies');
  }

  // Interaction pass (light, mobile width).
  await C.setTheme(send, BASE, 'light');
  await C.nav(send, BASE + '/me/feed', 2000);
  await C.fillAndSubmitLogin(send, EMAIL, PASS);
  await C.sleep(2500);
  await C.setDeviceMetrics(send, 390, 844, { mobile: true });
  await C.nav(send, BASE + ROUTE, 3000);

  console.log('type token:', await typeInto(send, "input[name='connect-MonobankTerminal']", 'uXprobeToken6406'));
  console.log('type bad id:', await typeInto(send, "input[name='connect-MonobankTerminal-key']", '4444555566'));
  await C.sleep(500);
  console.log('click (bad id):', await clickConnect(send));
  await C.sleep(1500);
  console.log('after bad id:', await groupState(send));
  await C.evaluate(send, `(() => { const f = document.querySelector("input.lf-input[name^='connect-MonobankTerminal']"); if (f) f.closest('section.ps-grp').scrollIntoView({block:'center'}); return 1; })()`);
  await shot(send, 'connect-bad-id-390-light');

  console.log('type good id:', await typeInto(send, "input[name='connect-MonobankTerminal-key']", 'mt006406'));
  await C.sleep(500);
  console.log('click (good id):', await clickConnect(send));
  await C.sleep(2500);
  console.log('after good id:', await groupState(send));
  const text = await C.evaluate(send, `(() => { const s = [...document.querySelectorAll('section.ps-grp')].find(x => /monobank/i.test(x.getAttribute('aria-label') || '')); return s ? s.innerText : 'no group'; })()`);
  console.log('group text:', JSON.stringify(text));
  await C.evaluate(send, `(() => { const s = [...document.querySelectorAll('section.ps-grp')].find(x => /monobank/i.test(x.getAttribute('aria-label') || '')); if (s) s.scrollIntoView({block:'center'}); return 1; })()`);
  await shot(send, 'connected-390-light');
  process.exit(0);
})().catch(e => { console.error('ERR', e.message); process.exit(1); });
