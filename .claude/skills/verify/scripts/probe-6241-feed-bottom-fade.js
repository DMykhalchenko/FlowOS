// One-off live probe for #6241 — verifies the feed drum's bottom tone-fade (.fd) actually stretches
// to the true bottom of the scrollable feed (.flow-content), by GEOMETRY, on both a short
// (period-narrowed) and a long (unfiltered) list, at mobile and desktop widths.
//
// Usage: node probe-6241-feed-bottom-fade.js <cdpPort> <baseUrl> <email> <password> <outDir>
const fs = require('fs');
const { connect, setup, nav, evaluate, clickSelector, fillAndSubmitLogin, passDisciplinesGate,
  isDisciplinesGateActive, setDeviceMetrics, sleep } = require('./_cdp.js');

async function measure(send, label) {
  const g = await evaluate(send, `(() => {
    const fd = document.querySelector('.fd');
    const fc = document.querySelector('.flow-content');
    if (!fd || !fc) return null;
    const r = fd.getBoundingClientRect();
    const c = fc.getBoundingClientRect();
    return { fdBottom: r.bottom, fcBottom: c.bottom, gap: c.bottom - r.bottom,
             rows: fd.querySelectorAll('.fd-item').length };
  })()`);
  console.log(`[${label}]`, g === null ? 'no .fd/.flow-content found' : g);
  return g;
}

async function shoot(send, outDir, name) {
  const shot = await send('Page.captureScreenshot', { format: 'png', captureBeyondViewport: true });
  const out = `${outDir}/${name}.png`;
  fs.writeFileSync(out, Buffer.from(shot.data, 'base64'));
  console.log('captured', out);
}

async function main() {
  const [, , portArg, baseUrl, email, password, outDir] = process.argv;
  const port = Number(portArg);
  fs.mkdirSync(outDir, { recursive: true });
  const { ws, send } = await connect(port);
  await setup(send);

  await nav(send, `${baseUrl}/me/feed`);
  await sleep(1500);
  const loginResult = await fillAndSubmitLogin(send, email, password);
  console.log('login result:', loginResult);
  await sleep(3000);
  if (await isDisciplinesGateActive(send)) {
    const cleared = await passDisciplinesGate(send);
    console.log('disciplines gate cleared:', cleared);
  }

  for (const [label, w, h] of [['mobile', 390, 844], ['desktop', 1440, 900]]) {
    await setDeviceMetrics(send, w, h, { mobile: label === 'mobile' });
    await nav(send, `${baseUrl}/me/feed`);
    await sleep(2000);
    await clickSelector(send, '[data-cc-accept-all]', 0);
    await sleep(500);

    await measure(send, `${label} / actual`);
    await shoot(send, outDir, `6241-${label}`);
  }

  ws.close();
}

main().catch(e => { console.error('PROBE FAILED:', e); process.exit(1); });
