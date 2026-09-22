// FlowOS#5990 — does /platform/metrics render live data, and does the Admin gate really run per section?
// Real login, real page load, reads seeded studio/subscription/rollup rows through the whole stack.
//
// Usage: node probe-5990-metrics-page.js <wsPort> <baseUrl> <outDir> <email> <password>
const fs = require('fs');
const { connect, setup, setTheme, nav, sleep, evaluate, fillAndSubmitLogin, setDeviceMetrics } = require('./_cdp');

const [port, base, outDir, email, password] = process.argv.slice(2);
let failures = 0;
const check = (label, ok, detail = '') => { if (!ok) failures++; console.log(`${ok ? '✓' : '✗'} ${label}${detail ? ' — ' + detail : ''}`); };
const shot = async (send, name) => {
  const { data } = await send('Page.captureScreenshot', { format: 'png' });
  fs.writeFileSync(`${outDir}/${name}.png`, Buffer.from(data, 'base64'));
};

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
      await nav(send, `${base}/platform/metrics`, 3500);
      const tag = `${vp}-${theme}`;

      const headings = await evaluate(send, `Array.from(document.querySelectorAll('.mt h2')).map(h => h.textContent.trim()).join(' | ')`);
      check(`${tag}: all four sections rendered`, /Studios|Студії/.test(headings) && /Subscriptions|Підписки/.test(headings)
        && /practitioners|практики/i.test(headings) && /funnel|вирв/i.test(headings), headings);

      const text = await evaluate(send, `document.body.innerText`);
      check(`${tag}: seeded signups count present`, /\b37\b/.test(text));
      check(`${tag}: seeded funnel counts present (Admin caller)`, /512/.test(text) && /401/.test(text));
      check(`${tag}: no fabricated «Невідомо»/Unknown for a section that has real data`, !/Невідомо|Unknown/.test(text));
      const overflow = await evaluate(send, `document.documentElement.scrollWidth > window.innerWidth`);
      check(`${tag}: no horizontal overflow`, overflow === false);
      await shot(send, `${tag}`);
    }
  }
  ws.close();
  console.log(failures === 0 ? '\nALL PASS' : `\n${failures} FAILED`);
  process.exit(failures === 0 ? 0 : 1);
})().catch(e => { console.error(e); process.exit(3); });
