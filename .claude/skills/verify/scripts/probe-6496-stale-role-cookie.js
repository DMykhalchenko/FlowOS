// Probe for #6496 — does an ALREADY-signed-in account see a role granted to it in the DB only after
// re-authenticating? Signs in as a plain student, grants FlowOSRoles.Teacher directly via the caller
// (no RefreshSignInAsync — simulating SyntezProductionProvisioner.AttachHostAsync), then navigates to
// /admin/schedule/new on the SAME cookie (no new login) and reports whether the create form or the
// 403 access-denied page rendered.
const { connect, setup, setDeviceMetrics, fillAndSubmitLogin, nav, evaluate } = require('./_cdp.js');
const sleep = ms => new Promise(r => setTimeout(r, ms));

const [, , port, base, email, password] = process.argv;
if (!port || !base || !email || !password) {
  console.error('usage: node probe-6496-stale-role-cookie.js <port> <base> <email> <password>');
  process.exit(1);
}

(async () => {
  const { ws, send } = await connect(Number(port));
  await setup(send);
  await setDeviceMetrics(send, 1440, 900);
  await nav(send, base + '/me/feed');
  await sleep(1500);
  const loginResult = await fillAndSubmitLogin(send, email, password);
  console.log('login result:', loginResult, '(email:', email, ')');
  await sleep(2000);
  const afterSignIn = await evaluate(send, 'location.pathname');
  console.log('post-signin pathname:', afterSignIn);

  console.log('>>> pausing 10s for the DB role grant to happen out-of-band …');
  await sleep(10000);

  await nav(send, base + '/admin/schedule/new');
  const url = await evaluate(send, 'location.pathname');
  const h1 = await evaluate(send, "document.querySelector('h1')?.textContent ?? '(no h1)'");
  const bodyText = await evaluate(send, 'document.body.innerText.slice(0, 300)');
  console.log('after grant, nav to /admin/schedule/new -> pathname:', url);
  console.log('h1:', h1);
  console.log('body[0:300]:', bodyText);

  ws.close();
  process.exit(0);
})().catch(e => { console.error(e); process.exit(1); });
