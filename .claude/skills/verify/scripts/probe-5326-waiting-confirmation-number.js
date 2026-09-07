// SPDX-License-Identifier: Apache-2.0
// #5326 — the waiting page's confirmation number: two widths × two themes, and the two assertions
// that actually decide whether the mechanism is on screen at all.
//
// The page cannot be reached by navigating to it: it needs a code AND the session cookie the door
// writes, and those exist only if this browser MINTED them. So the probe presses the door the way a
// person does — a real form POST to /account/telegram-signin/start — and follows the redirect. A
// probe that opened the URL directly would photograph the door's `telegram_session_lost` refusal and
// call it a page.
//
// The negative half is the point of the change: a browser WITHOUT the cookie must not be shown the
// digits, because the code travels through Telegram in plain sight and whoever holds the link is
// exactly who the confirmation step exists to stop. Asserted in the same run as the positive one, so
// "no digits" cannot pass for a selector that never matched.
//
// Usage: node probe-5326-waiting-confirmation-number.js <cdpPort> <baseUrl> <outDir>
const path = require('path');
const fs = require('fs');
const { connect, setup, setTheme, nav, evaluate, setDeviceMetrics } = require('./_cdp');

const DIGITS = '.tg-confirm-digits';
const VIEWPORTS = [
  { label: '390', width: 390, height: 844, mobile: true },
  { label: '1440', width: 1440, height: 900, mobile: false },
];
const THEMES = ['light', 'dark'];

/// Press the door. A submitted form, not fetch(): the endpoint answers with a redirect that both
/// SETS the session cookie and lands the tab on the waiting page, and only a real navigation carries
/// the tab along with it.
const PRESS_THE_DOOR = baseUrl => `(() => {
  const f = document.createElement('form');
  f.method = 'POST';
  f.action = '${baseUrl}/account/telegram-signin/start';
  document.body.appendChild(f);
  f.submit();
  return true;
})()`;

(async () => {
  const [, , port, baseUrl, outDir] = process.argv;
  if (!port || !baseUrl || !outDir) {
    console.error('usage: probe-5326-waiting-confirmation-number.js <cdpPort> <baseUrl> <outDir>');
    process.exit(2);
  }
  fs.mkdirSync(outDir, { recursive: true });

  const { send, ws } = await connect(port);
  await setup(send, {});

  let failures = 0;

  for (const theme of THEMES) {
    await setTheme(send, baseUrl, theme);
    for (const vp of VIEWPORTS) {
      await setDeviceMetrics(send, vp.width, vp.height, { mobile: vp.mobile });

      await nav(send, `${baseUrl}/account/sign-in`, 2000);
      await evaluate(send, PRESS_THE_DOOR(baseUrl));
      await new Promise(r => setTimeout(r, 2000));

      const url = await evaluate(send, 'location.pathname');
      const digits = await evaluate(send, `(document.querySelector('${DIGITS}')||{}).textContent || ''`);
      const onWaiting = url === '/account/telegram-signin/waiting';

      // Two digits, and they must be ON the page rather than merely in the DOM: a number rendered
      // into a collapsed or clipped box is the failure this file exists to catch, so its box is
      // measured too.
      const box = await evaluate(send, `(() => {
        const el = document.querySelector('${DIGITS}');
        if (!el) return '0x0';
        const r = el.getBoundingClientRect();
        return Math.round(r.width) + 'x' + Math.round(r.height);
      })()`);
      const painted = box !== '0x0';
      const shaped = /^[0-9]{2}$/.test(digits.trim());

      const ok = onWaiting && shaped && painted;
      if (!ok) failures++;
      console.log(`${ok ? 'ok  ' : 'FAIL'} waiting ${vp.label} ${theme} — digits "${digits.trim()}" box ${box} at ${url}`);

      const shot = await send('Page.captureScreenshot', { format: 'png' });
      fs.writeFileSync(path.join(outDir, `5326-waiting-${vp.label}-${theme}.png`), Buffer.from(shot.data, 'base64'));
    }
  }

  // The negative, last and once: cookies cleared, the SAME waiting url reopened. The control is the
  // run above — the digits were on screen four times, so their absence here is the missing cookie.
  const waitingUrl = await evaluate(send, 'location.href');
  await send('Network.clearBrowserCookies');
  await nav(send, waitingUrl, 2000);

  const strandedAt = await evaluate(send, 'location.pathname + location.search');
  const strandedDigits = await evaluate(send, `!!document.querySelector('${DIGITS}')`);
  const refused = strandedAt.startsWith('/account/sign-in') && !strandedDigits;

  if (!refused) failures++;
  console.log(`${refused ? 'ok  ' : 'FAIL'} a browser without the cookie is refused — landed on ${strandedAt}, digits present: ${strandedDigits}`);

  ws.close();
  process.exit(failures ? 2 : 0);
})().catch(e => { console.error(e); process.exit(1); });
