// SPDX-License-Identifier: Apache-2.0
// #7431 S6d — the STUDIO's answer to a teacher's request, REAL clicks: «Потребує дії» → the «Підтвердити» row → the sheet (who asks, the class, the hall and its state) → «Підтвердити» (or «Відхилити»).
// Usage: node probe-7431-studio-answer.js <wsPort> <baseUrl> <email> <password> <outDir> <confirm|decline> [WxH]
const fs = require('fs');
const { connect, setup, nav, sleep, evaluate, fillAndSubmitLogin, setDeviceMetrics, clickSelector } = require('./_cdp');
const [port, base, email, pass, outDir, answer, vp = '390x844'] = process.argv.slice(2);
const [W, H] = vp.split('x').map(Number);

async function clickWhere(send, predicateSrc, label) {
  await evaluate(send, `document.querySelectorAll('[data-probe]').forEach(e => e.removeAttribute('data-probe'))`);
  const found = await evaluate(send, `(() => { const el = (${predicateSrc})(); if (!el) return ''; el.setAttribute('data-probe', '1'); el.scrollIntoView({ block: 'center' }); return 'ok'; })()`);
  if (!found) { console.log('NO-ELEMENT', label); return false; }
  await clickSelector(send, '[data-probe="1"]');
  await sleep(1500);
  return true;
}

async function main() {
  fs.mkdirSync(outDir, { recursive: true });
  const { ws, send } = await connect(port);
  await setup(send);
  await nav(send, base + '/me/feed'); await sleep(1500);
  await fillAndSubmitLogin(send, email, pass); await sleep(3500);
  await setDeviceMetrics(send, W, H, { mobile: true });
  await nav(send, base + '/me/feed'); await sleep(3500);
  const shot = async (n) => { const r = await send('Page.captureScreenshot', { format: 'png' }); fs.writeFileSync(`${outDir}/${n}-${vp}.png`, Buffer.from(r.data, 'base64')); console.log('captured', n); };
  console.log('needs-action rows:', await evaluate(send, `[...document.querySelectorAll('.na-row')].map(r => r.getAttribute('data-action-type') + ': ' + r.innerText.replace(/\\n/g,' | ')).join(' || ')`));
  await shot('needs-action');
  await clickWhere(send, `() => document.querySelector('.na-row[data-action-type="SlotHostingRequest"]')`, 'the request row');
  console.log('sheet:', await evaluate(send, `(document.querySelector('.hrs')||{}).innerText?.replace(/\\n/g,' | ')`));
  console.log('dock keys:', await evaluate(send, `[...document.querySelectorAll('.dock-wrap button')].map(b => b.textContent.trim() + (b.disabled ? ' (disabled)' : '')).join(' | ')`));
  await shot('sheet');
  const key = answer === 'decline' ? 'Відхилити' : 'Підтвердити';
  await clickWhere(send, `() => [...document.querySelectorAll('.dock-wrap button')].find(b => b.textContent.trim() === ${JSON.stringify(key)})`, key);
  await sleep(1500);
  console.log('after:', await evaluate(send, `[...document.querySelectorAll('.na-row')].map(r => r.getAttribute('data-action-type')).join(',') || '(no rows)'`), '| sheet open:', await evaluate(send, `!!document.querySelector('.hrs')`));
  await shot('after');
  ws.close(); process.exit(0);
}
main().catch(e => { console.error('ERR', e.message); process.exit(1); });
