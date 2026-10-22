// SPDX-License-Identifier: Apache-2.0
// #8294 / 22m — the calendar's «Роль · Стежу» (boards RoleFilterFollow, CalendarMonthFollow, DeskCalMonthFollow), driven by REAL clicks on the page's own controls.
// It carries its own controls in both directions: the value is OFF by default (no followed row, no dashed dot, no «стежу» in the legend BEFORE it is chosen), then ON (the same
// measurements must show them), then reset (they must go again) — so "the dashed dot is there" cannot pass for a probe that photographed the same page twice.
// Usage: node probe-8294-calendar-follow.js <wsPort> <baseUrl> <email> <password> <outDir> [WxH=1440x900] [theme=light]
const fs = require('fs');
const { connect, setup, nav, sleep, evaluate, clickSelector, fillAndSubmitLogin, isDisciplinesGateActive, passDisciplinesGate, setDeviceMetrics, setTheme } = require('./_cdp');
const [port, base, email, pass, outDir, size = '1440x900', theme = 'light'] = process.argv.slice(2);
const [W, H] = size.split('x').map(Number);

(async () => {
  fs.mkdirSync(outDir, { recursive: true });
  const { ws, send } = await connect(Number(port));
  await setup(send, { dom: true });
  const shot = async (n) => { const r = await send('Page.captureScreenshot', { format: 'png' }); fs.writeFileSync(`${outDir}/${n}-${size}-${theme}.png`, Buffer.from(r.data, 'base64')); console.log('captured', `${n}-${size}-${theme}`); };

  await nav(send, base + '/me/feed'); await sleep(1500);
  await fillAndSubmitLogin(send, email, pass); await sleep(3000);
  if (await isDisciplinesGateActive(send)) await passDisciplinesGate(send);
  await evaluate(send, `localStorage.setItem('flowos-consent', JSON.stringify({essential:true,analytics:true,marketing:true,decided:true,v:2}))`);
  await setDeviceMetrics(send, W, H, { mobile: W < 700 });
  await setTheme(send, base, theme);

  await nav(send, base + '/calendar'); await sleep(4000);
  const state = () => evaluate(send, `JSON.stringify({
    phone: !!document.querySelector('.fcal-shell--phone'),
    rolePill: !!document.querySelector('.ff-row .ff-pill[data-category="role"], [data-category="role"]'),
    followedDots: document.querySelectorAll('.fcal-ev-dot--following, .fcal-dot--following').length,
    followedChips: [...document.querySelectorAll('.csm')].map(e => e.textContent.trim()),
    legend: [...document.querySelectorAll('.fcal-roles-item')].map(e => e.textContent.trim()),
    lines: document.querySelectorAll('.fcal-line, .fcal-ev').length,
    options: [...document.querySelectorAll('.ff-pop [role="checkbox"]')].map(e => e.textContent.trim()),
  })`);

  console.log('BEFORE (default, «Усі»)', await state());
  await shot('default');

  const opened = await clickSelector(send, '.ff-row .ff-pill[data-category="role"]') || await clickSelector(send, '[data-category="role"]');
  console.log('opened the Роль value picker', opened); await sleep(800);
  console.log('OPTIONS', await state());
  await shot('role-options');

  const boxes = JSON.parse(await evaluate(send, `JSON.stringify([...document.querySelectorAll('.ff-pop [role="checkbox"]')].map(e => e.textContent.trim()))`));
  const idx = boxes.findIndex(t => /стежу/i.test(t));
  console.log('«Стежу» is option', idx, 'of', boxes.length, '→ last =', idx === boxes.length - 1);
  if (idx >= 0) { await clickSelector(send, '.ff-pop [role="checkbox"]', idx); await sleep(3500); }
  console.log('AFTER («Стежу» on)', await state());
  await shot('following-on');

  // a followed row's own markup — the dashed chip and the public reading
  console.log('FOLLOWED ROW', await evaluate(send, `JSON.stringify((() => { const chip = document.querySelector('.csm'); const row = chip && chip.closest('.cdr, .cr, .fcal-list-row, .fc-card, button, a, div'); const c = chip && getComputedStyle(chip);
    return chip ? { chip: chip.textContent.trim(), border: c.border, h: Math.round(chip.getBoundingClientRect().height), fs: c.fontSize, fw: c.fontWeight, color: c.color, row: row ? row.innerText.replace(/\\s+/g, ' ').slice(0, 140) : null } : null; })())`));

  const reset = await clickSelector(send, '.ff-reset');
  console.log('reset', reset); await sleep(3500);
  console.log('RESET', await state());
  await shot('after-reset');

  ws.close(); process.exit(0);
})().catch(e => { console.error('ERR', e.message); process.exit(1); });
