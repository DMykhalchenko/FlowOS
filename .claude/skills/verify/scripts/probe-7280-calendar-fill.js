// SPDX-License-Identifier: Apache-2.0
// #7280 — Month grid fills the area (no handle), compact day sheet (no «Заняття дня», scroll only when raised),
// empty Week shows its seven days. Shots 390/1440 × light/dark.
// Usage: node probe-7280-calendar-fill.js 9222 <base> <email> <pass> <outDir> [textOn=1]
const fs = require('fs');
const { connect, setup, nav, fillAndSubmitLogin, isDisciplinesGateActive, passDisciplinesGate, sleep, evaluate, setTheme, setDeviceMetrics, clickSelector } = require('./_cdp.js');
const [port, base, email, pass, outDir, textOn = '1'] = process.argv.slice(2);
const R = e => `(()=>{const r=${e}.getBoundingClientRect();return {t:Math.round(r.top),b:Math.round(r.bottom),h:Math.round(r.height),w:Math.round(r.width)}})()`;
const month = `JSON.stringify((() => {
  const q = s => document.querySelector(s);
  const g = q('.fcal-grid'), f = q('.fcal-filter'), dock = q('.flow-dock, .nav-dock, [class*="dock"]');
  const cells = [...document.querySelectorAll('.fcal-cell')];
  const rr = el => { if (!el) return null; const r = el.getBoundingClientRect(); return { t: Math.round(r.top), b: Math.round(r.bottom), h: Math.round(r.height) }; };
  return { vh: innerHeight, grid: rr(g), filter: rr(f), cell: rr(cells[10]), cells: cells.length,
    shell: rr(q('.fcal-shell')), handle: !!q('.fcal-handle'), expanded: !!q('.fcal-shell--expanded'),
    content: (c => c && { client: c.clientHeight, scroll: c.scrollHeight })(q('main.flow-content')),
    hscroll: document.documentElement.scrollWidth > innerWidth };
})())`;
const sheet = `JSON.stringify((() => {
  const p = document.querySelector('.fcal-panel'); if (!p) return null;
  const cs = getComputedStyle(p);
  return { h: Math.round(p.getBoundingClientRect().height), top: Math.round(p.getBoundingClientRect().top), client: p.clientHeight, scroll: p.scrollHeight,
    overflowY: cs.overflowY, overflowAttr: p.hasAttribute('data-overflow'), raised: p.classList.contains('fcal-panel--raised'),
    hdr: document.querySelector('.fcal-panel-hdr')?.textContent.trim(), sub: !!document.querySelector('.fcal-panel-hdr-sub'),
    grip: (g => g && { exp: g.getAttribute('aria-expanded'), label: g.getAttribute('aria-label'), h: Math.round(g.getBoundingClientRect().height) })(document.querySelector('.fcal-panel-grip')),
    rows: document.querySelectorAll('.fcal-panel-body > *').length };
})())`;
(async () => {
  fs.mkdirSync(outDir, { recursive: true });
  const { ws, send } = await connect(Number(port));
  await setup(send, { dom: true });
  const shot = async (name) => { const r = await send('Page.captureScreenshot', { format: 'png' }); fs.writeFileSync(`${outDir}/${name}.png`, Buffer.from(r.data, 'base64')); console.log('captured', name); };
  await nav(send, base + '/me/feed'); await sleep(1500);
  await fillAndSubmitLogin(send, email, pass); await sleep(3000);
  if (await isDisciplinesGateActive(send)) await passDisciplinesGate(send);
  await evaluate(send, `localStorage.setItem('flowos-consent', JSON.stringify({essential:true,analytics:true,marketing:true,decided:true,v:2})); ${textOn === '1' ? "localStorage.setItem('flowos-calendar-text','1')" : "localStorage.removeItem('flowos-calendar-text')"}`);

  await setDeviceMetrics(send, 390, 844, { mobile: true });
  await nav(send, base + '/calendar'); await sleep(4000);
  console.log('390 month     ', await evaluate(send, month)); await shot('m-390-rest');
  await clickSelector(send, '.fcal-cell--today'); await sleep(1200);
  console.log('390 sheet     ', await evaluate(send, sheet)); await shot('m-390-sheet');
  await clickSelector(send, '.fcal-panel-grip'); await sleep(700);
  console.log('390 raised    ', await evaluate(send, sheet)); await shot('m-390-raised');
  await clickSelector(send, '.fcal-panel-grip'); await sleep(700);
  console.log('390 lowered   ', await evaluate(send, sheet));

  // Week: page forward until the week holds no event, then count day headers.
  await nav(send, base + '/calendar'); await sleep(3500);
  await evaluate(send, `document.querySelectorAll('.fcal-seg button, .fcal-seg [role=tab], .fcal-seg *')[0]; [...document.querySelectorAll('.fcal-seg button')].find(b=>/Тиждень|Week/.test(b.textContent))?.click()`);
  await sleep(1500);
  for (let i = 0; i < 8; i++) {
    const w = JSON.parse(await evaluate(send, `JSON.stringify({hdr: document.querySelectorAll('.fcal-week-dayhdr').length, items: document.querySelectorAll('.fcal-week-item').length, empty: !!document.querySelector('.fcal-week--empty')})`));
    console.log('week', i, w);
    if (w.empty) break;
    await evaluate(send, `[...document.querySelectorAll('.fcal-header button')].filter(b=>b.getAttribute('aria-label')).pop()?.click()`); await sleep(1300);
  }
  await shot('w-390-empty');

  for (const theme of ['light', 'dark']) {
    await setTheme(send, base, theme);
    await setDeviceMetrics(send, 390, 844, { mobile: true });
    await nav(send, base + '/calendar'); await sleep(3500);
    console.log('390', theme, await evaluate(send, month)); await shot(`m-390-${theme}`);
    await setDeviceMetrics(send, 1440, 900, { mobile: false });
    await nav(send, base + '/calendar'); await sleep(3500);
    console.log('1440', theme, await evaluate(send, month)); await shot(`m-1440-${theme}`);
    await clickSelector(send, '.fcal-cell--today'); await sleep(1000);
    console.log('1440 panel', theme, await evaluate(send, sheet)); await shot(`m-1440-panel-${theme}`);
  }
  ws.close();
})().catch(e => { console.error('PROBE ERROR', e); process.exit(1); });
