// SPDX-License-Identifier: Apache-2.0
// compare-board.js — an approved board against the live screen, one number per text, #10121.
//
//   node .claude/skills/verify/scripts/compare-board.js <port> <base> <email> '<pass>' <boardUrl> <route> <WxH> \
//        [--theme=light|dark] [--cookie=n=v] [--public] [--tol=2] [--ytol=2] [--json=out.json] [--click=<text>]... [--type=<selector>::<text>]...
// --click and --type run in the order given (a sheet is opened, a field typed into, a suggestion picked).
//
// What it does: renders the board standalone at the SAME width (mobile:false — a board has no viewport meta, so a
// phone emulation shows it at 980, which cdpshot.js refuses), dumps every visible text node with its computed
// font size / weight / transform / colour and its box, does the same on the live route after the sign-in, pairs
// the two by text (in order, so a repeated word pairs with its own occurrence) and prints one line per
// DIFFERENCE. x, y and width are flagged beyond --tol / --ytol px (D52-K4a gives +-2 for the 1440 horizontal).
// Texts on one side only are listed too: sample data on a board (a name, a number) will not exist live, so read
// those as a question, not a defect — the output says which side they are on.
//
// Not a verdict: it prints facts a reviewer reads. The harness control runs first (it must be able to say NO),
// and a second control here: a dump compared with itself differs in nothing, and a dump with one size changed
// differs in exactly that.
const fs = require('fs');
const H = require('./_harness');

const own = { tol: 2, ytol: 2, json: null, click: [], steps: [] };
process.argv = process.argv.slice(0, 2).concat(process.argv.slice(2).filter(a => {
  if (a.startsWith('--tol=')) { own.tol = +a.slice(6); return false; }
  if (a.startsWith('--ytol=')) { own.ytol = +a.slice(7); return false; }
  if (a.startsWith('--json=')) { own.json = a.slice(7); return false; }
  if (a.startsWith('--click=')) { own.click.push(a.slice(8)); own.steps.push({ click: a.slice(8) }); return false; }
  if (a.startsWith('--type=')) { const [sel, ...v] = a.slice(7).split('::'); own.steps.push({ sel, value: v.join('::') }); return false; }
  return true;
}));

const DUMP = `(() => {
  const out = [], wk = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT), seen = new Set();
  while (wk.nextNode()) {
    const txt = wk.currentNode.textContent.replace(/\\s+/g, ' ').trim(); if (!txt) continue;
    const el = wk.currentNode.parentElement;
    if (!el || seen.has(el) || ['SCRIPT', 'STYLE', 'NOSCRIPT', 'TITLE'].includes(el.tagName)) continue;
    const cs = getComputedStyle(el), r = el.getBoundingClientRect();
    if (cs.display === 'none' || cs.visibility === 'hidden' || !r.width || !r.height || r.x < -100) continue;
    seen.add(el);
    out.push({ text: txt.slice(0, 60), font: cs.fontFamily.split(',')[0].replace(/"/g, '').trim(), size: parseFloat(cs.fontSize),
      weight: +cs.fontWeight, upper: cs.textTransform === 'uppercase', color: cs.color,
      x: Math.round(r.x), y: Math.round(r.y + scrollY), w: Math.round(r.width), h: Math.round(r.height) });
  }
  return out; })()`;

