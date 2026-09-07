// One-off probe for #4731 — screenshot the AuthLangTheme toggle in both themes to confirm the
// theme-toggle glyph reads as a sun (not a crosshair) once dark theme is active.
const { connect, setup, nav, setTheme, sleep } = require('./_cdp.js');

async function shoot(send, w, h, outPath) {
  await sleep(300);
  const r = await send('Page.captureScreenshot', { format: 'png', clip: { x: 0, y: 0, width: w, height: h, scale: 1 } });
  require('fs').writeFileSync(outPath, Buffer.from(r.data, 'base64'));
}

async function main() {
  const port = process.argv[2] || 9222;
  const baseUrl = process.argv[3] || 'http://host.containers.internal:5000';
  const outDir = process.argv[4] || '.tmp/scratch-4731';
  require('fs').mkdirSync(outDir, { recursive: true });
  const w = 390, h = 844;

  const { send } = await connect(port);
  await setup(send);
  await send('Emulation.setDeviceMetricsOverride', { width: w, height: h, deviceScaleFactor: 1, mobile: true });

  const eff = await setTheme(send, baseUrl, 'dark');
  await nav(send, `${baseUrl}/account/sign-in`, 2500);
  console.log('theme effective:', await eff());
  await shoot(send, w, h, `${outDir}/live-sign-in-dark.png`);

  const effLight = await setTheme(send, baseUrl, 'light');
  await nav(send, `${baseUrl}/account/sign-in`, 2500);
  console.log('theme effective:', await effLight());
  await shoot(send, w, h, `${outDir}/live-sign-in-light.png`);

  process.exit(0);
}

main().catch(e => { console.error(e); process.exit(1); });
