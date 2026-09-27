// #6295 — «Простори» folds into Teacher's «Розклад» as the «Вільні» sub-view, replacing «Чернетки»
// (component-canon §6a-subview measured no 390px room for a true fourth segment). Verifies: the plate
// shows exactly three segments (Відкриті · Вільні · Усі, no «Чернетки»), clicking «Вільні» is a REAL
// click that switches the axis and loads FeedRole.Spaces content (or its empty-state assist card), and
// the retired `?group=spaces` deep link redirects to `?group=schedule&view=spaces`. 390 and 1440, both
// themes.
const fs = require('fs');
const { connect, setup, setTheme, nav, evaluate, clickSelector, fillAndSubmitLogin, setDeviceMetrics, sleep } = require('./_cdp.js');

const port = Number(process.argv[2] || 9222);
const base = process.argv[3];
const email = process.argv[4];
const secret = process.argv[5];
const out = process.argv[6] || '.tmp/6295';
fs.mkdirSync(out, { recursive: true });

const MEASURE = `(() => {
  const plate = document.querySelector('.ftb');
  if (!plate) return JSON.stringify({ plate: 'NO PLATE' });
  const r = e => { const b = e.getBoundingClientRect(); return [Math.round(b.left), Math.round(b.right), Math.round(b.top), Math.round(b.height)]; };
  const segs = [...plate.querySelectorAll('.seg-item')].map(s => ({ text: s.textContent.trim(), rect: r(s), on: s.getAttribute('aria-checked') }));
  const group = plate.querySelector('[role=radiogroup]');
  return JSON.stringify({
    plate: r(plate),
    visibleText: plate.innerText.replace(/\\s+/g, ' ').trim(),
    axis: group?.getAttribute('aria-label') ?? null,
    segs,
    rows: document.querySelectorAll('.fd .fd-item').length,
    assistCards: [...document.querySelectorAll('.fd-ct, .flow-feed-assist, [class*=assist]')].map(c => c.textContent.trim().slice(0, 80)),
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

      await nav(send, `${base}/me/feed?group=schedule`, 4000);
      await dismissCookieBanner(send);
      const rest = await evaluate(send, MEASURE);
      console.log(`[${tag}] rest:`, rest);
      await shot(send, `${tag}-1-rest`);

      // Positive control for the click path, and the actual behaviour check: click «Вільні» (index 1)
      // and confirm the axis really switched — a screenshot alone cannot tell a live switch from a dead key.
      if (!(await clickSelector(send, '.ftb-views .seg-item', 1))) { console.log(`[${tag}] ✗ no visible «Вільні» segment`); continue; }
      await sleep(1000);
      console.log(`[${tag}] after clicking Вільні:`, await evaluate(send, MEASURE));
      await shot(send, `${tag}-2-spaces`);

      // The retired deep link must still land on this same sub-view.
      await nav(send, `${base}/me/feed?group=spaces`, 4000);
      await sleep(500);
      console.log(`[${tag}] ?group=spaces redirected to:`, await evaluate(send, 'location.pathname + location.search'));
      console.log(`[${tag}] after redirect:`, await evaluate(send, MEASURE));
      await shot(send, `${tag}-3-redirect`);
    }
  }
  process.exit(0);
})().catch(e => { console.error(e); process.exit(1); });
