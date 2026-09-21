// FlowOS#5879 — does the Users page actually work against a live database, with the action really taken?
//
// A screenshot proves the page has a search key, never that pressing it looks a person up. This types the
// term with real key events, presses the real key with a real mouse click, and reads what the page then
// holds. The AUDIT rows are read from outside the browser by the caller (psql) — the page cannot vouch
// for its own audit.
//
// Usage: node probe-5879-users-page.js <wsPort> <baseUrl> <outDir> <email> <password> [term]
const fs = require('fs');
const { connect, setup, setTheme, nav, sleep, evaluate, fillAndSubmitLogin, setDeviceMetrics, clickSelector } = require('./_cdp');

const [port, base, outDir, email, password, term = '+380671234521'] = process.argv.slice(2);
let failures = 0;
const check = (label, ok, detail = '') => { if (!ok) failures++; console.log(`${ok ? '✓' : '✗'} ${label}${detail ? ' — ' + detail : ''}`); };

async function type(send, text) {
  for (const ch of text) {
    await send('Input.dispatchKeyEvent', { type: 'keyDown', text: ch, key: ch });
    await send('Input.dispatchKeyEvent', { type: 'keyUp', key: ch });
    await sleep(25);
  }
}

async function shot(send, name) {
  const { data } = await send('Page.captureScreenshot', { format: 'png' });
  fs.writeFileSync(`${outDir}/${name}.png`, Buffer.from(data, 'base64'));
}

const q = (send, expr) => evaluate(send, expr);

(async () => {
  fs.mkdirSync(outDir, { recursive: true });
  const { send, ws } = await connect(port);
  await setup(send);
  await nav(send, `${base}/account/sign-in`, 2500);
  await fillAndSubmitLogin(send, email, password);
  await sleep(1500);

  for (const [w, h, vp] of [[390, 844, '390'], [1440, 900, '1440']]) {
    for (const theme of ['light', 'dark']) {
      await setDeviceMetrics(send, w, h, { deviceScaleFactor: 1 });
      await setTheme(send, base, theme);
      await nav(send, `${base}/platform/users`, 3500);

      const tag = `${vp}-${theme}`;
      const where = await q(send, 'location.pathname');
      const denied = await q(send, `!!document.querySelector('.us .us-state a[href="/me/feed"]')`);
      const hasField = await q(send, `!!document.querySelector('.us input.us-fld-in')`);
      // POSITIVE HALF: the page really rendered its field — otherwise every absence below passes on a
      // sign-in redirect just as well.
      check(`${tag}: on /platform/users and the search field exists`, where === '/platform/users' && hasField, `path=${where} denied=${denied}`);
      if (!hasField) { await shot(send, `${tag}-NOFIELD`); continue; }

      const groups = await q(send, `document.querySelectorAll('.us-dv').length`);
      const dots = await q(send, `JSON.stringify(Array.from(document.querySelectorAll('.us-dv .us-dot')).map(d => d.className))`);
      check(`${tag}: duplicates report lists the seeded number and Telegram groups`, groups >= 2, `groups=${groups}`);
      check(`${tag}: every account reads Unknown (hollow dot), none Empty/Has data`,
        JSON.parse(dots).length > 0 && JSON.parse(dots).every(c => c.includes('unk')), dots);
      check(`${tag}: no action inside an account row`, (await q(send, `document.querySelectorAll('.us-ac button, .us-ac a').length`)) === 0);
      await shot(send, `${tag}-1-duplicates`);

      // The real gesture: focus, type, then a real mouse click on the key.
      await q(send, `document.querySelector('.us input.us-fld-in').focus()`);
      await type(send, term);
      await sleep(400);
      const before = await q(send, `document.querySelectorAll('.us-group').length`);
      await clickSelector(send, '.us-fld .us-key');
      await sleep(2500);

      const found = await q(send, `JSON.stringify(Array.from(document.querySelectorAll('.us-rows')).map(u => u.parentElement && u.querySelectorAll(':scope > .us-ac').length))`);
      const foundHeading = await q(send, `Array.from(document.querySelectorAll('.us-group')).map(h => h.textContent.trim()).join(' | ')`);
      check(`${tag}: the click looked the number up (a «found» group appeared)`, /·\s*2\b/.test(foundHeading), foundHeading);
      const keys = await q(send, `JSON.stringify(Array.from(document.querySelectorAll('.us-ac-key')).map(e => e.textContent.trim()))`);
      check(`${tag}: both key shapes present (email + phone)`, /email/i.test(keys) && /(телефон|phone)/i.test(keys), keys);
      const leaked = await q(send, `/380671234521/.test(document.body.innerText)`);
      check(`${tag}: the full number is not on the page (masked)`, leaked === false);
      await shot(send, `${tag}-2-lookup`);
    }
  }

  ws.close();
  console.log(failures === 0 ? '\nALL PASS' : `\n${failures} FAILED`);
  process.exit(failures === 0 ? 0 : 1);
})().catch(e => { console.error(e); process.exit(3); });
