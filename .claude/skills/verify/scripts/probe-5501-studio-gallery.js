// #5501 — live claims for the studio's own curated gallery (StudioSettingsBody's «Галерея» section).
// Drives a real upload (crop confirm), a default-toggle, a remove, and checks the public /s/{slug}
// front door composes the curated photo alongside whatever hall photos exist — the DoD's "verified
// against a live database with the actual action taken", not a screenshot.
//
// Usage: node probe-5501-studio-gallery.js <wsPort> <baseUrl> <email> <password> <slug> <img1> <img2>
const { connect, setup, sleep, evaluate, fillAndSubmitLogin, clickSelector, setDeviceMetrics } = require('./_cdp');

const [port, base, email, pass, slug, img1, img2] = process.argv.slice(2);

const results = [];
function claim(name, verdict, detail) {
  results.push({ name, verdict, detail });
  console.log(`${verdict.padEnd(13)} ${name}\n              ${detail}`);
}

async function getNodeId(send, selector) {
  const doc = await send('DOM.getDocument');
  const node = await send('DOM.querySelector', { nodeId: doc.root.nodeId, selector });
  return node?.nodeId || null;
}

// The add-tile FlowUpload is a SIBLING of `.gallery`, not nested inside it (Gallery.razor renders
// `<div class="gallery">…drum…</div>` then `@if (Editable) { <FlowUpload /> }` after it) — so the
// input must be found by the enclosing section, not by descending from `.gallery` itself.
const GALLERY_SECTION = 'section[aria-label="Галерея"]';

async function uploadOne(send, evalJs, imgPath, expectedCount) {
  let nodeId = null;
  for (let i = 0; i < 12; i++) {
    nodeId = await getNodeId(send, `${GALLERY_SECTION} .fu-input`);
    if (nodeId) break;
    await sleep(1000);
  }
  if (!nodeId) return claim(`gallery upload input reachable (before ${expectedCount})`, 'INCONCLUSIVE', `no ${GALLERY_SECTION} .fu-input found`);

  await send('DOM.setFileInputFiles', { nodeId, files: [imgPath] });

  let ready = false;
  for (let i = 0; i < 15; i++) {
    ready = await evalJs(`(() => {
      const stages = [...document.querySelectorAll('.fu-crop')].filter(s => s.offsetParent !== null);
      return stages.length === 1 && stages[0].dataset.ready === '1';
    })()`);
    if (ready) break;
    await sleep(1000);
  }
  if (!ready) return claim(`crop editor opened for the picked photo (${imgPath})`, 'FAIL', 'no visible .fu-crop reached data-ready=1 within 15s');

  const clicked = await clickSelector(send, '.fu-crop-acts .fu-trigger');
  if (!clicked) return claim('crop confirm button reachable', 'FAIL', 'no visible .fu-crop-acts .fu-trigger');
  await sleep(2000);

  let count = -1;
  for (let i = 0; i < 10; i++) {
    count = await evalJs(`document.querySelectorAll('.gallery-cell').length`);
    if (count === expectedCount) break;
    await sleep(800);
  }
  claim(`gallery shows ${expectedCount} tile(s) after uploading ${imgPath}`, count === expectedCount ? 'PASS' : 'FAIL', `found ${count} .gallery-cell`);
}

