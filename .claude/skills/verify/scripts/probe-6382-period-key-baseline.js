// #6382 — baseline of the §6a-subview period key on a cell with sub-views («Бронювання»): the plate at
// rest, with the key opened, and after a narrowed period is picked (the state in which the list is
// filtered but the plate shows the sub-view axis again). 390 and 1440, both themes. Measures geometry and
// what a sighted user can read on the plate (visible text), next to what the accessible name carries.
const fs = require('fs');
const { connect, setup, setTheme, nav, evaluate, clickSelector, fillAndSubmitLogin, setDeviceMetrics, sleep } = require('./_cdp.js');

const port = Number(process.argv[2] || 9222);
const base = process.argv[3];
const email = process.argv[4];
const secret = process.argv[5];
const out = process.argv[6] || '.tmp/6382';
const group = process.argv[7] || 'bookings';
fs.mkdirSync(out, { recursive: true });

const MEASURE = `(() => {
  const plate = document.querySelector('.ftb');
  if (!plate) return JSON.stringify({ plate: 'NO PLATE' });
  const r = e => { const b = e.getBoundingClientRect(); return [Math.round(b.left), Math.round(b.right), Math.round(b.top), Math.round(b.height)]; };
  const key = plate.querySelector('.ftb-period-key');
  const segs = [...plate.querySelectorAll('.seg-item')].map(s => ({ text: s.textContent.trim(), rect: r(s), on: s.getAttribute('aria-checked') }));
  const group = plate.querySelector('[role=radiogroup]');
  return JSON.stringify({
    plate: r(plate),
    visibleText: plate.innerText.replace(/\\s+/g, ' ').trim(),
    key: key ? { rect: r(key), aria: key.getAttribute('aria-label'), expanded: key.getAttribute('aria-expanded'), title: key.title } : null,
    axis: group?.getAttribute('aria-label') ?? null,
    segs,
    readAll: !!plate.querySelector('.ftb-read-all'),
    ring: document.querySelector('.fgb-cell--active, [aria-current=true]')?.textContent?.trim() ?? null,
    rows: document.querySelectorAll('.fd-row, [data-fd-row]').length,
    url: location.pathname + location.search,
  });
})()`;

async function shot(send, name) {
  const s = await send('Page.captureScreenshot', { format: 'png' });
  fs.writeFileSync(`${out}/${name}.png`, Buffer.from(s.data, 'base64'));
}

async function dismissCookieBanner(send) {
  if (await evaluate(send, "!!document.querySelector('[data-cc-accept-all]')")) {
    await clickSelector(send, '[data-cc-accept-all]');
    await sleep(500);
  }
}

(async () => {
  const { send } = await connect(port);
  await setup(send, {});
  await setDeviceMetrics(send, 390, 844);
  await nav(send, `${base}/account/sign-in`, 2500);
  await dismissCookieBanner(send);
  await fillAndSubmitLogin(send, email, secret);

  for (const theme of ['light', 'dark']) {
    await setTheme(send, base, theme);
    for (const [w, h] of [[390, 844], [1440, 900]]) {
      const tag = `${w}-${theme}`;
      await setDeviceMetrics(send, w, h);
      await nav(send, `${base}/me/feed?group=${group}`, 4000);
      await dismissCookieBanner(send);
      console.log(`[${tag}] theme attr:`, await evaluate(send, "document.documentElement.getAttribute('data-theme')"));
      console.log(`[${tag}] rest:`, await evaluate(send, MEASURE));
      await shot(send, `${tag}-1-rest`);

      // Positive control for the click path: the key's aria-expanded must flip, or nothing below is about the app.
      if (!(await clickSelector(send, '.ftb-period-key'))) { console.log(`[${tag}] ✗ no visible period key`); continue; }
      await sleep(800);
      console.log(`[${tag}] open:`, await evaluate(send, MEASURE));
      await shot(send, `${tag}-2-open`);

      // Narrow to «Тиждень» (index 1) — then the plate returns to the sub-view axis while the list is filtered.
      await clickSelector(send, '.ftb-period .seg-item', 1);
      await sleep(1200);
      console.log(`[${tag}] narrowed:`, await evaluate(send, MEASURE));
      await shot(send, `${tag}-3-narrowed`);

      // Restore «Усе» so the next pass starts from the default.
      await clickSelector(send, '.ftb-period-key');
      await sleep(600);
      await clickSelector(send, '.ftb-period .seg-item', 2);
      await sleep(800);
      console.log(`[${tag}] restored:`, await evaluate(send, `JSON.parse(${MEASURE}).key?.aria`));
    }
  }
  process.exit(0);
})().catch(e => { console.error(e); process.exit(1); });
