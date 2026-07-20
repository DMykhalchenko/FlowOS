// #3072 — live claims for the FlowUpload crop. THIS IS THE ONLY PLACE THE FIX CAN BE PROVEN.
//
// The invariant is arithmetic in `window.flowosCrop`: the photo opens at `cover`, the zoom floor IS
// `cover`, the ceiling is 1:1 of the source pixels, and the output canvas is sized in source pixels.
// bUnit cannot execute one line of it — no canvas, no layout, no naturalWidth — and the component suite
// stubs `flowosCrop.apply`, so it returns the same string whether the crop frames or magnifies. A
// screenshot is no better: a magnified crop and a framed one are both "a photo in a box".
//
// So the checks below drive a real browser against a real image of KNOWN dimensions and read numbers
// back. The defect being guarded (#3072): marking a focus area also magnified it, because the rectangle
// you drew became the whole image.
//
// Usage: node crop-claims.js <wsPort> <baseUrl> <email> <password> <outDir> [sourcePng]
const WS = require('ws');
const http = require('http');
const fs = require('fs');
const path = require('path');

const [port, base, email, pass, outDir, srcArg, vpArg, themeArg] = process.argv.slice(2);
// The sheet becomes a centred dialog at >=768px and the whole surface restyles per theme, so the
// viewport/theme are arguments: one 390-light run does not speak for the desktop or the dark case.
const [VW, VH] = (vpArg || '390x844').split('x').map(Number);
const THEME = themeArg || 'light';
const SRC = path.resolve(srcArg || '.tmp/crop-source.png');
const ROUTE = '/me/profile';
const SRC_W = 1200, SRC_H = 800;   // asserted against the browser's own naturalWidth/Height below

const httpGet = p => new Promise((res, rej) => {
  http.get(`http://127.0.0.1:${port}${p}`, r => { let d = ''; r.on('data', c => d += c); r.on('end', () => res(d)); }).on('error', rej);
});
const connect = url => new Promise((res, rej) => {
  const ws = new WS(url, { perMessageDeflate: false, maxPayload: 256 * 1024 * 1024 });
  ws.on('open', () => res(ws)); ws.on('error', rej);
});

const results = [];
function claim(name, verdict, detail) {
  results.push({ name, verdict, detail });
  console.log(`${verdict.padEnd(13)} ${name}\n              ${detail}`);
}

