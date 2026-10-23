// SPDX-License-Identifier: Apache-2.0
// #8354 — the password sheet's dock «Зберегти» really POSTs the form: two passwords that differ must come back to /settings?active=security&error=password_mismatch
// with the password sheet open and the message drawn INSIDE it. Safe on any stand: the handler refuses before it touches the account.
// Usage: node probe-8354-password-dock-submit.js <wsPort> <baseUrl> <email> <password> <outDir>
const fs = require('fs');
const { connect, setup, nav, sleep, evaluate, fillAndSubmitLogin, setDeviceMetrics, setTheme, clickSelector, captureFullPage } = require('./_cdp');

const [port, base, email, pass, outDir] = process.argv.slice(2);

async function main() {
  fs.mkdirSync(outDir, { recursive: true });
  const { ws, send } = await connect(port);
  await setup(send);
  await setTheme(send, base, 'light');
  await nav(send, base + '/me/feed');
  await sleep(1500);
  await fillAndSubmitLogin(send, email, pass);
  await sleep(3500);
  await setDeviceMetrics(send, 390, 844, { mobile: true });
  await nav(send, base + '/settings?active=security');
  await sleep(3000);
  await clickSelector(send, '.sec-email-toggle');
  await sleep(1200);
  await clickSelector(send, '.sec-password-entry');
  await sleep(1500);
  await evaluate(send, `(() => { document.querySelector('input[name=CurrentPassword]').value = 'whatever'; document.querySelector('input[name=NewPassword]').value = 'One-Password-2026'; document.querySelector('input[name=ConfirmPassword]').value = 'Another-Password-2026'; })()`);
  await evaluate(send, `[...document.querySelectorAll('button')].find(b => b.textContent.trim() === 'Зберегти').setAttribute('data-probe', 'save')`);
  await clickSelector(send, '[data-probe="save"]');
  await sleep(3500);
  console.log('after save', await evaluate(send, `JSON.stringify({ at: location.pathname + location.search, sheet: !!document.querySelector('form[action="/account/change-password"]'), msgInSheet: (document.querySelector('.sps .flow-inline-message-error')||{}).textContent })`));
  fs.writeFileSync(`${outDir}/security-password-error-390.png`, Buffer.from(await captureFullPage(send, 390, 844), 'base64'));
  ws.close();
  process.exit(0);
}
main().catch(e => { console.error('ERR', e.message); process.exit(1); });
