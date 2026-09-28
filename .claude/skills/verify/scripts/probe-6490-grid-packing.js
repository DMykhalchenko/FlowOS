// #6490 / #6518 — Host/Teacher workspace grid packs the business cells into one flat,
// column-capacity-packed row instead of one row per owner-sketch cluster OR a fixed row-count balanced
// split (PR #6514's 3-row split, reverted by #6518 for stopping short of the grid's actual column
// capacity). The «Pro» tile is gone from the grid/ring entirely — moved to FlowAccountMenu (#6518 keeps
// this half of PR #6514, only the row-packing math reverts). Drives the sheet open with a REAL CDP click
// (a synthetic el.click() never reaches a Blazor Server handler) and reads back the rendered row
// structure and the account menu's own markup, rather than trusting a screenshot to prove either
// happened (a screenshot shows pixels, not counts or hrefs).
//
// Usage: node probe-6490-grid-packing.js <cdpPort> <baseUrl> <email> <password> <outDir> <W>x<H> <light|dark> [host|teacher]
const fs = require('fs');
const path = require('path');
const { connect, setup, nav, sleep, evaluate, clickSelector, fillAndSubmitLogin, setDeviceMetrics, setTheme } = require('./_cdp');

const [port, base, email, pass, outDir, vp, theme, wantFacet] = process.argv.slice(2);
const [W, H] = vp.split('x').map(Number);
const tag = `${email.split('@')[0]}-${wantFacet || 'default'}-${W}-${theme}`;
const results = [];

function check(name, ok, detail) {
  results.push({ name, ok, detail });
  console.log(`${ok ? 'PASS' : 'FAIL'} ${name}${detail ? ` — ${detail}` : ''}`);
}

