// #6740 — drives the waitlist-join form end to end: opens it from the queue cell, reads what the body
// renders (no title, events as list rows, no table), picks an event and a client with real clicks, and
// presses the dock key. A screenshot shows the rows exist; only the press shows the pick reached the form.
//
// Control for the absences: the same read reports the client picker's search field and the event rows,
// which MUST be present, so "no h1 / no table" cannot pass on a sheet that never opened.
//
// Usage: node probe-6740-waitlist-join-form.js <wsPort> <baseUrl> <email> <password> <outDir> <clientQuery>
const fs = require('fs');
const { connect, setup, nav, evaluate, sleep, fillAndSubmitLogin, setDeviceMetrics, clickSelector, setTheme } = require('./_cdp');

const [port, base, email, pass, outDir, clientQuery] = process.argv.slice(2);
const ROUTE = '/me/feed?group=bookings&view=queue';

const READ = `JSON.stringify({
  sheet: !!document.querySelector('.jws-shell'),
  h1InSheet: document.querySelectorAll('.jws-shell h1, .jws-shell .jws-hero').length,
  tables: document.querySelectorAll('.jws-shell table').length,
  help: document.querySelectorAll('.jws-shell .flow-field-help').length,
  searchField: document.querySelectorAll('.jws-shell input[name="client-picker-search"]').length,
  eventLabel: document.querySelector('.jws-shell .flow-slot-picker .flow-field-label-text, .jws-shell .flow-slot-picker label')?.textContent.trim(),
  eventRows: [...document.querySelectorAll('.jws-shell .flow-slot-picker .fep-result-btn')].slice(0, 3).map(b => [...b.children].map(c => c.textContent.trim()).join(' | ')),
  eventRowCount: document.querySelectorAll('.jws-shell .flow-slot-picker .fep-result-btn').length,
  rowHeight: Math.round(document.querySelector('.jws-shell .flow-slot-picker .fep-result-btn')?.getBoundingClientRect().height || 0),
  selected: [...document.querySelectorAll('.jws-shell .flow-picker-selected')].map(e => e.textContent.trim().replace(/\\s+/g, ' ')),
  dock: [...document.querySelectorAll('.dock .dk-act')].filter(e => e.offsetParent).map(e => e.textContent.trim() + (e.disabled || e.classList.contains('is-dis') ? ' [disabled]' : '')),
  notice: document.querySelector('.jws-shell .flow-inline-message')?.textContent.trim() || null,
  queueRows: document.querySelectorAll('.fd-ct .asr').length,
})`;

async function shot(send, name) {
  fs.writeFileSync(`${outDir}/${name}.png`, Buffer.from((await send('Page.captureScreenshot', { format: 'png' })).data, 'base64'));
}

async function open(send) {
  await nav(send, base + ROUTE);
  await sleep(3000);
  // The cookie notice sits over the lower half of the sheet and swallows a click aimed at an event row —
  // the row's centre resolved to the notice, not the button, until it was dismissed.
  await evaluate(send, `document.querySelector('[data-cc-accept-all]')?.click()`);
  await sleep(600);
  // The join trigger is the queue cell's «+» row — the only .asr with a dialog popup.
  if (!await clickSelector(send, '.asr[aria-haspopup="dialog"]')) throw new Error('join trigger row not found');
  await sleep(2500);
}

async function main() {
  const { send } = await connect(port);
  await setup(send, { dom: true });
  await setDeviceMetrics(send, 390, 844, { mobile: true, deviceScaleFactor: 2 });
  await nav(send, base + '/me/feed');
  await sleep(1500);
  await fillAndSubmitLogin(send, email, pass);
  await sleep(2000);

  for (const theme of ['light', 'dark']) {
    await setTheme(send, base, theme);
    for (const [w, h, mobile] of [[390, 844, true], [1440, 900, false]]) {
      await setDeviceMetrics(send, w, h, { mobile, deviceScaleFactor: mobile ? 2 : 1 });
      await open(send);
      await shot(send, `6740-form-${w}-${theme}`);
      console.log(`== ${w} ${theme}:`, await evaluate(send, READ));
    }
  }

  // The act itself, once, at 390 light.
  await setTheme(send, base, 'light');
  await setDeviceMetrics(send, 390, 844, { mobile: true, deviceScaleFactor: 2 });
  await open(send);
  const before = JSON.parse(await evaluate(send, READ));
  await evaluate(send, `document.querySelector('.jws-shell .flow-slot-picker .fep-result-btn').scrollIntoView({ block: 'center', behavior: 'instant' })`);
  await sleep(300);
  await clickSelector(send, '.jws-shell .flow-slot-picker .fep-result-btn');
  await sleep(1200);
  console.log('== after event pick:', await evaluate(send, READ));

  await evaluate(send, `document.querySelector('.jws-shell input[name="client-picker-search"]').scrollIntoView({ block: 'center', behavior: 'instant' })`);
  await sleep(300);
  await clickSelector(send, '.jws-shell input[name="client-picker-search"]');
  await send('Input.insertText', { text: clientQuery });
  await evaluate(send, `document.querySelector('.jws-shell input[name="client-picker-search"]').dispatchEvent(new Event('change', { bubbles: true }))`);
  await sleep(500);
  await clickSelector(send, '.jws-shell .flow-search-row button');
  await sleep(2000);
  await clickSelector(send, '.jws-shell .flow-client-picker .fep-result-btn');
  await sleep(1200);
  await shot(send, '6740-picked-390-light');
  console.log('== after client pick:', await evaluate(send, READ));

  await clickSelector(send, '.dock .dk-act', 1);
  await sleep(3000);
  await shot(send, '6740-after-submit-390-light');
  const after = JSON.parse(await evaluate(send, READ));
  console.log('== after submit:', JSON.stringify(after));
  console.log(`queue rows: ${before.queueRows} before the form → ${after.queueRows} after submit; sheet still open: ${after.sheet}`);
  process.exit(0);
}

main().catch(e => { console.error(e); process.exit(1); });
