// SPDX-License-Identifier: Apache-2.0
// #7112 — VenuesPage ?edit= dirty guard driven for real: a Rooms card is clicked with a real mouse event, the name is
// typed (native setter + input), then ?edit= is moved to another hall through Blazor's own navigation. A dirty form keeps
// its text and the URL goes back to the hall being edited; once the sheet is closed the other hall opens. Shots 390/1440.
// Usage: node probe-7112-venues-guard.js 9222 <base> <email> <pass> <outDir> <otherHallId>
const fs = require('fs');
const { connect, setup, nav, fillAndSubmitLogin, isDisciplinesGateActive, passDisciplinesGate, sleep, evaluate, setDeviceMetrics, clickSelector } = require('./_cdp.js');
const [port, base, email, pass, outDir, otherId] = process.argv.slice(2);
const state = `JSON.stringify({ edit: new URL(location.href).searchParams.get('edit'), name: document.querySelector('input.ven-input')?.value ?? null, sheet: !!document.querySelector('.ven-sheet') })`;
const typeName = (v) => `(() => { const el = document.querySelector('input.ven-input'); const s = Object.getOwnPropertyDescriptor(Object.getPrototypeOf(el), 'value').set; s.call(el, ${JSON.stringify(v)}); el.dispatchEvent(new Event('input',{bubbles:true})); el.dispatchEvent(new Event('change',{bubbles:true})); })()`;
(async () => {
  fs.mkdirSync(outDir, { recursive: true });
  const { ws, send } = await connect(Number(port));
  await setup(send);
  await nav(send, base + '/me/feed'); await sleep(1500);
  await fillAndSubmitLogin(send, email, pass); await sleep(3000);
  if (await isDisciplinesGateActive(send)) await passDisciplinesGate(send);
  for (const vp of [[1440, 900], [390, 844]]) {
    await setDeviceMetrics(send, vp[0], vp[1], { mobile: vp[0] < 700 });
    await nav(send, base + '/settings?active=rooms'); await sleep(3500);
    await evaluate(send, `localStorage.setItem('flowos-consent', JSON.stringify({essential:true,analytics:true,marketing:true,decided:true,v:2}))`);
    console.log(vp[0], 'cards ', await evaluate(send, `document.querySelectorAll('.rm-card').length`));
    console.log(vp[0], 'click ', await clickSelector(send, '.rm-card', 0)); await sleep(3000);
    console.log(vp[0], 'opened', await evaluate(send, state));
    await evaluate(send, typeName('Typed but unsaved')); await sleep(600);
    console.log(vp[0], 'typed ', await evaluate(send, state));
    await evaluate(send, `window.__same = 1; Blazor.navigateTo('/practitioner/venues?edit=${otherId}')`); await sleep(1500);
    console.log(vp[0], 'samedoc', await evaluate(send, `window.__same === 1`));
    console.log(vp[0], 'dirty ', await evaluate(send, state));
    const r = await send('Page.captureScreenshot', { format: 'png' });
    fs.writeFileSync(`${outDir}/venues-guard-${vp[0]}.png`, Buffer.from(r.data, 'base64'));
    for (const type of ['mousePressed', 'mouseReleased']) await send('Input.dispatchMouseEvent', { type, x: 4, y: 4, button: 'left', clickCount: 1 });
    await sleep(1000);
    console.log(vp[0], 'closed', await evaluate(send, state));
    await evaluate(send, `Blazor.navigateTo('/practitioner/venues?edit=${otherId}')`); await sleep(1500);
    console.log(vp[0], 'clean ', await evaluate(send, state));
  }
  ws.close();
})().catch(e => { console.error('PROBE ERROR', e); process.exit(1); });
