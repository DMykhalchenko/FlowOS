// SPDX-License-Identifier: Apache-2.0
// #8354 slice 2 — /settings?active=security as the list «Способи входу» (board SecurityFull): reads the rows, shoots the list, then REAL clicks:
// the phone «Змінити» opens the sheet (shoot), the dock «Скасувати» closes it, the e-mail «Змінити» opens its sheet, «Приватність ›» opens its screen.
// Usage: node probe-8354-security-list.js <wsPort> <baseUrl> <email> <password> <outDir> <W>x<H> [light|dark]
const fs = require('fs');
const { connect, setup, nav, sleep, evaluate, fillAndSubmitLogin, setDeviceMetrics, setTheme, clickSelector, captureFullPage } = require('./_cdp');

const [port, base, email, pass, outDir, vp, theme = 'light'] = process.argv.slice(2);
const [W, H] = vp.split('x').map(Number);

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
  await nav(send, base + '/settings?active=security');
  await sleep(3000);
  const shot = async (name) => { const out = `${outDir}/security-${name}-${vp}-${theme}.png`; fs.writeFileSync(out, Buffer.from(await captureFullPage(send, W, H), 'base64')); console.log('captured', out); };
  console.log('rows', await evaluate(send, `JSON.stringify([...document.querySelectorAll('.sec-methods .asr')].map(r => r.querySelector('.asr-title').textContent.trim() + ' | ' + ((r.querySelector('.asr-detail')||{}).textContent||'').trim() + ' | ' + (r.querySelector('.asr-trailing')||{}).textContent.trim().replace(/\\s+/g,' ')))`));
  console.log('rule', await evaluate(send, `(document.querySelector('.sec-rule')||{}).textContent`));
  await shot('list');
  await clickSelector(send, '.sec-phone-toggle');
  await sleep(1500);
  console.log('phone sheet', await evaluate(send, `JSON.stringify({ title: (document.querySelector('.spc-title')||{}).textContent, field: !!document.querySelector('input[name=NewPhoneNumber]'), dock: [...document.querySelectorAll('.flow-dock button, [class*=dock] button')].map(b=>b.textContent.trim()).filter(Boolean) })`));
  await shot('phone-sheet');
  const keys = await evaluate(send, `JSON.stringify([...document.querySelectorAll('button')].filter(b=>/^(Скасувати|Надіслати код)$/.test(b.textContent.trim())).map(b=>b.textContent.trim()))`);
  console.log('dock keys', keys);
  await evaluate(send, `[...document.querySelectorAll('button')].find(b=>b.textContent.trim()==='Скасувати')?.click()`);
  await sleep(1200);
  console.log('after cancel', await evaluate(send, `JSON.stringify({ sheet: !!document.querySelector('.spc-title') })`));
  await clickSelector(send, '.sec-email-toggle');
  await sleep(1500);
  console.log('email sheet', await evaluate(send, `JSON.stringify({ title: (document.querySelector('.sec-title')||{}).textContent, now: (document.querySelector('.sec-now')||{}).textContent, why: (document.querySelector('.sec-why')||{}).textContent })`));
  await shot('email-sheet');
  await clickSelector(send, '.sec-password-entry');
  await sleep(1500);
  console.log('password sheet', await evaluate(send, `JSON.stringify({ title: (document.querySelector('.sps-title')||{}).textContent, fields: [...document.querySelectorAll('.sps-form input')].map(i => i.name + ':' + i.type), emailSheetGone: !document.querySelector('form[action="/account/change-email"]'), dock: [...document.querySelectorAll('button')].filter(b=>/^(Скасувати|Зберегти)$/.test(b.textContent.trim())).map(b=>b.textContent.trim()) })`));
  await shot('password-sheet');
  await evaluate(send, `[...document.querySelectorAll('button')].find(b=>b.textContent.trim()==='Скасувати')?.click()`);
  await sleep(1200);
  await evaluate(send, `document.querySelector('.sec-privacy a.asr').scrollIntoView({ block: 'center' })`);
  await sleep(400);
  await clickSelector(send, '.sec-privacy a.asr');
  await sleep(2500);
  console.log('privacy', await evaluate(send, `JSON.stringify({ at: location.pathname + location.search, back: (document.querySelector('.stg-back')||{}).textContent, backHref: (document.querySelector('.stg-back')||{}).getAttribute && document.querySelector('.stg-back').getAttribute('href') })`));
  console.log('privacy rows', await evaluate(send, `JSON.stringify({ head: (document.querySelector('.prv-h')||{}).textContent, rows: [...document.querySelectorAll('.prv-item')].map(r => r.querySelector('.k').textContent.trim() + ' | ' + r.querySelector('.v').textContent.trim() + (r.querySelector('.prv-chev') ? ' ›' : '')), policy: (document.querySelector('.prv-policy a')||{}).getAttribute && document.querySelector('.prv-policy a').getAttribute('href') })`));
  await shot('privacy');
  ws.close();
  process.exit(0);
}
main().catch(e => { console.error('ERR', e.message); process.exit(1); });
