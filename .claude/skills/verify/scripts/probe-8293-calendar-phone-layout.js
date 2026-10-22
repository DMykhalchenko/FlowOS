// SPDX-License-Identifier: Apache-2.0
// The phone «Календар» laid out from the screen's own height, not the board's (D13-S2, owner 2026-10-22, #8293). For each size, in the month and in the week, prints the boxes and ASSERTS:
//   · the «+ Заняття…» button (and the whole empty block) ends above the dock's top edge;
//   · the empty-state text ends before the filter button's left edge;
//   · the centre of the active tab's border equals the centre of its label (±2px);
//   · no day header over an empty day (month), and the empty block sits in the space under the grid / strip.
// The page must show an EMPTY month day and an EMPTY week: sign in as an account with no classes this week (the demo `s7.host@demo.flowos.ua`). Exit code 1 on any failed assertion.
// Usage: node probe-8293-calendar-phone-layout.js <wsPort> <baseUrl> <email> <password> <W>x<H>[,<W>x<H>...]
const { connect, setup, nav, sleep, evaluate, clickSelector, fillAndSubmitLogin, isDisciplinesGateActive, passDisciplinesGate, setDeviceMetrics } = require('./_cdp');

const [port, base, email, pass, sizes] = process.argv.slice(2);

// The page may scroll (a short screen, a month of six rows): the check is about the END of the content, so it is scrolled to the end first — the reserve under it is what keeps it above the dock.
const MEASURE = `(() => {
  const sc = document.querySelector('.flow-content'); if (sc) sc.scrollTop = sc.scrollHeight;
  const vis = s => [...document.querySelectorAll(s)].find(e => e.offsetParent !== null || getComputedStyle(e).position === 'fixed');
  const box = e => { if (!e) return null; const b = e.getBoundingClientRect(); return { l: b.left, t: b.top, r: b.right, b: b.bottom }; };
  const on = vis('.fcal-toolbar .seg-item.seg-on');
  let tab = null;
  if (on) {
    const rg = document.createRange(); rg.selectNodeContents(on); const lb = rg.getBoundingClientRect(); const b = on.getBoundingClientRect();
    tab = { labelCx: (lb.left + lb.right) / 2, borderCx: (b.left + b.right) / 2, border: getComputedStyle(on).borderBottomWidth };
  }
  const st = vis('.fcal-pstate--day, .fcal-pstate--week');
  const text = st ? [...st.querySelectorAll('.fcal-pstate-title, .fcal-pstate-sub')].map(box) : [];
  const grid = vis('.fcal-grid') || vis('.fcal-wstrip');
  return JSON.stringify({
    state: box(st), text, btn: box(st && st.querySelector('.fcal-pstate-btn')), dock: box(vis('.dock-wrap')), fab: box(vis('.ff-fab')), above: box(grid),
    dayHeader: !!vis('.fcal-byday-hdr'), tab,
  });
})()`;

async function main() {
  const { ws, send } = await connect(port);
  await setup(send);
  await nav(send, base + '/me/feed');
  await sleep(1500);
  await fillAndSubmitLogin(send, email, pass);
  await sleep(3500);
  if (await isDisciplinesGateActive(send)) await passDisciplinesGate(send);

  let failed = 0;
  const check = (ok, what) => { if (!ok) failed++; console.log(`  ${ok ? 'ok  ' : 'FAIL'} ${what}`); };

  for (const sz of sizes.split(',')) {
    const [W, H] = sz.split('x').map(Number);
    await setDeviceMetrics(send, W, H, { mobile: true });
    for (const view of ['month', 'week']) {
      await nav(send, base + '/calendar');
      await sleep(2500);
      if (view === 'week') { await clickSelector(send, '.fcal-seg button', 0); await sleep(2000); }
      const m = JSON.parse(await evaluate(send, MEASURE));
      console.log(`${sz} ${view}`);
      // The positive halves first: the things the negatives below are about are actually on the page.
      check(!!m.state && !!m.dock && !!m.fab && !!m.tab, 'an empty block, the dock, the filter button and the active tab are all measurable');
      if (!m.state || !m.dock || !m.fab || !m.tab) continue;
      const lastBottom = Math.max(m.state.b, m.btn ? m.btn.b : 0);
      check(lastBottom < m.dock.t, `the block ends above the dock (${Math.round(lastBottom)} < ${Math.round(m.dock.t)})`);
      check(m.text.every(t => t.r < m.fab.l), `the text ends before the filter button (${Math.round(Math.max(...m.text.map(t => t.r)))} < ${Math.round(m.fab.l)})`);
      check(Math.abs(m.tab.labelCx - m.tab.borderCx) <= 2, `the tab border's centre is its label's (${m.tab.borderCx.toFixed(1)} vs ${m.tab.labelCx.toFixed(1)}, border ${m.tab.border})`);
      check(m.state.t >= m.above.b - 1, `the block sits under the ${view === 'month' ? 'grid' : 'strip'} (${Math.round(m.state.t)} >= ${Math.round(m.above.b)})`);
      if (view === 'month') check(!m.dayHeader, 'no day header over the empty day');
    }
  }
  ws.close();
  process.exit(failed ? 1 : 0);
}
main().catch(e => { console.error('ERR', e.message); process.exit(1); });
