// SPDX-License-Identifier: Apache-2.0
// #8226 — shots of canvas boards served by `python3 -m http.server 8099` from docs/ui/redesign/canvas.
// Usage: node probe-8226-boards.js <wsPort> <boardBase> <outDir> <W>x<H> <Board,Board,...>
const fs = require('fs');
const { connect, setup, nav, sleep, setDeviceMetrics, captureFullPage } = require('./_cdp');

const [port, base, outDir, vp, boards] = process.argv.slice(2);
const [W, H] = vp.split('x').map(Number);

async function main() {
  fs.mkdirSync(outDir, { recursive: true });
  const { ws, send } = await connect(port);
  await setup(send);
  await setDeviceMetrics(send, W, H, { mobile: false });
  for (const b of boards.split(',')) {
    await nav(send, `${base}/${b}.html`);
    await sleep(1500);
    fs.writeFileSync(`${outDir}/board-${b}-${vp}.png`, Buffer.from(await captureFullPage(send, W, H), 'base64'));
    console.log(b);
  }
  ws.close();
  process.exit(0);
}
main().catch(e => { console.error('ERR', e.message); process.exit(1); });