// pair(board, live, tol, ytol) -> { diffs, boardOnly, liveOnly, matched }
function pair(board, live, tol, ytol) {
  const used = new Set(), diffs = [], boardOnly = [];
  let matched = 0;
  for (const b of board) {
    const i = live.findIndex((l, k) => !used.has(k) && l.text === b.text);
    if (i < 0) { boardOnly.push(b); continue; }
    used.add(i); matched++;
    const l = live[i], d = [];
    if (b.size !== l.size) d.push(`size ${b.size} -> ${l.size}`);
    if (b.weight !== l.weight) d.push(`weight ${b.weight} -> ${l.weight}`);
    if (b.upper !== l.upper) d.push(`case ${b.upper ? 'UPPER' : 'as typed'} -> ${l.upper ? 'UPPER' : 'as typed'}`);
    if (b.font !== l.font) d.push(`font ${b.font} -> ${l.font}`);
    if (b.color !== l.color) d.push(`colour ${b.color} -> ${l.color}`);
    if (Math.abs(b.x - l.x) > tol) d.push(`x ${b.x} -> ${l.x} (${l.x - b.x > 0 ? '+' : ''}${l.x - b.x})`);
    if (Math.abs(b.y - l.y) > ytol) d.push(`y ${b.y} -> ${l.y} (${l.y - b.y > 0 ? '+' : ''}${l.y - b.y})`);
    if (Math.abs(b.w - l.w) > tol) d.push(`w ${b.w} -> ${l.w}`);
    if (d.length) diffs.push({ text: b.text, diff: d });
  }
  const liveOnly = live.filter((_, k) => !used.has(k));
  return { diffs, boardOnly, liveOnly, matched };
}

H.run(async () => {
  const a = H.args(['port', 'base', 'email', 'pass', 'boardUrl', 'route', 'vp']);
  if (!a.boardUrl || !a.route || !a.vp) throw new Error('usage: compare-board.js <port> <base> <email> <pass> <boardUrl> <route> <WxH> [flags]');
  const s = await H.open(a);

  await s.viewport(s.W, s.H, { mobile: false });
  await s.goto(a.boardUrl, { settle: 2500, checkTheme: false });
  const board = await s.eval(DUMP);
  const board2 = await s.eval(DUMP);

  await s.viewport(s.W, s.H, { mobile: s.W < 1024 });
  await s.goto(a.route, { settle: 3500 });
  for (const st of own.steps) {
    if (st.sel) {
      s.check(`typed into ${st.sel}`, await s.setValue(st.sel, st.value) === 'typed');
      await s.sleep(1500);
      continue;
    }
    const t = st.click;
    // `sel:<css>` clicks the first element a selector finds — for a row whose text is a label over a value.
    const pred = t.startsWith('sel:')
      ? `() => document.querySelector(${JSON.stringify(t.slice(4))})`
      : `() => [...document.querySelectorAll('button,a,[role=button],[role=tab],[role=radio]')].find(e => (e.innerText || '').trim() === ${JSON.stringify(t)} || e.getAttribute('aria-label') === ${JSON.stringify(t)})`;
    s.check(`clicked «${t}»`, await s.clickWhere(pred, t));
    await s.sleep(1200);
  }
  const live = await s.eval(DUMP);

  // The instrument must be able to say NO and YES: a dump against itself differs in nothing; one size changed differs in exactly one text.
  const same = pair(board, board2, own.tol, own.ytol);
  const bent = board.map((r, i) => (i === 0 ? { ...r, size: r.size + 1 } : r));
  const control = pair(board, bent, own.tol, own.ytol);
  s.check('control: a board compared with itself differs in nothing', board.length > 0 && same.diffs.length === 0, `${board.length} texts`);
  s.check('control: one changed size is found, and only that one', control.diffs.length === 1);
  s.check('the live page has texts to compare', live.length > 0, `${live.length} texts`);

  const r = pair(board, live, own.tol, own.ytol);
  console.log(`\n${a.route} at ${s.W}x${s.H}${s.theme ? ' ' + s.theme : ''} against ${a.boardUrl}: ${r.matched} paired, ${r.diffs.length} differ, ${r.boardOnly.length} on the board only, ${r.liveOnly.length} on the screen only`);
  for (const d of r.diffs) console.log(`DIFF  «${d.text}»  ${d.diff.join(' · ')}`);
  for (const b of r.boardOnly) console.log(`BOARD «${b.text}»  ${b.size}/${b.weight} x${b.x} y${b.y} — not on the screen (sample data, or missing?)`);
  for (const l of r.liveOnly) console.log(`LIVE  «${l.text}»  ${l.size}/${l.weight} x${l.x} y${l.y} — not on the board`);
  if (own.json) fs.writeFileSync(own.json, JSON.stringify({ route: a.route, board: a.boardUrl, vp: a.vp, theme: s.theme, tol: own.tol, ytol: own.ytol, ...r }, null, 2));
  s.close();
});
