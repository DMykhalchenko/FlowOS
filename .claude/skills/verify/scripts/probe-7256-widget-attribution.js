// SPDX-License-Identifier: Apache-2.0
// #7256 — a booking made through the widget keeps the campaign its visitor arrived with, and the studio's
// host reads it beside the booking. The stand page is opened with utm_source/utm_campaign plus two
// parameters that must NOT travel (utm_id, ref); a guest is booked through the frame with real clicks;
// the caller then reads the stored row. With HOST_EMAIL/HOST_PASSWORD it signs in as the studio's host,
// opens the class and reads the «Джерело» line on that booking's row — and counts the rows without one,
// which is the control: the line is drawn for the booking that has a source and for no other.
// Usage: SMS_LOG=<file> node probe-7256-widget-attribution.js <cdpPort> <standBase> <appBase> <outDir>
const fs = require('fs');
const { connect, setup, nav, sleep, evaluate, setDeviceMetrics, fillAndSubmitLogin } = require('./_cdp.js');
const [port, stand, app, outDir] = process.argv.slice(2);

(async () => {
  fs.mkdirSync(outDir, { recursive: true });
  const { ws, send } = await connect(Number(port));
  await setup(send);
  await setDeviceMetrics(send, 390, 844, { mobile: true });
  const frameSession = async () => {
    const tree = await send('Page.getFrameTree');
    const f = (tree.frameTree.childFrames || []).map(x => x.frame).find(x => (x.url + (x.unreachableUrl || '')).includes('/embed/s/'));
    if (!f || f.unreachableUrl) return null;
    const { executionContextId } = await send('Page.createIsolatedWorld', { frameId: f.id, worldName: 'probe' });
    return { eval: async (expression) => (await send('Runtime.evaluate', { expression, contextId: executionContextId, returnByValue: true, awaitPromise: true })).result.value };
  };
  const mouse = async (x, y) => { for (const type of ['mousePressed', 'mouseReleased']) await send('Input.dispatchMouseEvent', { type, x, y, button: 'left', clickCount: 1 }); };
  const clickIn = async (frame, selector) => { const b = JSON.parse(await frame.eval(`(() => { const e = document.querySelector(${JSON.stringify(selector)}); if (!e) return 'null'; e.scrollIntoView({ block: 'center' }); const r = e.getBoundingClientRect(); return JSON.stringify({ x: r.left + r.width / 2, y: r.top + r.height / 2 }); })()`)); if (!b) throw new Error('no element ' + selector); await mouse(b.x, b.y); await sleep(1400); };
  const shot = async (name) => { const r = await send('Page.captureScreenshot', { format: 'png' }); fs.writeFileSync(`${outDir}/${name}.png`, Buffer.from(r.data, 'base64')); };

  await nav(send, `${stand}/door.html?utm_source=instagram&utm_campaign=blogger_x&utm_id=42&ref=friend`); await sleep(2500);
  const b = JSON.parse(await evaluate(send, `JSON.stringify((r => ({ x: r.left + r.width / 2, y: r.top + r.height / 2 }))(document.querySelector('booking-door').shadowRoot.querySelector('button').getBoundingClientRect()))`));
  await mouse(b.x, b.y); await sleep(4500);
  console.log('frame url    ', (await evaluate(send, `document.querySelector('iframe').src`)).replace(/^[^?]*/, ''));
  const frame = await frameSession();
  if (!frame) throw new Error('the frame did not render');
  while (await frame.eval(`document.querySelectorAll('.bw-row').length`)) await clickIn(frame, '.bw-row');
  const chosen = await frame.eval(`(() => { const c = document.querySelector('.bw-class'); return c.querySelector('.bw-class-time').textContent.trim() + ' ' + c.querySelector('.bw-class-name').textContent.trim() + ' / day ' + document.querySelector('.bw-day--sel b').textContent; })()`);
  await clickIn(frame, '.bw-class'); await sleep(1200);

  const type = (name, value) => frame.eval(`(() => { const el = document.querySelector("input[name='${name}']"); if (!el) return 'NO FIELD ${name}'; const set = Object.getOwnPropertyDescriptor(Object.getPrototypeOf(el), 'value').set; set.call(el, ${JSON.stringify(value)}); el.dispatchEvent(new Event('input', { bubbles: true })); el.dispatchEvent(new Event('change', { bubbles: true })); return 'typed'; })()`);
  const phone = '+38067' + String(Date.now()).slice(-7);
  await type('widget-phone', phone); await sleep(400); await clickIn(frame, '.bw-foot .bw-confirm'); await sleep(1500);
  await type('widget-name', 'Utm Probe'); await sleep(400); await clickIn(frame, '.bw-foot .bw-confirm'); await sleep(2500);
  const sms = JSON.parse(fs.readFileSync(process.env.SMS_LOG, 'utf8').trim().split('\n').pop());
  await type('widget-code', ((sms.sms.sms || sms.sms).text.match(/\d{4,8}/) || [])[0]); await sleep(400); await clickIn(frame, '.bw-foot .bw-confirm'); await sleep(3500);
  console.log('booked       ', chosen, '→', await frame.eval(`document.querySelector('.bw-lead')?.textContent.trim() ?? document.querySelector('.bw-error')?.textContent.trim() ?? 'NO VERDICT'`));
  console.log('PHONE', phone);

  if (process.env.HOST_EMAIL && process.env.SLOT_ID) {
    await nav(send, `${app}/account/sign-in`); await sleep(1500);
    await fillAndSubmitLogin(send, process.env.HOST_EMAIL, process.env.HOST_PASSWORD);
    await nav(send, `${app}/me/event/${process.env.SLOT_ID}`); await sleep(4500);
    console.log('host sees    ', await evaluate(send, `JSON.stringify({ rows: [...document.querySelectorAll('.ev-signup-item')].map(r => [r.querySelector('.ev-signup-name')?.textContent.trim(), r.querySelector('.ev-signup-src')?.textContent.trim() ?? null]) })`));
    await evaluate(send, `document.querySelector('.ev-signup-src')?.scrollIntoView({ block: 'center' })`); await sleep(500);
    await shot('host-source-390-light');
  }
  ws.close();
})().catch(e => { console.error('PROBE ERROR', e); process.exit(1); });
