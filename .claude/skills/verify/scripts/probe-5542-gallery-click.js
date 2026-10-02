// #5542 — verifies the FIX for the Chromium compositor hit-test bug: a real dispatched click
// (CDP mousePressed+mouseReleased, via clickSelector) on .gallery-default-chip / .gallery-remove-btn
// inside the perspective-transformed .gallery drum must resolve event.target to the button itself and
// fire OnSetDefault/OnRemove — not silently land on the outer .gallery container.
//
// Usage: node probe-5542-gallery-click.js <wsPort> <baseUrl> <email> <password> <filePath1> <filePath2>
const { connect, setup, nav, evaluate, sleep, fillAndSubmitLogin, clickSelector, setDeviceMetrics } = require('./_cdp');

const [port, base, email, pass, file1, file2] = process.argv.slice(2);

// The gallery editor lives behind SettingsShell's category ring/list — "bio" is the initial ActiveId,
// not "gallery", so the drum (and its file input) isn't in the DOM until this category is activated.
async function clickByText(send, selector, text) {
  const v = await evaluate(send, `(() => {
    const el = [...document.querySelectorAll(${JSON.stringify(selector)})].find(e => e.textContent.trim() === ${JSON.stringify(text)});
    if (!el) return '';
    const b = el.getBoundingClientRect();
    return JSON.stringify({ x: b.left + b.width / 2, y: b.top + b.height / 2 });
  })()`);
  if (!v) return false;
  const { x, y } = JSON.parse(v);
  await send('Input.dispatchMouseEvent', { type: 'mousePressed', x, y, button: 'left', clickCount: 1 });
  await send('Input.dispatchMouseEvent', { type: 'mouseReleased', x, y, button: 'left', clickCount: 1 });
  return true;
}

async function uploadOne(send, filePath) {
  const doc = await send('DOM.getDocument', { depth: -1 });
  const node = await send('DOM.querySelector', { nodeId: doc.root.nodeId, selector: 'input[type=file]' });
  if (!node?.nodeId) throw new Error('no file input on the gallery edit page');
  await send('DOM.setFileInputFiles', { files: [filePath], nodeId: node.nodeId });
  await sleep(2500);

  const opened = await evaluate(send, `!!document.querySelector('.fsh-sheet') && !!document.querySelector('.fu-crop-img')?.getAttribute('src')`);
  if (opened !== true) throw new Error('pick did not open a painted crop editor');

  const ok = await clickSelector(send, '.fu-crop-acts .fu-trigger');
  if (!ok) throw new Error('no confirm key in the crop editor');
  await sleep(3000);

  const sheetGone = await evaluate(send, `!document.querySelector('.fsh-sheet')`);
  if (sheetGone !== true) throw new Error('crop sheet stayed open after confirm');
}

async function main() {
  const { ws, send } = await connect(port);
  await setup(send, { dom: true });
  // Wide (≥880px) is required so SettingsShell renders the .ss-list master beside the detail body
  // rather than the narrow ring-only layout — the master list is what clickByText below drives.
  await setDeviceMetrics(send, 1440, 900, { mobile: false });

  await nav(send, base + '/me/feed');
  await sleep(1500);
  await fillAndSubmitLogin(send, email, pass);
  await sleep(2000);

  await nav(send, base + '/practitioner/profile/edit');
  await sleep(2500);

  const activated = (await clickByText(send, '.ss-li', 'Галерея')) || (await clickByText(send, '.fr .fr-item, .fr button', 'Галерея'));
  if (!activated) { console.error('FAIL: could not find the "Галерея" settings category to activate'); ws.close(); process.exit(1); }
  await sleep(1500);

  let count = Number(await evaluate(send, `document.querySelectorAll('.gallery-img').length`));
  console.log(`starting gallery-img count: ${count}`);

  // Get to exactly 2 photos regardless of what this account already carries, so the two real-click
  // assertions below have a deterministic second tile to act on.
  if (count < 2) {
    await uploadOne(send, file1);
    await sleep(1000);
    count = Number(await evaluate(send, `document.querySelectorAll('.gallery-img').length`));
    console.log(`after upload 1: ${count}`);
  }
  if (count < 2) {
    await uploadOne(send, file2);
    await sleep(1000);
    count = Number(await evaluate(send, `document.querySelectorAll('.gallery-img').length`));
    console.log(`after upload 2: ${count}`);
  }
  if (count < 2) { console.error(`FAIL: only ${count} gallery photo(s) present, need 2+ to reproduce #5542`); ws.close(); process.exit(1); }

  // --- Real click #1: the default chip on tile 0. Bug: event.target would resolve to .gallery
  // instead of .gallery-default-chip, so OnSetDefault never fires and no chip gets --on.
  const onBefore = Number(await evaluate(send, `document.querySelectorAll('.gallery-default-chip--on').length`));
  const clicked1 = await clickSelector(send, '.gallery-default-chip', 0);
  if (!clicked1) { console.error('FAIL: no .gallery-default-chip found to click'); ws.close(); process.exit(1); }
  await sleep(1500);
  const onAfter = Number(await evaluate(send, `document.querySelectorAll('.gallery-default-chip--on').length`));
  console.log(`default-chip--on before=${onBefore} after=${onAfter}`);
  // Tile 0 may already be the default from a previous run of this probe — pressing its chip again is a
  // legitimate un-designate (§3310), so either direction of change is proof the click reached the
  // button; only "nothing changed" is the #5542 regression.
  if (onAfter === onBefore) {
    console.error('FAIL: real click on .gallery-default-chip did not designate a default — click did not reach the button (#5542 regression)');
    ws.close(); process.exit(2);
  }
  console.log('PASS: real click on .gallery-default-chip reached the button and OnSetDefault fired');

  // --- Real click #2: the remove button on tile 0 (bug repro's exact target). Bug: event.target would
  // resolve to .gallery instead of .gallery-remove-btn, so OnRemove never fires and the tile survives.
  const before = Number(await evaluate(send, `document.querySelectorAll('.gallery-img').length`));
  const clicked2 = await clickSelector(send, '.gallery-remove-btn', 0);
  if (!clicked2) { console.error('FAIL: no .gallery-remove-btn found to click'); ws.close(); process.exit(1); }
  await sleep(1500);
  const after = Number(await evaluate(send, `document.querySelectorAll('.gallery-img').length`));
  console.log(`gallery-img before=${before} after=${after}`);
  if (after !== before - 1) {
    console.error('FAIL: real click on .gallery-remove-btn did not remove the tile — click did not reach the button (#5542 regression)');
    ws.close(); process.exit(2);
  }
  console.log('PASS: real click on .gallery-remove-btn reached the button and OnRemove fired');

  ws.close();
  process.exit(0);
}
main().catch(e => { console.error('ERR', e.message); process.exit(1); });
