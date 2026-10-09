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
  // Week mode (FlowCard rows): the same chip, first in .fc-right; own rows carry none.
  for (const [w, h] of [[390, 844], [1440, 900]]) {
    await setDeviceMetrics(send, w, h);
    await setTheme(send, BASE, 'light');
    await nav(send, `${BASE}/calendar`, 3500);
    await evaluate(send, `[...document.querySelectorAll('.fcal-header button, .fcal-header [role=radio]')].find(b => b.textContent.trim() === 'Тиждень')?.click()`);
    await sleep(1500);
    await evaluate(send, `[...document.querySelectorAll('button')].find(b => b.textContent.includes('Прийняти всі'))?.click()`);
    await sleep(500);
    const wk = JSON.parse(await evaluate(send, `(() => {
      const rights = [...document.querySelectorAll('.fcal-week-item .fc-right')];
      return JSON.stringify({
        rows: rights.length,
        chips: [...document.querySelectorAll('.fcal-week-item .csm')].map(c => c.textContent.trim()),
        chipFirst: rights.filter(r => r.querySelector('.csm')).every(r => r.firstElementChild.classList.contains('csm')),
        shapes: document.querySelectorAll('.csm-shape').length,
      });
    })()`));
    report[`week-${w}`] = wk;
    console.log('week', w, JSON.stringify(wk));
    const first = await evaluate(send, `(() => { const c = document.querySelector('.fcal-week-item .csm'); if (c) c.scrollIntoView({block:'center'}); return !!c; })()`);
    await sleep(800);
    const shot = await send('Page.captureScreenshot', { format: 'png' });
    fs.writeFileSync(path.join(OUT, `cal7226-week-${w}.png`), Buffer.from(shot.data, 'base64'));
  }
  fs.writeFileSync(path.join(OUT, 'cal7226-report.json'), JSON.stringify(report, null, 2));
  process.exit(0);
})().catch(e => { console.error(e); process.exit(1); });
