// SPDX-License-Identifier: Apache-2.0
// #5603 — student (/me/settings) and staff/practitioner (/practitioner/settings) «Сповіщення» tab,
// both themes, both viewports. One-off verification shooter, not part of any routine run.
const path = require('path');
const fs = require('fs');
const C = require('./_cdp.js');

const [, , portArg, baseArg, outArg] = process.argv;
const PORT = Number(portArg || 9222);
const BASE = baseArg || 'http://host.containers.internal:5000';
const OUT = outArg || '.tmp/v5603';

const shot = async (send, name) => {
  const { data } = await send('Page.captureScreenshot', { format: 'png' });
  fs.mkdirSync(OUT, { recursive: true });
  fs.writeFileSync(path.join(OUT, name + '.png'), Buffer.from(data, 'base64'));
  console.log('captured ' + name + '.png');
};

const CASES = [
  { key: 'student', email: 's2.student@demo.flowos.ua', pass: 'Demo!S2#2026', route: '/me/settings?active=notifications' },
  { key: 'teacher', email: 's6.teacher@demo.flowos.ua', pass: 'Demo!S6#2026', route: '/practitioner/settings?active=notifications' },
];

(async () => {
  const { send } = await C.connect(PORT);
  await C.setup(send);

  for (const c of CASES) {
    for (const theme of ['light', 'dark']) {
      const effective = await C.setTheme(send, BASE, theme);
      await C.nav(send, BASE + '/me/feed', 2000);
      const loginResult = await C.fillAndSubmitLogin(send, c.email, c.pass);
      if (loginResult === 'already-signed-in')
        console.warn(`WARNING: ${c.key} — no sign-in door, shooting as whoever is already signed in`);
      await C.sleep(2500);

      for (const [w, h] of [[390, 844], [1440, 900]]) {
        await C.setDeviceMetrics(send, w, h, { mobile: w < 768 });
        await C.nav(send, BASE + c.route, 2500);
        await C.sleep(1200);
        const t = JSON.parse(await effective());
        console.log(`${c.key} ${w} theme=${t.documentElement} url=${await C.evaluate(send, 'location.href')}`);
        await shot(send, `${c.key}-${w}-${theme}`);
        const bodyText = await C.evaluate(send, 'document.body.innerText');
        console.log(`  contains "Email" row title exactly: ${/(^|\n)Email\n/.test(bodyText)}`);
        console.log(`  contains "Facebook": ${bodyText.includes('Facebook')}`);
        console.log(`  contains "your own events" / "ваші власні заняття": ${bodyText.includes('your own events') || bodyText.includes('ваші власні заняття')}`);
        console.log(`  contains "booking and waitlist" / "бронювання та чергу": ${bodyText.includes('booking and waitlist') || bodyText.includes('бронювання та чергу')}`);
        console.log(`  contains "Завжди"/"Always" badge text alone: ${/\bAlways\b/.test(bodyText) || /\bЗавжди\b/.test(bodyText)}`);
      }

      // clear session between account/theme combos
      await send('Network.clearBrowserCookies');
    }
  }
  process.exit(0);
})().catch(e => { console.error('ERR', e.message); process.exit(1); });
