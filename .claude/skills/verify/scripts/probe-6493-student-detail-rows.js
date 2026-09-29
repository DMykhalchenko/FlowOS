// #6493 — StudentDetail edge-fact rows: log in as a teacher with a new student, open the «Учні» sheet through
// the feed, read the two rows, and shoot 390/1440 in both themes. The channel row's value is compared across an
// open and a revoked edge by the caller re-running after flipping is_channel_open in the DB.
const fs = require('fs');
const { connect, setup, nav, evaluate, clickSelector, fillAndSubmitLogin, setDeviceMetrics, setTheme } = require('./_cdp.js');

const port = Number(process.argv[2] || 9222);
const base = process.argv[3];
const email = process.argv[4];
const pw = process.argv[5];
const outDir = process.argv[6] || '.tmp';
const tag = process.argv[7] || 'open';
const sleep = ms => new Promise(r => setTimeout(r, ms));

(async () => {
  const { send } = await connect(port);
  let failures = 0;
  for (const theme of ['light', 'dark']) {
    for (const [w, h] of [[390, 844], [1440, 900]]) {
      await setup(send, {});
      await setTheme(send, base, theme);
      await setDeviceMetrics(send, w, h);
      await nav(send, `${base}/account/sign-in`, 2000);
      if (await evaluate(send, "!!document.querySelector('[data-cc-accept-all]')")) {
        await clickSelector(send, '[data-cc-accept-all]'); await sleep(500);
      }
      await fillAndSubmitLogin(send, email, pw);
      await nav(send, `${base}/me/feed?group=new-students`, 3500);
      const opened = await evaluate(send, "!!document.querySelector('.sd-shell')");
      if (!opened) {
        await clickSelector(send, '.fc-card--clickable');
        await sleep(2000);
      }
      const rows = await evaluate(send, "[...document.querySelectorAll('.sd-row')].map(r => r.innerText.replace(/\\s+/g,' ').trim())");
      const title = await evaluate(send, "document.querySelector('.sd-hero-title')?.textContent?.trim() ?? 'NO SHEET'");
      console.log(`${theme} ${w}: title=${title} rows=${JSON.stringify(rows)}`);
      if (title === 'NO SHEET' || rows.length !== 2) failures++;
      const shot = await send('Page.captureScreenshot', { format: 'png' });
      fs.writeFileSync(`${outDir}/sd6493-${tag}-${theme}-${w}.png`, Buffer.from(shot.data, 'base64'));
    }
  }
  console.log(failures ? `✗ ${failures} failure(s)` : '✓ rows present in all 4 shots');
  process.exit(failures ? 2 : 0);
})();
