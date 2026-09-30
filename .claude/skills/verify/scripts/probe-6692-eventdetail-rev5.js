// FlowOS#6692 — EventDetail revision 5, live: teacher photo, time-state badge under the discount badge,
// no «Поки нікого». Positive controls sit in the SAME run as every absence assertion.
//
// Usage: node probe-6692-eventdetail-rev5.js <wsPort> <baseUrl> <outDir> <slotLive> <slotEnded> <slotNoPrice> <slotUpcoming>
const fs = require('fs');
const { connect, setup, setTheme, nav, sleep, evaluate, fillAndSubmitLogin,
        isDisciplinesGateActive, passDisciplinesGate, setDeviceMetrics, clearCookies } = require('./_cdp');

const [port, base, out, live, ended, noPrice, upcoming] = process.argv.slice(2);
const ACC = { email: 'stand.host@demo.flowos.ua', pass: 'Demo!Stand#2026' };

const read = `JSON.stringify({
  img: document.querySelector('.ev-hero .ev-person .ev-face img')?.getAttribute('src') ?? null,
  imgLoaded: (() => { const i = document.querySelector('.ev-hero .ev-person .ev-face img'); return !!i && i.complete && i.naturalWidth > 0; })(),
  face: document.querySelector('.ev-hero .ev-person .ev-face')?.textContent.trim() ?? null,
  priceHead: !!document.querySelector('.ev-price-head'),
  badges: [...document.querySelectorAll('.ev-price-head .ev-badges > *')].map(e => e.className.split(' ')[0] + ':' + e.textContent.trim()),
  stateInBadges: document.querySelectorAll('.ev-price-head .ev-badges .ev-state').length,
  stateInPlace: document.querySelectorAll('.ev-where .ev-state').length,
  stateAll: document.querySelectorAll('.ev-state').length,
  stateText: document.querySelector('.ev-state')?.textContent.trim() ?? null,
  stateRightGap: (() => { const s = document.querySelector('.ev-state'); const c = s?.closest('.ev-where-tx, .ev-price-head'); if (!s || !c) return null; return Math.round(c.getBoundingClientRect().right - s.getBoundingClientRect().right); })(),
  nobody: document.body.textContent.includes('Поки нікого'),
})`;

async function shot(send, name) {
  const r = await send('Page.captureScreenshot', { format: 'png' });
  fs.writeFileSync(`${out}/${name}.png`, Buffer.from(r.data, 'base64'));
}

(async () => {
  fs.mkdirSync(out, { recursive: true });
  const { send } = await connect(port);
  await setup(send);
  await setDeviceMetrics(send, 390, 844);
  await nav(send, `${base}/account/sign-in`, 2500);
  console.log('login:', await fillAndSubmitLogin(send, ACC.email, ACC.pass));
  await sleep(3000);
  if (await isDisciplinesGateActive(send)) { console.log('gate passed:', await passDisciplinesGate(send)); await sleep(2500); }

  const scenes = [['live', live], ['ended', ended], ['noprice', noPrice], ['upcoming', upcoming]];
  for (const [w, h, wname] of [[390, 844, 'm'], [1440, 900, 'd']]) {
    await setDeviceMetrics(send, w, h);
    for (const theme of ['light', 'dark']) {
      await setTheme(send, base, theme);
      for (const [name, id] of scenes) {
        if (name === 'live' && theme === 'light' && w === 390) console.log('url-after-nav-check start');
        await nav(send, `${base}/me/event/${id}`, 3500);
        const d = JSON.parse(await evaluate(send, read));
        console.log(`${wname}/${theme}/${name}: ${JSON.stringify(d)}`);
        await shot(send, `${wname}-${theme}-${name}`);
      }
    }
  }
  process.exit(0);
})().catch(e => { console.error(e); process.exit(1); });
