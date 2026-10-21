// SPDX-License-Identifier: Apache-2.0
// #7431 — shoots the wizard's two choice sheets (organiser on step 1, «Хто веде» on step 4) for comparison with boards EventOrg / EventTeach.
// Usage: node probe-7431-choice-sheets.js <wsPort> <baseUrl> <email> <password> <outDir> <W>x<H> <light|dark>
const fs = require('fs');
const { connect, setup, nav, sleep, evaluate, fillAndSubmitLogin, setDeviceMetrics, setTheme, clickSelector } = require('./_cdp');
const [port, base, email, pass, outDir, vp, theme] = process.argv.slice(2);
const [W, H] = vp.split('x').map(Number);

async function shot(send, name) {
  const r = await send('Page.captureScreenshot', { format: 'png' });
  const f = `${outDir}/${name}-${theme}-${vp}.png`;
  fs.writeFileSync(f, Buffer.from(r.data, 'base64'));
  console.log('captured', f);
}
const click = (send, expr) => evaluate(send, `(() => { const e = ${expr}; if (!e) return 'MISSING'; e.click(); return 'ok'; })()`);

async function main() {
  fs.mkdirSync(outDir, { recursive: true });
  const { ws, send } = await connect(port);
  await setup(send);
  const readTheme = await setTheme(send, base, theme);
  await nav(send, base + '/me/feed'); await sleep(1500);
  await fillAndSubmitLogin(send, email, pass); await sleep(3500);
  await setDeviceMetrics(send, W, H, { mobile: true });

  await nav(send, base + '/admin/schedule/new?date=2026-10-24'); await sleep(2500);
  if ((JSON.parse(await readTheme())).documentElement !== theme) { console.error('ERR theme'); process.exit(1); }
  console.log('organiser row:', await evaluate(send, `(() => { const r = document.querySelector('.wzr-row'); return r ? r.innerText.replace(/\\n/g,' | ') : 'MISSING'; })()`));
  await shot(send, 'org-row');
  await clickSelector(send, '.wzr-row'); await sleep(1200);
  console.log('organiser sheet items:', await evaluate(send, `[...document.querySelectorAll('.wzc-item')].map(i => i.innerText.replace(/\\n/g,' | ')).join(' || ')`));
  await shot(send, 'org-sheet');

  // step 4: reload, name + discipline, Next x3
  await nav(send, base + '/admin/schedule/new?date=2026-10-24'); await sleep(2500);
  await evaluate(send, `(() => { const i = document.querySelector('input[name="wzt-title"]'); i.value='Board check'; i.dispatchEvent(new Event('input',{bubbles:true})); i.dispatchEvent(new Event('change',{bubbles:true})); })()`);
  await click(send, `[...document.querySelectorAll('.op-sheet-trigger')].find(b => b.textContent.includes('Оберіть дисципліну'))`); await sleep(900);
  await click(send, `[...document.querySelectorAll('.op-pop-opt')].find(e => e.textContent.trim()==='Віньяса')`); await sleep(700);
  for (let i = 0; i < 3; i++) { await click(send, `[...document.querySelectorAll('button')].filter(b => (b.getAttribute('aria-label')||b.textContent.trim())==='Далі').pop()`); await sleep(900); }
  console.log('step title:', await evaluate(send, `document.querySelector('.wiz')?.innerText.slice(0,40).replace(/\\n/g,' | ')`));
  await shot(send, 'lead-row');
  await clickSelector(send, '.wzr-row'); await sleep(1200);
  console.log('leader sheet items:', await evaluate(send, `[...document.querySelectorAll('.wzc-item')].map(i => i.innerText.replace(/\\n/g,' | ')).join(' || ')`));
  await shot(send, 'lead-sheet');
  ws.close(); process.exit(0);
}
main().catch(e => { console.error('ERR', e.message); process.exit(1); });
