// SPDX-License-Identifier: Apache-2.0
// #5169 — does a long, unbreakable AssistRow title stay inside its own box?
//
// A bUnit test computes no layout, so only a live viewport answers this. The probe measures the
// SHIPPED CSS on a REAL rendered AssistRow, and it measures both ways: it first restores the
// pre-fix state on the same node (white-space:normal; overflow:visible; text-overflow:clip) and
// asserts the title DOES escape its box there. An instrument that has not been made to say NO is
// not evidence — without that half, "no overflow" passes for a selector that never matched.
//
// Usage: node probe-5169-assistrow-title.js <cdpPort> <baseUrl> <email> <password> [route]
const { connect, setup, nav, evaluate, sleep, fillAndSubmitLogin, passDisciplinesGate,
        isDisciplinesGateActive, setDeviceMetrics } = require('./_cdp.js');

const [, , port, base, email, password, routeArg] = process.argv;
const ROUTE = routeArg || '/me/settings?active=followers';
// Long enough that it CANNOT fit the body column at 390px even beside a narrow trailing control —
// a realistic address that merely fits proves nothing (measured: 254px title, 358px trailing edge).
const LONG = 'stand.host.very.long.local.part@demo.subdomain.flowos.ua';

const measure = `
  (() => {
    const row = window.__asrRow;
    if (!row) return { found: false };
    const t = row.querySelector('.asr-title');
    const trailing = row && row.querySelector('.asr-trailing');
    const cs = getComputedStyle(t);
    const tr = t.getBoundingClientRect();
    const gr = trailing ? trailing.getBoundingClientRect() : null;
    return {
      found: true,
      text: t.textContent.trim(),
      whiteSpace: cs.whiteSpace, overflow: cs.overflow, textOverflow: cs.textOverflow,
      scrollWidth: t.scrollWidth, clientWidth: t.clientWidth,
      escapesOwnBox: t.scrollWidth > t.clientWidth + 1,
      titleRight: Math.round(tr.right), trailingLeft: gr ? Math.round(gr.left) : null,
      // The BOX never moves — .asr-title's right edge is 344 in both states — so a box-rect overlap
      // test is structurally incapable of saying NO here, and reporting it as a pass would be the
      // "instrument that cannot fail" trap. What differs is what gets PAINTED past that edge, which
      // only pixels can see: hence the two cropped captures below, and the byte comparison of them.
      overlapsTrailingBoxes: gr ? tr.right > gr.left + 1 : null,
      rowHeight: row ? Math.round(row.getBoundingClientRect().height) : null,
    };
  })()`;

// The row's own pixels — the only instrument that can see paint escaping a box whose rect never moves.
async function shootRow(cdp) {
  const box = await evaluate(cdp, `
    (() => { const r = window.__asrRow.getBoundingClientRect();
             return JSON.stringify({x:Math.floor(r.x),y:Math.floor(r.y),
                                    w:Math.ceil(r.width),h:Math.ceil(r.height)}); })()`);
  const b = JSON.parse(box);
  const res = await cdp('Page.captureScreenshot',
    { format: 'png', clip: { x: b.x, y: b.y, width: b.w, height: b.h, scale: 2 } });
  return res.data;
}

(async () => {
  const { send: cdp } = await connect(port);
  await setup(cdp);
  await setDeviceMetrics(cdp, 390, 844);

  await nav(cdp, `${base}/account/sign-in`);
  await fillAndSubmitLogin(cdp, email, password);
  await sleep(1500);
  if (await isDisciplinesGateActive(cdp)) await passDisciplinesGate(cdp);

  await nav(cdp, `${base}${ROUTE}`);
  await sleep(1500);

  // The defect is "the title runs UNDER the trailing control", so measure a row that HAS one —
  // a row whose trailing slot is empty cannot show the symptom at all.
  const rows = await evaluate(cdp, `
    (() => {
      const all = [...document.querySelectorAll('.asr')];
      window.__asrRow = all.find(r => { const g = r.querySelector('.asr-trailing');
                                        return g && g.getBoundingClientRect().width > 40; }) || all[0];
      return all.length;
    })()`);
  console.log(`AssistRows on ${ROUTE}: ${rows}`);
  if (!rows) { console.log('NO ROW — nothing measured. Pick a route that renders an AssistRow.'); process.exit(2); }

  // Force the hard case: a long, space-free title in a real row.
  await evaluate(cdp, `
    (() => { window.__asrRow.querySelector('.asr-title').textContent = ${JSON.stringify(LONG)};
             return true; })()`);
  await sleep(300);

  // CONTROL first — put the node back to its pre-#5169 styling and confirm it overflows.
  await evaluate(cdp, `
    (() => { const t = window.__asrRow.querySelector('.asr-title');
             t.style.whiteSpace='normal'; t.style.overflow='visible'; t.style.textOverflow='clip';
             return true; })()`);
  await sleep(200);
  const before = await evaluate(cdp, measure);
  console.log('CONTROL (pre-fix styling forced back on):', JSON.stringify(before, null, 2));
  const pngBefore = await shootRow(cdp);

  // Then the shipped rule, by removing the override.
  await evaluate(cdp, `
    (() => { const t = window.__asrRow.querySelector('.asr-title');
             t.style.whiteSpace=''; t.style.overflow=''; t.style.textOverflow=''; return true; })()`);
  await sleep(200);
  const after = await evaluate(cdp, measure);
  console.log('SHIPPED CSS:', JSON.stringify(after, null, 2));
  const pngAfter = await shootRow(cdp);

  require('fs').writeFileSync('.tmp/5169-control-overflowing.png', Buffer.from(pngBefore, 'base64'));
  require('fs').writeFileSync('.tmp/5169-shipped-clipped.png', Buffer.from(pngAfter, 'base64'));
  console.log(`\npixels differ between the two states: ${pngBefore !== pngAfter}`);
  console.log('wrote .tmp/5169-control-overflowing.png and .tmp/5169-shipped-clipped.png');

  const controlFailed = !before.escapesOwnBox;
  const fixHolds = after.whiteSpace === 'nowrap' && after.overflow === 'hidden'
                   && after.textOverflow === 'ellipsis';
  console.log(`\ncontrol could say NO: ${!controlFailed}`);
  console.log(`fix holds:           ${fixHolds}`);
  process.exit(controlFailed || !fixHolds ? 2 : 0);
})().catch(e => { console.error(e); process.exit(1); });
