// SPDX-License-Identifier: Apache-2.0
// #7574 — live shots of the public catalog /practitioners (no login), one per cell, at one viewport and theme.
// Usage: node probe-7574-catalog.js <wsPort> <baseUrl> <outDir> <W>x<H> <light|dark>
const fs = require('fs');
const { connect, setup, nav, sleep, evaluate, setDeviceMetrics, setTheme, captureFullPage } = require('./_cdp');

const [port, base, outDir, vp, theme] = process.argv.slice(2);
const [W, H] = vp.split('x').map(Number);
const ROUTES = ['/practitioners', '/practitioners?feed=teachers', '/practitioners?feed=studios', '/practitioners?rental=1', '/practitioners?online=1'];

async function main() {
  fs.mkdirSync(outDir, { recursive: true });
  const { ws, send } = await connect(port);
  await setup(send);
  await setTheme(send, base, theme);
  await setDeviceMetrics(send, W, H, { mobile: W < 1024 });
  for (const r of ROUTES) {
    await nav(send, base + r);
    await sleep(3000);
    const info = await evaluate(send, `JSON.stringify({ cards: document.querySelectorAll('.cc').length, persons: document.querySelectorAll('.cc--person').length, spaces: document.querySelectorAll('.cc--space').length, rows: document.querySelectorAll('.cc-row').length, tabs: [...document.querySelectorAll('.pd-tab')].map(t => t.textContent.trim() + (t.getAttribute('aria-selected') === 'true' ? '*' : '')), h1: (document.querySelector('h1') || {}).textContent, scrollW: document.documentElement.scrollWidth, innerW: innerWidth })`);
    const f = `${outDir}/catalog${r.replace(/[\/?=&]/g, '_')}-${theme}-${vp}.png`;
    fs.writeFileSync(f, Buffer.from(await captureFullPage(send, W, H), 'base64'));
    console.log(r, info);
  }
  ws.close();
  process.exit(0);
}
main().catch(e => { console.error('ERR', e.message); process.exit(1); });
