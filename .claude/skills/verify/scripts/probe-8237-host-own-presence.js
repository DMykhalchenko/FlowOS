// SPDX-License-Identifier: Apache-2.0
// #8237 — the host's OWN pending part on the conduct roster, REAL clicks: «Провести» → the roster's host row → «Присутність» → «Завершити». Before the fix the host row had no buttons and
// «Завершити» answered «Не всі учасники підтверджені.». Usage: node probe-8237-host-own-presence.js <wsPort> <baseUrl> <email> <password> <outDir> <slotId>
const fs = require('fs');
const { connect, setup, nav, sleep, evaluate, fillAndSubmitLogin, setDeviceMetrics, clickSelector } = require('./_cdp');
const [port, base, email, pass, outDir, slotId] = process.argv.slice(2);

async function clickWhere(send, predicateSrc, label) {
  await evaluate(send, `document.querySelectorAll('[data-probe]').forEach(e => e.removeAttribute('data-probe'))`);
  const found = await evaluate(send, `(() => { const el = (${predicateSrc})(); if (!el) return ''; el.setAttribute('data-probe', '1'); el.scrollIntoView({ block: 'center' }); return 'ok'; })()`);
  if (!found) { console.log('NO-ELEMENT', label); return false; }
  await clickSelector(send, '[data-probe="1"]');
  await sleep(1200);
  return true;
}
const byText = (sel, text) => `() => [...document.querySelectorAll(${JSON.stringify(sel)})].find(b => b.textContent.trim() === ${JSON.stringify(text)})`;

async function main() {
  fs.mkdirSync(outDir, { recursive: true });
  const { ws, send } = await connect(port);
  await setup(send);
  await nav(send, base + '/me/feed'); await sleep(1500);
  await fillAndSubmitLogin(send, email, pass); await sleep(3500);
  await setDeviceMetrics(send, 390, 844, { mobile: true });
  await nav(send, base + '/me/event/' + slotId); await sleep(3000);
  await clickWhere(send, byText('.dock-wrap button', 'Провести'), 'Провести');
  console.log('roster rows:', await evaluate(send, `[...document.querySelectorAll('.ev-roster-row')].map(r => r.innerText.replace(/\\n/g,' | ')).join(' || ')`));
  const shot = async (n) => { const r = await send('Page.captureScreenshot', { format: 'png' }); fs.writeFileSync(`${outDir}/${n}.png`, Buffer.from(r.data, 'base64')); console.log('captured', n); };
  await shot('roster-before');
  await clickWhere(send, byText('.ev-roster-btn--present', 'Присутність'), 'Присутність (own row)');
  console.log('roster after:', await evaluate(send, `[...document.querySelectorAll('.ev-roster-row')].map(r => r.innerText.replace(/\\n/g,' | ')).join(' || ')`));
  await clickWhere(send, byText('.dock-wrap button', 'Завершити'), 'Завершити');
  console.log('notice:', await evaluate(send, `(document.querySelector('.ev-notice, [role="status"], .flow-notice')||{}).innerText || document.body.innerText.includes('Не всі учасники підтверджені')`));
  await shot('roster-after');
  ws.close(); process.exit(0);
}
main().catch(e => { console.error('ERR', e.message); process.exit(1); });
