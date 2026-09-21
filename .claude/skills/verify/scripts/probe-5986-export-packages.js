// FlowOS#5986 — does the export-package section on /platform/privacy-requests really render live data,
// and does the queue above it still work? Real login, real mouse click on a request's «Опрацювати».
// The token and artefact key are seeded into the DB by the caller; this asserts they never reach the page.
//
// Usage: node probe-5986-export-packages.js <wsPort> <baseUrl> <outDir> <email> <password>
const fs = require('fs');
const { connect, setup, setTheme, nav, sleep, evaluate, fillAndSubmitLogin, setDeviceMetrics, clickSelector } = require('./_cdp');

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
      await nav(send, `${base}/platform/privacy-requests`, 3500);
      const tag = `${vp}-${theme}`;

      const headings = await evaluate(send, `Array.from(document.querySelectorAll('.pq h2, .pq h3')).map(h => h.textContent.trim()).join(' | ')`);
      const rows = await evaluate(send, `document.querySelectorAll('.pq-row-item').length`);
      check(`${tag}: page rendered the packages section (positive half)`, /Пакети експорту|Export packages/.test(headings) && rows > 0, headings);

      const text = await evaluate(send, `document.body.innerText`);
      check(`${tag}: attention group present with «Збій» and «Завис»`, /Збій|Failed/.test(text) && /Завис|Stalled/.test(text));
      check(`${tag}: a package in each remaining state`, /Доставлено|Delivered/.test(text) && /Збирається|Building/.test(text));
      check(`${tag}: link use COUNT shown`, /використань 1 з 5|link used 1 of 5/.test(text));
      const html = await evaluate(send, `document.documentElement.outerHTML`);
      check(`${tag}: token and artefact key never reach the page`, !/SECRETTOKEN|privacy-exports\//.test(html));
      const late = await evaluate(send, `document.querySelectorAll('.pq-row-item .pq-dot.late').length`);
      check(`${tag}: broken packages carry the rose dot (plus the word)`, late >= 2, `late=${late}`);
      const overflow = await evaluate(send, `document.documentElement.scrollWidth > window.innerWidth`);
      check(`${tag}: no horizontal overflow`, overflow === false);

      // The queue above still works: a real click opens the inline resolve form.
      await clickSelector(send, 'button.pq-act');
      await sleep(800);
      check(`${tag}: real click on «Опрацювати» opens the resolve form`, await evaluate(send, `!!document.querySelector('.pq-form')`));
      await nav(send, `${base}/platform/privacy-requests`, 3000);
      await shot(send, `${tag}`);
    }
  }
  ws.close();
  console.log(failures === 0 ? '\nALL PASS' : `\n${failures} FAILED`);
  process.exit(failures === 0 ? 0 : 1);
})().catch(e => { console.error(e); process.exit(3); });
