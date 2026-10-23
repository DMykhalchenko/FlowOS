// SPDX-License-Identifier: Apache-2.0
// #8226 — the slot edit routes: finds slot ids from the schedule page, opens /practitioner/events/{id}/edit and /admin/schedule/{id}/edit.
// Usage: node probe-8226-edit.js <wsPort> <baseUrl> <email> <password> <outDir> <W>x<H> <light|dark>
const fs = require('fs');
const { connect, setup, nav, sleep, evaluate, fillAndSubmitLogin, setDeviceMetrics, setTheme, captureFullPage } = require('./_cdp');

const [port, base, email, pass, outDir, vp, theme] = process.argv.slice(2);
const [W, H] = vp.split('x').map(Number);

async function main() {
  fs.mkdirSync(outDir, { recursive: true });
  const { ws, send } = await connect(port);
  await setup(send);
  await setTheme(send, base, theme);
  await nav(send, base + '/me/feed');
  await sleep(1500);
  await fillAndSubmitLogin(send, email, pass);
  await sleep(3500);
  await setDeviceMetrics(send, W, H, { mobile: W < 1024 });
  await nav(send, base + '/calendar');
  await sleep(3000);
  const links = await evaluate(send, `JSON.stringify([...new Set([...document.querySelectorAll('a[href]')].map(a=>a.getAttribute('href')).filter(h=>/\\/(events|schedule|book)\\/[0-9a-f-]{36}/.test(h)))].slice(0,8))`);
  console.log('slot links:', links);
  const ids = process.argv[9] ? process.argv[9].split(",") : [...new Set((links.match(/[0-9a-f]{8}-[0-9a-f-]{27}/g) || []))].slice(0, 2);
  for (const id of ids) for (const r of [`/practitioner/events/${id}/edit`, `/admin/schedule/${id}/edit`]) {
    await nav(send, base + r);
    await sleep(3000);
    const info = await evaluate(send, `JSON.stringify({ at: location.pathname + location.search, h: (document.querySelector('h1,h2')||{}).textContent?.trim().slice(0,60), txt: document.body.innerText.trim().slice(0,160).replace(/\\n/g,' / ') })`);
    fs.writeFileSync(`${outDir}/edit${r.replace(/[\/{}]/g, '_')}-${theme}-${vp}.png`, Buffer.from(await captureFullPage(send, W, H), 'base64'));
    console.log(r, info);
  }
  ws.close();
  process.exit(0);
}
main().catch(e => { console.error('ERR', e.message); process.exit(1); });
