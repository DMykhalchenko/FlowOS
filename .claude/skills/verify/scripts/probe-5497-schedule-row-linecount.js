// #5497 — the Розклад row's line count used to be purely content-width driven (flex-wrap with no
// breakpoint), so the SAME row rendered 2 lines at 390/480/834px but collapsed to 1 congested line
// at 560-760px, then back to 2 lines once the 2-column grid narrowed the column above ~800px. The
// fix forces .pub-fd-seats onto its own line (flex-basis:100%) so the row is deterministically
// 2-line at every width. This probe measures the live row's rect height across the same width
// sweep the bug report used, and fails if any width in the previously-broken band renders at the
// single-line height instead of the two-line height.
const { connect, setup, nav, evaluate, setDeviceMetrics } = require('./_cdp.js');

const port = Number(process.argv[2] || 9222);
const base = process.argv[3] || 'http://host.containers.internal:5000';
const route = process.argv[4] || '/s/demo-stand';
const WIDTHS = [390, 480, 560, 600, 650, 700, 760, 834, 1440];

(async () => {
  const { send } = await connect(port);
  await setup(send, {});

  let heights = [];
  let failures = 0;

  for (const w of WIDTHS) {
    await setDeviceMetrics(send, w, 900);
    await nav(send, base + route, 2000);

    const rowCount = await evaluate(send, "document.querySelectorAll('.pub-fd-row').length");
    if (Number(rowCount) === 0) {
      console.log(`${w}px  ✗ NO .pub-fd-row rendered on this route — needs a studio with an open schedule`);
      failures++;
      continue;
    }

    const rect = await evaluate(send, "(() => { const r = document.querySelector('.pub-fd-row').getBoundingClientRect(); return JSON.stringify({ h: Math.round(r.height) }); })()");
    const { h } = JSON.parse(rect);
    heights.push({ w, h });
    console.log(`${w}px  row height=${h}px`);
  }

  if (heights.length === 0) {
    console.log('\nFAIL (0) — no measurements taken');
    process.exit(1);
  }

  // Every width must agree on the SAME height now — that is the whole claim (deterministic, not
  // content-width-driven). A tolerance of a couple px covers subpixel rounding across widths.
  const base_h = heights[0].h;
  for (const { w, h } of heights) {
    if (Math.abs(h - base_h) > 4) {
      console.log(`  ✗ ${w}px height (${h}px) diverges from ${heights[0].w}px height (${base_h}px) — line count is still width-dependent`);
      failures++;
    }
  }

  console.log(failures === 0 ? `\nPASS — row height constant (~${base_h}px) across ${heights[0].w}-${heights[heights.length - 1].w}px` : `\nFAIL (${failures})`);
  process.exit(failures === 0 ? 0 : 2);
})().catch(e => { console.error(e); process.exit(1); });
