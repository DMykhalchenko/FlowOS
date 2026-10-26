// SPDX-License-Identifier: Apache-2.0
// #8392 layer 7/8 — «Правила оренди» on /practitioner/venues: real clicks through the row, the sheet, the price sheet and «Зберегти»; computed styles against the boards HallRules / HallRulesPrice; shoots every state.
// Usage: node probe-8392-rules.js <wsPort> <baseUrl> <email> <password> <outDir> <W>x<H> <theme> [newPrice]
const fs = require('fs');
const { connect, setup, nav, sleep, evaluate, clickSelector, fillAndSubmitLogin, setDeviceMetrics, setTheme, captureFullPage } = require('./_cdp');

const [port, base, email, pass, outDir, vp, theme, newPrice] = process.argv.slice(2);
const [W, H] = vp.split('x').map(Number);

const MEASURE = `JSON.stringify((() => {
  const q = s => document.querySelector(s);
  const box = e => { if (!e) return null; const r = e.getBoundingClientRect(); return { x: Math.round(r.x), y: Math.round(r.y), w: Math.round(r.width), h: Math.round(r.height) }; };
  const st = (e, props) => { if (!e) return null; const c = getComputedStyle(e); const o = {}; for (const p of props) o[p] = c[p]; return o; };
  const sheet = q('.hrs-sheet');
  return {
    row: { text: q('.ven-rules')?.innerText, box: box(q('.ven-rules')), ...st(q('.ven-rules-lbl'), ['fontSize', 'fontWeight']), val: st(q('.ven-rules-val'), ['fontSize', 'color']) },
    title: { text: q('.hrs-title')?.innerText, ...st(q('.hrs-title'), ['fontFamily', 'fontSize', 'fontWeight']) },
    sub: st(q('.hrs-sub'), ['fontSize', 'color']),
    tiles: [...document.querySelectorAll('.hrs-tile')].map(t => ({ text: t.innerText.replace(/\\n/g, ' | '), box: box(t), lbl: st(t.querySelector('.hrs-tile-lbl'), ['fontSize']), val: st(t.querySelector('.hrs-tile-val'), ['fontSize']) })),
    switch: { checked: q('.hrs-sw')?.getAttribute('aria-checked'), box: box(q('.hrs-sw')) },
    dock: [...document.querySelectorAll('.hrs-dk-btn')].map(b => ({ text: b.innerText.trim(), box: box(b), disabled: b.disabled })),
    sheetBox: box(sheet),
  };
})())`;

async function shoot(send, name) {
  const out = `${outDir}/rules-${name}-${vp}-${theme}.png`;
  fs.writeFileSync(out, Buffer.from(await captureFullPage(send, W, H), 'base64'));
  console.log('captured', out);
}

async function main() {
  fs.mkdirSync(outDir, { recursive: true });
  const { ws, send } = await connect(port);
  await setup(send);
  await setTheme(send, base, theme);
  await nav(send, base + '/me/feed');
  await sleep(1500);
  await fillAndSubmitLogin(send, email, pass);
  await sleep(3500);
  await setDeviceMetrics(send, W, H, { mobile: W < 1024 });
  await nav(send, base + '/practitioner/venues');
  await sleep(3500);
  console.log('ROW', JSON.stringify(JSON.parse(await evaluate(send, MEASURE)).row));
  await shoot(send, '1-list');
  await clickSelector(send, '.ven-rules');
  await sleep(1500);
  console.log('SHEET', JSON.stringify(JSON.parse(await evaluate(send, MEASURE)), null, 1));
  await shoot(send, '2-sheet');
  if (newPrice) {
    await clickSelector(send, "button[name='rules-hour']");
    await sleep(1000);
    await clickSelector(send, "input[name='rules-hour-price']");
    await evaluate(send, `document.querySelector("input[name='rules-hour-price']").select()`);
    await send('Input.insertText', { text: newPrice });
    await sleep(600);
    await shoot(send, '3-price');
    await clickSelector(send, "button[name='rules-price-save']");
    await sleep(2000);
    console.log('AFTER SAVE', JSON.stringify(JSON.parse(await evaluate(send, MEASURE)).tiles));
    await shoot(send, '4-saved');
  }
  ws.close();
  process.exit(0);
}
main().catch(e => { console.error('ERR', e.message); process.exit(1); });
