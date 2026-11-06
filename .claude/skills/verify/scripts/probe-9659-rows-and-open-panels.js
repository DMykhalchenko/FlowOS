// probe-9659-rows-and-open-panels.js — FlowOS#9659 closing layer. Per route at 1440 and 1920:
//   col  = left edge of the page column minus the right edge of the rail (the rule: 24),
//   rowBox / text = left edge of the first ROW (its box, and its first text — an avatar's initials when the row has one) minus the right edge of the rail.
//   Norm D52-K4a (owner 06.11): column = plate's right edge + 36, row = + 52, tolerance ±2.
//   right = right edge of the column; and, for routes with a detail, the same with the detail panel OPEN
//   (a real click on the first row). Usage: node probe-9659-rows-and-open-panels.js <port> <baseUrl> <email> <secret> <route>[,<rowSelector>] ...
const { connect, setup, nav, sleep, evaluate, fillAndSubmitLogin, setDeviceMetrics } = require('./_cdp');

const [PORT, BASE, EMAIL, LOGIN_SECRET, ...ROUTES] = [Number(process.argv[2]), process.argv[3], process.argv[4], process.argv[5], ...process.argv.slice(6)];
if (!PORT || !BASE || !EMAIL || !LOGIN_SECRET || ROUTES.length === 0) {
  console.error('usage: node probe-9659-rows-and-open-panels.js <port> <baseUrl> <email> <secret> <route>[,<clickSelector>] ...');
  process.exit(2);
}

const MEASURE = `(() => {
  const rail = document.querySelector('.flow-shell--rail > nav');
  const content = document.querySelector('.flow-content');
  if (!rail || !content) return JSON.stringify({ railless: true, path: location.pathname });
  const railRight = Math.round(rail.getBoundingClientRect().right);
  const shell = [...content.querySelectorAll('*')].slice(0, 150)
    .find(e => /(^|\\s)[a-z]+-(shell|sheet)(\\s|$)/.test(e.className?.toString() ?? '') && e.getBoundingClientRect().width > 200) ?? content.firstElementChild;
  const sr = shell.getBoundingClientRect();
  const rowEl = [...content.querySelectorAll('li, [class*="-row"], [class*="-item"]')]
    .find(e => e.getBoundingClientRect().width > 200 && e.getBoundingClientRect().height > 20 && (e.textContent || '').trim().length > 0);
  let textLeft = null;
  if (rowEl) {
    const w = document.createTreeWalker(rowEl, NodeFilter.SHOW_TEXT);
    let n; const lefts = [];
    while ((n = w.nextNode())) {
      if (!n.textContent.trim()) continue;
      const rg = document.createRange(); rg.selectNodeContents(n);
      const b = rg.getBoundingClientRect();
      if (b.width > 0) lefts.push(b.left);
    }
    if (lefts.length) textLeft = Math.round(Math.min(...lefts));
  }
  const panel = document.querySelector('.fmd-detail-open .fmd-pane, .fmd-detail-open [class*="fmd-detail"], .fmd-pane');
  const pr = panel && panel.getBoundingClientRect().width > 0 ? panel.getBoundingClientRect() : null;
  return JSON.stringify({
    path: location.pathname, shell: (shell.className?.toString() ?? '').split(/\\s+/)[0],
    col: Math.round(sr.left) - railRight, rowBox: rowEl ? Math.round(rowEl.getBoundingClientRect().left) - railRight : null, text: textLeft === null ? null : textLeft - railRight,
    right: Math.round(sr.right), panelLeft: pr ? Math.round(pr.left) : null, vw: innerWidth,
    row: rowEl ? (rowEl.className?.toString() ?? '').split(/\\s+/)[0] : null,
  });
})()`;

(async () => {
  const { send } = await connect(PORT);
  await setup(send);
  for (const vw of [1440, 1920]) {
    await setDeviceMetrics(send, vw, 1000);
    await nav(send, `${BASE}/calendar`, 3000);
    if (await fillAndSubmitLogin(send, EMAIL, LOGIN_SECRET) === 'ok') await sleep(2500);
    for (const spec of ROUTES) {
      const [route, clickSel] = spec.split(',');
      await nav(send, `${BASE}${route}`, 3000);
      console.log(JSON.stringify({ route, vw, panel: 'closed', ...JSON.parse(await evaluate(send, MEASURE)) }));
      if (clickSel) {
        const clicked = await evaluate(send, `(() => { const e = document.querySelector(${JSON.stringify(clickSel)}); if (!e) return 'MISSING'; e.click(); return 'ok'; })()`);
        await sleep(1800);
        console.log(JSON.stringify({ route, vw, panel: `open (${clicked})`, ...JSON.parse(await evaluate(send, MEASURE)) }));
      }
    }
  }
  process.exit(0);
})().catch(e => { console.error('ERR', e.message); process.exit(1); });
