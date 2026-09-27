// SPDX-License-Identifier: Apache-2.0
// #6420 — drive the host's «Викладачі» cell for real: invite, withdraw, re-invite, (as the
// practitioner) accept, then pause/resume/end — reading the row's own status marker and the
// PractitionerDetail dock after each transition. A screenshot proves a key EXISTS; only the click,
// against the live dev DB, proves it reaches a domain operation that accepts it (Definition of Done).
//
// Usage: node probe-6420-collaboration-dock.js <cdp-port> <base-url> <out-dir>
const fs = require('fs');
const path = require('path');
const C = require('./_cdp.js');

const [, , portArg, baseArg, outArg] = process.argv;
const PORT = Number(portArg || 9222);
const BASE = baseArg || 'http://host.containers.internal:5000';
const OUT = outArg || '.tmp/v6420';

const HOST_EMAIL = 'lotus.dnipro@demo.flowos.ua';
const HOST_PASS = 'Demo!Studio#2026';
const PRACT_EMAIL = 's7.host@demo.flowos.ua';
const PRACT_PASS = 'Demo!S7#2026';
const PRACT_NAME = 'Зборислав Данилко';

const shot = async (send, name) => {
  const { data } = await send('Page.captureScreenshot', { format: 'png' });
  fs.mkdirSync(OUT, { recursive: true });
  fs.writeFileSync(path.join(OUT, name + '.png'), Buffer.from(data, 'base64'));
};

async function login(send, email, pass) {
  await C.nav(send, `${BASE}/account/sign-in`, 3000);
  // The cookie-consent overlay sits over the auth-sheet dock key at this viewport and swallows the
  // click otherwise (plain JS, no Blazor handler — a scripted click is fine here).
  await C.evaluate(send, `document.querySelector('[data-cc-accept-all]')?.click()`);
  await C.sleep(400);
  const r = await C.fillAndSubmitLogin(send, email, pass);
  console.log(`login ${email}: ${r}`);
  await C.sleep(1200);
}

// Finds the practitioner's row on the «Викладачі» cell and returns its own status marker text
// (fc-status-label), or null if the row carries none.
async function readRowStatus(send) {
  await C.nav(send, `${BASE}/me/feed?group=practitioners`, 3500);
  for (let i = 0; i < 40 && !(await C.evaluate(send,
    `[...document.querySelectorAll('.fc-card--clickable')].some(e => e.textContent.includes(${JSON.stringify(PRACT_NAME)}))`)); i++) await C.sleep(250);
  return JSON.parse(await C.evaluate(send, `(() => {
    const cards = [...document.querySelectorAll('.fc-card--clickable')].filter(e => e.offsetParent !== null);
    const idx = cards.findIndex(e => e.textContent.includes(${JSON.stringify(PRACT_NAME)}));
    if (idx < 0) return JSON.stringify({ found: false });
    const label = cards[idx].querySelector('.fc-status-label');
    return JSON.stringify({ found: true, idx, statusLabel: label ? label.textContent.trim() : null });
  })()`));
}

async function openRow(send) {
  const before = await readRowStatus(send);
  if (!before.found) throw new Error(`no «Викладачі» card for ${PRACT_NAME}`);
  await C.evaluate(send, `[...document.querySelectorAll('.fc-card--clickable')].filter(e => e.offsetParent !== null)[${before.idx}].scrollIntoView({block:'center'})`);
  await C.sleep(300);
  await C.clickSelector(send, '.fc-card--clickable', before.idx);
  for (let i = 0; i < 24 && !(await C.evaluate(send, `!!document.querySelector('.prd-shell')`)); i++) await C.sleep(250);
  await C.sleep(400);
  return before;
}

async function readSheet(send) {
  return JSON.parse(await C.evaluate(send, `JSON.stringify({
    sheet: !!document.querySelector('.prd-shell'),
    relationship: !!document.querySelector('.prd-relationship'),
    standing: document.querySelector('.prd-rel-standing')?.textContent?.trim() ?? null,
    since: document.querySelector('.prd-rel-since')?.textContent?.trim() ?? null,
    dockKeys: [...document.querySelectorAll('.dk-act')].map(b => ({
      label: b.querySelector('.dk-inner span')?.textContent?.trim(),
      disabled: b.disabled,
      danger: b.classList.contains('dk-act--danger'),
    })),
  })`));
}

