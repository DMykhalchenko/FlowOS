// SPDX-License-Identifier: Apache-2.0
// Live probe for #6768 — a session proposal carries the format the student chose (individual / group).
//   mode "student" (default): sends one proposal from EACH entry point with real clicks —
//     PractitionerDetail «Запросити» (toggles to «Групове» and back, sends «Індивідуальне») and the calendar
//     day-panel step (sends «Групове») — then opens the student's own «Інтерес» row and reads the «Формат» fact.
//   mode "practitioner": opens the practitioner's «Інтерес» inbox and reads the «Формат» fact off each row's sheet.
// The stored value is checked separately, in the database — this probe proves the choice is offered and read back.
const fs = require('fs');
const path = require('path');
const { connect, setup, nav, evaluate, clickSelector, sleep, fillAndSubmitLogin, passDisciplinesGate, setDeviceMetrics, setTheme } = require('./_cdp.js');

const MINUTE = String(Math.floor(Math.random() * 60)).padStart(2, '0');

async function shot(send, out, name) {
  fs.mkdirSync(out, { recursive: true });
  await sleep(500);
  let data;
  try { ({ data } = await send('Page.captureScreenshot', { format: 'png' })); }
  catch { await sleep(1500); ({ data } = await send('Page.captureScreenshot', { format: 'png' })); }
  fs.writeFileSync(path.join(out, `${name}.png`), Buffer.from(data, 'base64'));
}

async function clickByText(send, selector, text) {
  const i = await evaluate(send, `[...document.querySelectorAll(${JSON.stringify(selector)})].findIndex(e => e.textContent.trim() === ${JSON.stringify(text)})`);
  if (i < 0) return false;
  await evaluate(send, `document.querySelectorAll(${JSON.stringify(selector)})[${i}].scrollIntoView({ block: 'center' })`);
  await sleep(300);
  await clickSelector(send, selector, i);
  return true;
}

const formatState = (send, scope) => evaluate(send, `JSON.stringify([...document.querySelectorAll('${scope} .opt-seg .opt-chip')].map(b => [b.textContent.trim(), b.getAttribute('aria-checked')]))`);
const facts = send => evaluate(send, `JSON.stringify([...document.querySelectorAll('.sid-row')].map(r => [r.querySelector('.sid-row-tx')?.textContent.trim(), r.querySelector('.sid-row-rt')?.textContent.trim()]))`);
const acceptCookies = send => evaluate(send, `[...document.querySelectorAll('button')].find(b => b.textContent.trim() === 'Прийняти всі')?.click()`);

async function fromPractitionerDetail(send, base, out) {
  await nav(send, `${base}/me/feed?group=discover`, 3000);
  await passDisciplinesGate(send);
  await acceptCookies(send);
  await sleep(600);
  await clickSelector(send, '.fc-card--clickable', 0);
  await sleep(1000);
  console.log('practitioner:', await evaluate(send, `document.querySelector('.prd-hero-title')?.textContent`));
  const pressed = await evaluate(send, `document.querySelector('.prd-follow')?.getAttribute('aria-pressed')`);
  if (pressed === 'false') { await clickSelector(send, '.prd-follow', 0); await sleep(1000); }

  if (!await clickByText(send, '.dk-act', 'Запросити')) throw new Error('no «Запросити» dock key');
  await sleep(700);
  console.log('detail step, format on open:', await formatState(send, '.prd-request'));
  await clickByText(send, '.prd-request .opt-chip', 'Групове');
  await sleep(300);
  console.log('after picking «Групове»:   ', await formatState(send, '.prd-request'));
  await clickByText(send, '.prd-request .opt-chip', 'Індивідуальне');
  await sleep(300);
  console.log('back to «Індивідуальне»:   ', await formatState(send, '.prd-request'));

  await clickSelector(send, '.prd-request .dtf-trigger', 0);
  await sleep(400);
  await clickSelector(send, '.dtf-nav[aria-label="Наступний місяць"]', 0);
  await sleep(200);
  await clickSelector(send, '.dtf-day:not([disabled])', 0);
  await sleep(300);
  await evaluate(send, `(() => {
    const set = (el, v) => { el.value = v; el.dispatchEvent(new Event('change', { bubbles: true })); };
    set(document.querySelector('.prd-request select[name="interest-request-time-h"]'), '11');
    set(document.querySelector('.prd-request select[name="interest-request-time-m"]'), '${MINUTE}');
  })()`);
  await sleep(300);
  await shot(send, out, 'detail-step');
  await clickByText(send, '.dk-act', 'Надіслати');
  await sleep(1500);
  const ok = await evaluate(send, `document.querySelector('.prd-request .flow-inline-message-success')?.textContent?.trim()`);
  console.log('detail send:', ok ?? ('REFUSED: ' + await evaluate(send, `document.querySelector('.prd-request .flow-inline-message')?.textContent?.trim()`)));
  if (!ok) throw new Error('PractitionerDetail proposal was not sent');
}

async function openCalendarStep(send, base) {
  await nav(send, `${base}/calendar`, 3000);
  await acceptCookies(send);
  const idx = await evaluate(send, `[...document.querySelectorAll('.fcal-cell')].findIndex(c => c.classList.contains('fcal-cell--today')) + 1`);
  if (idx < 1) throw new Error('no cell after today');
  await clickSelector(send, '.fcal-cell', idx);
  await sleep(700);
  await clickSelector(send, '.fcal-panel .asr', 1);
  await sleep(900);
}

