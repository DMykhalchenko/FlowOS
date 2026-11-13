// #10169 / D52-U1 - after a file is picked the person sees the work or the failure, never silence.
// Drives a REAL browser: a corrupt "jpg", a big valid one, and a pick with the circuit cut. Reads `.fu[data-pick]`,
// the line that is visible and whether the crop sheet is up.
//
// Usage: node probe-10169-pick-feedback.js <wsPort> <baseUrl> <email> <password> <vp e.g. 390x844> [outDir]
// Both files must exist INSIDE the browser container: podman cp x.jpg flowos-cdp:/tmp/x.jpg
const H = require('./_harness');
const a = H.args(['port', 'base', 'email', 'pass', 'vp', 'outDir']);

const state = `(() => {
  const input = document.querySelector('input.fu-input[data-crop="1"]');
  const control = input && input.closest('.fu');
  const root = control && (control.closest('[data-fu-host]') || control);
  const vis = sel => { const e = root && root.querySelector(sel); return !!e && getComputedStyle(e).display !== 'none'; };
  return JSON.stringify({
    pick: root ? (root.dataset.pick ?? '') : null,
    opening: vis('.fu-pick-opening'), openingRole: root?.querySelector('.fu-pick-opening')?.getAttribute('role') ?? null,
    failed: vis('.fu-pick-failed[data-reason="' + (root?.dataset.pickReason || '') + '"]'), failedRole: root?.querySelector('.fu-pick-failed[data-reason="' + (root?.dataset.pickReason || '') + '"]')?.getAttribute('role') ?? null,
    failedText: [...(root?.querySelectorAll('.fu-pick-failed') || [])].find(e => getComputedStyle(e).display !== 'none')?.textContent.trim() ?? null,
    reason: root?.dataset.pickReason ?? null,
    sheet: !!document.querySelector('.fsh-sheet'), stage: document.querySelector('.fu-crop')?.dataset.ready ?? null
  });
})()`;

async function pick(s, file) {
  const doc = await s.send('DOM.getDocument', { depth: -1 });
  const node = await s.send('DOM.querySelector', { nodeId: doc.root.nodeId, selector: 'input.fu-input[data-crop="1"]' });
  if (!node?.nodeId) throw new Error('no crop-mode file input on the page');
  await s.send('DOM.setFileInputFiles', { files: [file], nodeId: node.nodeId });
}
const read = async s => JSON.parse(await s.eval(state));

H.run(async () => {
  const s = await H.open({ ...a, dom: true, loginSettleMs: 2000 });

  await s.goto('/practitioner/profile/edit?active=gallery');
  const rest = await read(s);
  H.check('at rest: a crop control is on the page and no line is shown (positive half of every absence below)', rest.pick === '' && !rest.opening && !rest.failed && rest.failedRole === null && rest.sheet === false, JSON.stringify(rest));

  // A. a file the browser cannot decode
  await pick(s, '/tmp/pick-corrupt.jpg');
  await s.sleep(250);
  const early = await read(s);
  await s.sleep(5000);
  const late = await read(s);
  H.check('corrupt jpg: ends in the failed line, with an alert role and the owner\'s words', late.pick === 'failed' && late.failed && late.failedRole === 'alert' && late.reason === 'unreadable' && /Оберіть інше/.test(late.failedText || ''), JSON.stringify({ early: early.pick, late }));
  H.check('corrupt jpg: the empty crop sheet is not left open', late.sheet === false, JSON.stringify(late));

  // B. a big valid photo: the sheet opens, the lines step aside
  await pick(s, '/tmp/pick-big.jpg');
  await s.sleep(6000);
  const ok = await read(s);
  H.check('big valid jpg: the crop sheet opens with a ready stage, no line left under the trigger', ok.sheet && ok.stage === '1' && ok.pick === '' && !ok.opening && !ok.failed, JSON.stringify(ok));
  await s.eval(`document.querySelector('.fu-crop-cancel')?.click()`);
  await s.sleep(800);

  // C. the circuit is gone before the pick: nothing from C# can arrive, and the person must still be told
  await s.eval(`Blazor.disconnect()`);
  await s.sleep(500);
  await pick(s, '/tmp/pick-corrupt.jpg');
  await s.sleep(500);
  const during = await read(s);
  H.check('circuit cut: the opening line shows at once, from the script alone', during.pick === 'opening' && during.opening && during.openingRole === 'status', JSON.stringify(during));
  await s.sleep(21000);
  const after = await read(s);
  H.check('circuit cut: after the limit the failed line replaces it (not silence)', after.pick === 'failed' && after.failed && !after.opening && after.reason === 'noanswer' && /Застосунок не відповів/.test(after.failedText || ''), JSON.stringify(after));
});
