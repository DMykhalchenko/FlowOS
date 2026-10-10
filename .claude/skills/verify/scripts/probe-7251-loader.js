// SPDX-License-Identifier: Apache-2.0
// #7251, ADR-0024 — the booking widget end to end FROM THE PASTED SNIPPET, on a genuinely cross-site stand
// page: the loader draws the trigger in the studio's colour, a real click opens the frame, the frame
// reports ready, a real click on the scrim closes it and returns focus, Escape closes it, and the three
// analytics events reach the studio's page with no personal data. With SMS_LOG set it also books a guest
// through the frame and reads the booking_complete event. The undeclared-origin stand is the control: the
// same snippet there ends in the loader's own "unavailable" panel.
// Usage: node probe-7251-loader.js <cdpPort> <allowedStandBase> <refusedStandBase> <outDir>
const fs = require('fs');
const { connect, setup, nav, sleep, evaluate, setDeviceMetrics } = require('./_cdp.js');
const [port, allowed, refused, outDir] = process.argv.slice(2);

const host = `JSON.stringify((() => { const d = document.querySelector('booking-door'); const b = d?.shadowRoot?.querySelector('button'); const f = document.querySelector('iframe');
  return { trigger: b ? { text: b.textContent, bg: b.style.background, ink: b.style.color, h: Math.round(b.getBoundingClientRect().height) } : null,
    frame: f ? f.src.replace(/^[^?]*\\?/, '?') : null, frameScheme: f ? f.style.colorScheme : null, overflow: document.documentElement.style.overflow,
    focusOnTrigger: d?.shadowRoot?.activeElement === b, down: d?.shadowRoot?.querySelector('[role=alertdialog]')?.textContent ?? null,
    events: window.__events, bodyChildren: document.body.children.length }; })())`;
const frameState = `JSON.stringify({ host: document.getElementById('bw-host')?.dataset.origin ?? null, lang: document.documentElement.lang, theme: document.documentElement.dataset.theme,
  title: document.getElementById('bw-title')?.textContent.trim() ?? null, focus: document.activeElement?.id || document.activeElement?.tagName, cookie: document.cookie,
  rows: document.querySelectorAll('.bw-row').length, classes: document.querySelectorAll('.bw-class').length, lead: document.querySelector('.bw-lead')?.textContent.trim() ?? null })`;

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
  const clickIn = async (frame, selector, nth = 0) => { const b = JSON.parse(await frame.eval(`(() => { const e = document.querySelectorAll(${JSON.stringify(selector)})[${nth}]; if (!e) return 'null'; e.scrollIntoView({ block: 'center' }); const r = e.getBoundingClientRect(); return JSON.stringify({ x: r.left + r.width / 2, y: r.top + r.height / 2 }); })()`)); if (!b) throw new Error('no element ' + selector); await mouse(b.x, b.y); await sleep(1300); };
  const log = async (label) => console.log(label.padEnd(13), await evaluate(send, host));

  // The control: the SAME snippet on a site the studio never declared.
  await nav(send, `${refused}/door.html`); await sleep(2500);
  await clickTrigger(); await sleep(13500);
  await log('undeclared');

  await nav(send, `${allowed}/door.html?lang=en`); await sleep(2500);
  await log('trigger');
  await clickTrigger(); await sleep(4500);
  await log('opened');
  let frame = await frameSession();
  if (!frame) throw new Error('declared origin: the frame did not render');
  console.log('in frame     ', await frame.eval(frameState));

  // A tap outside the sheet: the top-left corner of the frame is scrim at every width.
  await mouse(12, 12); await sleep(900);
  await log('scrim closed');

  await clickTrigger(); await sleep(4000);
  await send('Input.dispatchKeyEvent', { type: 'keyDown', key: 'Escape', code: 'Escape', windowsVirtualKeyCode: 27 });
  await send('Input.dispatchKeyEvent', { type: 'keyUp', key: 'Escape', code: 'Escape', windowsVirtualKeyCode: 27 });
  await sleep(900);
  await log('escape closed');

  await clickTrigger(); await sleep(4000);
  frame = await frameSession();
  while (await frame.eval(`document.querySelectorAll('.bw-row').length`)) await clickIn(frame, '.bw-row', 0);
  await clickIn(frame, '.bw-class', 0); await sleep(1200);
  console.log('chosen       ', await frame.eval(frameState));
  await log('selected');

  if (process.env.SMS_LOG) {
    const type = (name, value) => frame.eval(`(() => { const el = document.querySelector("input[name='${name}']"); if (!el) return 'NO FIELD ${name}'; const set = Object.getOwnPropertyDescriptor(Object.getPrototypeOf(el), 'value').set; set.call(el, ${JSON.stringify(value)}); el.dispatchEvent(new Event('input', { bubbles: true })); el.dispatchEvent(new Event('change', { bubbles: true })); return 'typed'; })()`);
    const phone = '+38067' + String(Date.now()).slice(-7);
    await type('widget-phone', phone); await sleep(400); await clickIn(frame, '.bw-foot .bw-confirm'); await sleep(1500);
    await type('widget-name', 'Loader Probe'); await sleep(400); await clickIn(frame, '.bw-foot .bw-confirm'); await sleep(2500);
    const sms = JSON.parse(fs.readFileSync(process.env.SMS_LOG, 'utf8').trim().split('\n').pop());
    await type('widget-code', (sms.sms.text.match(/\d{4,8}/) || [])[0]); await sleep(400); await clickIn(frame, '.bw-foot .bw-confirm'); await sleep(3500);
    console.log('booked       ', await frame.eval(frameState));
    const events = JSON.parse(await evaluate(send, host)).events;
    console.log('events       ', JSON.stringify(events));
    console.log('PII in events', JSON.stringify(events).includes(phone.slice(-7)) || JSON.stringify(events).includes('Loader Probe') ? 'YES — LEAK' : 'none');
    console.log('PHONE', phone);
  }

  for (const vp of [[390, 844], [1440, 900]]) for (const theme of ['light', 'dark']) for (const lang of ['uk', 'en']) {
    await setDeviceMetrics(send, vp[0], vp[1], { mobile: vp[0] < 700 });
    await nav(send, `${allowed}/door.html?lang=${lang}&theme=${theme}`); await sleep(2200);
    if (lang === 'uk' && theme === 'light') { const r = await send('Page.captureScreenshot', { format: 'png' }); fs.writeFileSync(`${outDir}/loader-${vp[0]}-trigger.png`, Buffer.from(r.data, 'base64')); }
    await clickTrigger(); await sleep(4200);
    const f = await frameSession();
    const s = f ? JSON.parse(await f.eval(frameState)) : null;
    const r = await send('Page.captureScreenshot', { format: 'png' });
    const path = `${outDir}/loader-${vp[0]}-${theme}-${lang}.png`;
    fs.writeFileSync(path, Buffer.from(r.data, 'base64')); console.log('captured', path, s ? `${s.lang}/${s.theme} «${s.title}»` : 'NO FRAME');
  }
  ws.close();
})().catch(e => { console.error('PROBE ERROR', e); process.exit(1); });
