// SPDX-License-Identifier: Apache-2.0
// #5505 — the four required frames (390/1440 × light/dark) of the roster's end affordance and its
// confirm dialog. Shoots only; the acting half is probe-5505-end-collaboration.js.
const path = require('path');
const fs = require('fs');
const C = require('./_cdp.js');

const [, , portArg, baseArg, email, pass, outArg] = process.argv;
const PORT = Number(portArg || 9222);
const BASE = baseArg || 'http://host.containers.internal:5000';
const OUT = outArg || '.tmp/v5505';

const shot = async (send, name) => {
  const { data } = await send('Page.captureScreenshot', { format: 'png' });
  fs.mkdirSync(OUT, { recursive: true });
  fs.writeFileSync(path.join(OUT, name + '.png'), Buffer.from(data, 'base64'));
  console.log('captured ' + name + '.png');
};

(async () => {
  const { send } = await C.connect(PORT);
  await C.setup(send);

  for (const theme of ['light', 'dark']) {
    const effective = await C.setTheme(send, BASE, theme);
    await C.nav(send, BASE + '/account/sign-in', 3000);
    await C.fillAndSubmitLogin(send, email, pass);

    for (const [w, h] of [[390, 844], [1440, 900]]) {
      await C.setDeviceMetrics(send, w, h);
      await C.nav(send, BASE + '/practitioner/instructors', 3000);
      await C.evaluate(send, `(() => { const b = document.querySelector('[data-cc-accept-all]'); if (b) b.click(); })()`);
      await C.sleep(900);
      console.log(`${theme} ${w} theme=${await effective()} ends=${await C.evaluate(send, 'document.querySelectorAll(".ins-end").length')}`);
      await shot(send, `roster-${w}-${theme}`);

      await C.clickSelector(send, '.ins-end', 0);
      await C.sleep(900);
      await shot(send, `confirm-${w}-${theme}`);
      await C.evaluate(send, `(() => { const d = [...document.querySelectorAll('dialog[open]')].pop(); if (d) d.close(); })()`);
      await C.sleep(400);
    }
  }
  process.exit(0);
})().catch(e => { console.error(e); process.exit(1); });
