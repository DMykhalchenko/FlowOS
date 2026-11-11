// SPDX-License-Identifier: Apache-2.0
// The same numbers for a board: serve docs/ui/redesign/canvas (python3 -m http.server 8765) and give the board names. Boards are shot at 1440 and read from the left part, because cdpshot refuses a board at 390 (innerWidth 980).
// Usage: node probe-board-x.js <wsPort> <boardBaseUrl> <BoardName> [<BoardName> ...]
const H = require('./_harness.js');
const Q = `JSON.stringify((() => {
  const root = document.querySelector('[data-sc-name]') || document.body;
  const leaves = [...document.querySelectorAll('body *')].filter(e => e.children.length === 0 && (e.textContent || '').trim().length > 1 && getComputedStyle(e).display !== 'none' && e.tagName !== 'STYLE' && e.tagName !== 'SCRIPT' && e.tagName !== 'TITLE');
  const rs = leaves.map(e => ({ b: e.getBoundingClientRect(), fs: getComputedStyle(e).fontSize, t: e.textContent.trim().slice(0, 22) })).filter(o => o.b.y > 60 && o.b.y < 760 && o.b.x < 390 && o.b.width > 0);
  const h = rs.find(o => parseFloat(o.fs) >= 22) || null;
  return { minX: Math.round(Math.min(...rs.map(o => o.b.x))), maxR: Math.round(Math.max(...rs.map(o => o.b.right))), h: h ? [Math.round(h.b.x), Math.round(h.b.width), h.fs, h.t] : null, n: rs.length };
})())`;
(async () => {
  const a = H.args(['port', 'base', '...names']);
  const s = await H.open({ ...a, vp: '390x844', theme: 'light', public: true });
  for (const n of a.names) {
    await H.nav(s.send, a.base + '/' + n + '.html', 2500);
    console.log('BOARD', n, await s.eval(Q));
  }
  s.ws.close();
})();
