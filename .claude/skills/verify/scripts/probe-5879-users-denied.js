// FlowOS#5879 — a signed-in studio Host must be refused /platform/users AND leave no audit trail of a read.
// Usage: node probe-5879-users-denied.js <wsPort> <baseUrl> <outDir> <email> <password>
const fs = require('fs');
const { connect, setup, nav, sleep, evaluate, fillAndSubmitLogin, setDeviceMetrics } = require('./_cdp');
const [port, base, outDir, email, password] = process.argv.slice(2);
(async () => {
  fs.mkdirSync(outDir, { recursive: true });
  const { send, ws } = await connect(port);
  await setup(send);
  await nav(send, `${base}/account/sign-in`, 2500);
  await fillAndSubmitLogin(send, email, password);
  await sleep(1500);
  await setDeviceMetrics(send, 390, 844, { deviceScaleFactor: 1 });
  await nav(send, `${base}/platform/users`, 3500);
  const r = JSON.parse(await evaluate(send, `JSON.stringify({
    path: location.pathname,
    denied: !!document.querySelector('.us .us-state a[href="/me/feed"]'),
    field: !!document.querySelector('.us input.us-fld-in'),
    rows: document.querySelectorAll('.us-ac, .us-dv').length,
    text: /dup\\.olena|380/.test(document.body.innerText)
  })`));
  const { data } = await send('Page.captureScreenshot', { format: 'png' });
  fs.writeFileSync(`${outDir}/denied-390.png`, Buffer.from(data, 'base64'));
  console.log(JSON.stringify(r));
  const ok = r.path === '/platform/users' && r.denied && !r.field && r.rows === 0 && !r.text;
  console.log(ok ? 'DENIED-OK' : 'DENIED-FAIL');
  ws.close(); process.exit(ok ? 0 : 1);
})().catch(e => { console.error(e); process.exit(3); });
