// #7178 — an online class on the public surfaces: the schedule card and the booking card say «Онлайн»,
// the book link still works, and the meeting link appears nowhere in the rendered page.
const { connect, setup, setTheme, nav, evaluate, setDeviceMetrics } = require('./_cdp.js');
const fs = require('fs');

const port = Number(process.argv[2] || 9222);
const base = process.argv[3];
const slug = process.argv[4];
const slotId = process.argv[5];
const out = process.argv[6] || '.tmp/probe-7178';
const sleep = ms => new Promise(r => setTimeout(r, ms));

(async () => {
  fs.mkdirSync(out, { recursive: true });
  const { send } = await connect(port);
  await setup(send, {});
  let failures = 0;
  const check = (label, ok, detail) => { console.log(`${ok ? '✓' : '✗'} ${label}: ${detail}`); if (!ok) failures++; };
  const shot = async name => {
    const r = await send('Page.captureScreenshot', { format: 'png' });
    fs.writeFileSync(`${out}/${name}.png`, Buffer.from(r.data, 'base64'));
  };
  for (const [w, h] of [[390, 844], [1440, 900]]) {
    for (const theme of ['light', 'dark']) {
      await setDeviceMetrics(send, w, h, { mobile: w < 600 });
      await setTheme(send, base, theme);
      const tag = `${w}-${theme}`;

      await nav(send, `${base}/s/${slug}/classes`, 4000);
      const card = await evaluate(send, `(() => { const c = [...document.querySelectorAll('.cls-card')].find(c => c.querySelector('a[href*="${slotId}"]')); return c ? { facts: c.querySelector('.fef')?.innerText ?? '', html: c.outerHTML } : null; })()`);
      check(`${tag} classes card found`, !!card, card ? 'yes' : 'no card with the book link');
      if (card) {
        check(`${tag} classes card says Online`, /Онлайн|Online/.test(card.facts), JSON.stringify(card.facts));
        check(`${tag} no meeting link on card`, !card.html.includes('secret-room'), 'checked outerHTML');
      }
      await shot(`classes-${tag}`);

      await nav(send, `${base}/s/${slug}`, 4000);
      const home = await evaluate(send, `(() => { const c = [...document.querySelectorAll('.cls-card')].find(c => c.querySelector('a[href*="${slotId}"]')); return c ? c.querySelector('.fef')?.innerText ?? '' : null; })()`);
      check(`${tag} home card`, home === null || /Онлайн|Online/.test(home), home === null ? 'slot not among the home cards (nearest-N)' : JSON.stringify(home));

      await nav(send, `${base}/s/${slug}/book/${slotId}`, 4000);
      const book = await evaluate(send, `({ facts: document.querySelector('.fef')?.innerText ?? '', leaked: document.documentElement.outerHTML.includes('secret-room') })`);
      check(`${tag} booking card says Online`, /Онлайн|Online/.test(book.facts), JSON.stringify(book.facts));
      check(`${tag} no meeting link on booking page`, !book.leaked, String(book.leaked));
      await shot(`book-${tag}`);
    }
  }
  console.log(failures ? `FAILED ${failures}` : 'ALL OK');
  process.exit(failures ? 1 : 0);
})();
