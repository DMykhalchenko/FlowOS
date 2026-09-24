// SPDX-License-Identifier: Apache-2.0
// #6172 — live proof of the header search + the period plate, by REAL CDP input (mouse + keyboard), at
// 390 and 1440 in both themes. Each step reads the effect back from the page rather than trusting the
// input landed (Blazor Server ignores untrusted events, and an ignored click looks like a dead feature).
//
// Usage: node probe-6172-header-search.js <cdpPort> <baseUrl> <email> <password> <outDir> <query> [cellQuery]
const fs = require('fs');
const path = require('path');
const cdp = require('./_cdp');

const [port, base, email, pass, outDir, query, cellQuery = 'клієнт'] = process.argv.slice(2);

async function shot(send, name) {
  const r = await send('Page.captureScreenshot', { format: 'png' });
  fs.writeFileSync(path.join(outDir, `6172-${name}.png`), Buffer.from(r.data, 'base64'));
}

async function typeText(send, text) {
  await send('Input.insertText', { text });
  await cdp.sleep(600);
}

async function pressEnter(send) {
  for (const type of ['keyDown', 'keyUp'])
    await send('Input.dispatchKeyEvent', { type, key: 'Enter', code: 'Enter', windowsVirtualKeyCode: 13, text: type === 'keyDown' ? '\r' : undefined });
}

const read = (send, expr) => cdp.evaluate(send, `JSON.stringify(${expr})`).then(JSON.parse);

(async () => {
  fs.mkdirSync(outDir, { recursive: true });
  const { send } = await cdp.connect(port);
  await cdp.setup(send, { dom: true });
  const report = [];

  let loggedIn = false;
  for (const [w, h] of [[390, 844], [1440, 900]]) {
    for (const theme of ['light', 'dark']) {
      const tag = `${w}-${theme}`;
      await cdp.setDeviceMetrics(send, w, h);
      const effective = await cdp.setTheme(send, base, theme);
      await cdp.nav(send, `${base}/account/sign-in`, 3000);
      if (!loggedIn) { await cdp.fillAndSubmitLogin(send, email, pass); loggedIn = true; }
      await cdp.nav(send, `${base}/me/feed`, 4500);
      const t = JSON.parse(await effective());
      const r = { tag, theme: t.documentElement };

      // 1 — the plate on a timeline cell: three segments, «Усе» active, fixed height.
      r.plate = await read(send, `(() => { const p = document.querySelector('.ftb'); return {
        h: p && Math.round(p.getBoundingClientRect().height),
        segs: [...document.querySelectorAll('.ftb .seg-item')].map(b => b.textContent.trim() + (b.getAttribute('aria-checked') === 'true' ? '*' : '')),
        rows: document.querySelectorAll('.fd-item').length, now: document.querySelectorAll('.fd-now').length,
        activeCell: document.querySelector('.fr-active-label')?.textContent.trim() } })()`);
      await shot(send, `${tag}-1-feed-all`);

      // 2 — «Тиждень» by a real click: past rows and the «зараз» marker leave.
      await cdp.clickSelector(send, '.ftb .seg-item', 1);
      await cdp.sleep(900);
      r.week = await read(send, `({ checked: document.querySelectorAll('.ftb .seg-item')[1]?.getAttribute('aria-checked'),
        rows: document.querySelectorAll('.fd-item').length, now: document.querySelectorAll('.fd-now').length,
        empty: document.querySelector('.fd-empty-msg')?.textContent.trim() ?? null })`);
      await shot(send, `${tag}-2-feed-week`);
      await cdp.clickSelector(send, '.ftb .seg-item', 2);
      await cdp.sleep(900);
      r.backToAll = await read(send, `({ rows: document.querySelectorAll('.fd-item').length })`);

      // 3 — the header search: icon → field; typing suggests CELLS.
      r.iconBeforeOpen = await read(send, `!!document.querySelector('.hs-open')`);
      await cdp.clickSelector(send, '.hs-open');
      await cdp.sleep(700);
      await typeText(send, cellQuery);
      r.suggest = await read(send, `({ focused: document.activeElement?.classList.contains('hs-input'),
        cells: [...document.querySelectorAll('.hs-row:not(.hs-run) .hs-nm')].map(e => e.textContent.trim()),
        run: document.querySelector('.hs-run')?.textContent.trim() })`);
      await shot(send, `${tag}-3-suggest`);

      // 4 — Enter searches content across every cell.
      await send('Runtime.evaluate', { expression: `(() => { const i = document.querySelector('.hs-input'); i.select(); })()` });
      await typeText(send, query);
      await pressEnter(send);
      await cdp.sleep(4000);
      r.results = await read(send, `({ groups: [...document.querySelectorAll('.hs-grp')].map(g => g.querySelector('.hs-gn').textContent.trim() + ':' + g.querySelector('.hs-gc').textContent.trim()),
        note: document.querySelector('.hs-note')?.textContent.trim() ?? null })`);
      await shot(send, `${tag}-4-results`);

      // 5 — a group opens its cell, filtered; the field keeps the query.
      if (await cdp.clickSelector(send, '.hs-grp')) {
        await cdp.sleep(3500);
        r.opened = await read(send, `({ url: location.pathname + location.search,
          cell: document.querySelector('.fr-active-label')?.textContent.trim(),
          field: document.querySelector('.hs-input')?.value, rows: document.querySelectorAll('.fd-item').length,
          plateH: Math.round(document.querySelector('.ftb')?.getBoundingClientRect().height ?? -1),
          segs: document.querySelectorAll('.ftb .seg-item').length })`);
        await shot(send, `${tag}-5-opened`);

        // 6 — ✕ clears the field AND the filter.
        await cdp.clickSelector(send, '.hs-clear');
        await cdp.sleep(2500);
        r.cleared = await read(send, `({ url: location.pathname + location.search, rows: document.querySelectorAll('.fd-item').length,
          field: document.querySelector('.hs-input')?.value ?? null })`);
      }

      // 7 — present on another page too.
      await cdp.nav(send, `${base}/calendar`, 3500);
      r.calendarIcon = await read(send, `!!document.querySelector('.hs-open')`);
      report.push(r);
      console.log(JSON.stringify(r));
    }
  }
  fs.writeFileSync(path.join(outDir, '6172-report.json'), JSON.stringify(report, null, 2));
  process.exit(0);
})().catch(e => { console.error(e); process.exit(1); });
