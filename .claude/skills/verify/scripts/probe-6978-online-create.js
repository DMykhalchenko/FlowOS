// #6978 — create an online class through the real form with real CDP clicks: pick Online, the room swaps for a link,
// the class is created, and (checked by the caller in the DB) the row is Online with a link and no hall.
// Shots at 390 and 1440 in both themes.
const { connect, setup, setTheme, nav, evaluate, clickSelector, fillAndSubmitLogin, setDeviceMetrics } = require('./_cdp.js');
const fs = require('fs');

const port = Number(process.argv[2] || 9222);
const base = process.argv[3];
const email = process.argv[4];
const pw = process.argv[5];
const out = process.argv[6] || '.tmp/probe-6978';
const series = process.argv[7] === 'series';   // pass `series` to create an online SERIES instead of one class
const sleep = ms => new Promise(r => setTimeout(r, ms));

(async () => {
  fs.mkdirSync(out, { recursive: true });
  const { send } = await connect(port);
  await setup(send, {});
  let failures = 0;
  const check = (label, ok, detail) => { console.log(`${ok ? '✓' : '✗'} ${label}: ${detail}`); if (!ok) failures++; };
  const shot = async name => {
    const r = await send('Page.captureScreenshot', { format: 'png' });
    fs.writeFileSync(`${out}/${name}.png`, Buffer.from(r.data, 'base64'));
  };
  // Tag the first visible element of `sel` whose own text is exactly `text`, then really click it.
  const clickText = async (sel, text, scope = 'document') => {
    const tag = await evaluate(send, `(() => { const el = [...${scope}.querySelectorAll(${JSON.stringify(sel)})].filter(e => e.offsetParent !== null).find(e => e.innerText.replace(/\\s+/g, ' ').trim() === ${JSON.stringify(text)}); if (!el) return ''; el.setAttribute('data-probe', '1'); el.scrollIntoView({ block: 'center' }); return '[data-probe]'; })()`);
    if (!tag) return false;
    await sleep(250);
    await clickSelector(send, tag);
    await evaluate(send, "document.querySelector('[data-probe]')?.removeAttribute('data-probe')");
    await sleep(500);
    return true;
  };
  const typeInto = async (selector, text) => {
    await evaluate(send, `document.querySelector(${JSON.stringify(selector)}).scrollIntoView({ block: 'center' })`);
    await sleep(250);
    await clickSelector(send, selector);
    await evaluate(send, `document.querySelector(${JSON.stringify(selector)}).select()`);
    await send('Input.insertText', { text });
    await evaluate(send, `document.querySelector(${JSON.stringify(selector)}).dispatchEvent(new Event('change', { bubbles: true }))`);
    await evaluate(send, `document.querySelector(${JSON.stringify(selector)}).blur()`);
    await sleep(400);
  };
  const stamp = Date.now().toString().slice(-5);
  const link = `https://meet.example.com/probe-${stamp}`;

  await setDeviceMetrics(send, 1440, 1000);
  await nav(send, `${base}/account/sign-in`, 2000);
  if (await evaluate(send, "!!document.querySelector('[data-cc-accept-all]')")) { await clickSelector(send, '[data-cc-accept-all]'); await sleep(500); }
  console.log('login:', await fillAndSubmitLogin(send, email, pw));
  await nav(send, `${base}/admin/schedule/new`, 3500);

  if (series) {
    const ok = await evaluate(send, "(() => { const f = [...document.querySelectorAll('.op-field')].find(f => f.querySelector('.op-label')?.textContent.includes('Тип події')); const c = [...(f?.querySelectorAll('.opt-chip') ?? [])].find(c => c.innerText.trim() === 'Серія занять'); if (!c) return false; c.setAttribute('data-probe', '1'); return true; })()");
    check('series type chip found', ok, '');
    await clickSelector(send, '[data-probe]'); await evaluate(send, "document.querySelector('[data-probe]')?.removeAttribute('data-probe')"); await sleep(800);
  }
  // Positive half first: both format segments exist before anything is asserted absent.
  check('format segment has Очно and Онлайн',
    await evaluate(send, "[...document.querySelectorAll('button')].some(b => b.innerText.trim() === 'Очно') && [...document.querySelectorAll('button')].some(b => b.innerText.trim() === 'Онлайн')"), '');
  check('room picker is present while Очно', await evaluate(send, "[...document.querySelectorAll('.op-label')].some(l => l.textContent.includes('Кімната'))"), '');

  // Discipline + teacher, by real clicks (OptionPicker sheets: the trigger inside .op-field, then li.op-sheet-opt > button).
  const openPicker = async label => {
    const ok = await evaluate(send, `(() => { const f = [...document.querySelectorAll('.op-field')].find(f => f.querySelector('.op-label')?.textContent.includes(${JSON.stringify(label)})); const t = f?.querySelector('button:not(.opt-chip), [role=combobox]'); if (!t) return false; t.setAttribute('data-probe', '1'); return true; })()`);
    if (!ok) return false;
    await clickSelector(send, '[data-probe]');
    await evaluate(send, "document.querySelector('[data-probe]')?.removeAttribute('data-probe')");
    await sleep(700);
    return true;
  };
  console.log('instructor field:', await evaluate(send, "(() => { const f = [...document.querySelectorAll('.op-field')].find(f => f.querySelector('.op-label')?.textContent.includes('Викладач')); return f ? f.innerText.replace(/\\s+/g, ' ') + ' || ' + [...f.querySelectorAll('button')].map(b => b.className + ':' + b.innerText.trim()).join(' ; ') : 'none'; })()"));
  const gotTeacher = await openPicker('Викладач');
  console.log('teacher picker opened:', gotTeacher, await evaluate(send, "[...document.querySelectorAll('.op-sheet-opt button')].map(b => b.innerText.trim())"));
  await openPicker('Викладач');
  // One teacher: the field is Static and «Змінити» promotes it to inline chips; pick the first chip.
  const chip = await evaluate(send, "(() => { const f = [...document.querySelectorAll('.op-field')].find(f => f.querySelector('.op-label')?.textContent.includes('Викладач')); const c = f?.querySelector('.opt-chip'); if (!c) return ''; c.setAttribute('data-probe', '1'); return c.innerText.trim(); })()");
  console.log('teacher chip:', chip);
  if (chip) { await clickSelector(send, '[data-probe]'); await evaluate(send, "document.querySelector('[data-probe]')?.removeAttribute('data-probe')"); await sleep(600); }
  // Дисципліна AFTER Викладач: changing the teacher re-derives (and may clear) the discipline list (#5871).
  await sleep(1500);
  console.log('discipline field:', await evaluate(send, "(() => { const f = [...document.querySelectorAll('.op-field')].find(f => f.querySelector('.op-label')?.textContent.includes('Дисципліна')); return f ? f.innerText.replace(/\\s+/g,' ') + ' || ' + [...f.querySelectorAll('button')].map(b => b.className + ':' + b.innerText.trim()).join(' ; ') : 'none'; })()"));
  await openPicker('Дисципліна');
  const dchip = await evaluate(send, "(() => { const f = [...document.querySelectorAll('.op-field')].find(f => f.querySelector('.op-label')?.textContent.includes('Дисципліна')); const c = f?.querySelector('.opt-chip'); if (!c) return ''; c.setAttribute('data-probe', '1'); return c.innerText.trim(); })()");
  check('discipline chip offered by the teacher', !!dchip, dchip);
  if (dchip) { await clickSelector(send, '[data-probe]'); await evaluate(send, "document.querySelector('[data-probe]')?.removeAttribute('data-probe')"); await sleep(600); }
  await shot('1440-light-inperson');
  check('Онлайн segment clicked', await clickText('button', 'Онлайн'), '');
  await sleep(600);
  check('room picker is gone once Онлайн (positive half: link field present)',
    await evaluate(send, "![...document.querySelectorAll('.op-label')].some(l => l.textContent.includes('Кімната')) && !!document.querySelector('[name=slot-meeting-link]')"), '');
  await typeInto('[name=slot-meeting-link]', link);
  await typeInto('[name=slot-capacity-online]', '30');
  await shot('1440-light-online');
  console.log('values:', await evaluate(send, "JSON.stringify({ link: document.querySelector('[name=slot-meeting-link]')?.value, cap: document.querySelector('[name=slot-capacity-online]')?.value })"));

  await clickText('.dk-act--save', 'Створити');
  await sleep(3500);
  console.log('after create url:', await evaluate(send, 'location.pathname'), '| status:', await evaluate(send, "document.querySelector('p[role=status]')?.innerText ?? ''"));
  console.log('PROBE_LINK=' + link);
  await shot('after-create');

  // Shots: the Онлайн state at both widths in both themes (no submit).
  for (const [w, h] of [[390, 844], [1440, 1000]]) {
    for (const theme of ['light', 'dark']) {
      await setDeviceMetrics(send, w, h);
      await setTheme(send, base, theme);
      await nav(send, `${base}/admin/schedule/new`, 3500);
      console.log(`${w}px ${theme}: at`, await evaluate(send, 'location.pathname'));
      await openPicker('Викладач');
      console.log('  after picker:', await evaluate(send, 'location.pathname'));
      const t = await evaluate(send, "(() => { const f = [...document.querySelectorAll('.op-field')].find(f => f.querySelector('.op-label')?.textContent.includes('Викладач')); const c = f?.querySelector('.opt-chip'); if (!c) return ''; c.setAttribute('data-probe', '1'); return 'ok'; })()");
      if (t) { await clickSelector(send, '[data-probe]'); await evaluate(send, "document.querySelector('[data-probe]')?.removeAttribute('data-probe')"); await sleep(600); }
      await clickText('button', 'Онлайн');
      console.log('  after Онлайн:', await evaluate(send, 'location.pathname'), await evaluate(send, '!!document.querySelector("[name=slot-meeting-link]")'));
      await typeInto('[name=slot-meeting-link]', 'https://meet.example.com/yoga-flow');
      await evaluate(send, "document.querySelector('[name=slot-meeting-link]').scrollIntoView({block:'center'})");
      await sleep(500);
      const overflow = await evaluate(send, "document.documentElement.scrollWidth > document.documentElement.clientWidth");
      check(`${w}px ${theme}: no horizontal overflow`, overflow === false, String(overflow));
      const box = await evaluate(send, "JSON.stringify(['[name=slot-meeting-link]','.dk-act--save'].map(sel => { const r = document.querySelector(sel).getBoundingClientRect(); return [Math.round(r.width), Math.round(r.height)]; }))");
      console.log(`${w}px ${theme}: link field & create key (w,h): ${box}`);
      await shot(`${w}-${theme}-online`);
    }
  }
  process.exit(0);
})();
