// One-off probe for #5715 — a non-movement discipline («Скрипка» / Violin) added to the taxonomy
// must survive the three surfaces that read it: the practitioner picker (saves on toggle), the
// student disciplines settings (Save), and the public directory filter. Each claim is read back
// after a RELOAD, so a checkbox that flipped client-side and never persisted does not pass.
const { connect, setup, nav, sleep, evaluate, clickSelector, clearCookies, fillAndSubmitLogin, passDisciplinesGate } = require('./_cdp.js');

const TARGET_UK = 'Скрипка';

const rowState = `(() => {
  const rows = [...document.querySelectorAll('.dms-row')];
  // clickSelector's nth counts VISIBLE matches only; every row is visible here, so the index agrees.
  const row = rows.find(r => r.querySelector('.dms-name')?.textContent.trim() === ${JSON.stringify(TARGET_UK)});
  return JSON.stringify({ rows: rows.length, found: !!row, on: row ? row.classList.contains('dms-on') : null,
    idx: row ? rows.indexOf(row) : -1 });
})()`;

// The student settings page disables the picker's own search (the drum toolbar owns it), so search
// is best-effort: rows are located by name either way.
async function search(send) {
  if (!(await clickSelector(send, '.dms-search input'))) return;
  await sleep(200);
  await send('Input.insertText', { text: TARGET_UK });
  await sleep(900);
}

async function ensureOn(send, tag, saveSelector) {
  await search(send);
  let s = JSON.parse(await evaluate(send, rowState));
  console.log(`${tag} after search: ${JSON.stringify(s)}`);
  if (!s.found) return false;
  if (!s.on) {
    // A row far down a 67-row list is outside the viewport, and the cookie sheet covers the bottom:
    // a click at its unscrolled coordinates lands on nothing and reports success.
    await clickSelector(send, '.cc-key-primary');
    await evaluate(send, `document.querySelectorAll('.dms-row')[${s.idx}].scrollIntoView({ block: 'center' })`);
    await sleep(400);
    await clickSelector(send, '.dms-row input[type="checkbox"]', s.idx);
    await sleep(1200);
    console.log(`${tag} after click (before save): ${await evaluate(send, rowState)}`);
    if (saveSelector) { console.log(`${tag} save clicked=${await clickSelector(send, saveSelector)}`); await sleep(1800); }
  }
  return true;
}

// Settings categories are lazy — the picker is not in the DOM until its category is opened, with a
// REAL mouse event (a synthetic el.click() is ignored by the Blazor Server handler).
async function clickText(send, text) {
  const v = await evaluate(send, `(() => {
    const el = [...document.querySelectorAll('button, a, [role="tab"]')]
      .find(e => e.offsetParent !== null && e.textContent.trim() === ${JSON.stringify(text)});
    if (!el) return '';
    el.scrollIntoView({ block: 'center' });
    const b = el.getBoundingClientRect();
    return JSON.stringify({ x: b.left + b.width / 2, y: b.top + b.height / 2 });
  })()`);
  if (!v) return false;
  const { x, y } = JSON.parse(v);
  await send('Input.dispatchMouseEvent', { type: 'mousePressed', x, y, button: 'left', clickCount: 1 });
  await send('Input.dispatchMouseEvent', { type: 'mouseReleased', x, y, button: 'left', clickCount: 1 });
  await sleep(1500);
  return true;
}

async function login(send, base, email, pass) {
  await clearCookies(send);
  await nav(send, `${base}/account/sign-in`, 2500);
  // The auth sheet occasionally does not open on the first dock-key click right after a
  // cookie clear; one retry on a fresh load, then let the helper's throw stand.
  try { await fillAndSubmitLogin(send, email, pass); }
  catch { await nav(send, `${base}/account/sign-in`, 3500); await fillAndSubmitLogin(send, email, pass); }
  await sleep(1200);
  await passDisciplinesGate(send).catch(() => {});
}

async function main() {
  const port = process.argv[2] || 9222;
  const base = process.argv[3] || 'http://host.containers.internal:5000';
  const { send } = await connect(port);
  await setup(send);
  await send('Emulation.setDeviceMetricsOverride', { width: 1440, height: 1000, deviceScaleFactor: 1, mobile: false });
  const results = {};

  await login(send, base, 's6.teacher@demo.flowos.ua', 'Demo!S6#2026');
  const TAB = 'Дисципліни, які викладаю';
  await nav(send, `${base}/practitioner/settings`, 3000);
  console.log(`teacher category opened=${await clickText(send, TAB)}`);
  await ensureOn(send, 'teacher', null);
  await nav(send, `${base}/practitioner/settings`, 3000);
  await clickText(send, TAB);
  await search(send);
  results.teacher = JSON.parse(await evaluate(send, rowState));

  await login(send, base, 's2.student@demo.flowos.ua', 'Demo!S2#2026');
  await nav(send, `${base}/me/settings/disciplines`, 3000);
  const saveSel = await evaluate(send, `document.querySelector('.dk-act--save') ? '.dk-act--save' : 'button[type="submit"]'`);
  await ensureOn(send, 'student', saveSel);
  await nav(send, `${base}/me/settings/disciplines`, 3000);
  await search(send);
  results.student = JSON.parse(await evaluate(send, rowState));

  await clearCookies(send);
  await nav(send, `${base}/practitioners?disciplines=Violin`, 3500);
  results.directoryViolin = await evaluate(send, `JSON.stringify([...document.querySelectorAll('.pd-disc')].map(e => e.textContent.trim()).filter(t => t === ${JSON.stringify(TARGET_UK)} || t === 'Violin').length)`);
  // Control: a taxonomy entry nobody practises must filter to no Violin chips at all.
  await nav(send, `${base}/practitioners?disciplines=Blacksmithing`, 3500);
  results.directoryControl = await evaluate(send, `JSON.stringify([...document.querySelectorAll('.pd-disc')].map(e => e.textContent.trim()).filter(t => t === ${JSON.stringify(TARGET_UK)} || t === 'Violin').length)`);

  console.log('\n' + JSON.stringify(results, null, 1));
  const pass = results.teacher.on === true && results.student.on === true
    && Number(results.directoryViolin) > 0 && Number(results.directoryControl) === 0;
  console.log(pass ? 'VERDICT: PASS' : 'VERDICT: FAIL');
  process.exit(pass ? 0 : 1);
}
main().catch(e => { console.error(e); process.exit(3); });
