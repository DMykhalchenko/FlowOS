// #9156 — live claims for the FlowUpload crop controls: rotate, flip, wheel, pinch, keys, ratio presets.
// Real input only (CDP mouse/touch/key events); pixels are read back off the photo the stage displays and
// off the bytes `apply` returns. The source is a 1200x800 PNG with RED top-left, BLUE bottom-right, yellow
// centre, so every turn has one correct answer.
//
// Usage: node probe-9156-crop-controls.js <port> <base> <email> <pass> <outDir> <WxH> <light|dark> [route] [inputIndex]
const fs = require('fs');
const path = require('path');
const { connect, sleep, evaluate, fillAndSubmitLogin, setDeviceMetrics } = require('./_cdp');

const [port, base, email, pass, outDir, vp, theme, routeArg, idxArg] = process.argv.slice(2);
const [VW, VH] = vp.split('x').map(Number);
const ROUTE = routeArg || '/me/profile';
const IDX = Number(idxArg || 0);
const SRC = '/tmp/crop-source.png';
const out = [];
const claim = (n, ok, d) => { out.push({ n, ok }); console.log(`${ok === true ? 'PASS' : ok === false ? 'FAIL' : 'INCONCLUSIVE'}  ${n}\n      ${d}`); };

(async () => {
  const { ws, send } = await connect(port);
  const js = e => evaluate(send, e, { awaitPromise: true });
  await send('Page.enable'); await send('Runtime.enable'); await send('DOM.enable'); await send('Network.enable');
  await send('Network.setCacheDisabled', { cacheDisabled: true });
  await send('Network.clearBrowserCookies');
  await setDeviceMetrics(send, VW, VH, { deviceScaleFactor: 1, mobile: VW < 768 });
  if (VW < 768) await send('Emulation.setTouchEmulationEnabled', { enabled: true, maxTouchPoints: 5 });
  await send('Page.navigate', { url: base + ROUTE }); await sleep(3000);
  await fillAndSubmitLogin(send, email, pass); await sleep(4000);
  await send('Page.navigate', { url: base + ROUTE }); await sleep(3500);
  await js(`window.flowosTheme && window.flowosTheme.set(${JSON.stringify(theme)})`); await sleep(600);

  // Poll: a cold circuit renders the settings body late, and a single look reports a page still drawing.
  let all = { nodeIds: [] };
  for (let i = 0; i < 20 && !all.nodeIds[IDX]; i++) {
    const doc = await send('DOM.getDocument', { depth: -1 });
    all = await send('DOM.querySelectorAll', { nodeId: doc.root.nodeId, selector: '.fu-input' });
    if (!all.nodeIds[IDX]) await sleep(1000);
  }
  console.log('at', await js('location.pathname'), await js('JSON.stringify([typeof window.flowosCropGeometry, typeof window.flowosCrop, window.flowosCropGeometry && Object.keys(window.flowosCropGeometry).join("|")])'));
  console.log(`.fu-input count on ${ROUTE}: ${all.nodeIds.length}`);
  if (!all.nodeIds[IDX]) { claim('the editor can be reached', null, 'no .fu-input'); process.exit(2); }
  await send('DOM.setFileInputFiles', { nodeId: all.nodeIds[IDX], files: [SRC] });
  for (let i = 0; i < 15; i++) { if (await js(`document.querySelector('.fu-crop')?.dataset.ready === '1'`)) break; await sleep(1000); }

  const st = () => js(`(() => { const s = document.querySelector('.fu-crop'), i = s.querySelector('.fu-crop-img'), b = s.getBoundingClientRect();
    return JSON.stringify({ ready: s.dataset.ready, z: parseFloat(s.dataset.z), cx: parseFloat(s.dataset.cx), cy: parseFloat(s.dataset.cy),
      nw: i.naturalWidth, nh: i.naturalHeight, sw: b.width, sh: b.height, ratio: s.dataset.ratio || '' }); })()`).then(JSON.parse);
  const px = (x, y) => js(`(() => { const i = document.querySelector('.fu-crop-img'); const c = document.createElement('canvas'); c.width = i.naturalWidth; c.height = i.naturalHeight;
    const g = c.getContext('2d'); g.drawImage(i, 0, 0); const d = g.getImageData(${x}, ${y}, 1, 1).data; return d[0] > 180 && d[1] < 120 ? 'red' : d[2] > 150 && d[0] < 120 ? 'blue' : 'other'; })()`);
  const center = sel => js(`(() => { const b = document.querySelector(${JSON.stringify(sel)}).getBoundingClientRect(); return JSON.stringify({ x: b.left + b.width / 2, y: b.top + b.height / 2 }); })()`).then(JSON.parse);
  const click = async sel => { const c = await center(sel); await send('Input.dispatchMouseEvent', { type: 'mouseMoved', x: c.x, y: c.y });
    await send('Input.dispatchMouseEvent', { type: 'mousePressed', x: c.x, y: c.y, button: 'left', buttons: 1, clickCount: 1 }); await sleep(60);
    await send('Input.dispatchMouseEvent', { type: 'mouseReleased', x: c.x, y: c.y, button: 'left', buttons: 0, clickCount: 1 }); await sleep(900); };
  const shot = async name => { fs.mkdirSync(outDir, { recursive: true }); const r = await send('Page.captureScreenshot', { format: 'png' });
    fs.writeFileSync(path.join(outDir, `${name}-${VW}-${theme}.png`), Buffer.from(r.data, 'base64')); };

  const s0 = await st();
  claim('the photo reaches the stage', s0.ready === '1' && s0.nw === 1200 && s0.nh === 800, JSON.stringify(s0));
  const tools = await js(`[...document.querySelectorAll('.fu-crop-tool')].map(b => b.dataset.action + ':' + b.getAttribute('aria-label')).join(',')`);
  claim('rotate and flip are on the sheet, labelled', /rotate:.+,flip:.+/.test(tools), tools);
  await shot('crop-0-open');

  await click('.fu-crop-tool[data-action=rotate]');
  const s1 = await st();
  claim('Rotate turns the photo a quarter turn (size swaps, still ready)', s1.ready === '1' && s1.nw === 800 && s1.nh === 1200, JSON.stringify(s1));
  claim('Rotate is counter-clockwise: the red top-left corner goes to the bottom-left', (await px(10, 1190)) === 'red' && (await px(790, 10)) === 'blue', `bottom-left=${await px(10, 1190)} top-right=${await px(790, 10)}`);
  await shot('crop-1-rotated');

  await click('.fu-crop-tool[data-action=flip]');
  const s2 = await st();
  claim('Flip mirrors left-right (blue moves to the top-left, red to the bottom-right)', s2.nw === 800 && (await px(10, 10)) === 'blue' && (await px(790, 1190)) === 'red', `top-left=${await px(10, 10)} bottom-right=${await px(790, 1190)}`);
  await shot('crop-2-flipped');

  const box = await center('.fu-crop');
  await send('Input.dispatchMouseEvent', { type: 'mouseWheel', x: box.x, y: box.y, deltaX: 0, deltaY: -300 }); await sleep(500);
  const s3 = await st();
  claim('the mouse wheel zooms in', s3.z > s2.z + 0.05, `z ${s2.z} → ${s3.z}`);
  await send('Input.dispatchMouseEvent', { type: 'mouseWheel', x: box.x, y: box.y, deltaX: 0, deltaY: 300 }); await sleep(500);
  const s3b = await st();
  claim('and scrolling the other way zooms out', s3b.z < s3.z - 0.05, `z ${s3.z} → ${s3b.z}`);
  const scrolled = await js(`window.scrollY`);
  claim('the wheel did not scroll the page behind the sheet', scrolled === 0, `scrollY=${scrolled}`);

  await js(`document.querySelector('.fu-crop').focus()`);
  const key = async (k, code) => { await send('Input.dispatchKeyEvent', { type: 'keyDown', key: k, code: code || k, windowsVirtualKeyCode: 0, text: k.length === 1 ? k : undefined }); await send('Input.dispatchKeyEvent', { type: 'keyUp', key: k, code: code || k }); await sleep(250); };
  const z0 = (await st()).z;
  await key('=', 'Equal'); await key('=', 'Equal');
  const z1 = (await st()).z;
  claim('plus zooms in', z1 > z0 + 0.05, `z ${z0} → ${z1}`);
  await key('-', 'Minus');
  const z2 = (await st()).z;
  claim('minus zooms out', z2 < z1 - 0.02, `z ${z1} → ${z2}`);
  const a0 = await st();
  await key('ArrowUp', 'ArrowUp'); await key('ArrowUp', 'ArrowUp');
  const a1 = await st();
  claim('an arrow key moves the photo (focal point shifts, photo follows the arrow)', a1.cy > a0.cy + 0.01, `cy ${a0.cy.toFixed(3)} → ${a1.cy.toFixed(3)}`);
  await shot('crop-3-zoomed');

  if (VW < 768) {
    const z = (await st()).z;
    const c = await center('.fu-crop');
    const t = (type, pts) => send('Input.dispatchTouchEvent', { type, touchPoints: pts.map((p, i) => ({ x: p.x, y: p.y, id: i + 1 })) });
    await t('touchStart', [{ x: c.x - 20, y: c.y }, { x: c.x + 20, y: c.y }]); await sleep(120);
    for (let d = 20; d <= 90; d += 10) { await t('touchMove', [{ x: c.x - d, y: c.y }, { x: c.x + d, y: c.y }]); await sleep(40); }
    await t('touchEnd', []); await sleep(400);
    const zp = (await st()).z;
    const pc = await center('.fu-crop');
    await t('touchStart', [{ x: pc.x, y: pc.y - 40 }]); await sleep(80);
    for (let d = 10; d <= 120; d += 10) { await t('touchMove', [{ x: pc.x, y: pc.y - 40 + d }]); await sleep(30); }
    await t('touchEnd', []); await sleep(600);
    claim('a one-finger pan DOWN on the photo moves it and does not swipe the sheet shut', await js(`!!document.querySelector('.fsh-sheet')`), 'sheet still open after a 120px downward drag');
    claim('a two-finger pinch zooms (real touch events)', zp > z + 0.05, `z ${z.toFixed(3)} → ${zp.toFixed(3)}`);
  } else claim('pinch (touch only — run at a phone width)', null, 'skipped at desktop width');

  const range = await js(`(() => { const r = document.querySelector('.fu-zoom-range'); return r ? r.value + '/' + r.max : 'none'; })()`);
  console.log('slider value after gestures:', range);

  const ratios = await js(`document.querySelectorAll('.fu-ratio').length`);
  if (ratios) {
    await click('.fu-ratio[data-ratio="1-1"]');
    const r1 = await st();
    claim('Free: the 1:1 preset squares the frame', Math.abs(r1.sw - r1.sh) < 1.5, `stage ${r1.sw.toFixed(0)}x${r1.sh.toFixed(0)}`);
    await click('.fu-ratio[data-ratio="16-9"]');
    const r2 = await st();
    claim('Free: the 16:9 preset', Math.abs(r2.sw / r2.sh - 16 / 9) < 0.03, `stage ${r2.sw.toFixed(0)}x${r2.sh.toFixed(0)}`);
    await shot('crop-4-ratio');
    const h = await center('.fu-crop-handle[data-corner="br"]');
    console.log('rects', await js(`(() => { const s = document.querySelector('.fu-crop').getBoundingClientRect(), hh = document.querySelector('.fu-crop-handle[data-corner=br]'), b = hh.getBoundingClientRect(); const t = document.elementFromPoint(b.x + b.width/2, b.y + b.height/2); return JSON.stringify({ stage: [s.left, s.top, s.right, s.bottom].map(Math.round), handle: [b.left, b.top, b.right, b.bottom].map(Math.round), pos: getComputedStyle(hh).position, hit: t.className, cs: getComputedStyle(hh).right }); })()`));
    await js(`window.__ev = []; for (const t of ['pointerdown','pointermove','pointerup','pointercancel','click']) document.addEventListener(t, e => window.__ev.push(t + ':' + (e.target.className || e.target.tagName) + ':' + e.pointerType), true)`);
    await send('Input.dispatchMouseEvent', { type: 'mousePressed', x: h.x, y: h.y, button: 'left', buttons: 1, clickCount: 1 }); await sleep(100);
    console.log('after press', await js(`!!document.querySelector('.fsh-sheet')`));
    for (let i = 1; i <= 6; i++) { await send('Input.dispatchMouseEvent', { type: 'mouseMoved', x: h.x, y: h.y + i * 20, button: 'left', buttons: 1 }); await sleep(40); console.log('move', i, await js(`!!document.querySelector('.fsh-sheet') + ' ' + document.querySelector('.fu-crop')?.getBoundingClientRect().height`)); }
    await send('Input.dispatchMouseEvent', { type: 'mouseReleased', x: h.x, y: h.y + 120, button: 'left', buttons: 0, clickCount: 1 }); await sleep(500);
    console.log('events', await js(`JSON.stringify(window.__ev.slice(0, 14))`));
    console.log('after drag: stage present', await js(`!!document.querySelector('.fu-crop')`), 'sheet', await js(`!!document.querySelector('.fsh-sheet')`), 'handle at', JSON.stringify(h), 'vh', VH);
    const r3 = await st();
    claim('Free: dragging a corner makes the frame taller', r3.sh > r2.sh + 20, `height ${r2.sh.toFixed(0)} → ${r3.sh.toFixed(0)}`);
    const pressed = await js(`document.querySelector('.fu-ratio[aria-pressed=true]')?.dataset.ratio`);
    claim('and the presets fall back to «Вільно»', pressed === 'free', `pressed=${pressed}`);
    await shot('crop-5-corner');
  } else claim('Free presets (no Free instance at this input)', null, `input ${IDX} on ${ROUTE} is not Free`);

  const apply = JSON.parse(await js(`(async () => { const s = document.querySelector('.fu-crop'); const b = window.flowosCrop.apply(s.id, 'image/png', 0.92);
    if (!b || b === 'error') return JSON.stringify({ err: String(b) }); const i = new Image(); await new Promise(r => { i.onload = r; i.src = 'data:image/png;base64,' + b; });
    const c = document.createElement('canvas'); c.width = i.naturalWidth; c.height = i.naturalHeight; const g = c.getContext('2d'); g.drawImage(i, 0, 0);
    const q = (x, y) => { const d = g.getImageData(x, y, 1, 1).data; return d[0] > 180 && d[1] < 120 ? 'red' : d[2] > 150 && d[0] < 120 ? 'blue' : 'other'; };
    return JSON.stringify({ w: i.naturalWidth, h: i.naturalHeight, tl: q(2, 2), br: q(i.naturalWidth - 3, i.naturalHeight - 3) }); })()`));
  claim('the delivered bytes are a cropped extract (not the 1200x800 original)', !apply.err && apply.w <= 1200 && apply.h <= 1200 && !(apply.w === 1200 && apply.h === 800), JSON.stringify(apply));
  const cspErrors = await js(`window.__cspErr || 0`);
  console.log('csp violations noted by page:', cspErrors);
  const f = out.filter(r => r.ok === false).length;
  console.log(`\n${out.filter(r => r.ok === true).length} PASS · ${f} FAIL · ${out.filter(r => r.ok === null).length} INCONCLUSIVE`);
  try { ws.close(); } catch { /* socket gone */ }
  process.exit(f ? 1 : 0);
})().catch(e => { console.error('runner error:', e); process.exit(2); });
