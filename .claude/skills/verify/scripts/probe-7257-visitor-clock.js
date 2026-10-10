// SPDX-License-Identifier: Apache-2.0
// #7257 — the booking widget's clock, from the pasted snippet on a cross-site stand page, with the BROWSER'S
// zone overridden. Proves the loader sends the zone the browser names, and that the sheet stays on the
// studio's clock: a visitor on another one is told whose clock it is, an online class adds their own time
// (with the weekday when it lands on another day for them), an in-person class never does. The studio's own
// zone is the control in the same run: nothing is added there.
// Usage: node probe-7257-visitor-clock.js <cdpPort> <standBase> <outDir> <onlineClassTitle>
const fs = require('fs');
const { connect, setup, nav, sleep, evaluate, setDeviceMetrics } = require('./_cdp.js');
const [port, stand, outDir, onlineTitle] = process.argv.slice(2);

const list = `JSON.stringify({ zone: document.querySelector('.bw-zone')?.textContent.trim() ?? null,
  day: document.querySelector('.bw-day--sel')?.textContent.replace(/\\s+/g, ' ').trim() ?? null,
  parts: [...document.querySelectorAll('.bw-part')].map(e => e.textContent.trim()),
  classes: [...document.querySelectorAll('.bw-class')].map(e => [e.querySelector('.bw-class-time').textContent.trim(), e.querySelector('.bw-class-name').textContent.trim(), e.querySelector('.bw-class-sub').textContent.trim()]) })`;
const facts = `JSON.stringify([...document.querySelectorAll('.fef-row')].map(r => r.textContent.replace(/\\s+/g, ' ').trim()))`;

(async () => {
  fs.mkdirSync(outDir, { recursive: true });
  const { ws, send } = await connect(Number(port));
  await setup(send);
  const frameSession = async () => {
    const tree = await send('Page.getFrameTree');
    const f = (tree.frameTree.childFrames || []).map(x => x.frame).find(x => (x.url + (x.unreachableUrl || '')).includes('/embed/s/'));
    if (!f || f.unreachableUrl) return null;
    const { executionContextId } = await send('Page.createIsolatedWorld', { frameId: f.id, worldName: 'probe' });
    return { eval: async (expression) => (await send('Runtime.evaluate', { expression, contextId: executionContextId, returnByValue: true, awaitPromise: true })).result.value };
  };
  const mouse = async (x, y) => { for (const type of ['mousePressed', 'mouseReleased']) await send('Input.dispatchMouseEvent', { type, x, y, button: 'left', clickCount: 1 }); };
  const clickTrigger = async () => { const b = JSON.parse(await evaluate(send, `JSON.stringify((r => ({ x: r.left + r.width / 2, y: r.top + r.height / 2 }))(document.querySelector('booking-door').shadowRoot.querySelector('button').getBoundingClientRect()))`)); await mouse(b.x, b.y); };
  const clickEl = async (frame, expression) => { const b = JSON.parse(await frame.eval(`(() => { const e = ${expression}; if (!e) return 'null'; e.scrollIntoView({ block: 'center' }); const r = e.getBoundingClientRect(); return JSON.stringify({ x: r.left + r.width / 2, y: r.top + r.height / 2 }); })()`)); if (!b) return false; await mouse(b.x, b.y); await sleep(1300); return true; };
  const shot = async (name) => { const r = await send('Page.captureScreenshot', { format: 'png' }); fs.writeFileSync(`${outDir}/${name}.png`, Buffer.from(r.data, 'base64')); };

  const openOn = async (zone, lang, theme) => {
    await send('Emulation.setTimezoneOverride', { timezoneId: zone });
    await nav(send, `${stand}/door.html`); await sleep(2200);
    await evaluate(send, `(() => { const d = document.querySelector('booking-door'); d.setAttribute('lang', '${lang}'); d.setAttribute('theme', '${theme}'); return 1; })()`);
    await clickTrigger(); await sleep(4500);
    const src = await evaluate(send, `document.querySelector('iframe')?.src ?? null`);
    const frame = await frameSession();
    if (!frame) throw new Error(`${zone}: the frame did not render`);
    while (await frame.eval(`document.querySelectorAll('.bw-row').length`)) await clickEl(frame, `document.querySelector('.bw-row')`);
    // The day that holds the online class.
    for (let i = 0; i < 14; i++) {
      if (await frame.eval(`[...document.querySelectorAll('.bw-class-name')].some(e => e.textContent.trim() === ${JSON.stringify(onlineTitle)} && e.parentElement.querySelector('.bw-class-sub').textContent.match(/Онлайн|Online/))`)) break;
      if (!await clickEl(frame, `[...document.querySelectorAll('.bw-day:not([disabled])')][${i}]`)) break;
    }
    return { frame, tz: new URL(src).searchParams.get('tz') };
  };
  const online = `[...document.querySelectorAll('.bw-class')].find(e => e.querySelector('.bw-class-sub').textContent.match(/Онлайн|Online/))`;
  const inPerson = `[...document.querySelectorAll('.bw-class')].find(e => !e.querySelector('.bw-class-sub').textContent.match(/Онлайн|Online/))`;

  for (const zone of ['Europe/Kyiv', 'Europe/Warsaw', 'Asia/Tokyo']) {
    await setDeviceMetrics(send, 390, 844, { mobile: true });
    const { frame, tz } = await openOn(zone, 'uk', 'light');
    console.log(`\n== ${zone} — loader sent tz=${tz}`);
    console.log('list      ', await frame.eval(list));
    if (await clickEl(frame, online)) { await sleep(1200); console.log('online    ', await frame.eval(facts)); await clickEl(frame, `document.querySelector('.bw-back')`); }
    if (await clickEl(frame, inPerson)) { await sleep(1200); console.log('in person ', await frame.eval(facts)); }
  }

  for (const vp of [[390, 844], [1440, 900]]) for (const theme of ['light', 'dark']) {
    await setDeviceMetrics(send, vp[0], vp[1], { mobile: vp[0] < 700 });
    const { frame } = await openOn('Europe/Warsaw', vp[0] === 390 ? 'uk' : 'en', theme);
    await shot(`clock-${vp[0]}-${theme}-list`);
    await clickEl(frame, online); await sleep(1500);
    await shot(`clock-${vp[0]}-${theme}-online`);
    console.log('captured', vp[0], theme);
  }
  ws.close();
})().catch(e => { console.error('PROBE ERROR', e); process.exit(1); });
