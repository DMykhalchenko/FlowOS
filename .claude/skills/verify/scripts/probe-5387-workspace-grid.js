// One-off probe for #5387 — the workspace grid is bottom-anchored and filled bottom-up.
// A screenshot alone cannot settle this: an empty grid and a grid hidden behind the cookie
// sheet look identical, and "the bottom row does not move between facets" is a claim about
// two numbers, not about pixels. So measure geometry, per facet, and print it.
const { connect, setup, nav, sleep, evaluate, clickSelector, fillAndSubmitLogin, passDisciplinesGate } = require('./_cdp.js');

const READ = `(() => {
  const grid = document.querySelector('.ws-grid');
  const tiles = [...document.querySelectorAll('.ws-tile')];
  const rect = e => { if (!e) return null; const b = e.getBoundingClientRect();
    return { top: Math.round(b.top), bottom: Math.round(b.bottom), left: Math.round(b.left), width: Math.round(b.width) }; };
  const label = t => t ? t.textContent.trim() : null;
  // rows keyed by rounded y, so "which tile is in the bottom row" is answered by the DOM
  const rows = {};
  for (const t of tiles) { const y = Math.round(t.getBoundingClientRect().top); (rows[y] ||= []).push(label(t)); }
  const ys = Object.keys(rows).map(Number).sort((a, b) => a - b);
  return JSON.stringify({
    url: location.pathname,
    tiles: tiles.length,
    cols: grid ? getComputedStyle(grid).getPropertyValue('--ws-cols').trim() : null,
    wrap: grid ? getComputedStyle(grid).flexWrap : null,
    gridRect: rect(grid),
    viewportH: innerHeight,
    gapFromBottom: grid ? Math.round(innerHeight - grid.getBoundingClientRect().bottom) : null,
    topRow: ys.length ? rows[ys[0]] : null,
    bottomRow: ys.length ? rows[ys[ys.length - 1]] : null,
    firstTileInDom: label(tiles[0]),
  });
})()`;

async function read(send, base, tag) {
  await nav(send, `${base}/me/workspace`, 2200);
  const v = JSON.parse(await evaluate(send, READ));
  console.log(`${tag}  tiles=${v.tiles} cols=${v.cols} gridH=${v.gridRect ? v.gridRect.bottom - v.gridRect.top : '—'} gapFromBottom=${v.gapFromBottom}`);
  console.log(`         bottom row: ${JSON.stringify(v.bottomRow)}`);
  return v;
}

async function main() {
  const port = process.argv[2] || 9222;
  const base = process.argv[3] || 'http://host.containers.internal:5000';
  const { send } = await connect(port);
  await setup(send);
  // ONE viewport throughout: .flow-content's own bottom padding differs by 8px across the 760px
  // breakpoint (--space-6 vs --space-4), so comparing across widths measures the SHELL, not the grid.
  await send('Emulation.setDeviceMetricsOverride', { width: 390, height: 844, deviceScaleFactor: 1, mobile: true });

  await nav(send, `${base}/account/sign-in`, 2500);
  await fillAndSubmitLogin(send, 's7.host@demo.flowos.ua', 'Demo!S7#2026');
  await sleep(1200);
  await passDisciplinesGate(send).catch(() => {});

  const asStudent = await read(send, base, 'facet:default (student)');

  // Switch facet with REAL CDP clicks — a held facet is only active after an explicit switch
  // (MainLayout reads a stored FacetPreference and otherwise falls back to held[0] = Student).
  const opened = await clickSelector(send, '.fam-trigger');
  await sleep(700);
  const options = await evaluate(send, `JSON.stringify([...document.querySelectorAll('button.fam-item[role="menuitem"]')].map(b => b.textContent.trim()))`);
  console.log(`\naccount menu opened=${opened} facet options=${options}`);
  const switched = await clickSelector(send, 'button.fam-item[role="menuitem"]');
  console.log(`facet switch clicked=${switched}`);
  await sleep(2500);
  const other = await read(send, base, 'facet:switched      ');

  if (asStudent.gapFromBottom == null || other.gapFromBottom == null) {
    console.log('\nVERDICT: INCONCLUSIVE — a grid did not render'); process.exit(2);
  }
  if (asStudent.tiles === other.tiles) {
    console.log(`\nVERDICT: INCONCLUSIVE — both facets rendered ${asStudent.tiles} tiles, so the two`);
    console.log('measurements are the same measurement twice and cannot disconfirm anything.');
    process.exit(2);
  }
  const delta = Math.abs(asStudent.gapFromBottom - other.gapFromBottom);
  console.log(`\ntiles ${asStudent.tiles} vs ${other.tiles} (grid height ${asStudent.gridRect.bottom - asStudent.gridRect.top} vs ${other.gridRect.bottom - other.gridRect.top})`);
  console.log(`bottom gap ${asStudent.gapFromBottom} vs ${other.gapFromBottom}  delta=${delta}px`);
  console.log(delta <= 2 ? 'VERDICT: PASS — the grid grows upward; its bottom edge does not move between facets'
                         : 'VERDICT: FAIL — the bottom edge moves between facets');
  process.exit(delta <= 2 ? 0 : 1);
}
main().catch(e => { console.error('ERR', e.message); process.exit(1); });
