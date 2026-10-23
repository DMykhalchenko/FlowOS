// SPDX-License-Identifier: Apache-2.0
// #8379 — an account with no password changes its e-mail by a code in SMS. Local dev DB ONLY: the probe nulls the account's password hash and
// sets a confirmed number through `podman exec flowos_db_1 psql`, signs in BEFORE doing so, and puts the hash back at the end.
// The dev server has no SMS provider, so the real «Зберегти» comes back with the provider-unavailable message — the send itself is covered by the
// integration tests with a capturing sender; no SMS leaves this run. The code step is reached by its `phase=email-code` query.
// Usage: node probe-8379-email-code.js <wsPort> <baseUrl> <email> <password> <outDir> <W>x<H>
const fs = require('fs');
const { execFileSync } = require('child_process');
const { connect, setup, nav, sleep, evaluate, fillAndSubmitLogin, setDeviceMetrics, setTheme, clickSelector, captureFullPage } = require('./_cdp');

const [port, base, email, pass, outDir, vp] = process.argv.slice(2);
const [W, H] = vp.split('x').map(Number);
const sql = (q) => execFileSync('podman', ['exec', 'flowos_db_1', 'psql', '-U', 'flowos', '-d', 'flowos', '-Atc', q]).toString().trim();

async function main() {
  fs.mkdirSync(outDir, { recursive: true });
  const hash = sql(`select "PasswordHash" from "AspNetUsers" where "Email" = '${email}'`);
  const { ws, send } = await connect(port);
  await setup(send);
  await setTheme(send, base, 'light');
  await nav(send, base + '/me/feed');
  await sleep(1500);
  await fillAndSubmitLogin(send, email, pass);
  await sleep(3500);
  try {
    sql(`update "AspNetUsers" set "PasswordHash" = null, "PhoneNumber" = '+380500000083', "PhoneNumberConfirmed" = true where "Email" = '${email}'`);
    await setDeviceMetrics(send, W, H, { mobile: W < 1024 });
    const shot = async (name) => { const out = `${outDir}/email-code-${name}-${vp}.png`; fs.writeFileSync(out, Buffer.from(await captureFullPage(send, W, H), 'base64')); console.log('captured', out); };
    const state = (label) => evaluate(send, `JSON.stringify({ label: ${JSON.stringify(label)}, at: location.pathname + location.search, password: !!document.querySelector('input[name=CurrentPassword]'), email: !!document.querySelector('input[name=Email]'), code: !!document.querySelector('input[name=Code]'), action: (document.querySelector('.sec-form')||{}).action, why: [...document.querySelectorAll('.sec-why')].map(e => e.textContent.trim()), msg: (document.querySelector('.sec .flow-inline-message')||{}).textContent, saveDisabled: ([...document.querySelectorAll('button')].find(b => /^(Зберегти|Підтвердити)$/.test(b.textContent.trim()))||{}).disabled })`).then((v) => console.log(v));

    await nav(send, base + '/settings?active=security'); await sleep(3000);
    await clickSelector(send, '.sec-email-toggle'); await sleep(1500);
    await state('1 passwordless, confirmed number'); await shot('1-address');

    await evaluate(send, `document.querySelector('input[name=Email]').value = 'probe-8379@demo.flowos.ua'`);
    await evaluate(send, `[...document.querySelectorAll('button')].find(b => b.textContent.trim() === 'Зберегти').setAttribute('data-probe', 'save')`);
    await clickSelector(send, '[data-probe="save"]'); await sleep(3500);
    await state('2 after a real «Зберегти»'); await shot('2-after-save');
    console.log('address unchanged', sql(`select "Email" from "AspNetUsers" where "Email" = '${email}'`) === email);

    await nav(send, base + '/settings?active=security&phase=email-code'); await sleep(3000);
    await state('3 code step'); await shot('3-code-step');
    await evaluate(send, `document.querySelector('input[name=Code]').value = '123456'`);
    await evaluate(send, `[...document.querySelectorAll('button')].find(b => b.textContent.trim() === 'Підтвердити').setAttribute('data-probe', 'confirm')`);
    await clickSelector(send, '[data-probe="confirm"]'); await sleep(3500);
    await state('4 code with no pending cookie'); await shot('4-no-cookie');
    console.log('address unchanged', sql(`select "Email" from "AspNetUsers" where "Email" = '${email}'`) === email);

    sql(`update "AspNetUsers" set "PhoneNumberConfirmed" = false where "Email" = '${email}'`);
    await nav(send, base + '/settings?active=security'); await sleep(3000);
    await clickSelector(send, '.sec-email-toggle'); await sleep(1500);
    await state('5 passwordless, number not confirmed'); await shot('5-no-number');
  } finally {
    sql(`update "AspNetUsers" set "PasswordHash" = '${hash}', "PhoneNumber" = null, "PhoneNumberConfirmed" = false where "Email" = '${email}'`);
  }
  ws.close();
  process.exit(0);
}
main().catch(e => { console.error('ERR', e.message); process.exit(1); });
