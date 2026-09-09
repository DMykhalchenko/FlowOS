// #5504 — StudioClassesPage's discipline filter (.cls-filter-trigger) opened but never rendered
// visibly: `.cls-filters` set `overflow-x: auto` with no `overflow-y`, which CSS computes to `auto`
// too, clipping the absolutely-positioned `.cls-filter-panel` dropdown to the row's own ~44px
// height. This probe opens the trigger with a real CDP click (the trigger is a Blazor Server
// @onclick — a synthetic el.click() would not fire it) and measures whether the panel's own visible
// box actually escapes `.cls-filters`' clipped box, rather than trusting that the panel node exists.
const { connect, setup, nav, evaluate, clickSelector, setDeviceMetrics } = require('./_cdp.js');

const port = Number(process.argv[2] || 9222);
const base = process.argv[3] || 'http://host.containers.internal:5000';
const ROUTE = process.argv[4] || '/s/demo-flow-kyiv/classes';

const MEASURE = `(() => {
  const filters = document.querySelector('.cls-filters');
  const panel = document.querySelector('.cls-filter-panel');
  if (!filters || !panel) return JSON.stringify({ error: filters ? 'no .cls-filter-panel (did the trigger open?)' : 'no .cls-filters' });
  const fr = filters.getBoundingClientRect();
  const pr = panel.getBoundingClientRect();
  const cs = getComputedStyle(filters);
  return JSON.stringify({
    filtersH: Math.round(fr.height),
    panelH: Math.round(pr.height),
    panelBottom: Math.round(pr.bottom),
    filtersBottom: Math.round(fr.bottom),
    overflowX: cs.overflowX, overflowY: cs.overflowY,
    rows: document.querySelectorAll('.cls-filter-row').length,
  });
})()`;

(async () => {
  const { send } = await connect(port);
  await setup(send, {});
  await setDeviceMetrics(send, 1280, 800);
  await nav(send, base + ROUTE, 2500);

  const opened = await clickSelector(send, '.cls-filter-trigger');
  await new Promise(r => setTimeout(r, 400));
  const m = JSON.parse(await evaluate(send, MEASURE));

  if (!opened || m.error) {
    console.log(`FAIL  opened=${opened}  ${m.error ?? ''}`);
    process.exit(2);
  }

  // The defect: the panel's own rendered box has non-zero height AND extends below the (clipped)
  // filters row's own bottom edge — i.e. it actually escapes, rather than being squashed to the
  // ~44px trigger height its ancestor's computed overflow-y would otherwise clip it to.
  const visiblyExpanded = m.panelH > 20 && m.panelBottom > m.filtersBottom;
  const oneAxisOnly = m.overflowY === 'visible';

  const ok = visiblyExpanded && oneAxisOnly && m.rows > 0;
  console.log(
    `${ok ? 'PASS' : 'FAIL'}  filters h=${m.filtersH} bottom=${m.filtersBottom}  ` +
    `panel h=${m.panelH} bottom=${m.panelBottom}  overflow ${m.overflowX}/${m.overflowY}  rows=${m.rows}` +
    (ok ? '' : `  [visiblyExpanded=${visiblyExpanded} oneAxisOnly=${oneAxisOnly}]`));
  process.exit(ok ? 0 : 2);
})().catch(e => { console.error('FAILED', e); process.exit(1); });
