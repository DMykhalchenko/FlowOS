#!/usr/bin/env node
// #8391 — /s/{slug}/book/{slot} against board SpaceBook / SpaceBookCode: the guest sheet. Anonymous, both themes,
// 390 and 1440, then the flow: name + new phone -> the code step.
// Usage: node probe-8391-space-book.js <cdpPort> <baseUrl> <outDir> <slug> <slotId>
const fs = require('fs');
const { connect, setup, setTheme, setDeviceMetrics, nav, evaluate, sleep } = require('./_cdp.js');
const [, , port = '9222', base = 'http://host.containers.internal:5000', outDir = '.tmp/book8391', slug, slotId] = process.argv;
const probe = `(() => {
  const q = s => document.querySelector(s);
  const cs = (s, p) => { const e = q(s); return e ? getComputedStyle(e)[p] : null; };
  const r = s => { const e = q(s); if (!e) return null; const b = e.getBoundingClientRect(); return [Math.round(b.left), Math.round(b.top), Math.round(b.width), Math.round(b.height)]; };
  return JSON.stringify({
    sheet: r('.bk-sheet'), sheetRadius: cs('.bk-sheet', 'borderTopLeftRadius'), sheetBg: cs('.bk-sheet', 'backgroundColor'),
    title: q('.bk-sheet-title')?.innerText, titleFont: cs('.bk-sheet-title', 'fontSize') + ' ' + cs('.bk-sheet-title', 'fontFamily'),
    teacher: q('.bk-sheet-sub')?.innerText, time: q('.bk-sheet-time')?.innerText, timeFont: cs('.bk-sheet-time', 'fontSize'), date: q('.bk-sheet-date')?.innerText,
    ways: [...document.querySelectorAll('.bk-pay-way')].map(e => e.innerText.replace(/\\n/g, ' | ') + ' [' + e.getAttribute('aria-checked') + ',' + Math.round(e.getBoundingClientRect().height) + ']'),
    fields: [...document.querySelectorAll('.bk-guest-pair input')].map(e => e.name + ' h=' + Math.round(e.getBoundingClientRect().height)),
    sw: [...document.querySelectorAll('.bk-switch')].map(e => e.getAttribute('aria-checked')),
    button: q('.bk-confirm-btn')?.innerText, buttonH: r('.bk-confirm-btn'), buttonBg: cs('.bk-confirm-btn', 'backgroundColor'), buttonColor: cs('.bk-confirm-btn', 'color'),
    scrollW: document.documentElement.scrollWidth, innerW: innerWidth,
  });
})()`;
(async () => {
  const { send } = await connect(port);
  await setup(send, {});
  fs.mkdirSync(outDir, { recursive: true });
  const url = `${base}/s/${slug}/book/${slotId}`;
  for (const theme of ['light', 'dark']) {
    await setTheme(send, base, theme);
    for (const [vp, w, h] of [['390', 390, 844], ['1440', 1440, 900]]) {
      await setDeviceMetrics(send, w, h);
      await nav(send, url, 3500);
      await evaluate(send, `document.querySelector('[data-cookie-consent]')?.remove()`);
      const shot = await send('Page.captureScreenshot', { format: 'png' });
      const fn = `${outDir}/book-${vp}-${theme}.png`;
      fs.writeFileSync(fn, Buffer.from(shot.data, 'base64'));
      console.log(fn, await evaluate(send, probe));
    }
  }
  // the flow, light 390: a blank name is refused, then name + new number reaches the code step
  await setTheme(send, base, 'light');
  await setDeviceMetrics(send, 390, 844);
  await nav(send, url, 3500);
  const setVal = (name, v) => `(() => { const e = document.querySelector('input[name=${name}]'); e.value = ${JSON.stringify(v)}; e.dispatchEvent(new Event('input', {bubbles:true})); e.dispatchEvent(new Event('change', {bubbles:true})); })()`;
  await evaluate(send, setVal('phone', '+380671238391'));
  await evaluate(send, `document.querySelector('.bk-confirm-btn').click()`);
  await sleep(1500);
  console.log('blank-name:', await evaluate(send, `document.querySelector('.bk-error-box')?.innerText ?? 'NO ERROR BOX'`));
  fs.writeFileSync(`${outDir}/book-390-light-noname.png`, Buffer.from((await send('Page.captureScreenshot', { format: 'png' })).data, 'base64'));
  await evaluate(send, setVal('fullname', 'Олена'));
  await evaluate(send, `document.querySelector('.bk-confirm-btn').click()`);
  await sleep(2500);
  console.log('code-step:', await evaluate(send, `JSON.stringify({code: !!document.querySelector('input[name=Code],input[name=code]'), prompt: document.querySelector('.bk-pay-prompt')?.innerText, err: document.querySelector('.bk-error-box')?.innerText ?? null})`));
  fs.writeFileSync(`${outDir}/book-390-light-code.png`, Buffer.from((await send('Page.captureScreenshot', { format: 'png' })).data, 'base64'));
  process.exit(0);
})().catch(e => { console.error(e); process.exit(1); });
