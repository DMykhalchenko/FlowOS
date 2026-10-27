// SPDX-License-Identifier: Apache-2.0
// #8392 slice 2 — /practitioner/venues against the boards Venues (390) and DeskVenues (1440): computed styles of the eyebrow, title block, «Додати», a row and its keys; shoots the route.
// Usage: node probe-8392-venues.js <wsPort> <baseUrl> <email> <password> <outDir> <W>x<H> <theme>
const fs = require('fs');
const { connect, setup, nav, sleep, evaluate, fillAndSubmitLogin, setDeviceMetrics, setTheme, captureFullPage } = require('./_cdp');

const [port, base, email, pass, outDir, vp, theme] = process.argv.slice(2);
const [W, H] = vp.split('x').map(Number);

const MEASURE = `JSON.stringify((() => {
  const q = s => document.querySelector(s);
  const box = e => { if (!e) return null; const r = e.getBoundingClientRect(); return { x: Math.round(r.x), y: Math.round(r.y), w: Math.round(r.width), h: Math.round(r.height) }; };
  const st = (e, props) => { if (!e) return null; const c = getComputedStyle(e); const o = {}; for (const p of props) o[p] = c[p]; return o; };
  const rows = [...document.querySelectorAll('.ven-card')];
  const first = rows[0];
  return {
    path: location.pathname,
    cards: rows.length,
    shell: { box: box(q('.ven-shell')), ...st(q('.ven-shell'), ['paddingLeft', 'paddingTop', 'maxWidth']) },
    eyebrow: { box: box(q('.ven-eyebrow')), ...st(q('.ven-eyebrow'), ['fontSize', 'fontWeight', 'letterSpacing', 'textTransform', 'color']) },
    title: { box: box(q('.ven-title')), ...st(q('.ven-title'), ['fontFamily', 'fontSize', 'fontWeight', 'lineHeight']) },
    sub: { box: box(q('.ven-sub')), ...st(q('.ven-sub'), ['fontSize', 'marginTop', 'color']) },
    add: { box: box(q('.ven-add')), ...st(q('.ven-add'), ['height', 'borderRadius', 'fontSize', 'fontWeight', 'borderTopWidth', 'color', 'backgroundColor']) },
    list: { box: box(q('.ven-list')), ...st(q('.ven-list'), ['display', 'gridTemplateColumns', 'marginTop', 'columnGap']) },
    card: first && { box: box(first), ...st(first, ['display', 'paddingTop', 'borderBottomWidth', 'borderTopWidth', 'borderRadius', 'backgroundColor']) },
    photo: first && { box: box(first.querySelector('.ven-card-photo')), ...st(first.querySelector('.ven-card-photo'), ['borderRadius']) },
    name: first && st(first.querySelector('.ven-card-name'), ['fontSize', 'fontWeight']),
    cap: first && { text: first.querySelector('.ven-card-cap').textContent, ...st(first.querySelector('.ven-card-cap'), ['fontSize']) },
    eq: first && st(first.querySelector('.ven-card-eq'), ['fontSize']),
    keys: first && [...first.querySelectorAll('.ven-card-btn')].map(b => ({ box: box(b), radius: getComputedStyle(b).borderRadius })),
    empty: box(q('.ven-empty')),
  };
})())`;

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
  console.log(JSON.stringify(JSON.parse(await evaluate(send, MEASURE)), null, 1));
  const out = `${outDir}/venues-${vp}-${theme}.png`;
  fs.writeFileSync(out, Buffer.from(await captureFullPage(send, W, H), 'base64'));
  console.log('captured', out);
  ws.close();
  process.exit(0);
}
main().catch(e => { console.error('ERR', e.message); process.exit(1); });
