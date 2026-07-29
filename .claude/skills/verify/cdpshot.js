// Raw CDP screenshot — version-independent (bypasses the playwright/chromium version drift).
// Usage: node cdpshot.js <wsPort> <baseUrl> <email> <password> <outDir> <W>x<H> <route1> <route2> ...
// Launch chromium first:  chromium --headless=new --no-sandbox --remote-debugging-port=<wsPort> --user-data-dir=/tmp/cdp about:blank &
const fs = require('fs');
const { connect, setup, nav, sleep, fillAndSubmitLogin, isDisciplinesGateActive, passDisciplinesGate, setDeviceMetrics } = require('./_cdp');

const [port, base, email, pass, outDir, vp, ...routes] = process.argv.slice(2);
const [W, H] = vp.split('x').map(Number);

async function main() {
  const { ws, send } = await connect(port);
  await setup(send);

  // 1) go somewhere that requires auth → app redirects to the login page
  await nav(send, base + '/me/feed');
  await sleep(1500);
  // 2) fill + submit the login form (works for a standard POST form; also dispatches input events for Blazor)
  await fillAndSubmitLogin(send, email, pass);
  await sleep(3500);

  // 2b) disciplines hard-gate (#176) — see _cdp.js's passDisciplinesGate for the click sequence and
  //     why it verifies .disc-gate is actually gone instead of assuming the click worked.
  if (await isDisciplinesGateActive(send)) {
    const cleared = await passDisciplinesGate(send);
    if (!cleared)
      console.error('WARNING: disciplines gate-pass did not clear — screenshots below may still show the gate. Consider FLOWOS_SEED_PROFILE=demo + a pre-seeded account instead (see SKILL.md).');
  }

  // 3) mobile viewport
  await setDeviceMetrics(send, W, H, { mobile: true });

  for (const route of routes) {
    await nav(send, base + route);
    await sleep(1800);
    const shot = await send('Page.captureScreenshot', { format: 'png', captureBeyondViewport: true });
    const name = route.replace(/\//g, '-').replace(/^-/, '') || 'root';
    const out = `${outDir}/live-${name}.png`;
    fs.writeFileSync(out, Buffer.from(shot.data, 'base64'));
    console.log('captured', out);
  }
  ws.close();
  process.exit(0);
}
main().catch(e => { console.error('ERR', e.message); process.exit(1); });
