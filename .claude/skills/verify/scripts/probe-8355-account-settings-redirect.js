// SPDX-License-Identifier: Apache-2.0
// #8355 — /account/settings and /account/settings/security must land in the /settings tree, not on /error/404.
// Usage: node probe-8355-account-settings-redirect.js <wsPort> <baseUrl> <email> <password>
const { connect, setup, nav, sleep, evaluate, fillAndSubmitLogin, setDeviceMetrics, setTheme } = require('./_cdp');

const [port, base, email, pass] = process.argv.slice(2);

async function main() {
  const { ws, send } = await connect(port);
  await setup(send);
  await setTheme(send, base, 'light');
  await nav(send, base + '/me/feed');
  await sleep(1500);
  await fillAndSubmitLogin(send, email, pass);
  await sleep(3500);
  await setDeviceMetrics(send, 1440, 900, { mobile: false });
  for (const path of ['/account/settings', '/account/settings/security', '/account/settings/security?success=unlinked', '/error/404']) {
    await nav(send, base + path);
    await sleep(3000);
    console.log(path, '->', await evaluate(send, 'location.pathname + location.search'));
  }
  ws.close();
  process.exit(0);
}
main().catch(e => { console.error('ERR', e.message); process.exit(1); });
