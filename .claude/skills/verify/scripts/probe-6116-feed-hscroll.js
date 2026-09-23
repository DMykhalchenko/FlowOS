// Bug report probe — user-reported horizontal scroll in the feed's «Актуальне» cell, and possibly
// other feed cells (Discover/Навчання/Обране). Measures MAIN.flow-content scrollWidth vs clientWidth
// (the real scroll surface a user feels) plus document/body (which stay clipped at the app-shell level
// regardless — html/body/.flow-shell are overflow:hidden by design, so they can NEVER show this defect;
// checking only them is a false negative that matches this issue's own first failed local-repro note)
// across cells at mobile width, where the ring's own horizontal scroll (by design) can be confused with
// an unintended surface-level horizontal scroll.
const { connect, setup, nav, evaluate, clickSelector, fillAndSubmitLogin, setDeviceMetrics } = require('./_cdp.js');

const port = Number(process.argv[2] || 9222);
const base = process.argv[3] || 'http://host.containers.internal:5000';
const email = process.argv[4] || 's2.student@demo.flowos.ua';
const pass = process.argv[5] || 'Demo!S2#2026';

const CELLS = ['Досліджуйте', 'Актуальне', 'Навчання', 'Обране'];

const MEASURE = `(() => {
  const doc = document.documentElement;
  const body = document.body;
  const flowContent = document.querySelector('main.flow-content, .flow-content');
  const ring = document.querySelector('.ffg-ring, [class*="ffg-ring"]');
  const drum = document.querySelector('.ff-drum, [class*="drum"]');
  const card = document.querySelector('.fc-card');
  const nebula = document.querySelector('.fc-nebula');
  const ambient = document.querySelector('.fc-nebula .fa-ambient, .fa-ambient');
  const rect = el => el ? (() => { const r = el.getBoundingClientRect(); return { left: Math.round(r.left), right: Math.round(r.right), width: Math.round(r.width) }; })() : null;
  return JSON.stringify({
    flowContentScrollW: flowContent ? flowContent.scrollWidth : null,
    flowContentClientW: flowContent ? flowContent.clientWidth : null,
    docScrollW: doc.scrollWidth, docClientW: doc.clientWidth,
    bodyScrollW: body.scrollWidth, bodyClientW: body.clientWidth,
    ringScrollW: ring ? ring.scrollWidth : null, ringClientW: ring ? ring.clientWidth : null,
    activeTab: document.querySelector('[class*="ffg"] [class*="active"], .ffg-cell.active, [aria-selected="true"]')?.textContent?.trim() ?? null,
    card: rect(card), nebula: rect(nebula), ambient: rect(ambient),
  });
})()`;

(async () => {
  const { send } = await connect(port);
  await setup(send, {});
  await setDeviceMetrics(send, 390, 844);
  await nav(send, base + '/me/feed', 2500);
  await fillAndSubmitLogin(send, email, pass);
  await new Promise(r => setTimeout(r, 800));

const clickByText = async (send, text) => {
  const v = await evaluate(send, `(() => {
    const all = [...document.querySelectorAll('button, [role="tab"], a, div, span')];
    const el = all.find(e => e.offsetParent !== null && e.textContent.trim() === ${JSON.stringify(text)});
    if (!el) return '';
    const b = el.getBoundingClientRect();
    return JSON.stringify({ x: b.left + b.width / 2, y: b.top + b.height / 2 });
  })()`);
  if (!v) return false;
  const { x, y } = JSON.parse(v);
  await send('Input.dispatchMouseEvent', { type: 'mousePressed', x, y, button: 'left', clickCount: 1 });
  await send('Input.dispatchMouseEvent', { type: 'mouseReleased', x, y, button: 'left', clickCount: 1 });
  return true;
};

  let failures = 0;
  for (const cell of CELLS) {
    const clicked = await clickByText(send, cell);
    if (!clicked) console.log(`  (no clickable «${cell}» tab found — measuring current cell)`);
    await new Promise(r => setTimeout(r, 900));
    const m = JSON.parse(await evaluate(send, MEASURE));
    const flowContentFits = m.flowContentScrollW === null || m.flowContentScrollW <= m.flowContentClientW + 1;
    if (!flowContentFits) failures++;
    console.log(`${flowContentFits ? 'PASS' : 'FAIL'}  cell=${cell}  active=${m.activeTab}  flow-content ${m.flowContentClientW}->${m.flowContentScrollW}  doc ${m.docClientW}->${m.docScrollW}  body ${m.bodyClientW}->${m.bodyScrollW}  ring ${m.ringClientW}->${m.ringScrollW}`);
    if (m.card) console.log(`    card  left=${m.card.left} right=${m.card.right} width=${m.card.width}`);
    if (m.nebula) console.log(`    nebula left=${m.nebula.left} right=${m.nebula.right} width=${m.nebula.width}`);
    if (m.ambient) console.log(`    ambient left=${m.ambient.left} right=${m.ambient.right} width=${m.ambient.width}${m.card && m.ambient.right > m.card.right ? '  <-- EXCEEDS card right edge by ' + (m.ambient.right - m.card.right) + 'px' : ''}`);
  }

  console.log(failures === 0 ? '\nALL PASS' : `\n${failures} FAILED`);
  process.exit(failures === 0 ? 0 : 2);
})().catch(e => { console.error('FAILED', e); process.exit(1); });
