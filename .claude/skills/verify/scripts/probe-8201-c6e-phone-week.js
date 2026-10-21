// SPDX-License-Identifier: Apache-2.0
// #8201 C6e — the phone week (board Calendar), Release.Calendar.PhoneBoards ON, 390px: the strip of seven days over the classes by day. REAL clicks on the page's own controls.
// Measures the strip against the board's inline styles, taps a day and checks it neither adds a history entry nor leaves the calendar.
// Usage: node probe-8201-c6e-phone-week.js <wsPort> <baseUrl> <email> <password> <outDir>
const fs = require('fs');
const { connect, setup, nav, sleep, evaluate, fillAndSubmitLogin, isDisciplinesGateActive, passDisciplinesGate, setDeviceMetrics, setTheme, clickSelector } = require('./_cdp');
const [port, base, email, pass, outDir] = process.argv.slice(2);

const styleOf = (sel, nth = 0) => `JSON.stringify((() => { const el = document.querySelectorAll(${JSON.stringify(sel)})[${nth}]; if (!el) return null; const c = getComputedStyle(el); const r = el.getBoundingClientRect();
  return { fs: c.fontSize, fw: c.fontWeight, color: c.color, h: Math.round(r.height), w: Math.round(r.width), bb: c.borderBottom, gap: c.gap, mt: c.marginTop, br: c.borderRadius, bg: c.backgroundColor }; })())`;

(async () => {
  fs.mkdirSync(outDir, { recursive: true });
  const { ws, send } = await connect(Number(port));
  await setup(send, { dom: true });
  const shot = async (n) => { const r = await send('Page.captureScreenshot', { format: 'png' }); fs.writeFileSync(`${outDir}/${n}.png`, Buffer.from(r.data, 'base64')); console.log('captured', n); };

  await nav(send, base + '/me/feed'); await sleep(1500);
  await fillAndSubmitLogin(send, email, pass); await sleep(3000);
  if (await isDisciplinesGateActive(send)) await passDisciplinesGate(send);
  await evaluate(send, `localStorage.setItem('flowos-consent', JSON.stringify({essential:true,analytics:true,marketing:true,decided:true,v:2}))`);
  await setDeviceMetrics(send, 390, 844, { mobile: true });
  await setTheme(send, base, 'light');
  await nav(send, base + '/calendar'); await sleep(4000);

  // «Тиждень» is the first button of the segment.
  await evaluate(send, `[...document.querySelectorAll('.fcal-toolbar .seg-item')].find(b => /Тиждень|Week/.test(b.textContent))?.setAttribute('data-probe', '1')`);
  await clickSelector(send, '[data-probe="1"]'); await sleep(2500);
  console.log('week mode       ', await evaluate(send, `!!document.querySelector('.fcal-shell--week')`), ' strip:', await evaluate(send, `document.querySelectorAll('.fcal-wstrip-day').length`));
  await shot('c6e-week');
  console.log('strip           ', await evaluate(send, styleOf('.fcal-wstrip')), '  board: grid 7 cols, mt 10, border-bottom 1px .13');
  console.log('day (picked)    ', await evaluate(send, styleOf('.fcal-wstrip-day--sel')), '  board: 58px, 2px green underline, gap 2');
  console.log('name            ', await evaluate(send, styleOf('.fcal-wstrip-name')), '  board: 11px / 600');
  console.log('number          ', await evaluate(send, styleOf('.fcal-wstrip-num')), '  board: 16px / 600');
  console.log('dot on / off    ', await evaluate(send, styleOf('.fcal-wstrip-dot--on')), await evaluate(send, `JSON.stringify((() => { const d = [...document.querySelectorAll('.fcal-wstrip-dot')].find(e => !e.classList.contains('fcal-wstrip-dot--on')); return d && { w: d.getBoundingClientRect().width, bg: getComputedStyle(d).backgroundColor }; })())`), '  board: 4x4 r2, green / transparent');
  console.log('day header      ', await evaluate(send, styleOf('.fcal-week-byday-hdr')), ' parts:', await evaluate(send, `[...document.querySelectorAll('.fcal-week-byday-hdr')].map(h => h.querySelector('.fcal-byday-word')?.textContent.trim() + ' / ' + h.querySelector('.fcal-byday-date')?.textContent.trim()).join(' | ')`));
  console.log('old buttons     ', await evaluate(send, `document.querySelectorAll('.fcal-week-dayhdr').length`), '(0 expected)');

  // Tap a day that has classes, other than the picked one: the pick moves, the list scrolls, history does not grow, the page stays /calendar.
  const before = await evaluate(send, `JSON.stringify({ len: history.length, path: location.pathname, picked: document.querySelector('.fcal-wstrip-day--sel .fcal-wstrip-num')?.textContent.trim() })`);
  await evaluate(send, `(() => { const d = [...document.querySelectorAll('.fcal-wstrip-day')].find(b => !b.classList.contains('fcal-wstrip-day--sel') && b.querySelector('.fcal-wstrip-dot--on')); d?.setAttribute('data-probe', '2'); })()`);
  const tapped = await evaluate(send, `!!document.querySelector('[data-probe="2"]')`);
  if (tapped) {
    await clickSelector(send, '[data-probe="2"]'); await sleep(1500);
    console.log('before tap      ', before);
    console.log('after tap       ', await evaluate(send, `JSON.stringify({ len: history.length, path: location.pathname, hash: location.hash, picked: document.querySelector('.fcal-wstrip-day--sel .fcal-wstrip-num')?.textContent.trim() })`));
    await shot('c6e-week-tapped');
  } else console.log('no other day with classes in this week — tap not exercised');
  ws.close(); process.exit(0);
})().catch(e => { console.error('ERR', e.message); process.exit(1); });