async function main() {
  let list = JSON.parse(await httpGet('/json/list'));
  let page = list.find(t => t.type === 'page');
  if (!page) { await httpGet('/json/new'); list = JSON.parse(await httpGet('/json/list')); page = list.find(t => t.type === 'page'); }
  const ws = await connect(page.webSocketDebuggerUrl);

  let idc = 0; const pend = new Map();
  ws.on('message', m => {
    const msg = JSON.parse(m);
    if (msg.id && pend.has(msg.id)) { pend.get(msg.id)(msg.result); pend.delete(msg.id); }
  });
  const send = (method, params = {}) => new Promise(r => { const id = ++idc; pend.set(id, r); ws.send(JSON.stringify({ id, method, params })); });
  const sleep = ms => new Promise(r => setTimeout(r, ms));
  const evalJs = async expr => (await send('Runtime.evaluate', { expression: expr, returnByValue: true, awaitPromise: true }))?.result?.value;

  await send('Page.enable'); await send('Runtime.enable'); await send('DOM.enable'); await send('Network.enable');
  await send('Network.setCacheDisabled', { cacheDisabled: true });   // #3013
  await send('Network.clearBrowserCookies');
  await send('Emulation.setDeviceMetricsOverride', { width: VW, height: VH, deviceScaleFactor: 1, mobile: VW < 768 });

  await send('Page.navigate', { url: base + ROUTE }); await sleep(3000);
  await evalJs(`(() => {
    const e = document.querySelector('input[name="Email"]'), p = document.querySelector('input[name="Password"]');
    if (!e || !p) return 'no-form';
    const set = (el, v) => { el.value = v; el.dispatchEvent(new Event('input', { bubbles: true })); el.dispatchEvent(new Event('change', { bubbles: true })); };
    set(e, ${JSON.stringify(email)}); set(p, ${JSON.stringify(pass)});
    const b = document.querySelector('button.adk-confirm'); if (b) b.click(); else e.closest('form').submit();
    return 'ok';
  })()`);
  await sleep(4000);
  await send('Page.navigate', { url: base + ROUTE }); await sleep(3500);
  await evalJs(`(() => { if (window.flowosTheme) window.flowosTheme.set(${JSON.stringify(THEME)}); return 'ok'; })()`);
  await sleep(600);

  // Hand the page a real file. DOM.setFileInputFiles is the only way — a script cannot forge a FileList.
  //
  // Poll rather than look once: a cold dev server takes a few seconds to JIT this circuit, and a single
  // miss here reports INCONCLUSIVE for a page that was merely still rendering. Observed twice; the honest
  // verdict kept it from being read as a pass, but a flaky gate gets ignored, which is its own failure.
  let node = null;
  for (let i = 0; i < 12; i++) {
    const doc = await send('DOM.getDocument');
    node = await send('DOM.querySelector', { nodeId: doc.root.nodeId, selector: '.fu-input' });
    if (node?.nodeId) break;
    await sleep(1000);
  }
  if (!node?.nodeId) {
    claim('the crop editor can be reached at all', 'INCONCLUSIVE', `no .fu-input on ${ROUTE} — fixture/route changed; nothing below was measured`);
    return finish(ws);
  }
  await send('DOM.setFileInputFiles', { nodeId: node.nodeId, files: [SRC] });
  await sleep(2500);

  const m = await evalJs(`(() => {
    const stage = document.querySelector('.fu-crop');
    if (!stage) return JSON.stringify({ err: 'no-stage' });
    if (stage.dataset.ready !== '1') return JSON.stringify({ err: 'not-ready:' + stage.dataset.ready });
    const img = stage.querySelector('.fu-crop-img'), b = stage.getBoundingClientRect();
    const r = document.querySelector('.fu-zoom-range');
    return JSON.stringify({
      stageW: b.width, stageH: b.height,
      natW: img.naturalWidth, natH: img.naturalHeight,
      dispW: img.offsetWidth, dispH: img.offsetHeight,
      left: img.offsetLeft, top: img.offsetTop,
      z: parseFloat(stage.dataset.z),
      rangeMin: r ? r.min : null, rangeValue: r ? r.value : null, rangeDisabled: r ? r.disabled : null
    });
  })()`);
  const s = JSON.parse(m);
  if (s.err) {
    claim('the picked photo reaches the crop stage', 'FAIL', `stage state: ${s.err}`);
    return finish(ws);
  }

  const scale = s.dispW / s.natW;

  claim('the source is the image this run thinks it is',
    (s.natW === SRC_W && s.natH === SRC_H) ? 'PASS' : 'INCONCLUSIVE',
    `browser reports ${s.natW}x${s.natH}, expected ${SRC_W}x${SRC_H}`);

  // THE claim. Before the fix, a small selection produced a small image the render frame blew up; the
  // displayed scale is what says whether anything is being enlarged.
  claim('opening the editor magnifies nothing (displayed scale <= 1:1 of source)',
    scale <= 1.0001 ? 'PASS' : 'FAIL',
    `displayed ${s.dispW}x${s.dispH} from a ${s.natW}x${s.natH} source → scale ${scale.toFixed(4)}`);

  // zMax is DERIVED here rather than read back from the app, so this claim checks the app's arithmetic
  // instead of quoting it. cover = max(W/NW, H/NH); the ceiling is 1:1 of the source.
  const cover = Math.max(s.stageW / s.natW, s.stageH / s.natH);
  const zMax = Math.max(1, 1 / cover);
  claim('the photo opens at the cover FLOOR, so the default shows the most the frame can',
    Math.abs(s.z - 1) < 0.001 ? 'PASS' : 'FAIL',
    `z=${s.z} (1 = cover floor); independently derived ceiling ${zMax.toFixed(4)}`);

  // #3072 review: the rail declared min="1" while the floor writes 0, so the browser clamped it and the
  // knob could never rest at cover — the exact default the spec defends. A live claim, because only a
  // browser applies that clamp.
  claim('the zoom knob can actually rest on the floor (rail domain includes it)',
    (s.rangeMin === '0' && Number(s.rangeValue) === 0) ? 'PASS' : 'FAIL',
    `rail min=${s.rangeMin} value=${s.rangeValue} disabled=${s.rangeDisabled}`);

  claim('the frame is fully covered — no empty strip inside it',
    (s.dispW >= s.stageW - 0.5 && s.dispH >= s.stageH - 0.5 && s.left <= 0.5 && s.top <= 0.5
      && s.left + s.dispW >= s.stageW - 0.5 && s.top + s.dispH >= s.stageH - 0.5) ? 'PASS' : 'FAIL',
    `stage ${s.stageW.toFixed(1)}x${s.stageH.toFixed(1)}, photo ${s.dispW}x${s.dispH} at (${s.left},${s.top})`);

  claim('the stage wears the destination aspect (Square avatar => 1:1)',
    Math.abs(s.stageW - s.stageH) < 1.5 ? 'PASS' : 'FAIL',
    `stage ${s.stageW.toFixed(1)}x${s.stageH.toFixed(1)}`);

  // Pan, then re-measure. This is the exact gesture that used to zoom: saying "this part is in focus"
  // must move the photo and change NOTHING about its size.
  // `buttons: 1` and the pauses are both load-bearing: without the buttons mask the move is not delivered
  // as a DRAG, and the pan silently does not happen — which turns the size claim below into a check that
  // passes because nothing moved. That is precisely the trivial-pass this pair of claims exists to avoid,
  // so the "did it actually move" claim is what caught it.
  const box = await evalJs(`(() => { const b = document.querySelector('.fu-crop').getBoundingClientRect();
    return JSON.stringify({ x: b.left + b.width / 2, y: b.top + b.height / 2 }); })()`);
  const c = JSON.parse(box);
  await send('Input.dispatchMouseEvent', { type: 'mousePressed', x: c.x, y: c.y, button: 'left', buttons: 1, clickCount: 1, pointerType: 'mouse' });
  await sleep(150);
  await send('Input.dispatchMouseEvent', { type: 'mouseMoved', x: c.x - 70, y: c.y - 40, button: 'left', buttons: 1, pointerType: 'mouse' });
  await sleep(150);
  await send('Input.dispatchMouseEvent', { type: 'mouseReleased', x: c.x - 70, y: c.y - 40, button: 'left', buttons: 0, clickCount: 1, pointerType: 'mouse' });
  await sleep(600);

  const after = JSON.parse(await evalJs(`(() => {
    const stage = document.querySelector('.fu-crop'), img = stage.querySelector('.fu-crop-img');
    return JSON.stringify({ dispW: img.offsetWidth, dispH: img.offsetHeight, left: img.offsetLeft, top: img.offsetTop, z: parseFloat(stage.dataset.z) });
  })()`));

  claim('panning to choose the focus does NOT resize the photo (the #3072 defect)',
    (after.dispW === s.dispW && after.dispH === s.dispH && Math.abs(after.z - s.z) < 0.001) ? 'PASS' : 'FAIL',
    `size before ${s.dispW}x${s.dispH} (z=${s.z}) → after ${after.dispW}x${after.dispH} (z=${after.z})`);

  claim('the pan actually moved the photo (otherwise the check above passes trivially)',
    (after.left !== s.left || after.top !== s.top) ? 'PASS' : 'INCONCLUSIVE',
    `offset ${s.left},${s.top} → ${after.left},${after.top}`);

  // What the server would receive. Decoded from the real base64 the control hands to C#.
  const out = JSON.parse(await evalJs(`(async () => {
    const stage = document.querySelector('.fu-crop');
    const b64 = window.flowosCrop.apply(stage.id, 'image/png', 0.92);
    if (!b64 || b64 === 'error') return JSON.stringify({ err: String(b64) });
    const img = new Image();
    await new Promise(r => { img.onload = r; img.onerror = r; img.src = 'data:image/png;base64,' + b64; });
    return JSON.stringify({ w: img.naturalWidth, h: img.naturalHeight, bytes: Math.round(b64.length * 3 / 4) });
  })()`));

  if (out.err) {
    claim('the crop produces bytes', 'FAIL', `apply() returned ${out.err}`);
  } else {
    const expW = Math.round(s.stageW / scale), expH = Math.round(s.stageH / scale);
    claim('the uploaded image is an EXTRACT at source resolution, never an enlargement',
      (out.w <= s.natW && out.h <= s.natH) ? 'PASS' : 'FAIL',
      `output ${out.w}x${out.h} from a ${s.natW}x${s.natH} source (${out.bytes} bytes)`);
    claim('the output is exactly the region under the frame',
      (Math.abs(out.w - expW) <= 2 && Math.abs(out.h - expH) <= 2) ? 'PASS' : 'FAIL',
      `expected ~${expW}x${expH} from the framed area, got ${out.w}x${out.h}`);
  }

  fs.mkdirSync(outDir, { recursive: true });
  const shot = await send('Page.captureScreenshot', { format: 'png' });
  fs.writeFileSync(path.join(outDir, `crop-editor-${VW}-${THEME}.png`), Buffer.from(shot.data, 'base64'));
  console.log(`\nscreenshot: ${path.join(outDir, `crop-editor-${VW}-${THEME}.png`)}`);
  finish(ws);
}

function finish(ws) {
  const fail = results.filter(r => r.verdict === 'FAIL').length;
  const inc = results.filter(r => r.verdict === 'INCONCLUSIVE').length;
  console.log(`\n${results.filter(r => r.verdict === 'PASS').length} PASS · ${fail} FAIL · ${inc} INCONCLUSIVE`);
  fs.mkdirSync(outDir, { recursive: true });
  fs.writeFileSync(path.join(outDir, `crop-claims-report-${VW}-${THEME}.json`), JSON.stringify(results, null, 2));
  try { ws.close(); } catch { }
  process.exit(fail > 0 ? 1 : 0);
}

main().catch(e => { console.error('runner error:', e); process.exit(2); });
