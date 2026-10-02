// SPDX-License-Identifier: Apache-2.0
// #6827 — FlowTimeField hour grid → minute grid sheet on /admin/schedule/new (Початок), real CDP mouse
// clicks, both themes, both viewports. One-off verification shooter, not part of any routine run.
const path = require('path');
const fs = require('fs');
const C = require('./_cdp.js');

const [, , portArg, baseArg, outArg] = process.argv;
const PORT = Number(portArg || 9222);
const BASE = baseArg || 'http://host.containers.internal:5000';
const OUT = outArg || '.tmp/v6827';

const shot = async (send, name) => {
  const { data } = await send('Page.captureScreenshot', { format: 'png' });
  fs.mkdirSync(OUT, { recursive: true });
  fs.writeFileSync(path.join(OUT, name + '.png'), Buffer.from(data, 'base64'));
  console.log('captured ' + name + '.png');
};

const trigger = () => `document.querySelector('#slot-start-time')?.textContent.trim()`;

(async () => {
  const { send } = await C.connect(PORT);
  await C.setup(send);

  for (const theme of ['light', 'dark']) {
    await C.setTheme(send, BASE, theme);
    await C.nav(send, BASE + '/me/feed', 2000);
    await C.fillAndSubmitLogin(send, 's7.host@demo.flowos.ua', 'Demo!S7#2026');
    await C.sleep(2500);

    for (const [w, h] of [[390, 844], [1440, 900]]) {
      await C.setDeviceMetrics(send, w, h, { mobile: w < 768 });
      await C.nav(send, BASE + '/admin/schedule/new', 3000);
      const tag = `${w}-${theme}`;
      console.log(`${tag} url=${await C.evaluate(send, 'location.href')} trigger="${await C.evaluate(send, trigger())}" selects=${await C.evaluate(send, `document.querySelectorAll('.ftf select').length`)}`);
      await shot(send, `closed-${tag}`);

      const opened = await C.clickSelector(send, '#slot-start-time');
      await C.sleep(600);
      console.log(`  opened=${opened} dialogOpen=${await C.evaluate(send, `!!document.querySelector('.ftf-sheet[open]')`)} hourCells=${await C.evaluate(send, `document.querySelectorAll('.ftf-sheet[open] .ftf-cell').length`)}`);
      await shot(send, `hours-${tag}`);

      await C.clickSelector(send, '.ftf-sheet[open] .ftf-cell', 9);   // "09"
      await C.sleep(600);
      console.log(`  after hour: cells=${await C.evaluate(send, `document.querySelectorAll('.ftf-sheet[open] .ftf-cell').length`)} fine=${await C.evaluate(send, `!!document.querySelector('.ftf-sheet[open] .ftf-fine')`)}`);
      await shot(send, `minutes-${tag}`);

      await C.clickSelector(send, '.ftf-sheet[open] .ftf-cell', 3);   // "15"
      await C.sleep(500);
      const fine = await C.evaluate(send, `!!document.querySelector('.ftf-sheet[open] .ftf-fine')`);
      if (fine) {
        await C.clickSelector(send, '.ftf-sheet[open] .ftf-nudge', 1);   // +1 -> 16
        await C.sleep(400);
        console.log(`  fine value=${await C.evaluate(send, `document.querySelector('.ftf-sheet[open] .ftf-fine-now')?.textContent`)}`);
        await C.clickSelector(send, '.ftf-sheet[open] .ftf-done');
        await C.sleep(500);
      }
      console.log(`  after pick: sheetOpen=${await C.evaluate(send, `!!document.querySelector('.ftf-sheet[open]')`)} trigger="${await C.evaluate(send, trigger())}"`);
      await shot(send, `picked-${tag}`);
    }
    await send('Network.clearBrowserCookies');
  }
  process.exit(0);
})().catch(e => { console.error('ERR', e.message); process.exit(1); });
