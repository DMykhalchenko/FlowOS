// SPDX-License-Identifier: Apache-2.0
// #7250, ADR-0024 — the booking widget driven INSIDE A REAL CROSS-SITE FRAME. A stand page on one site
// (a raw IP) frames /embed/s/{slug} on another (host.containers.internal): same-site would let cookies
// flow and pass for the wrong reason. Proves: the declared origin is allowed to frame and an undeclared
// one is refused (the control, same run); the framed document has no cookie; real mouse clicks walk the
// steps to a class; the hand-off is a real link to the full booking page; the page keeps the frame's
// language after it turns interactive. Shots 390/1440 × light/dark.
// Usage: node probe-7250-embed-frame.js <cdpPort> <allowedStandBase> <refusedStandBase> <studioSlug> <outDir>
const fs = require('fs');
const { connect, setup, nav, sleep, setDeviceMetrics } = require('./_cdp.js');
const [port, allowed, refused, slug, outDir] = process.argv.slice(2);

// The frame is in-process in headless-shell (no separate CDP target), so its document is reached through
// an isolated world created in the frame — same DOM, and cross-SITE rules (cookies, framing) still apply,
// because those are decided by site, not by process.
const embedFrame = async (send) => {
  const tree = await send('Page.getFrameTree');
  return (tree.frameTree.childFrames || []).map(f => f.frame).find(f => (f.url + (f.unreachableUrl || '')).includes('/embed/s/')) || null;
};
const attach = async (send, frameId) => {
  const { executionContextId } = await send('Page.createIsolatedWorld', { frameId, worldName: 'probe' });
  return {
    eval: async (expression) => {
      const r = await send('Runtime.evaluate', { expression, contextId: executionContextId, returnByValue: true, awaitPromise: true });
      if (r.exceptionDetails) throw new Error(r.exceptionDetails.exception?.description || r.exceptionDetails.text);
      return r.result.value;
    },
  };
};
const state = `JSON.stringify({ url: location.pathname + location.search, lang: document.documentElement.lang, theme: document.documentElement.dataset.theme,
  cookie: document.cookie, title: document.querySelector('#bw-title')?.textContent.trim() ?? null,
  rows: [...document.querySelectorAll('.bw-row .bw-row-name')].map(e => e.textContent.trim()),
  days: document.querySelectorAll('.bw-day').length, openDays: document.querySelectorAll('.bw-day:not([disabled])').length,
  classes: [...document.querySelectorAll('.bw-class')].map(e => e.querySelector('.bw-class-time').textContent.trim() + ' ' + e.querySelector('.bw-class-name').textContent.trim()),
  chosen: document.querySelector('.bw-chosen')?.textContent.trim() ?? null,
  handoff: (a => a ? a.getAttribute('href') + ' target=' + a.target + ' rel=' + a.rel + ' fill=' + a.querySelector('rect')?.getAttribute('fill') + ' ink=' + getComputedStyle(a).color : null)(document.querySelector('.bw-confirm')),
  consent: !!document.querySelector('.cc, #cookie-consent, [class*="consent"]'), scripts: [...document.scripts].map(s => s.src.split('/').pop().split('?')[0]),
  bodyBg: getComputedStyle(document.body).backgroundColor, lead: document.querySelector('.bw-lead, .bw-nothing')?.textContent.trim() ?? null })`;

