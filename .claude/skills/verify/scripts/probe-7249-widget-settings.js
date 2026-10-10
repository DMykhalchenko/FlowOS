// SPDX-License-Identifier: Apache-2.0
// #7249 — the «Віджет запису» settings group driven for real: real mouse clicks add a site (a pasted URL is
// reduced to its origin), a non-https site is refused with the field kept open, a preset recolours the
// preview, a colour below AA is refused and the previous one stays, the first step switches, the code is
// copied, and a removed site comes back through undo. Every outcome is read back after a RELOAD, so a row
// that only changed in the circuit's memory does not pass. Shots 390/1440 × light/dark.
// Usage: node probe-7249-widget-settings.js 9222 <base> <email> <pass> <outDir>
const fs = require('fs');
const { connect, setup, nav, fillAndSubmitLogin, isDisciplinesGateActive, passDisciplinesGate, sleep, evaluate, setTheme, setDeviceMetrics, clickSelector } = require('./_cdp.js');
const [port, base, email, pass, outDir] = process.argv.slice(2);
const set = (name, v) => `(() => { const el = document.querySelector("input[name='${name}']"); if (!el) return 'NO FIELD'; const s = Object.getOwnPropertyDescriptor(Object.getPrototypeOf(el), 'value').set; s.call(el, ${JSON.stringify(v)}); el.dispatchEvent(new Event('input', { bubbles: true })); el.dispatchEvent(new Event('change', { bubbles: true })); return 'set'; })()`;
const state = `JSON.stringify({
  group: !!document.querySelector('.bws'),
  locked: !!document.querySelector('.bws a.asr[href="/admin/settings/billing/plans"]'),
  sites: [...document.querySelectorAll('.bws-list .bws-row-val')].map(e => e.textContent.trim()),
  siteField: document.querySelector("input[name='widget-site']")?.value ?? null,
  siteError: document.querySelector('#bws-site-error')?.textContent.trim() ?? null,
  chip: document.querySelector('.bws-chip[aria-checked="true"]')?.textContent.trim() ?? null,
  preview: (t => t ? t.querySelector('rect')?.getAttribute('fill') + ' ' + getComputedStyle(t).color : null)(document.querySelector('.bws-trigger')),
  colourError: document.querySelector('#bws-colour-error')?.textContent.trim() ?? null,
  step: document.querySelector('.bws [aria-selected="true"], .bws [aria-checked="true"]:not(.bws-chip), .bws .fseg-on, .bws .is-active')?.textContent.trim() ?? null,
  snippet: document.querySelector('.bws-snippet')?.textContent ?? null,
  needSite: [...document.querySelectorAll('.bws-state')].map(e => e.textContent.trim()),
  undo: !!document.querySelector('.bws-undo'),
})`;
const reveal = (send, sel = '.bws') => evaluate(send, `document.querySelector(${JSON.stringify(sel)})?.scrollIntoView({block:'center'})`).then(() => sleep(400));
const chipIndex = (label) => `[...document.querySelectorAll('.bws-chip')].findIndex(c => c.textContent.trim() === ${JSON.stringify(label)})`;
(async () => {
  fs.mkdirSync(outDir, { recursive: true });
  const { ws, send } = await connect(Number(port));
  await setup(send);
  await send('Browser.grantPermissions', { permissions: ['clipboardReadWrite', 'clipboardSanitizedWrite'], origin: base }).catch(() => {});
  await nav(send, base + '/me/feed'); await sleep(1500);
  await fillAndSubmitLogin(send, email, pass); await sleep(3000);
  if (await isDisciplinesGateActive(send)) await passDisciplinesGate(send);
  const open = async () => { await nav(send, base + '/settings?active=integrations'); await sleep(3500); await reveal(send); };
  const log = async (label) => console.log(label.padEnd(12), await evaluate(send, state));
  const clickChip = async (label) => { const i = await evaluate(send, chipIndex(label)); await clickSelector(send, '.bws-chip', i); await sleep(1500); };
  await open();
  await evaluate(send, `localStorage.setItem('flowos-consent', JSON.stringify({essential:true,analytics:true,marketing:true,decided:true,v:2}))`);
  await log('initial');
  if (process.env.EXPECT_LOCKED) { ws.close(); return; }

  await clickSelector(send, '.bws-add'); await sleep(800);
  console.log('typed       ', await evaluate(send, set('widget-site', 'http://probe-7249.example')));
  await sleep(600); await clickSelector(send, '.bws-row--edit .bws-key--confirm'); await sleep(1500);
  await log('refused');
  console.log('typed       ', await evaluate(send, set('widget-site', 'https://Probe-7249.example/schedule?x=1')));
  await sleep(600); await clickSelector(send, '.bws-row--edit .bws-key--confirm'); await sleep(1500);
  await log('added');
  await open(); await log('added+reload');

  await clickChip(process.env.PRESET || 'Індиго'); await log('preset');
  await clickChip(process.env.CUSTOM || 'Свій'); await sleep(500);
  console.log('typed       ', await evaluate(send, set('widget-colour', '#5e7a3f'))); await sleep(1500);
  await log('lowContrast');
  await open(); await log('colour+reload');

  console.log('stepMarkup  ', await evaluate(send, `document.querySelector('.bws-row:has(.bws-row-val) + .bws-label') ? [...document.querySelectorAll('.bws .bws-row')].map(r => r.querySelectorAll('button').length + ':' + (r.querySelector('button')?.className ?? '')).join(' | ') : 'n/a'`));
  const stepSel = await evaluate(send, `(() => { const rows = [...document.querySelectorAll('.bws .bws-row')]; const row = rows.find(r => r.querySelectorAll('button').length === 2 && !r.classList.contains('bws-row--edit') && !r.querySelector('.bws-key')); if (!row) return null; row.setAttribute('data-probe-step', '1'); return '[data-probe-step] button'; })()`);
  console.log('stepSel     ', stepSel);
  if (stepSel) { await clickSelector(send, stepSel, 1); await sleep(1500); console.log('stepAfter   ', await evaluate(send, `[...document.querySelectorAll('[data-probe-step] button')].map(b => b.textContent.trim() + '=' + (b.getAttribute('aria-selected') ?? b.getAttribute('aria-checked') ?? b.getAttribute('aria-pressed') ?? b.className)).join(' | ')`)); }

  await reveal(send, '.bws-code'); await clickSelector(send, '.bws-code .bws-key'); await sleep(900);
  console.log('copyLabel   ', await evaluate(send, `document.querySelector('.bws-code .bws-key').textContent.trim()`));
  console.log('clip        ', await evaluate(send, `navigator.clipboard.readText().catch(e => 'ERR ' + e.name)`, { awaitPromise: true }));

  for (const vp of [[390, 844], [1440, 900]]) for (const theme of ['light', 'dark']) {
    await setTheme(send, base, theme); await setDeviceMetrics(send, vp[0], vp[1], { mobile: vp[0] < 700 });
    await open(); await reveal(send, '.bws-colour');
    const r = await send('Page.captureScreenshot', { format: 'png' });
    const path = `${outDir}/widget-settings-${vp[0]}-${theme}.png`;
    fs.writeFileSync(path, Buffer.from(r.data, 'base64')); console.log('captured', path);
  }

  await open(); await log('step+reload');
  await reveal(send, '.bws-list'); await clickSelector(send, '.bws-list .bws-key'); await sleep(1500);
  await log('removed');
  await clickSelector(send, '.bws-undo .bws-key'); await sleep(1500);
  await log('undone');
  await reveal(send, '.bws-list'); await clickSelector(send, '.bws-list .bws-key'); await sleep(1500);
  await open(); await log('removed+reload');
  ws.close();
})().catch(e => { console.error('PROBE ERROR', e); process.exit(1); });
