// SPDX-License-Identifier: Apache-2.0
// #7064 — «Налаштування платежів» / «Підписка і тарифи» are two categories: new ids resolve, the retired
// teacher-billing / space-billing ids land on payments, legacy ?active= redirects, the tariffs link is present.
// Usage: node probe-7064-payments-subscription.js 9222 <base> <email> <pass> <outDir>
const fs = require('fs');
const { connect, setup, nav, fillAndSubmitLogin, isDisciplinesGateActive, passDisciplinesGate, sleep, evaluate, setDeviceMetrics } = require('./_cdp.js');
const [port, base, email, pass, outDir] = process.argv.slice(2);
const state = `JSON.stringify({ url: location.pathname + location.search, tabs: [...document.querySelectorAll('[role=tab]')].map(t => (t.getAttribute('aria-selected') === 'true' ? '*' : '') + t.textContent.trim()).join(' | '), tariffs: [...document.querySelectorAll('a.asr')].filter(a => /Плани й тарифи|Plans and pricing/.test(a.textContent)).map(a => a.getAttribute('href')), plan: /Безкоштовний|Free plan|Pro/.test(document.body.innerText), providers: !!document.querySelector('[name=billing-contact-email]') })`;
(async () => {
  fs.mkdirSync(outDir, { recursive: true });
  const { ws, send } = await connect(Number(port));
  await setup(send, { dom: true });
  await nav(send, base + '/me/feed'); await sleep(1500);
  await fillAndSubmitLogin(send, email, pass); await sleep(3000);
  if (await isDisciplinesGateActive(send)) await passDisciplinesGate(send);
  await setDeviceMetrics(send, 1440, 900, { mobile: false });
  for (const path of ['/settings?active=teacher-payments', '/settings?active=teacher-subscription', '/settings?active=teacher-billing', '/practitioner/settings?active=subscription', '/practitioner/settings?active=payments',
                      '/settings?active=space-payments', '/settings?active=space-subscription', '/settings?active=space-billing', '/admin/settings?active=subscription']) {
    await nav(send, base + path); await sleep(3500);
    console.log(path.padEnd(52), await evaluate(send, state));
    const shot = await send('Page.captureScreenshot', { format: 'png' });
    fs.writeFileSync(`${outDir}/7064-${path.replace(/[^a-z0-9]+/gi, '_')}.png`, Buffer.from(shot.data, 'base64'));
  }
  ws.close();
})().catch(e => { console.error('PROBE ERROR', e); process.exit(1); });
