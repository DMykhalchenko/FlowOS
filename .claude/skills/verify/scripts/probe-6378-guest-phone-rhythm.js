// SPDX-License-Identifier: Apache-2.0
// #6378 — screenshot the public booking guest-phone step (Phase 1: phone field + Далі + sign-in
// hint) at 390/1440, both themes, to verify the spacing-rhythm fix (BookingPage.razor.css
// .bk-guest-form gap/margin, .bk-guest-signin-hint centring).
//
// usage: node probe-6378-guest-phone-rhythm.js <cdpPort> <base> <slug> <slotId> [outDir]
const fs = require('fs');
const { connect, setup, nav, sleep, setDeviceMetrics, setTheme, clickSelector, clearCookies } = require('./_cdp');

const [port, base, slug, slotId] = process.argv.slice(2);
const OUT = process.argv[6] || '.tmp/p6378';
fs.mkdirSync(OUT, { recursive: true });

async function shoot(send, name) {
  for (const [w, h] of [[390, 844], [1440, 900]]) {
    await setDeviceMetrics(send, w, h, { mobile: w < 700 });
    await sleep(300);
    const shot = await send('Page.captureScreenshot', { format: 'png' });
    fs.writeFileSync(`${OUT}/${name}-${w}.png`, Buffer.from(shot.data, 'base64'));
  }
}

(async () => {
  const { send } = await connect(port);
  await setup(send);

  for (const theme of ['light', 'dark']) {
    await clearCookies(send);
    await setTheme(send, base, theme);
    await setDeviceMetrics(send, 390, 844, { mobile: true });
    await nav(send, `${base}/s/${slug}/book/${slotId}`, 3500);
    await sleep(1500);
    if (await clickSelector(send, '[data-cc-reject]')) await sleep(400);
    await shoot(send, `guest-phone-${theme}`);
  }

  console.log('done — screenshots in', OUT);
})().catch(e => { console.error(e); process.exit(1); });
