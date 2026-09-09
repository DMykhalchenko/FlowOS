// #5475 — the public discipline filter's panel shipped 152px wide, narrower than its own option
// rows, so `.dms-rows` overflowed in BOTH axes and 37 disciplines were presented through a 140px
// window. A screenshot shows a small panel; it cannot say WHY, and it cannot distinguish "narrow but
// intentional" from "scrolls sideways". Both halves of this defect are measurements the layout
// engine has already made, so this probe reads them: the panel's own width against the widest row it
// must show, and whether either axis of the row list actually overflows.
//
// The width half is only visible with the panel OPEN, and the trigger is a Blazor Server component —
// a synthetic el.click() is ignored (component-canon §6b's no-JS-interop idiom is a real @onclick),
// so the open goes through clickSelector's real CDP mouse events. Reading .dms-rows before the click
// would measure a node that does not exist yet, which reads as "no overflow" — the wrong pass.
const { connect, setup, nav, evaluate, clickSelector, setDeviceMetrics } = require('./_cdp.js');

const port = Number(process.argv[2] || 9222);
const base = process.argv[3] || 'http://host.containers.internal:5000';
const ROUTE = process.argv[4] || '/practitioners';

// The reported viewports, and the one the floor width is written for: 390px is where a 280px control
// plus the clear button no longer fits on one line, so it also exercises .pd-filter's flex-wrap.
const VIEWPORTS = [[1280, 800], [1440, 900], [390, 844]];

const MEASURE = `(() => {
  const panel = document.querySelector('.dms-panel');
  const rows = document.querySelector('.dms-rows');
  if (!panel || !rows) return JSON.stringify({ error: panel ? 'no .dms-rows' : 'no .dms-panel (did the trigger open?)' });
  const row = rows.querySelector('.dms-row');
  const cs = getComputedStyle(rows);
  return JSON.stringify({
    filterW: Math.round(document.querySelector('.pd-filter')?.getBoundingClientRect().width ?? -1),
    panelW: Math.round(panel.getBoundingClientRect().width),
    rowsClientW: rows.clientWidth, rowsScrollW: rows.scrollWidth,
    rowsClientH: rows.clientHeight, rowsScrollH: rows.scrollHeight,
    overflowX: cs.overflowX, overflowY: cs.overflowY,
    options: rows.querySelectorAll('.dms-row').length,
    rowH: row ? Math.round(row.getBoundingClientRect().height) : -1,
    docScrollW: document.documentElement.scrollWidth,
    docClientW: document.documentElement.clientWidth,
  });
})()`;

(async () => {
  const { send } = await connect(port);
  await setup(send, {});

  let failures = 0;
  for (const [w, h] of VIEWPORTS) {
    await setDeviceMetrics(send, w, h);
    await nav(send, base + ROUTE, 2500);

    // The positive half of every absence claim below: the trigger must be here and must open. If it
    // does not, the measurement never happened and "no horizontal overflow" would pass for that.
    const opened = await clickSelector(send, '.pd-filter .dms-trigger');
    await new Promise(r => setTimeout(r, 400));
    const m = JSON.parse(await evaluate(send, MEASURE));

    if (!opened || m.error) {
      failures++;
      console.log(`FAIL  ${w}x${h}  opened=${opened}  ${m.error ?? ''}`);
      continue;
    }

    // 1. The invariant the issue names: a panel may never be narrower than one of its option rows.
    //    scrollWidth is the width the content actually needs, so this compares the real numbers
    //    rather than a threshold anyone has to keep in sync with the taxonomy.
    const fitsRows = m.rowsScrollW <= m.rowsClientW;
    // 2. One scroll axis. The vertical one is expected (37 options, bounded max-height); the
    //    horizontal one is the defect, and `overflow-x` must be STATED, not computed to auto.
    const oneAxis = m.overflowX === 'hidden' || m.overflowX === 'clip';
    // 3. The page itself must not have gained a horizontal scroll from the wider control (390px).
    const pageFits = m.docScrollW <= m.docClientW;
    // 4. The window is usable: more than a row or two of the taxonomy visible at once.
    const readable = m.options > 0 && m.rowsClientH >= m.rowH * 3;

    const ok = fitsRows && oneAxis && pageFits && readable;
    if (!ok) failures++;
    console.log(
      `${ok ? 'PASS' : 'FAIL'}  ${w}x${h}  .pd-filter=${m.filterW}px  panel=${m.panelW}px  ` +
      `rows w ${m.rowsClientW}→${m.rowsScrollW} h ${m.rowsClientH}→${m.rowsScrollH}  ` +
      `overflow ${m.overflowX}/${m.overflowY}  options=${m.options}  doc ${m.docClientW}→${m.docScrollW}` +
      (ok ? '' : `  [fitsRows=${fitsRows} oneAxis=${oneAxis} pageFits=${pageFits} readable=${readable}]`));
  }

  console.log(failures === 0 ? '\nALL PASS' : `\n${failures} FAILED`);
  process.exit(failures === 0 ? 0 : 2);
})().catch(e => { console.error('FAILED', e); process.exit(1); });
