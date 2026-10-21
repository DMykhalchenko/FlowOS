// SPDX-License-Identifier: Apache-2.0
// The dock holds at most three keys (owner 2026-10-21): the host's future class shows «Назад · <key> · Ще», and «Ще» opens the sheet with the rest. REAL clicks.
// Usage: node probe-dock-more.js <wsPort> <baseUrl> <email> <password> <outDir> <slotId> [WxH]
const fs = require('fs');
const { connect, setup, nav, sleep, evaluate, fillAndSubmitLogin, setDeviceMetrics, clickSelector } = require('./_cdp');
const [port, base, email, pass, outDir, slotId, vp = '390x844'] = process.argv.slice(2);
const [W, H] = vp.split('x').map(Number);
async function clickWhere(send, predicateSrc, label) {
  await evaluate(send, `document.querySelectorAll('[data-probe]').forEach(e => e.removeAttribute('data-probe'))`);
  const found = await evaluate(send, `(() => { const el = (${predicateSrc})(); if (!el) return ''; el.setAttribute('data-probe', '1'); el.scrollIntoView({ block: 'center' }); return 'ok'; })()`);
  if (!found) { console.log('NO-ELEMENT', label); return false; }
  await clickSelector(send, '[data-probe="1"]'); await sleep(1200); return true;
}
const dock = `[...document.querySelectorAll('.dock-wrap button')].map(b => b.textContent.trim()).join(' | ')`;
async function main() {
  fs.mkdirSync(outDir, { recursive: true });
  const { ws, send } = await connect(port);
  await setup(send);
  await nav(send, base + '/me/feed'); await sleep(1500);
  await fillAndSubmitLogin(send, email, pass); await sleep(3500);
  await setDeviceMetrics(send, W, H, { mobile: true });
  await nav(send, base + '/me/feed'); await sleep(2500);
  // the host facet: the role chip of the header, then the space owner's option
  await clickWhere(send, `() => document.querySelector('.flow-header button[aria-haspopup], .flow-header .role-chip, .flow-header [class*="facet"] button')`, 'the role chip');
  await clickWhere(send, `() => [...document.querySelectorAll('[role="menuitem"], [role="option"], .facet-opt, li button')].find(e => /Власник/.test(e.textContent))`, 'the owner option');
  await nav(send, base + '/me/event/' + slotId); await sleep(3500);
  const shot = async (n) => { const r = await send('Page.captureScreenshot', { format: 'png' }); fs.writeFileSync(`${outDir}/${n}-${vp}.png`, Buffer.from(r.data, 'base64')); console.log('captured', n); };
  console.log('dock:', await evaluate(send, dock));
  console.log('pill scrolls sideways:', await evaluate(send, `(() => { const d = document.querySelector('.dock'); return d ? d.scrollWidth > d.clientWidth + 1 : 'no .dock'; })()`));
  await shot('dock');
  await clickWhere(send, `() => [...document.querySelectorAll('.dock-wrap button')].find(b => b.textContent.trim() === 'Ще')`, 'Ще');
  console.log('sheet:', await evaluate(send, `[...document.querySelectorAll('.dms-key')].map(b => b.textContent.trim()).join(' | ')`));
  console.log('dock under the sheet:', await evaluate(send, dock));
  await shot('more-sheet');
  ws.close(); process.exit(0);
}
main().catch(e => { console.error('ERR', e.message); process.exit(1); });
