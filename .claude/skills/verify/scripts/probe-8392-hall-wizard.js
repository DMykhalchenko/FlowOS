// SPDX-License-Identifier: Apache-2.0
// #8392 layer 8/8 — the hall wizard's step 5 against the board NewSpaceQuota: no rules on the step, the row «Правила оренди ›», and the real click that leaves for the sheet.
// Usage: node probe-8392-hall-wizard.js <wsPort> <baseUrl> <email> <password> <outDir> <W>x<H> <theme>
const fs = require('fs');
const { connect, setup, nav, sleep, evaluate, clickSelector, fillAndSubmitLogin, setDeviceMetrics, setTheme, captureFullPage } = require('./_cdp');

const [port, base, email, pass, outDir, vp, theme] = process.argv.slice(2);
const [W, H] = vp.split('x').map(Number);

const tag = (send, text) => evaluate(send, `(() => { const b = [...document.querySelectorAll('button')].filter(e => e.offsetParent !== null).find(e => e.innerText.trim() === ${JSON.stringify(text)}); if (!b) return 'none'; b.setAttribute('data-probe', 'k'); return 'ok'; })()`);
const type = async (send, selector, text) => {
  await clickSelector(send, selector);
  await evaluate(send, `document.querySelector(${JSON.stringify(selector)}).select()`);
  await send('Input.insertText', { text });
  await sleep(400);
};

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
  await nav(send, base + '/practitioner/spaces/new-hall');
  await sleep(3500);
  await type(send, "input[name='premises-hall-name']", 'Probe hall');
  await type(send, "input[name='premises-hall-capacity']", '12');
  console.log('next', await tag(send, 'Далі'));
  await clickSelector(send, "button[data-probe='k']");
  await sleep(2500);
  const state = JSON.parse(await evaluate(send, `JSON.stringify({
    path: location.pathname + location.search,
    hours: !!document.querySelector('.phk'), confirm: !!document.querySelector('.premises-confirm'), cancel: !!document.querySelector("input[name='premises-free-cancel']"), freeFor: !!document.querySelector('.op-sheet-trigger--multi'),
    hourPrice: !!document.querySelector("input[name='premises-hour-price']"), evePrice: !!document.querySelector("input[name='premises-evening-price']"),
    row: document.querySelector("button[name='premises-rules']")?.innerText, rowBox: (() => { const r = document.querySelector("button[name='premises-rules']")?.getBoundingClientRect(); return r && { y: Math.round(r.y), h: Math.round(r.height), w: Math.round(r.width) }; })(),
    caption: [...document.querySelectorAll('.premises-step-hint')].map(e => e.innerText) })`));
  console.log('STEP5', JSON.stringify(state));
  fs.writeFileSync(`${outDir}/wizard-step5-${vp}-${theme}.png`, Buffer.from(await captureFullPage(send, W, H), 'base64'));
  await clickSelector(send, "button[name='premises-rules']");
  await sleep(3000);
  console.log('AFTER ROW', JSON.stringify(JSON.parse(await evaluate(send, `JSON.stringify({ path: location.pathname + location.search, sheet: document.querySelector('.hrs-title')?.innerText })`))));
  fs.writeFileSync(`${outDir}/wizard-rules-${vp}-${theme}.png`, Buffer.from(await captureFullPage(send, W, H), 'base64'));
  ws.close();
  process.exit(0);
}
main().catch(e => { console.error('ERR', e.message); process.exit(1); });