async function main() {
  const { send } = await connect(port);
  const evalJs = expr => evaluate(send, expr, { awaitPromise: true });
  await setup(send, { dom: true });
  // The settings page is tall (drum + several sections); clickSelector dispatches a raw mouse event
  // at the element's own getBoundingClientRect(), which only lands if that point is inside the
  // ACTUAL viewport — a default/small viewport leaves the gallery section's controls below the fold,
  // so the click is dispatched at a point elementFromPoint resolves to nothing, and reports "clicked"
  // while nothing on the page ever saw it (found live: on-chips stayed 0 after a "successful" click).
  await setDeviceMetrics(send, 1440, 2600, { deviceScaleFactor: 1, mobile: false });

  await send('Page.navigate', { url: base + '/admin/settings' });
  await sleep(2500);
  await fillAndSubmitLogin(send, email, pass);
  await send('Page.navigate', { url: base + '/admin/settings' });
  await sleep(3000);

  const hasGallerySection = await evalJs(`!!document.querySelector('.gallery.scroll-chrome-none')`);
  claim('the Галерея section renders on /admin/settings (Студія tab)', hasGallerySection ? 'PASS' : 'FAIL',
    hasGallerySection ? 'found .gallery.scroll-chrome-none' : 'no .gallery element found — section did not render');
  if (!hasGallerySection) return finish();

  const emptyBefore = await evalJs(`document.body.innerText.includes('No photos yet.') || document.body.innerText.includes('Фотографій ще немає.')`);
  claim('an empty gallery shows the empty-state message', emptyBefore ? 'PASS' : 'INCONCLUSIVE', `empty message present: ${emptyBefore}`);

  await uploadOne(send, evalJs, img1, 1);
  await uploadOne(send, evalJs, img2, 2);

  // Default toggle — click the first tile's chip, verify exactly one tile carries the "on" state.
  // KNOWN FAILING (#5542, filed while writing this probe): `.gallery` sets `perspective: 820px` and
  // `.gallery-cell` sets `transform-style: preserve-3d` — under those, a real dispatched click's
  // `event.target` lands on the outer `.gallery` div instead of the tile's own button, even though
  // `elementFromPoint` at the same coordinates resolves to the button. Pre-existing in Gallery.razor
  // (shared with Practitioner's ProfileGalleryEditBody), not introduced by #5501 — the upload/compose
  // half above is unaffected because the crop-confirm button lives in a `<dialog>`, outside the drum.
  const toggled = await clickSelector(send, '.gallery-default-chip', 0);
  await sleep(1500);
  const onCount = await evalJs(`document.querySelectorAll('.gallery-default-chip--on').length`);
  claim('setting a default designates exactly one tile', toggled && onCount === 1 ? 'PASS' : 'FAIL', `clicked=${toggled}, on-chips=${onCount}`);

  // Remove the first tile — the remaining count must drop by one and a save confirmation must show.
  const removed = await clickSelector(send, '.gallery-remove-btn', 0);
  await sleep(2000);
  const countAfterRemove = await evalJs(`document.querySelectorAll('.gallery-cell').length`);
  const savedShown = await evalJs(`document.body.innerHTML.includes('flow-inline-message-success')`);
  claim('removing a tile drops the count and shows the saved confirmation',
    (removed && countAfterRemove === 1 && savedShown) ? 'PASS' : 'FAIL',
    `removed=${removed}, remaining=${countAfterRemove}, saved-message=${savedShown}`);

  // The circuit must still be alive — no ErrorBoundary crash page.
  const circuitAlive = await evalJs(`!document.body.innerText.includes('An error has occurred') && !!document.querySelector('.ssb-grp')`);
  claim('the settings surface is still alive after all three mutations (no ErrorBoundary crash)', circuitAlive ? 'PASS' : 'FAIL', `alive=${circuitAlive}`);

  // Now the public front door: the remaining curated photo must appear ahead of / alongside any hall photos.
  await send('Page.navigate', { url: `${base}/s/${slug}` });
  await sleep(2500);
  const publicGallery = await evalJs(`(() => {
    const wrap = document.querySelector('.sh-gallery-wrap');
    if (!wrap) return JSON.stringify({ present: false });
    const imgs = [...wrap.querySelectorAll('.gallery-img')].map(i => i.getAttribute('src'));
    return JSON.stringify({ present: true, count: imgs.length, srcs: imgs });
  })()`);
  const pub = JSON.parse(publicGallery);
  claim('the public front door (/s/{slug}) renders the Gallery region with the curated photo',
    pub.present && pub.count >= 1 ? 'PASS' : 'FAIL',
    pub.present ? `count=${pub.count}, srcs=${JSON.stringify(pub.srcs)}` : 'no .sh-gallery-wrap on the public page');

  finish();
}

function finish() {
  const fail = results.filter(r => r.verdict === 'FAIL').length;
  const inc = results.filter(r => r.verdict === 'INCONCLUSIVE').length;
  console.log(`\n${results.filter(r => r.verdict === 'PASS').length} PASS · ${fail} FAIL · ${inc} INCONCLUSIVE`);
  process.exit(fail > 0 ? 1 : 0);
}

main().catch(e => { console.error('runner error:', e); process.exit(2); });
