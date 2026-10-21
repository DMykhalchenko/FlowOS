// SPDX-License-Identifier: Apache-2.0
// Filter FAB under the menu and sheets (owner 2026-10-22): measures the FAB's display with the launcher shut and open, after a REAL click on «Меню».
// Usage: node probe-fab-under-menu.js <wsPort> <baseUrl> <email> <password> <route> <outDir>
const fs = require('fs');
const { connect, setup, nav, sleep, evaluate, fillAndSubmitLogin, setDeviceMetrics, clickSelector } = require('./_cdp');

const [port, base, email, pass, route, outDir] = process.argv.slice(2);

async function main() {
  fs.mkdirSync(outDir, { recursive: true });
  const { ws, send } = await connect(port);
  await setup(send);
  await nav(send, base + '/me/feed');
  await sleep(1500);
  await fillAndSubmitLogin(send, email, pass);
  await sleep(3500);
  await setDeviceMetrics(send, 390, 844, { mobile: true });
  await nav(send, base + route);
  await sleep(2500);
  const fab = `(() => { const e = document.querySelector('.ff-fab'); return e ? (e.getClientRects().length ? 'drawn' : 'hidden') : 'no-fab'; })()`;
  console.log('shut :', await evaluate(send, fab));
  await clickSelector(send, '.dk-key--menu');
  await sleep(1200);
  console.log('sheet:', await evaluate(send, `!!document.querySelector('.ls-sheet')`));
  console.log('open :', await evaluate(send, fab));
  const shot = await send('Page.captureScreenshot', { format: 'png' });
  fs.writeFileSync(`${outDir}/fab-under-menu.png`, Buffer.from(shot.data, 'base64'));
  ws.close();
  process.exit(0);
}
main().catch(e => { console.error('ERR', e.message); process.exit(1); });
