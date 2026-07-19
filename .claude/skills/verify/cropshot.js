// Raw CDP shooter for surfaces that only exist AFTER a file pick — the FlowUpload crop editor (#2933).
//
// Why this exists: `cdpshot.js` navigates and shoots, and the crop sheet is not reachable that way. It
// appears only once a real file is in a real <input type=file>, and neither a JS-set `value` (forbidden)
// nor a synthetic click on the label (opens a native dialog no headless browser will answer) produces
// one. `DOM.setFileInputFiles` does: it hands the input a file by path and fires the change event the
// browser itself would. #2933 shipped its first half with the crop editor NEVER SCREENSHOTTED for
// exactly this reason, so the gap is closed here rather than noted again.
//
// The path is resolved by the BROWSER, so it must exist inside the Chrome container:
//   podman cp /tmp/shot.jpg flowos-cdp:/tmp/shot.jpg
//
// Usage: node cropshot.js <wsPort> <baseUrl> <email> <password> <outDir> <W>x<H> <light|dark> <route> <filePathInBrowser>
const WS = require('ws');
const http = require('http');
const fs = require('fs');

const [port, base, email, pass, outDir, vp, theme, route, filePath] = process.argv.slice(2);
const [W, H] = vp.split('x').map(Number);

function httpGet(path) {
  return new Promise((res, rej) => {
    http.get(`http://127.0.0.1:${port}${path}`, r => {
      let d = ''; r.on('data', c => d += c); r.on('end', () => res(d));
    }).on('error', rej);
  });
}

function connect(url) {
  return new Promise((res, rej) => {
    const ws = new WS(url, { perMessageDeflate: false, maxPayload: 256 * 1024 * 1024 });
    ws.on('open', () => res(ws)); ws.on('error', rej);
  });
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

  await send('Page.enable');
  await send('Runtime.enable');
  await send('DOM.enable');
  await send('Network.enable');
  // #3013 — never shoot from cache; the container outlives dev-server rebuilds.
  await send('Network.setCacheDisabled', { cacheDisabled: true });
  await send('Network.clearBrowserCookies');

  const nav = async url => { await send('Page.navigate', { url }); await sleep(2500); };

  await send('Emulation.setDeviceMetricsOverride', { width: W, height: H, deviceScaleFactor: 2, mobile: W < 700 });

  await nav(base + '/me/feed');
  await sleep(1500);
  await send('Runtime.evaluate', { expression: `(() => {
    const e = document.querySelector('input[name="Email"]'); const p = document.querySelector('input[name="Password"]');
    if (!e || !p) return 'no-login-form';
    function set(el, v){ el.value = v; el.dispatchEvent(new Event('input',{bubbles:true})); el.dispatchEvent(new Event('change',{bubbles:true})); }
    set(e, ${JSON.stringify(email)}); set(p, ${JSON.stringify(pass)});
    const btn = document.querySelector('button.adk-confirm');
    if (btn) btn.click(); else (document.querySelector('form#af') || e.closest('form')).submit();
    return 'submitted';
  })()`, returnByValue: true });
  await sleep(4000);

  await send('Runtime.evaluate', {
    expression: `window.flowosTheme && window.flowosTheme.set(${JSON.stringify(theme)})`, returnByValue: true });
  await sleep(600);

  await nav(base + route);
  await sleep(2500);

  const tag = `${route.replace(/\//g, '-').replace(/^-/, '') || 'root'}-${W}-${theme}`;
  const shoot = async name => {
    const shot = await send('Page.captureScreenshot', { format: 'png', captureBeyondViewport: false });
    const out = `${outDir}/crop-${tag}-${name}.png`;
    fs.writeFileSync(out, Buffer.from(shot.data, 'base64'));
    console.log('captured', out);
  };

  // The trigger, before anything is picked — the avatar's own affordance.
  await shoot('trigger');

  // The pick. `DOM.setFileInputFiles` needs the input's backend node id, not a selector.
  const doc = await send('DOM.getDocument', { depth: -1 });
  const node = await send('DOM.querySelector', { nodeId: doc.root.nodeId, selector: 'input[type=file]' });
  if (!node?.nodeId) { console.error('FAIL: no file input on ' + route + ' — nothing to pick, so no crop editor exists to shoot.'); ws.close(); process.exit(1); }
  await send('DOM.setFileInputFiles', { files: [filePath], nodeId: node.nodeId });
  await sleep(3000);

  // Assert the editor actually opened. A screenshot of a page where nothing happened looks like a page
  // where nothing was supposed to happen — the verification has to state which one it is.
  const opened = await send('Runtime.evaluate', {
    expression: `!!document.querySelector('.fu-sheet') && !!document.querySelector('.fu-crop-img')?.getAttribute('src')`,
    returnByValue: true });
  if (!opened?.result?.value) {
    await shoot('NO-EDITOR');
    console.error('FAIL: the pick did not open a painted crop editor.');
    ws.close(); process.exit(1);
  }
  await shoot('editor');
  console.log('PASS: pick opened a painted crop editor on ' + route);

  // A screenshot shows a confirm key that EXISTS, never one that WORKS. Press it for real and require the
  // surface to change — this is the only step that exercises the canvas re-encode, the SignalR round-trip
  // of the cropped bytes, and the store behind them. #2520's lesson, applied to this control.
  const clickR = await send('Runtime.evaluate', { expression: `(() => {
    const el = document.querySelector('.fu-crop-acts .fu-trigger');
    if (!el) return '';
    const b = el.getBoundingClientRect();
    return JSON.stringify({ x: b.left + b.width / 2, y: b.top + b.height / 2 });
  })()`, returnByValue: true });
  if (!clickR?.result?.value) { console.error('FAIL: no confirm key in the editor.'); ws.close(); process.exit(1); }
  const { x, y } = JSON.parse(clickR.result.value);
  await send('Input.dispatchMouseEvent', { type: 'mousePressed', x, y, button: 'left', clickCount: 1 });
  await send('Input.dispatchMouseEvent', { type: 'mouseReleased', x, y, button: 'left', clickCount: 1 });
  await sleep(5000);

  const after = await send('Runtime.evaluate', { expression: `JSON.stringify({
    sheet: !!document.querySelector('.fu-sheet'),
    img: document.querySelector('.pf-av-up image')?.getAttribute('href') || '',
    alert: document.querySelector('[role=alert]')?.textContent?.trim() || ''
  })`, returnByValue: true });
  const state = JSON.parse(after.result.value);
  await shoot('confirmed');
  if (state.sheet) { console.error('FAIL: the editor stayed open after confirm — the dead end of #3033.'); ws.close(); process.exit(1); }
  if (!state.img.startsWith('/media/')) {
    console.error(`FAIL: confirm closed the editor but stored no avatar (alert: ${state.alert || 'none'}).`);
    ws.close(); process.exit(1);
  }
  console.log('PASS: confirm stored the cropped avatar → ' + state.img);
  ws.close();
  process.exit(0);
}
main().catch(e => { console.error('ERR', e.message); process.exit(1); });
