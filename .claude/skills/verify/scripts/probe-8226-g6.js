// SPDX-License-Identifier: Apache-2.0
// #8226 group 6 — live shots of the platform routes plus where each one lands and its first heading / main font.
// Usage: node probe-8226-g2.js <wsPort> <baseUrl> <email> <password> <outDir> <W>x<H> <light|dark>
const fs = require('fs');
const { connect, setup, nav, sleep, evaluate, fillAndSubmitLogin, setDeviceMetrics, setTheme, captureFullPage } = require('./_cdp');

const [port, base, email, pass, outDir, vp, theme] = process.argv.slice(2);
const [W, H] = vp.split('x').map(Number);
const ROUTES = ['/platform', '/platform/audit', '/platform/conversion-leads', '/platform/feedback', '/platform/integrations', '/platform/legal', '/platform/metrics', '/platform/notifications', '/platform/outbox', '/platform/practitioners', '/platform/privacy-requests', '/platform/roles', '/platform/studios', '/platform/subscriptions', '/platform/users'];

async function main() {
  fs.mkdirSync(outDir, { recursive: true });
  const { ws, send } = await connect(port);
  await setup(send);
  await setTheme(send, base, theme);
  await nav(send, base + '/me/feed');
  await sleep(1500);
  await fillAndSubmitLogin(send, email, pass);
  await sleep(3500);
  await setDeviceMetrics(send, W, H, { mobile: W < 1024 });
  for (const r of ROUTES) {
    await nav(send, base + r);
    await sleep(2500);
    const info = await evaluate(send, `JSON.stringify({ at: location.pathname + location.search, h: (document.querySelector('h1,h2,.pg-title,.sh-title')||{}).textContent?.trim().slice(0,60), font: getComputedStyle(document.querySelector('h1,h2')||document.body).fontFamily.slice(0,30), gate: !!document.querySelector('.disc-gate'), txt: document.body.innerText.trim().slice(0,90).replace(/\\n/g,' / ') })`);
    const f = `${outDir}/${r.replace(/[\/{}]/g, '_')}-${theme}-${vp}.png`;
    fs.writeFileSync(f, Buffer.from(await captureFullPage(send, W, H), 'base64'));
    console.log(r, info);
  }
  ws.close();
  process.exit(0);
}
main().catch(e => { console.error('ERR', e.message); process.exit(1); });
