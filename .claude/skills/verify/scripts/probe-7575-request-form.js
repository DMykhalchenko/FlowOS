#!/usr/bin/env node
// #7575 layer 2/3 — /bring-flowos by the boards (Release.Conversion.OwnerRequest on): the form, the error and the done states at 390/1440 in both themes, and the real submit.
// Usage: node probe-7575-request-form.js <cdpPort> <baseUrl> <outDir>
const fs = require('fs');
const { connect, setup, setTheme, setDeviceMetrics, nav, evaluate, sleep } = require('./_cdp.js');
const [, , port = '9222', base = 'http://host.containers.internal:5000', outDir = '.tmp/shots7575'] = process.argv;
const city = 'Probe-' + Date.now();
const layout = `(() => { const r = s => { const e = document.querySelector(s); if (!e) return null; const b = e.getBoundingClientRect(); return [Math.round(b.left), Math.round(b.top), Math.round(b.width), Math.round(b.height)]; };
  return JSON.stringify({ scrollW: document.documentElement.scrollWidth, innerW: innerWidth, key: r('.rq-key'), consent: r('.rq-consent'), submitDisabled: document.querySelector('#cf-submit')?.disabled ?? null }); })()`;
const fill = (sel, v) => `(() => { const e = document.querySelector(${JSON.stringify(sel)}); e.value = ${JSON.stringify(v)}; e.dispatchEvent(new Event('input', {bubbles:true})); e.dispatchEvent(new Event('change', {bubbles:true})); })()`;
(async () => {
  const { send } = await connect(port);
  await setup(send, {});
  fs.mkdirSync(outDir, { recursive: true });
  for (const theme of ['light', 'dark']) {
    await setTheme(send, base, theme);
    for (const [vp, w, h] of [['390', 390, 844], ['1440', 1440, 900]]) {
      await setDeviceMetrics(send, w, h);
      for (const [state, url] of [['form', '/bring-flowos'], ['error', '/bring-flowos?error=space,city,contact&role=owner']]) {
        await nav(send, base + url, 2000);
        await evaluate(send, `document.querySelector('[data-cookie-consent]')?.remove()`);
        const shot = await send('Page.captureScreenshot', { format: 'png' });
        fs.writeFileSync(`${outDir}/${state}-${vp}-${theme}.png`, Buffer.from(shot.data, 'base64'));
        console.log(state, vp, theme, await evaluate(send, layout));
      }
    }
  }
  // the real action, 390 light: an invalid contact comes back as an error, then a valid one is saved
  await setTheme(send, base, 'light');
  await setDeviceMetrics(send, 390, 844);
  await nav(send, base + '/bring-flowos', 2000);
  await evaluate(send, `document.querySelector('[data-cookie-consent]')?.remove()`);
  console.log('initially disabled:', await evaluate(send, `document.querySelector('#cf-submit').disabled`));
  await evaluate(send, `document.querySelector('input[name=Role][value=teacher]').click()`);
  await evaluate(send, fill('#cf-space', 'Probe Space'));
  await evaluate(send, fill('#cf-city', city));
  await evaluate(send, fill('#cf-contact', 'not-a-contact'));
  console.log('enabled after fill:', !(await evaluate(send, `document.querySelector('#cf-submit').disabled`)));
  await evaluate(send, `document.querySelector('#cf-submit').click()`);
  await sleep(2500);
  console.log('after bad contact:', await evaluate(send, `location.pathname + location.search`));
  console.log('summary:', await evaluate(send, `document.querySelector('.rq-summary')?.textContent`));
  await evaluate(send, fill('#cf-contact', '+380 99 000 11 22'));
  await evaluate(send, `document.querySelector('#cf-submit').click()`);
  await sleep(2500);
  console.log('after good contact:', await evaluate(send, `location.pathname + location.search`));
  const shot = await send('Page.captureScreenshot', { format: 'png' });
  fs.writeFileSync(`${outDir}/done-390-light.png`, Buffer.from(shot.data, 'base64'));
  console.log('city used:', city);
  process.exit(0);
})().catch(e => { console.error(e); process.exit(1); });
