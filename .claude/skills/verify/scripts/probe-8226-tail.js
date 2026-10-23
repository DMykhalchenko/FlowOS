// SPDX-License-Identifier: Apache-2.0
// #8226 tail — shots of the routes left after groups 1-6; logs in first, finds a plan id from the space page.
// Usage: node probe-8226-tail.js <wsPort> <baseUrl> <email> <password> <outDir> <W>x<H> <light|dark> <spaceSlug>
const fs = require('fs');
const { connect, setup, nav, sleep, evaluate, fillAndSubmitLogin, setDeviceMetrics, setTheme, captureFullPage } = require('./_cdp');

const [port, base, email, pass, outDir, vp, theme, space] = process.argv.slice(2);
const [W, H] = vp.split('x').map(Number);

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
  await nav(send, `${base}/s/${space}`);
  await sleep(2500);
  const plan = await evaluate(send, `(document.querySelector('a[href*="/buy/"]')||{}).getAttribute?.('href') || ''`);
  const slot = await evaluate(send, `(document.querySelector('a[href*="/book/"]')||{}).getAttribute?.('href') || ''`);
  console.log('plan link:', plan, 'book link:', slot);
  const routes = ['/calendar', '/practitioner/host-leases', '/discover', `/embed/s/${space}`];
  if (plan) routes.push(plan.replace(/^https?:\/\/[^/]+/, ''));
  for (const r of routes) {
    await nav(send, base + r);
    await sleep(2500);
    const info = await evaluate(send, `JSON.stringify({ at: location.pathname, h: (document.querySelector('h1,h2')||{}).textContent?.trim().slice(0,60), txt: document.body.innerText.trim().slice(0,110).replace(/\\n/g,' / ') })`);
    fs.writeFileSync(`${outDir}/tail${r.replace(/[\/{}]/g, '_')}-${theme}-${vp}.png`, Buffer.from(await captureFullPage(send, W, H), 'base64'));
    console.log(r, info);
  }
  ws.close();
  process.exit(0);
}
main().catch(e => { console.error('ERR', e.message); process.exit(1); });
