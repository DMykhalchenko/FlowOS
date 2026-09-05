// FlowOS#5122 — one dock on a content-hub editor surface, and its keys still act.
//
// Two things a screenshot cannot answer. Whether the shell dock CARRIES the editor's keys (a photo of
// two docks shows the symptom, not which component drew which), and whether the migrated primary key
// still does the thing the `type="submit"` button it replaces did — a dock key is a click handler and
// gets none of the EditForm's validation or submission for free.
//
// Usage: node probe-5122-content-dock.js <wsPort> <baseUrl>
const { connect, setup, nav, sleep, evaluate, clearCookies, fillAndSubmitLogin,
        isDisciplinesGateActive, passDisciplinesGate, setDeviceMetrics } = require('./_cdp');

const [port, base] = process.argv.slice(2);

let failures = 0;
function check(label, actual, expected) {
  const ok = JSON.stringify(actual) === JSON.stringify(expected);
  if (!ok) failures++;
  console.log(`${ok ? '✓' : '✗'} ${label}: ${JSON.stringify(actual)}${ok ? '' : `  (expected ${JSON.stringify(expected)})`}`);
}

const DOCKS = `JSON.stringify((() => {
  const shell = document.querySelector('.dock-wrap');
  const own = document.querySelector('.ch-dock');
  const text = el => el ? Array.from(el.querySelectorAll('button,a')).map(b => b.textContent.trim()).filter(Boolean) : [];
  return { shellKeys: text(shell), ownDock: !!own, ownKeys: text(own) };
})())`;

(async () => {
  const { send, ws } = await connect(port);
  await setup(send);
  await setDeviceMetrics(send, 390, 844);
  await clearCookies(send);
  await nav(send, `${base}/account/sign-in`, 2500);
  console.log('login:', await fillAndSubmitLogin(send, 's6.teacher@demo.flowos.ua', 'Demo!S6#2026'));
  await sleep(3000);
  if (await isDisciplinesGateActive(send)) { await passDisciplinesGate(send); await sleep(2500); }

  await nav(send, `${base}/practitioner/content/new`, 3500);
  await sleep(2000);

  const create = JSON.parse(await evaluate(send, DOCKS));
  check('the editor has no dock of its own', create.ownDock, false);
  check('the shell dock carries the editor keys instead of the nav keys', create.shellKeys, ['Закрити', 'Guide', 'Створити']);

  // #5117's subject, recorded here rather than asserted: this probe owns the dock's SHAPE, not its
  // wording, and the label moved from .ch-dock button.ch-dk to .dk-act with this change.
  const guideDisabled = await evaluate(send,
    `!!Array.from(document.querySelectorAll('.dock-wrap button.dk-act')).find(b => b.disabled && /Guide|Довідка/.test(b.textContent))`);
  check('the guide key survives the move, still disabled', guideDisabled, true);

  // The primary key must still act. Type a title, press it, and read where we land — a create that
  // silently does nothing looks exactly like a create that was never clicked.
  const slug = `probe-5122-${Date.now()}`;
  await evaluate(send, `(() => {
    const set = (sel, v) => { const el = document.querySelector(sel); const s = Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value').set; s.call(el, v); el.dispatchEvent(new Event('change', {bubbles:true})); };
    set('input[name="page-title"]', 'Probe 5122');
    set('input[name="page-slug"]', '${slug}');
  })()`);
  await sleep(1200);
  await evaluate(send, `Array.from(document.querySelectorAll('.dock-wrap button.dk-act')).find(b => /Створити/.test(b.textContent)).click()`);
  await sleep(4000);

  const landed = await evaluate(send, 'location.pathname');
  check('the create key actually created the page and drilled into it',
    /^\/practitioner\/content\/[0-9a-f-]{36}$/.test(landed), true);
  console.log(`landed on: ${landed}`);

  if (/^\/practitioner\/content\/[0-9a-f-]{36}$/.test(landed)) {
    const edit = JSON.parse(await evaluate(send, DOCKS));
    check('the edit surface has no dock of its own either', edit.ownDock, false);
    check('and its shell dock carries Close · Guide · Save', edit.shellKeys.length, 3);
    console.log(`edit dock keys: ${JSON.stringify(edit.shellKeys)}`);
  }

  // A DIRECT load of the editor, not a drill-in. These are different code paths — the drill-in enters
  // the dock while the circuit is already up, a fresh load races the component's own first render
  // against the shell's LocationChanged handler (#2822's subject). A screenshot of a direct load is
  // what first suggested they disagree.
  await nav(send, `${base}${landed}`, 4000);
  await sleep(3000);
  const direct = JSON.parse(await evaluate(send, DOCKS));
  check('a direct load of the editor also carries the editor keys', direct.shellKeys.length === 3 && !direct.shellKeys.includes('Стрічка'), true);
  console.log(`direct-load dock keys: ${JSON.stringify(direct.shellKeys)}`);

  // The key must not just EXIST — it must produce a visible result. A dock key fires outside the page's
  // event context (FlowDock owns the event), so a publish can succeed against the database while nothing
  // on screen moves: no message, a badge still reading Draft, and a primary key still offering to
  // publish, which invites a second press that fails as a domain error. That failure is invisible to any
  // assertion about the dock's SHAPE, which is why this one reads the page instead.
  const before = await evaluate(send, `document.querySelector('.ch-status')?.textContent.trim()`);
  check('precondition — the page is a draft', before, 'Draft');
  await evaluate(send, `Array.from(document.querySelectorAll('.dock-wrap button.dk-act')).find(b => /Опублікувати/.test(b.textContent)).click()`);
  await sleep(4000);
  const after = await evaluate(send, `document.querySelector('.ch-status')?.textContent.trim()`);
  check('publishing from the dock key re-renders the page', after, 'Published');
  const relabelled = await evaluate(send,
    `Array.from(document.querySelectorAll('.dock-wrap button.dk-act')).map(b => b.textContent.trim())`);
  console.log(`dock keys after publish: ${JSON.stringify(relabelled)}`);
  check('and the primary key stops offering to publish again',
    relabelled.some(k => /Опублікувати/.test(k)), false);

  // Control, and the one this fix could plausibly break: leaving the editor must give the nav keys
  // back. Dock.Exit() on dispose is what does it, and a leaked dock (#2654/#2822) looks identical to a
  // working one until you navigate away.
  await nav(send, `${base}/me/feed`, 3500);
  await sleep(2000);
  const feed = JSON.parse(await evaluate(send, DOCKS));
  check('leaving the editor restores the nav keys', feed.shellKeys, ['Стрічка', 'Календар', 'Профіль']);

  console.log(failures === 0 ? '\nALL CHECKS PASSED' : `\n${failures} CHECK(S) FAILED`);
  ws.close();
  process.exit(failures === 0 ? 0 : 1);
})();
