// SPDX-License-Identifier: Apache-2.0
// Doubled-gutter sweep (#8226): for each route prints the left edge and width of the main content, the first heading (x, width, font size), the right edge and whether the page overflows sideways. Run it at 390 and compare the numbers with `probe-board-x.js` for the board.
// Usage: node sweep-gutters.js <wsPort> <baseUrl> <email> <password> <routes.json>   (env VP=390x844 by default; SW_EMAIL / SW_PASS override the account)
const fs = require('fs');
const H = require('./_harness.js');

const Q = `JSON.stringify((() => {
  const main = document.querySelector('main.flow-content, main, .flow-content') || document.body;
  const vis = e => { const b = e.getBoundingClientRect(); const c = getComputedStyle(e); return b.width > 0 && b.height > 0 && c.visibility !== 'hidden' && c.display !== 'none'; };
  const leaves = [...main.querySelectorAll('*')].filter(e => e.children.length === 0 && (e.textContent || '').trim().length > 1 && vis(e));
  const rects = leaves.map(e => e.getBoundingClientRect()).filter(b => b.y < 844 + 400);
  const h = main.querySelector('h1, h2, .page-title, [class*=title]');
  const hb = h && vis(h) ? h.getBoundingClientRect() : null;
  const minX = rects.length ? Math.round(Math.min(...rects.map(b => b.x))) : null;
  const maxR = rects.length ? Math.round(Math.max(...rects.map(b => b.right))) : null;
  return { path: location.pathname, h: hb ? [Math.round(hb.x), Math.round(hb.width), getComputedStyle(h).fontSize] : null, minX, maxR, over: document.documentElement.scrollWidth > innerWidth + 1, n: rects.length };
})())`;

(async () => {
  const a = H.args(['port', 'base', 'file']);
  const routes = JSON.parse(fs.readFileSync(a.file, 'utf8'));
  const s = await H.open({ ...a, email: process.env.SW_EMAIL || a.email, pass: process.env.SW_PASS || a.pass, vp: process.env.VP || '390x844', theme: 'light' });
  for (const r of routes) {
    try {
      await H.nav(s.send, a.base + r, 3500);
      const v = JSON.parse(await s.eval(Q));
      console.log('ROW', r, JSON.stringify(v));
    } catch (e) {
      console.log('ROW', r, 'ERR', String(e.message).slice(0, 80));
    }
  }
  s.ws.close();
})();
