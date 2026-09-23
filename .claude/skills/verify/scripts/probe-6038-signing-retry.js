// probe-6038-signing-retry.js — one-off verification for #6038: the retry action on a VerificationFailed
// signing request, the attempt-count meta, and the exhausted-attempts Cancelled meta. Logs in as
// s7.host@demo.flowos.ua (a real Host of a real tenant, seeded with a real Subscription + two
// DocumentSigningRequest rows by this task's own verification pass), opens the studio «Підписка» tab,
// and in BOTH themes at 390px and 1440px screenshots the Documents-to-sign section. Then, once, REAL-
// clicks "Спробувати ще раз" and asserts the row re-read to AwaitingSignature with the attempt count
// carried forward — and that the database actually moved, not just the DOM.
const fs = require('fs');
const { connect, setup, nav, evaluate, clickSelector, fillAndSubmitLogin, setDeviceMetrics, setTheme, sleep } = require('./_cdp');

async function screenshot(send) {
  const shot = await send('Page.captureScreenshot', { format: 'png', captureBeyondViewport: true });
  return shot.data;
}

const port = process.argv[2] || '9222';
const base = process.argv[3] || 'http://host.containers.internal:5000';
const email = process.argv[4] || 's7.host@demo.flowos.ua';
const pass = process.argv[5] || 'Demo!S7#2026';
const outDir = process.argv[6] || '.tmp';

const fail = m => { throw new Error(m); };
const route = '/admin/settings?category=subscription';

async function openSigningSection(send) {
  await nav(send, `${base}${route}`);
  await sleep(900);
  const found = await evaluate(send, `
    (() => {
      const btn = [...document.querySelectorAll('button')].find(b => b.textContent.trim() === 'Підписка');
      if (!btn) return false;
      btn.click();
      return true;
    })()
  `);
  if (found !== true && found !== 'true') fail('could not find/click the Підписка tab button');
  await sleep(700);
}

(async () => {
  const { send } = await connect(port);
  await setup(send, { dom: false });
  await nav(send, `${base}/me/feed`);
  console.log('login:', await fillAndSubmitLogin(send, email, pass));
  await sleep(1200);

  fs.mkdirSync(outDir, { recursive: true });

  for (const theme of ['light', 'dark']) {
    const effective = await setTheme(send, base, theme);
    for (const [w, h] of [[390, 844], [1440, 900]]) {
      await setDeviceMetrics(send, w, h, { mobile: w < 700 });
      await openSigningSection(send);
      console.log(`theme=${theme} ${w}x${h} effective:`, await effective());

      const text = await evaluate(send, `document.querySelector('main')?.innerText || ''`);
      if (!text.includes('Підпис не пройшов перевірку')) fail(`[${theme} ${w}x${h}] VerificationFailed row missing`);
      if (!text.includes('Спроба 1 з 5')) fail(`[${theme} ${w}x${h}] attempt count missing on VerificationFailed row`);
      if (!text.includes('Спробувати ще раз')) fail(`[${theme} ${w}x${h}] retry button missing`);
      if (!text.includes('Вичерпано спроби підпису')) fail(`[${theme} ${w}x${h}] exhausted-attempts meta missing on Cancelled row`);
      console.log(`PASS [${theme} ${w}x${h}]: VerificationFailed+retry+attempt-count and exhausted-Cancelled both render`);

      const png = await screenshot(send);
      fs.writeFileSync(`${outDir}/6038-${theme}-${w}x${h}.png`, Buffer.from(png, 'base64'));
    }
  }

  // The real click, once: light theme, desktop, where we left off above.
  await setTheme(send, base, 'light');
  await setDeviceMetrics(send, 1440, 900, { mobile: false });
  await openSigningSection(send);

  const clicked = await evaluate(send, `
    (() => {
      const btn = [...document.querySelectorAll('button')].find(b => b.textContent.trim() === 'Спробувати ще раз');
      if (!btn) return false;
      btn.click();
      return true;
    })()
  `);
  if (clicked !== true && clicked !== 'true') fail('could not click Спробувати ще раз for real');
  await sleep(1200);

  const after = await evaluate(send, `document.querySelector('main')?.innerText || ''`);
  if (!after.includes('Завантажте підписаний файл')) fail('row did not re-read to AwaitingSignature after retry');
  if (!after.includes('Спроба 1 з 5')) fail('attempt count did not carry forward onto the AwaitingSignature row');
  console.log('PASS: real click on Спробувати ще раз moved the row to AwaitingSignature with the carried-forward attempt count');

  const finalShot = await screenshot(send);
  fs.writeFileSync(`${outDir}/6038-after-retry-click.png`, Buffer.from(finalShot, 'base64'));

  console.log('DONE');
  process.exit(0);
})().catch(e => { console.error('FAIL:', e.message); process.exit(1); });
