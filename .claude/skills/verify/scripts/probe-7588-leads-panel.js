#!/usr/bin/env node
// #7588 layer 2/2 — /platform/conversion-leads: the chips with their counts, the lead panel, the real steps
// («Звʼязалися» → «Перенесли розклад» → «Показали запис і оплату» → «Простір створено»), «Не зараз», and the audited
// key «Показати контакт». Drives the live Blazor circuit with el.click() (a CDP left_click lands without firing the handler).
// Usage: node probe-7588-leads-panel.js <cdpPort> <baseUrl> <email> <password> <outDir>
const fs = require('fs');
const path = require('path');
const { connect, setup, setDeviceMetrics, setTheme, nav, evaluate, fillAndSubmitLogin, sleep } = require('./_cdp.js');
const [, , port = '9222', base = 'http://host.containers.internal:5057', email, pass, out = '.tmp/7588'] = process.argv;

const text = `JSON.stringify({
  chips: [...document.querySelectorAll('.cl-chip')].map(c => c.textContent.replace(/\\s+/g, ' ').trim()),
  on: document.querySelector('.cl-chip-on')?.textContent.replace(/\\s+/g, ' ').trim(),
  rows: [...document.querySelectorAll('.cl-row-item')].map(r => r.querySelector('.cl-name')?.textContent),
  panel: document.querySelector('.cl-panel-title')?.textContent,
  steps: [...document.querySelectorAll('.cl-step')].map(s => (s.classList.contains('cl-step-done') ? '✓ ' : '· ') + s.querySelector('.cl-step-name')?.textContent + (s.querySelector('.cl-step-btn') ? ' [key]' : '')),
  keys: [...document.querySelectorAll('.cl-key')].map(k => k.textContent.trim() + (k.disabled ? ' [disabled]' : '')),
  message: document.querySelector('[role=alert]')?.textContent ?? null,
  picked: document.querySelector('.cl-body')?.classList.contains('cl-picked'),
})`;

const click = (sel, match) => `(() => { const el = [...document.querySelectorAll(${JSON.stringify(sel)})].find(e => ${match ? `e.textContent.includes(${JSON.stringify(match)})` : 'true'}); if (!el) return 'NO-MATCH'; el.click(); return 'clicked'; })()`;

async function shot(send, name) {
  const r = await send('Page.captureScreenshot', { format: 'png' });
  fs.mkdirSync(out, { recursive: true });
  fs.writeFileSync(path.join(out, name), Buffer.from(r.data, 'base64'));
  console.log('shot', name);
}

(async () => {
  const { send } = await connect(port);
  await setup(send, {});
  await setTheme(send, base, 'light');
  await setDeviceMetrics(send, 1440, 900);
  await nav(send, base + '/platform/conversion-leads', 2500);
  await fillAndSubmitLogin(send, email, pass);
  await sleep(3500);
  await nav(send, base + '/platform/conversion-leads', 3500);

  const first = JSON.parse(await evaluate(send, text));
  console.log('loaded (positive control — chips exist):', JSON.stringify(first));
  if (!first.chips.length) { console.error('ERR no .cl-chip: not this build, or not signed in as a platform admin'); process.exit(1); }
  await shot(send, '1440-light-list.png');

  await send('Network.clearBrowserCookies').catch(() => {});
  for (const theme of ['dark']) {
    await setTheme(send, base, theme);
    await nav(send, base + '/platform/conversion-leads', 1500);
    await fillAndSubmitLogin(send, email, pass).catch(() => {});
    await sleep(3000);
    await nav(send, base + '/platform/conversion-leads', 3500);
    await shot(send, `1440-${theme}-list.png`);
  }
  await setTheme(send, base, 'light');
  await nav(send, base + '/platform/conversion-leads', 3500);

  // — the real actions, on «Кора 7588» (a Telegram lead) —
  console.log('pick Кора:', await evaluate(send, click('.cl-row', 'Кора')));
  await sleep(800);
  console.log('after pick:', await evaluate(send, text));

  console.log('reveal contact:', await evaluate(send, click('.cl-key', 'Показати')));
  await sleep(1500);
  const revealed = await evaluate(send, `document.querySelector('.cl-panel').textContent`);
  console.log('full contact in the PANEL after the key:', /kora_studio7588/.test(revealed), '| in the LIST rows:', await evaluate(send, `/kora_studio7588/.test(document.querySelector('.cl-rows').textContent)`));
  await shot(send, '1440-light-panel-revealed.png');

  console.log('step «Звʼязалися»:', await evaluate(send, click('.cl-step-btn', 'Звʼязалися')));
  await sleep(2500);
  console.log('after contacted:', await evaluate(send, text));
  console.log('step «Перенесли розклад»:', await evaluate(send, click('.cl-step-btn', 'Перенесли')));
  await sleep(2500);
  console.log('after schedule:', await evaluate(send, text));
  console.log('step «Показали запис»:', await evaluate(send, click('.cl-step-btn', 'Показали')));
  await sleep(2500);
  console.log('after booking:', await evaluate(send, text));
  await shot(send, '1440-light-panel-inwork.png');
  console.log('step «Простір створено»:', await evaluate(send, click('.cl-step-btn', 'Простір створено')));
  await sleep(2500);
  const closed = JSON.parse(await evaluate(send, text));
  console.log('after space created:', JSON.stringify(closed));
  console.log('closed lead contact cell:', await evaluate(send, `document.querySelector('.cl-row-on .cl-cell-contact')?.textContent.trim()`));
  await shot(send, '1440-light-panel-closed.png');

  // — «Не зараз» on «Рух+» —
  await evaluate(send, `document.querySelectorAll('.cl-chip')[0].click()`);
  await sleep(600);
  console.log('pick Рух+:', await evaluate(send, click('.cl-row', 'Рух+')));
  await sleep(600);
  console.log('«Не зараз»:', await evaluate(send, click('.cl-key', 'Не зараз')));
  await sleep(2500);
  console.log('after not-now:', await evaluate(send, text));

  // — the phone: the list, then master–detail —
  await setDeviceMetrics(send, 390, 844, { mobile: true });
  await nav(send, base + '/platform/conversion-leads', 3500);
  console.log('390 list:', await evaluate(send, text));
  await shot(send, '390-light-list.png');
  await evaluate(send, click('.cl-row', 'Ліс'));
  await sleep(900);
  console.log('390 panel:', await evaluate(send, text));
  await shot(send, '390-light-panel.png');
  await evaluate(send, `document.querySelector('.cl-panel-back').click()`);
  await sleep(500);
  console.log('390 back to the list:', (JSON.parse(await evaluate(send, text))).picked === false);

  await send('Network.clearBrowserCookies').catch(() => {});
  await setTheme(send, base, 'dark');
  await nav(send, base + '/platform/conversion-leads', 1500);
  await fillAndSubmitLogin(send, email, pass).catch(() => {});
  await sleep(3000);
  await nav(send, base + '/platform/conversion-leads', 3500);
  await shot(send, '390-dark-list.png');
  await evaluate(send, click('.cl-row', 'Ліс'));
  await sleep(900);
  await shot(send, '390-dark-panel.png');
  process.exit(0);
})().catch(e => { console.error(e); process.exit(1); });
