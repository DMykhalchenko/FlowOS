// probe-8251-slotdetail-pause.js — one-off live check for FlowOS#8251 (SlotDetail dock by the boards, «Пауза»).
// Logs in as the demo-stand host, opens the «Заняття» row of the class that is running now, and with REAL CDP mouse
// events reads the dock, opens the pause step, presses «Призупинити» and prints the dock after it. The caller reads
// scheduling.schedule_slots afterwards. Usage: node probe-8251-slotdetail-pause.js <port> <base> <outDir> <mode>
//   mode: list | shoot | pause | resume
const fs = require('fs');
const path = require('path');
const { connect, setup, setTheme, nav, sleep, evaluate, clickSelector, fillAndSubmitLogin, setDeviceMetrics } = require('./_cdp');

const PORT = Number(process.argv[2] || 9222);
const BASE = process.argv[3] || 'http://host.containers.internal:5000';
const OUT = process.argv[4] || '.tmp';
const MODE = process.argv[5] || 'list';
const EMAIL = 'stand.host@demo.flowos.ua';
const PASS = 'Demo!Stand#2026';
const TITLE = process.env.SLOT_TITLE || 'Хатха-йога';

const j = (send, expr) => evaluate(send, `JSON.stringify(${expr})`).then(JSON.parse);

async function realClick(send, x, y) {
  await send('Input.dispatchMouseEvent', { type: 'mouseMoved', x, y });
  await send('Input.dispatchMouseEvent', { type: 'mousePressed', x, y, button: 'left', clickCount: 1 });
  await send('Input.dispatchMouseEvent', { type: 'mouseReleased', x, y, button: 'left', clickCount: 1 });
}

async function clickByText(send, scopeSel, text) {
  const r = await j(send, `(() => {
    const els = [...document.querySelectorAll(${JSON.stringify(scopeSel)})].filter(e => e.textContent.trim().replace('✓ ','') === ${JSON.stringify(text)} || e.textContent.trim() === ${JSON.stringify(text)});
    const el = els[0]; if (!el) return null;
    el.scrollIntoView({block:'center'}); const b = el.getBoundingClientRect();
    return {x: b.x + b.width/2, y: b.y + b.height/2, n: els.length};
  })()`);
  if (!r) throw new Error(`no element ${scopeSel} with text "${text}"`);
  await realClick(send, r.x, r.y);
  await sleep(700);
}

const dockKeys = send => j(send, `[...document.querySelectorAll('nav button')].map(b => b.textContent.trim().replace(/\\s+/g,' '))`);

async function openRow(send) {
  await nav(send, `${BASE}/me/feed`, 3000);
  const login = await fillAndSubmitLogin(send, EMAIL, PASS);
  if (login === 'ok') await sleep(2500);
  await evaluate(send, `[...document.querySelectorAll('button')].find(b => b.textContent.includes('Прийняти всі'))?.click()`);
  await sleep(500);
  await nav(send, `${BASE}/me/feed?group=studio&view=all`, 3500);
  const rows = await j(send, `[...document.querySelectorAll('.fd .fd-item')].map(r => r.textContent.trim().replace(/\\s+/g,' ').slice(0,120))`);
  if (MODE === 'list') { console.log(JSON.stringify(rows, null, 1)); return false; }
  const target = await j(send, `(() => {
    const r = [...document.querySelectorAll('.fd .fd-item')].find(r => r.textContent.includes(${JSON.stringify(TITLE)}));
    if (!r) return null;
    const c = r.querySelector('.fc-card') || r; c.scrollIntoView({block:'center'}); const b = c.getBoundingClientRect();
    return {x: b.x + b.width/2, y: b.y + b.height/2, text: r.textContent.trim().replace(/\\s+/g,' ').slice(0,120)};
  })()`);
  if (!target) throw new Error('no row for ' + TITLE + ': ' + JSON.stringify(rows));
  console.log('row:', target.text);
  await realClick(send, target.x, target.y);
  await sleep(1500);
  console.log('after click url:', await evaluate(send, 'location.pathname'), await j(send, `[...document.querySelectorAll('[class*="-shell"],[class^="ev-"]')].slice(0,6).map(e=>e.className)`));
  return !!(await evaluate(send, `!!document.querySelector('.sld-shell')`));
}

async function shot(send, name) {
  const s = await send('Page.captureScreenshot', { format: 'png' });
  const out = path.join(OUT, name + '.png');
  fs.writeFileSync(out, Buffer.from(s.data, 'base64'));
  console.log('wrote', out);
}

(async () => {
  fs.mkdirSync(OUT, { recursive: true });
  const { send } = await connect(PORT);
  await setup(send);
  const vp = (process.env.VP || '390x844').split('x').map(Number);
  const theme = process.env.THEME || 'light';
  const setter = await setTheme(send, BASE, theme);
  await setDeviceMetrics(send, vp[0], vp[1]);
  await setter();
  const opened = await openRow(send);
  if (MODE === 'list') process.exit(0);
  if (!opened) throw new Error('SlotDetail did not open');
  console.log('dock on open:', await dockKeys(send));
  const tag = `${vp[0]}-${theme}`;
  await shot(send, `slotdetail-dock-${tag}`);

  if (MODE === 'pause' || MODE === 'step' || MODE === 'custom') {
    await clickByText(send, 'nav button, .flow-dock button', 'Пауза');
    console.log('dock in step:', await dockKeys(send));
    console.log('chips:', await j(send, `[...document.querySelectorAll('.sld-chip')].map(c => c.textContent.trim() + ':' + c.getAttribute('aria-checked'))`));
    console.log('preview:', await j(send, `document.querySelector('.sld-pause-row')?.textContent.trim().replace(/\\s+/g,' ')`));
    await shot(send, `slotdetail-pause-${tag}`);
    if (MODE === 'custom') {
      await clickByText(send, '#sld-pause-custom', '–:–').catch(async () => { await clickSelector(send, '#sld-pause-custom'); await sleep(700); });
      await clickByText(send, '.ftf-cell', '19');
      await clickByText(send, '.ftf-cell', '00');
      await sleep(700);
      console.log('field:', await evaluate(send, `document.querySelector('.ftf-value')?.textContent`));
      console.log('chips:', await j(send, `[...document.querySelectorAll('.sld-chip')].map(c => c.textContent.trim() + ':' + c.getAttribute('aria-checked'))`));
      console.log('preview:', await j(send, `document.querySelector('.sld-pause-row')?.textContent.trim().replace(/\\s+/g,' ')`));
      await shot(send, `slotdetail-pause-custom-${tag}`);
      await clickByText(send, 'nav button', 'Призупинити');
      await sleep(1500);
      console.log('after pause, sheet open:', await evaluate(send, `!!document.querySelector('.sld-shell')`));
    }
    if (MODE === 'pause') {
      await clickByText(send, 'nav button, .flow-dock button', 'Призупинити');
      await sleep(1500);
      console.log('after pause, sheet open:', await evaluate(send, `!!document.querySelector('.sld-shell')`));
      console.log('announce:', await evaluate(send, `document.querySelector('[aria-live]')?.textContent ?? ''`));
    }
  }
  if (MODE === 'resume') {
    await clickByText(send, 'nav button, .flow-dock button', 'Відновити');
    await sleep(1500);
    console.log('after resume, sheet open:', await evaluate(send, `!!document.querySelector('.sld-shell')`));
  }
  process.exit(0);
})().catch(e => { console.error(e); process.exit(1); });