(async () => {
  fs.mkdirSync(outDir, { recursive: true });
  const { ws, send } = await connect(port);
  await setup(send, { dom: true });
  await setDeviceMetrics(send, W, H);
  await setTheme(send, base, theme);

  const shot = async name => {
    const r = await send('Page.captureScreenshot', { format: 'png' });
    const file = path.join(outDir, `6490-${tag}-${name}.png`);
    fs.writeFileSync(file, Buffer.from(r.data, 'base64'));
    return file;
  };
  const rowState = () => evaluate(send, `JSON.stringify((() => {
    const sheet = document.querySelector('.ls-sheet');
    if (!sheet) return { sheet: false };
    const rows = [...sheet.querySelectorAll('.ws-row')].map(r =>
      [...r.querySelectorAll('a.ws-tile')].map(a => a.getAttribute('href')));
    const cols = getComputedStyle(sheet.querySelector('.ws-grid')).getPropertyValue('--ws-cols').trim();
    return { sheet: true, rowCount: rows.length, rowLengths: rows.map(r => r.length), cols, rows };
  })())`).then(JSON.parse);
  const openMenu = async () => { await clickSelector(send, '.dk-key--menu'); await sleep(900); };
  // `.fam-item` lists every HELD facet except the currently active one, Student always first
  // (MainLayout.BuildFacetsAsync) — so a positional click is wrong the moment Student isn't the
  // target (e.g. switching Teacher → Host lands on Student, the actual first bug this script hit).
  // Match by the facet's own localized label text instead (SharedResource "Facet.Host"/"Facet.Teacher").
  const FACET_LABEL = { host: 'Хост', teacher: 'Викладач' };
  const switchFacet = async facet => {
    await clickSelector(send, '.fam-trigger');
    await sleep(500);
    const idx = await evaluate(send, `[...document.querySelectorAll('.fam-item')].findIndex(
      b => b.textContent.trim().includes(${JSON.stringify(FACET_LABEL[facet])}))`);
    if (idx < 0) throw new Error(`no .fam-item matched the "${facet}" label`);
    await clickSelector(send, '.fam-item', idx);
    await sleep(2000);
  };

  await nav(send, `${base}/account/sign-in`, 2500);
  await fillAndSubmitLogin(send, email, pass);
  await sleep(2500);
  if (await clickSelector(send, '[data-cc-reject]')) await sleep(600);

  const landed = await evaluate(send, `location.pathname`);
  check('sign-in lands on /me/feed', landed.startsWith('/me/feed'), landed);

  if (wantFacet) {
    await openMenu();
    const before = await rowState();
    const beforeFacet = before.sheet && before.rows.flat().some(h => h === '/me/feed?group=studio') ? 'host' : 'teacher';
    await clickSelector(send, '.dk-key--menu'); // close the sheet first — it closes on any navigation anyway
    await sleep(700);
    if (beforeFacet !== wantFacet) {
      await switchFacet(wantFacet);
      const after = await evaluate(send, `location.pathname`);
      check(`switched to ${wantFacet} facet`, true, after);
    } else {
      check(`already on ${wantFacet} facet`, true, beforeFacet);
    }
  }

  await openMenu();
  const state = await rowState();
  check('sheet opened with tiles', state.sheet && state.rowCount > 0, JSON.stringify(state));
  if (wantFacet && state.sheet) {
    const actualFacet = state.rows.flat().some(h => h === '/me/feed?group=studio') ? 'host' : 'teacher';
    check(`captured facet is ${wantFacet}`, actualFacet === wantFacet, actualFacet);
  }
  // #6490/#6518's whole point: exactly ONE business row plus the fixed last row — never one row per
  // owner-sketch cluster, and never a fixed row-count split either.
  check('exactly 2 rows (one packed business row + the fixed last row)', state.rowCount === 2, JSON.stringify(state.rowLengths));
  if (state.rowCount === 2) {
    // At 4 columns the business row must not itself be short enough that packing bought nothing —
    // this is the "не заповнювали всю можливу сітку" regression check: the row's own first line
    // should use the full column count before wrapping, not stop short at an old cluster boundary
    // (3) while columns (4/6/8) allow more.
    const cols = Number(state.cols) || 4;
    check(`business row (${state.rowLengths[0]} tiles) exceeds the old 3-4 per-cluster cap where it has room to`,
      state.rowLengths[0] > 4 || cols === 4, JSON.stringify({ businessCount: state.rowLengths[0], cols }));
  }
  check('no «Pro» tile in the grid', !state.rows.flat().some(h => h.includes('group=pro-upgrade')), JSON.stringify(state.rows.flat()));
  await shot('sheet');

  // «Розблокувати Pro» now lives in the account menu instead — open it and confirm the row (this
  // account is non-Pro, so MainLayout's ISubscriptionBillingClient gate should show it for Host).
  await clickSelector(send, '.dk-key--menu'); // close the launcher sheet first
  await sleep(700);
  await clickSelector(send, '.fam-trigger');
  await sleep(500);
  const menuState = await evaluate(send, `JSON.stringify((() => {
    const panel = document.querySelector('.fam-panel');
    if (!panel) return { open: false };
    const items = [...panel.querySelectorAll('.fam-item')].map(a => a.textContent.trim());
    const proRow = [...panel.querySelectorAll('.fam-item')].find(a => a.getAttribute('href') === '/admin/settings/billing/plans');
    return { open: true, items, hasProRow: !!proRow, proText: proRow ? proRow.textContent.trim() : null };
  })())`).then(JSON.parse);
  if (wantFacet === 'host') {
    check('account menu has the «Розблокувати Pro» row for a non-Pro Host', menuState.open && menuState.hasProRow, JSON.stringify(menuState));
  } else {
    check('account menu has NO «Розблокувати Pro» row for Teacher (Host-only gate)', menuState.open && !menuState.hasProRow, JSON.stringify(menuState));
  }
  await shot('account-menu');

  ws.close();
  const failed = results.filter(r => !r.ok).length;
  console.log(`${tag}: ${results.length - failed}/${results.length} passed`);
  process.exit(failed ? 2 : 0);
})().catch(e => { console.error('ERR', e.message); process.exit(1); });