async function clickDockKeyByLabel(send, label) {
  const idx = await C.evaluate(send, `[...document.querySelectorAll('.dk-act')].findIndex(b => b.querySelector('.dk-inner span')?.textContent?.trim() === ${JSON.stringify(label)})`);
  if (idx < 0) throw new Error(`no dock key labelled "${label}"`);
  return C.clickSelector(send, '.dk-act', idx);
}

async function clickChipByText(send, containerSelector, text) {
  const idx = await C.evaluate(send, `[...document.querySelectorAll(${JSON.stringify(containerSelector + ' .opt-chip')})].findIndex(b => b.textContent.includes(${JSON.stringify(text)}))`);
  if (idx < 0) throw new Error(`no chip containing "${text}" in ${containerSelector}`);
  return C.clickSelector(send, containerSelector + ' .opt-chip', idx);
}

(async () => {
  const { send } = await C.connect(PORT);
  await C.setup(send);
  await C.setDeviceMetrics(send, 390, 844);

  // 1. Clean baseline — no standing.
  await login(send, HOST_EMAIL, HOST_PASS);
  let row = await readRowStatus(send);
  console.log('1. baseline row status:', JSON.stringify(row));
  if (row.statusLabel) throw new Error(`expected no standing, row already shows "${row.statusLabel}"`);
  await openRow(send);
  await shot(send, '1-no-standing-sheet');
  let sheet = await readSheet(send);
  console.log('   sheet:', JSON.stringify(sheet));
  if (sheet.relationship) throw new Error('relationship section should be absent with no standing');
  const inviteKey = sheet.dockKeys.find(k => !k.label?.includes('Назад'));
  console.log('   invite key:', JSON.stringify(inviteKey));

  // 2. Invite — real click.
  console.log('2. clicking invite key…');
  await clickDockKeyByLabel(send, inviteKey.label);
  await C.sleep(1200);
  row = await readRowStatus(send);
  console.log('   row status after invite:', JSON.stringify(row));
  if (row.statusLabel !== 'Запрошено') throw new Error(`expected "Запрошено" after invite, got "${row.statusLabel}"`);
  await openRow(send);
  sheet = await readSheet(send);
  await shot(send, '2-invited-sheet');
  console.log('   sheet after invite:', JSON.stringify(sheet));
  if (sheet.standing !== 'Запрошено') throw new Error(`relationship standing expected "Запрошено", got "${sheet.standing}"`);
  const withdrawKey = sheet.dockKeys.find(k => k.label === 'Відкликати');
  if (!withdrawKey) throw new Error('expected a Відкликати key — the studio sent this invite');

  // 3. Withdraw — real click.
  console.log('3. clicking Відкликати…');
  await clickDockKeyByLabel(send, 'Відкликати');
  await C.sleep(1200);
  row = await readRowStatus(send);
  console.log('   row status after withdraw:', JSON.stringify(row));
  if (row.statusLabel !== 'Відкликано') throw new Error(`expected "Відкликано" after withdraw, got "${row.statusLabel}"`);
  await openRow(send);
  sheet = await readSheet(send);
  await shot(send, '3-withdrawn-sheet');
  const inviteAgainKey = sheet.dockKeys.find(k => k.label === 'Запросити знову');
  if (!inviteAgainKey) throw new Error('expected "Запросити знову" after withdraw');

  // 4. Invite again — real click, sets it back to Invited/Studio for the practitioner to accept.
  console.log('4. clicking Запросити знову…');
  await clickDockKeyByLabel(send, 'Запросити знову');
  await C.sleep(1200);
  row = await readRowStatus(send);
  console.log('   row status after re-invite:', JSON.stringify(row));
  if (row.statusLabel !== 'Запрошено') throw new Error(`expected "Запрошено" after re-invite, got "${row.statusLabel}"`);

  // 5. As the PRACTITIONER — accept the invite through their own collaborations page.
  console.log('5. logging in as the practitioner to accept…');
  await login(send, PRACT_EMAIL, PRACT_PASS);
  await C.nav(send, `${BASE}/practitioner/collaborations`, 3000);
  await C.sleep(800);
  const acceptClicked = await C.evaluate(send, `(() => { const b = [...document.querySelectorAll('button')].find(x => x.textContent.trim() === 'Прийняти'); return !!b; })()`);
  console.log('   accept button present:', acceptClicked);
  if (!acceptClicked) throw new Error('no Прийняти button on the practitioner collaborations page');
  const idx = await C.evaluate(send, `[...document.querySelectorAll('button')].findIndex(x => x.textContent.trim() === 'Прийняти')`);
  await C.clickSelector(send, 'button', idx);
  await C.sleep(1500);
  await shot(send, '5-practitioner-accepted');

  // 6. Back as the STUDIO — Active, Pause + End offered.
  console.log('6. back as the studio — expect Active…');
  await login(send, HOST_EMAIL, HOST_PASS);
  row = await readRowStatus(send);
  console.log('   row status after accept:', JSON.stringify(row));
  if (row.statusLabel !== 'Співпрацюєте') throw new Error(`expected "Співпрацюєте" after accept, got "${row.statusLabel}"`);
  await openRow(send);
  sheet = await readSheet(send);
  await shot(send, '6-active-sheet');
  console.log('   sheet:', JSON.stringify(sheet));
  if (!sheet.dockKeys.find(k => k.label === 'Призупинити')) throw new Error('expected Призупинити on Active');
  if (!sheet.dockKeys.find(k => k.label === 'Завершити' && k.danger)) throw new Error('expected a Danger Завершити on Active');

  // 7. Pause — real click.
  console.log('7. clicking Призупинити…');
  await clickDockKeyByLabel(send, 'Призупинити');
  await C.sleep(1200);
  row = await readRowStatus(send);
  console.log('   row status after pause:', JSON.stringify(row));
  if (row.statusLabel !== 'Призупинено') throw new Error(`expected "Призупинено" after pause, got "${row.statusLabel}"`);
  await openRow(send);
  sheet = await readSheet(send);
  await shot(send, '7-paused-sheet');
  if (!sheet.dockKeys.find(k => k.label === 'Відновити')) throw new Error('expected Відновити — the STUDIO paused it, so the studio may resume it');

  // 8. Resume — real click.
  console.log('8. clicking Відновити…');
  await clickDockKeyByLabel(send, 'Відновити');
  await C.sleep(1200);
  row = await readRowStatus(send);
  console.log('   row status after resume:', JSON.stringify(row));
  if (row.statusLabel !== 'Співпрацюєте') throw new Error(`expected "Співпрацюєте" after resume, got "${row.statusLabel}"`);

  // 9. End — reveals the reason picker, stays disabled until chosen, then a real click.
  console.log('9. clicking Завершити…');
  await openRow(send);
  await clickDockKeyByLabel(send, 'Завершити');
  await C.sleep(800);
  sheet = await readSheet(send);
  const confirmBefore = sheet.dockKeys.find(k => k.danger);
  console.log('   confirm key before a reason:', JSON.stringify(confirmBefore));
  if (!confirmBefore || confirmBefore.disabled !== true) throw new Error('expected the Danger confirm key disabled before a reason is picked');
  await shot(send, '9-end-reason-picker');

  await clickChipByText(send, '.op-inline', 'За взаємною згодою');
  await C.sleep(500);
  sheet = await readSheet(send);
  const confirmAfter = sheet.dockKeys.find(k => k.danger);
  console.log('   confirm key after a reason:', JSON.stringify(confirmAfter));
  if (!confirmAfter || confirmAfter.disabled !== false) throw new Error('expected the Danger confirm key ENABLED after a reason is picked');

  await clickDockKeyByLabel(send, confirmAfter.label);
  await C.sleep(1200);
  row = await readRowStatus(send);
  console.log('   row status after end:', JSON.stringify(row));
  if (row.statusLabel !== 'Завершено') throw new Error(`expected "Завершено" after end, got "${row.statusLabel}"`);
  await openRow(send);
  sheet = await readSheet(send);
  await shot(send, '10-ended-sheet');
  if (!sheet.dockKeys.find(k => k.label === 'Запросити знову')) throw new Error('expected "Запросити знову" after Ended');

  console.log('\nPASS — every #6420 transition reached the domain and the row reflected it back.');
  process.exit(0);
})().catch(e => { console.error(e); process.exit(1); });
