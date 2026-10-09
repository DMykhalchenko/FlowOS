// probe-7226-calendar-polish.js — FlowOS#7226. Logs in as a student, follows two studios by a real click on
// their public pages (so the calendar has FollowedStudio rows), then on /calendar:
//   - wide (1440): measures the month grid's height with the day panel closed and with the busiest day open
//     (must be equal — the panel no longer sizes the grid), and that the panel scrolls inside itself;
//   - both widths: the busiest day's rows carry a word chip (.csm) as the FIRST item of the right column and
//     no coloured shape (.csm-shape), and the day-panel/week list render no empty-caption note;
//   - the studio eyebrow (.cdr-eyebrow) is one line (its height equals its line height).
// Screenshots: cal7226-<width>-<theme>.png. Usage:
//   node probe-7226-calendar-polish.js <cdpPort> <base> <outDir> <email> <password> <studioSlug>...
const fs = require('fs');
const path = require('path');
const { connect, setup, nav, sleep, evaluate, fillAndSubmitLogin, setDeviceMetrics, setTheme, clickSelector } = require('./_cdp');

const PORT = Number(process.argv[2] || 9222);
const BASE = process.argv[3] || 'http://host.containers.internal:5000';
const OUT = process.argv[4] || '.tmp';
const EMAIL = process.argv[5];
const PASS = process.argv[6];
const SLUGS = process.argv.slice(7);

const cells = `document.querySelectorAll('.fcal-grid .fcal-cell:not(.fcal-cell--skel)')`;

async function openBusiestDay(send) {
  const n = Number(await evaluate(send, `${cells}.length`));
  let best = -1, bestRows = 0;
  for (let i = 0; i < n; i++) {
    await evaluate(send, `${cells}[${i}].click()`);
    await sleep(350);
    const rows = Number(await evaluate(send, `document.querySelectorAll('.fcal-panel .cdr').length`));
    if (rows > bestRows) { bestRows = rows; best = i; }
  }
  if (best >= 0) { await evaluate(send, `${cells}[${best}].click()`); await sleep(600); }
  return bestRows;
}

(async () => {
  fs.mkdirSync(OUT, { recursive: true });
  const { send } = await connect(PORT);
  await setup(send);
  await setDeviceMetrics(send, 1440, 900);
  await nav(send, `${BASE}/calendar`, 3000);
  const r = await fillAndSubmitLogin(send, EMAIL, PASS);
  console.log('login', r);
  await evaluate(send, `[...document.querySelectorAll('button')].find(b => b.textContent.includes('Прийняти всі'))?.click()`);
  await sleep(500);

  for (const slug of SLUGS) {
    await nav(send, `${BASE}/s/${slug}`, 3000);
    const before = await evaluate(send, `document.querySelector('.sh-follow')?.getAttribute('aria-pressed') ?? 'none'`);
    if (before !== 'true') {
      await clickSelector(send, '.sh-follow');
      await sleep(1200);
    }
    const after = await evaluate(send, `document.querySelector('.sh-follow')?.getAttribute('aria-pressed') ?? 'none'`);
    console.log('follow', slug, before, '->', after);
  }

  const report = {};
  for (const [w, h] of [[1440, 900], [390, 844]]) {
    for (const theme of ['light', 'dark']) {
      await setDeviceMetrics(send, w, h);
      await setTheme(send, BASE, theme);
      await nav(send, `${BASE}/calendar`, 3500);
      const gridClosed = Number(await evaluate(send, `document.querySelector('.fcal-grid')?.getBoundingClientRect().height ?? -1`));
      const rows = await openBusiestDay(send);
      const m = JSON.parse(await evaluate(send, `(() => {
        const p = document.querySelector('.fcal-panel');
        const grid = document.querySelector('.fcal-grid').getBoundingClientRect().height;
        const sides = [...document.querySelectorAll('.fcal-panel .cdr-side')];
        const eb = [...document.querySelectorAll('.fcal-panel .cdr-eyebrow')].map(e => {
          const cs = getComputedStyle(e); return { h: e.getBoundingClientRect().height, lh: parseFloat(cs.lineHeight) || parseFloat(cs.fontSize) * 1.5, ws: cs.whiteSpace };
        });
        return JSON.stringify({
          panelOpen: !!p, gridOpen: grid,
          panelScrolls: p ? p.scrollHeight > p.clientHeight : null,
          chips: [...document.querySelectorAll('.fcal-panel .csm')].map(c => c.textContent.trim()),
          chipFirstInSide: sides.filter(s => s.querySelector('.csm')).every(s => s.firstElementChild.classList.contains('csm')),
          shapes: document.querySelectorAll('.csm-shape').length,
          emptyNotes: document.querySelectorAll('.fcal-panel-empty-msg, .fcal-empty-note').length,
          eyebrows: eb,
        });
      })()`));
      m.gridClosed = gridClosed; m.rows = rows;
      report[`${w}-${theme}`] = m;
      console.log(w, theme, JSON.stringify(m));
      const shot = await send('Page.captureScreenshot', { format: 'png' });
      fs.writeFileSync(path.join(OUT, `cal7226-${w}-${theme}.png`), Buffer.from(shot.data, 'base64'));
    }
  }
  fs.writeFileSync(path.join(OUT, 'cal7226-report.json'), JSON.stringify(report, null, 2));
  process.exit(0);
})().catch(e => { console.error(e); process.exit(1); });
