// SPDX-License-Identifier: Apache-2.0
// Live probe for #6667 — the student's «Запропонувати заняття» step in the calendar day-panel.
// Logs in as a demo student, follows a practitioner (the step's picker offers followed ones only), then from
// /calendar proposes a session for a FUTURE day with a real click, and proves a second identical one is refused.
// Shoots the step at 390 and 1440, light and dark, into <outDir>/<viewport>/.
const fs = require('fs');
const path = require('path');
const { connect, setup, nav, evaluate, clickSelector, sleep, fillAndSubmitLogin, passDisciplinesGate, setDeviceMetrics, setTheme } = require('./_cdp.js');

// A fresh minute per run, so the FIRST proposal is never a duplicate of an earlier run's.
const MINUTE = String(Math.floor(Math.random() * 60)).padStart(2, '0');

async function shot(send, dir, name) {
  fs.mkdirSync(dir, { recursive: true });
  await evaluate(send, `window.scrollTo(0, 0)`);
  await sleep(500);
  let data;
  try { ({ data } = await send('Page.captureScreenshot', { format: 'png' })); }
  catch { await sleep(1500); ({ data } = await send('Page.captureScreenshot', { format: 'png' })); }
  fs.writeFileSync(path.join(dir, `${name}.png`), Buffer.from(data, 'base64'));
}

async function openStep(send) {
  const idx = await evaluate(send, `(() => {
    const cells = [...document.querySelectorAll('.fcal-cell')];
    const t = cells.findIndex(c => c.classList.contains('fcal-cell--today'));
    const i = t >= 0 ? t + 1 : -1;
    return i;
  })()`);
  if (idx < 0) throw new Error('no cell after today');
  await clickSelector(send, '.fcal-cell', idx);
  await sleep(700);
  const rows = await evaluate(send, `document.querySelectorAll('.fcal-panel .asr').length`);
  if (rows !== 2) throw new Error('expected 2 assist rows, got ' + rows);
  await clickSelector(send, '.fcal-panel .asr', 1);
  await sleep(900);
  return idx;
}

async function pickPractitioner(send) {
  const i = await evaluate(send, `[...document.querySelectorAll('.csp .opt-chip')].findIndex(b => b.textContent.includes('Юрчишина'))`);
  if (i >= 0) { await clickSelector(send, '.csp .opt-chip', i); await sleep(300); }
}

async function setTimeAndSend(send) {
  await pickPractitioner(send);
  await evaluate(send, `(() => {
    const set = (el, v) => { el.value = v; el.dispatchEvent(new Event('change', { bubbles: true })); };
    set(document.querySelector('select[name="propose-time-h"]'), '14');
    set(document.querySelector('select[name="propose-time-m"]'), '${MINUTE}');
  })()`);
  await sleep(300);
  const enabled = await evaluate(send, `!document.querySelector('.csp-actions .flow-btn-publish').disabled`);
  await evaluate(send, `document.querySelector('.csp-actions .flow-btn-publish').scrollIntoView({ block: 'center' })`);
  await sleep(400);
  await clickSelector(send, '.csp-actions .flow-btn-publish', 0);
  await sleep(1500);
  return enabled;
}

async function main() {
  const [port = 9222, base = 'http://host.containers.internal:5000', email = 's2.student@demo.flowos.ua', pass = 'Demo!S2#2026', out = '.tmp/6667'] = process.argv.slice(2);
  const { send } = await connect(port);
  await setup(send, { dom: true });
  await setDeviceMetrics(send, 390, 844);

  await nav(send, `${base}/me/feed`);
  console.log('login:', await fillAndSubmitLogin(send, email, pass));
  await nav(send, `${base}/me/feed?group=discover`, 3000);
  await passDisciplinesGate(send);
  await sleep(800);

  // Follow a practitioner: open the first discover row, press «Стежити» if not already following.
  await clickSelector(send, '.fc-card--clickable', 0);
  await sleep(1000);
  console.log('practitioner:', await evaluate(send, `document.querySelector('.prd-hero-title')?.textContent`));
  const pressed = await evaluate(send, `document.querySelector('.prd-follow')?.getAttribute('aria-pressed')`);
  if (pressed === 'false') { await clickSelector(send, '.prd-follow', 0); await sleep(1000); }
  console.log('following:', await evaluate(send, `document.querySelector('.prd-follow')?.getAttribute('aria-pressed')`));

  await setTheme(send, base, 'light');
  await nav(send, `${base}/calendar`, 3000);
  await evaluate(send, `[...document.querySelectorAll('button')].find(b => b.textContent.trim() === 'Прийняти всі')?.click()`);
  await sleep(500);
  await openStep(send);
  const followedOptions = await evaluate(send, `document.querySelector('.csp .op-static-value, .csp .op-trigger')?.textContent?.trim()`);
  console.log('step open; practitioner control shows:', followedOptions);
  await shot(send, path.join(out, '390'), 'step-light');

  console.log('--- first proposal (expect success) ---');
  const en1 = await setTimeAndSend(send);
  const status = await evaluate(send, `document.querySelector('.fcal-panel [role=status]')?.textContent?.trim()`);
  console.log('send enabled:', en1, '| status:', status);
  if (!status) { console.log('PANEL AFTER:', await evaluate(send, `document.querySelector('.fcal-panel')?.innerText`)); console.log('ERR:', await evaluate(send, `document.querySelector('.csp .flow-inline-message-error')?.textContent`)); await shot(send, path.join(out, '390'), 'debug'); console.log('FAIL: no confirmation'); process.exit(2); }
  await shot(send, path.join(out, '390'), 'sent-light');

  console.log('--- second identical proposal (expect refusal) ---');
  await clickSelector(send, '.fcal-panel .asr', 1);
  await sleep(900);
  await setTimeAndSend(send);
  const err = await evaluate(send, `document.querySelector('.csp .flow-inline-message-error')?.textContent?.trim()`);
  console.log('refusal:', err);
  if (!err) { console.log('FAIL: duplicate not refused'); process.exit(2); }
  await shot(send, path.join(out, '390'), 'refused-light');
  await setTheme(send, base, 'dark');
  await nav(send, `${base}/calendar`, 3000);
  await openStep(send);
  await shot(send, path.join(out, '390'), 'step-dark');

  await setDeviceMetrics(send, 1440, 900);
  await setTheme(send, base, 'light');
  await nav(send, `${base}/calendar`, 3000);
  await openStep(send);
  await shot(send, path.join(out, '1440'), 'step-light');
  await setTheme(send, base, 'dark');
  await nav(send, `${base}/calendar`, 3000);
  await openStep(send);
  await shot(send, path.join(out, '1440'), 'step-dark');

  console.log('PASS: proposal created live, duplicate refused live.');
  process.exit(0);
}

main().catch(e => { console.error('ERROR', e); process.exit(1); });