async function fromCalendar(send, base, out) {
  await openCalendarStep(send, base);
  // The step asks WHO first; with more than one followed practitioner nothing is preselected.
  await clickByText(send, '.csp .opt-chip', 'Феодосія Свидригайло');
  await sleep(300);
  console.log('calendar step, format on open:', await formatState(send, '.csp'));
  await clickByText(send, '.csp .opt-seg .opt-chip', 'Групове');
  await sleep(300);
  console.log('after picking «Групове»:     ', await formatState(send, '.csp'));
  await evaluate(send, `(() => {
    const set = (el, v) => { el.value = v; el.dispatchEvent(new Event('change', { bubbles: true })); };
    set(document.querySelector('select[name="propose-time-h"]'), '15');
    set(document.querySelector('select[name="propose-time-m"]'), '${MINUTE}');
  })()`);
  await sleep(300);
  await evaluate(send, `document.querySelector('.csp-actions .flow-btn-publish').scrollIntoView({ block: 'center' })`);
  await shot(send, out, 'calendar-step');
  await clickSelector(send, '.csp-actions .flow-btn-publish', 0);
  await sleep(1500);
  const status = await evaluate(send, `document.querySelector('.fcal-panel [role=status]')?.textContent?.trim()`);
  console.log('calendar send:', status ?? ('REFUSED: ' + await evaluate(send, `document.querySelector('.csp .flow-inline-message-error')?.textContent?.trim()`)));
  if (!status) throw new Error('calendar proposal was not sent');
}

// Opens the «Інтерес» sub-view and waits for ITS rows. For a practitioner who is also a Host the sub-view exists on
// the Teacher facet only, and the `?view=interest` deep link is what puts that hat on — but the same load can leave
// the cell holding the Host sub-view's items under the selected «Інтерес» tab, which renders «За вашим запитом
// нічого не знайдено» over a non-empty inbox (most loads, against an unchanged database). So a load is retried
// until the tab is selected AND rows of its own kind are there; 0 means every attempt lost that race.
async function openInterest(send, base, group) {
  for (let attempt = 0; attempt < 6; attempt++) {
    await nav(send, `${base}/me/feed?group=${group}&view=interest`, 5000);
    await acceptCookies(send);
    const rows = await evaluate(send, `document.querySelector('.seg-item.seg-on')?.textContent.trim() === 'Інтерес' ? document.querySelectorAll('.fd .fc-card--default.fc-card--clickable').length : -1`);
    if (rows > 0) return rows;
    // The other shape of the same load: the hat is on, the tab is offered, and pressing it loads its own rows.
    await nav(send, `${base}/me/feed?group=${group}`, 4000);
    if (await clickByText(send, '.seg-item', 'Інтерес')) {
      await sleep(2500);
      const pressed = await evaluate(send, `document.querySelectorAll('.fd .fc-card--default.fc-card--clickable').length`);
      if (pressed > 0) return pressed;
    }
  }
  return 0;
}

async function readSheets(send, base, group, out, name, max) {
  const n = await openInterest(send, base, group);
  console.log(`${group} «Інтерес» rows:`, n);
  const seen = [];
  for (let i = 0; i < Math.min(n, max); i++) {
    if (i > 0) await openInterest(send, base, group);
    await clickSelector(send, '.fd .fc-card--default.fc-card--clickable', i);
    await sleep(1200);
    const f = await facts(send);
    seen.push(f);
    console.log(`  row ${i}:`, await evaluate(send, `document.querySelector('.sid-hero-title')?.textContent?.trim()`), f);
    if (i === 0) await shot(send, out, name);
  }
  return seen;
}

async function main() {
  const [mode = 'student', email = 's2.student@demo.flowos.ua', pass = 'Demo!S2#2026', out = '.tmp/6768', port = 9222, base = 'http://host.containers.internal:5000'] = process.argv.slice(2);
  const { send } = await connect(port);
  await setup(send, { dom: true });
  await setDeviceMetrics(send, 390, 844);
  await nav(send, `${base}/me/feed`);
  console.log('login:', await fillAndSubmitLogin(send, email, pass));
  await setTheme(send, base, 'light');

  if (mode === 'student') {
    if (!process.env.SKIP_DETAIL) await fromPractitionerDetail(send, base, path.join(out, '390-light'));
    if (!process.env.SKIP_CALENDAR) await fromCalendar(send, base, path.join(out, '390-light'));
    const seen = await readSheets(send, base, 'favorites', path.join(out, '390-light'), 'student-sheet', 2);
    const formats = seen.map(s => JSON.parse(s).find(f => f[0] === 'Формат')?.[1]).sort();
    if (!formats.includes('Групове') || !formats.includes('Індивідуальне')) throw new Error('student sheets did not read back both formats: ' + formats);
    for (const [w, h, theme] of [[390, 844, 'dark'], [1440, 900, 'light'], [1440, 900, 'dark']]) {
      await setDeviceMetrics(send, w, h);
      await setTheme(send, base, theme);
      const dir = path.join(out, `${w}-${theme}`);
      await openCalendarStep(send, base);
      await evaluate(send, `document.querySelector('.csp-actions .flow-btn-publish').scrollIntoView({ block: 'center' })`);
      await shot(send, dir, 'calendar-step');
      await readSheets(send, base, 'favorites', dir, 'student-sheet', 1);
    }
  } else {
    const seen = await readSheets(send, base, 'bookings', path.join(out, '390-light'), 'practitioner-sheet', 1);
    if (!seen.length || seen.some(s => !JSON.parse(s).some(f => f[0] === 'Формат' && f[1]))) throw new Error('a practitioner sheet has no «Формат» fact');
  }
  console.log('PASS');
  process.exit(0);
}

main().catch(e => { console.error('ERROR', e.message ?? e); process.exit(1); });