(async () => {
  fs.mkdirSync(outDir, { recursive: true });
  const { ws, send } = await connect(Number(port));
  await setup(send);
  // A real click: the element's centre is read in the FRAME's session, the mouse event is sent on the PAGE's —
  // the frame covers the viewport from (0,0), so the two coordinate spaces coincide.
  const click = async (frame, selector, nth = 0) => {
    const box = JSON.parse(await frame.eval(`(() => { const e = document.querySelectorAll(${JSON.stringify(selector)})[${nth}]; if (!e) return 'null'; e.scrollIntoView({ block: 'center' }); const r = e.getBoundingClientRect(); return JSON.stringify({ x: r.left + r.width / 2, y: r.top + r.height / 2 }); })()`));
    if (!box) throw new Error('no element ' + selector);
    for (const type of ['mousePressed', 'mouseReleased']) await send('Input.dispatchMouseEvent', { type, x: box.x, y: box.y, button: 'left', clickCount: 1 });
    await sleep(1200);
  };
  // Returns the frame's session when the embed document RENDERED, or the refusal Chrome recorded for it.
  const open = async (base, query = '') => {
    await nav(send, `${base}/?studio=${slug}${query}`); await sleep(4500);
    const f = await embedFrame(send);
    if (!f) return { refusal: 'no embed frame in the tree' };
    if (f.unreachableUrl) return { refusal: `blocked: ${f.url} (wanted ${f.unreachableUrl})` };
    return attach(send, f.id);
  };

  // The control first: the same frame, from a site the studio never declared.
  const denied = await open(refused);
  console.log('undeclared  ', denied.refusal ? 'REFUSED — ' + denied.refusal : 'FRAME RENDERED — ' + await denied.eval(state));

  let frame = await open(allowed, '&lang=en');
  if (frame.refusal) throw new Error('declared origin: ' + frame.refusal);
  console.log('declared    ', await frame.eval(state));
  const walk = async () => {
    for (let i = 0; i < 2; i++) {
      const rows = await frame.eval(`document.querySelectorAll('.bw-row').length`);
      if (!rows) break;
      await click(frame, '.bw-row', Math.min(1, rows - 1));
      console.log('picked      ', await frame.eval(state));
    }
    if (await frame.eval(`document.querySelectorAll('.bw-class').length`)) {
      await click(frame, '.bw-class', 0);
      console.log('chosen      ', await frame.eval(state));
      await click(frame, '.bw-back', 0);
      console.log('back        ', await frame.eval(state));
    }
  };
  await walk();

  // The booking leg (second slice): a guest proves a phone with a real code and is booked INSIDE the frame.
  // SMS_LOG is the file a local stand-in for the SMS provider appends each message to; without it the leg is skipped.
  if (process.env.SMS_LOG) {
    const type = (name, value) => frame.eval(`(() => { const el = document.querySelector("input[name='${name}']"); if (!el) return 'NO FIELD ${name}'; const set = Object.getOwnPropertyDescriptor(Object.getPrototypeOf(el), 'value').set; set.call(el, ${JSON.stringify(value)}); el.dispatchEvent(new Event('input', { bubbles: true })); el.dispatchEvent(new Event('change', { bubbles: true })); return 'typed'; })()`);
    const form = `JSON.stringify({ title: document.querySelector('#bw-title')?.textContent.trim(), fields: [...document.querySelectorAll('.bw-body input')].map(i => i.name), key: document.querySelector('.bw-foot .bw-confirm, .bw-foot .bw-ghost')?.textContent.trim() ?? null, error: document.querySelector('.bw-error')?.textContent.trim() ?? null, notes: [...document.querySelectorAll('.bw-note')].map(n => n.textContent.trim()), lead: document.querySelector('.bw-lead')?.textContent.trim() ?? null, cookie: document.cookie })`;
    const phone = '+38067' + String(Date.now()).slice(-7);
    await click(frame, '.bw-class', 0);
    console.log('phone step  ', await frame.eval(form));
    console.log('            ', await type('widget-phone', phone)); await sleep(500);
    await click(frame, '.bw-foot .bw-confirm'); await sleep(1500);
    console.log('name step   ', await frame.eval(form));
    console.log('            ', await type('widget-name', 'Probe Guest')); await sleep(500);
    await click(frame, '.bw-foot .bw-confirm'); await sleep(2500);
    console.log('code step   ', await frame.eval(form));
    const sms = fs.readFileSync(process.env.SMS_LOG, 'utf8').trim().split('\n').pop();
    const code = (JSON.parse(sms).sms.text.match(/\d{4,8}/) || [])[0];
    console.log('sms         ', JSON.parse(sms).recipients, code ? 'code read' : 'NO CODE in ' + sms);
    console.log('            ', await type('widget-code', '000000' === code ? '111111' : '000000')); await sleep(500);
    await click(frame, '.bw-foot .bw-confirm'); await sleep(2000);
    console.log('wrong code  ', await frame.eval(form));
    console.log('            ', await type('widget-code', code)); await sleep(500);
    await click(frame, '.bw-foot .bw-confirm'); await sleep(3500);
    console.log('booked      ', await frame.eval(form));
    console.log('PHONE', phone);
    await click(frame, '.bw-foot .bw-ghost'); await sleep(2500);
    console.log('book another', await frame.eval(state));
    if (await frame.eval(`document.querySelectorAll('.bw-class').length`)) {
      await click(frame, '.bw-class', 0); await sleep(1500);
      console.log('same class  ', await frame.eval(form));
      await click(frame, '.bw-foot .bw-confirm'); await sleep(3000);
      console.log('duplicate   ', await frame.eval(form));
    }
  }

  for (const vp of [[390, 844], [1440, 900]]) for (const theme of ['light', 'dark']) {
    await setDeviceMetrics(send, vp[0], vp[1], { mobile: vp[0] < 700 });
    frame = await open(allowed, `&theme=${theme}`);
    if (frame.refusal) throw new Error('shot: ' + frame.refusal);
    const rows = await frame.eval(`document.querySelectorAll('.bw-row').length`);
    if (theme === 'dark' && rows) { await click(frame, '.bw-row', 0); if (await frame.eval(`document.querySelectorAll('.bw-row').length`)) await click(frame, '.bw-row', 0); }
    const r = await send('Page.captureScreenshot', { format: 'png' });
    const path = `${outDir}/widget-${vp[0]}-${theme}.png`;
    fs.writeFileSync(path, Buffer.from(r.data, 'base64')); console.log('captured', path, JSON.parse(await frame.eval(state)).title);
  }
  ws.close();
})().catch(e => { console.error('PROBE ERROR', e); process.exit(1); });
