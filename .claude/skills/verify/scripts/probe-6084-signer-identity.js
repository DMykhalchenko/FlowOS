// probe-6084-signer-identity.js — one-off verification for #6084: the new «Особа, що підписує» section
// on SubscriptionSettingsBody. Logs in as dev-owner@flowos.local (seeded with a Trialing Pro Subscription
// for this probe — see the verification notes in the PR), opens the practitioner «Підписка» tab, and
// REAL-fills + REAL-clicks the form: full name, the AccountHolder role chip, then Save. Asserts the
// success message renders. The DB-side proof (signer_full_name/signer_role actually persisted) is checked
// separately with a direct psql read, not by this script — this script is the browser half only.
const fs = require('fs');
const { connect, setup, nav, evaluate, fillAndSubmitLogin, setDeviceMetrics, setTheme, sleep } = require('./_cdp');

const port = process.argv[2] || '9222';
const base = process.argv[3] || 'http://host.containers.internal:5000';
const email = process.argv[4] || 'dev-owner@flowos.local';
const pass = process.argv[5] || 'DevOwner!2026';
const outDir = process.argv[6] || '.tmp';

const fail = m => { throw new Error(m); };
const route = '/practitioner/settings?active=subscription';

async function screenshot(send) {
  const shot = await send('Page.captureScreenshot', { format: 'png', captureBeyondViewport: true });
  return shot.data;
}

(async () => {
  const { send } = await connect(port);
  await setup(send, { dom: false });
  await nav(send, `${base}/me/feed`);
  console.log('login:', await fillAndSubmitLogin(send, email, pass));
  await sleep(1200);

  fs.mkdirSync(outDir, { recursive: true });

  await setTheme(send, base, 'light');
  await setDeviceMetrics(send, 1440, 900, { mobile: false });
  await nav(send, `${base}${route}`);
  await sleep(2500);

  const before = await evaluate(send, `document.querySelector('main')?.innerText || ''`);
  if (!before.toUpperCase().includes('ОСОБА, ЩО ПІДПИСУЄ')) fail('signer-identity section did not render on the subscription tab');
  console.log('PASS: «Особа, що підписує» section renders');

  const shotBefore = await screenshot(send);
  fs.writeFileSync(`${outDir}/6084-before-save.png`, Buffer.from(shotBefore, 'base64'));

  const filled = await evaluate(send, `
    (() => {
      const input = document.querySelector('input[name="signer-full-name"]');
      if (!input) return 'no-input';
      const setter = Object.getOwnPropertyDescriptor(window.HTMLInputElement.prototype, 'value').set;
      setter.call(input, 'Іваненко Іван Іванович');
      input.dispatchEvent(new Event('input', { bubbles: true }));
      input.dispatchEvent(new Event('change', { bubbles: true }));
      return 'ok';
    })()
  `);
  if (filled !== 'ok') fail(`could not fill the full-name field: ${filled}`);

  const clickedRole = await evaluate(send, `
    (() => {
      const chip = [...document.querySelectorAll('.opt-chip')].find(b => b.textContent.trim() === 'Власник акаунта');
      if (!chip) return false;
      chip.click();
      return true;
    })()
  `);
  if (clickedRole !== true && clickedRole !== 'true') fail('could not click the AccountHolder role chip');
  await sleep(400);

  const clickedSave = await evaluate(send, `
    (() => {
      const btn = document.querySelector('.sub-signer-key');
      if (!btn || btn.disabled) return btn ? 'disabled' : 'missing';
      btn.click();
      return true;
    })()
  `);
  if (clickedSave !== true && clickedSave !== 'true') fail(`could not click Зберегти for real: ${clickedSave}`);
  await sleep(1500);

  const after = await evaluate(send, `document.querySelector('main')?.innerText || ''`);
  if (!after.includes('Дані підписанта збережено')) fail('success message did not render after a real Save click');
  console.log('PASS: real click on Зберегти saved the signer identity and showed the success message');

  const shotAfter = await screenshot(send);
  fs.writeFileSync(`${outDir}/6084-after-save.png`, Buffer.from(shotAfter, 'base64'));

  console.log('DONE');
  process.exit(0);
})().catch(e => { console.error('FAIL:', e.message); process.exit(1); });
