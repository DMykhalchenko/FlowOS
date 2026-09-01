// probe-4770-ring-gesture.js — #4770 / component-canon §6a-gesture.
//
// A screenshot cannot verify a gesture: it proves the ring EXISTS, never that a swipe moves it
// (SKILL.md gate 4, and the DoD's "the actual action taken"). So this drives REAL input through the
// CDP input pipeline — Input.dispatchMouseEvent / dispatchKeyEvent, not synthetic JS events — and
// asserts the active cell actually changed.
//
// Four probes, and the fourth is the point:
//   1. swipe left      → ratchets (one cell)
//   2. horizontal wheel→ ratchets (one cell)
//   3. ArrowRight      → ratchets (one cell)
//   4. VERTICAL drag   → must NOT ratchet
//
// (4) is the control. Without it the first three pass for a ring that ratchets on ANY pointer
// activity, which is precisely the defect §6a-gesture forbids: the band is a pinned occluder across
// the top of a scrolling feed, so a ring that consumed vertical intent would trap the page's scroll.
// An instrument that cannot say NO is not evidence (AGENTS.md → Evidence).
//
// Usage: node probe-4770-ring-gesture.js <cdpPort> <baseUrl> <email> <password>

const { connect, sleep, setup, nav, evaluate, fillAndSubmitLogin, passDisciplinesGate, setDeviceMetrics } = require('./_cdp');

const [port, base, email, pass] = process.argv.slice(2);
if (!port || !base || !email || !pass) {
  console.error('usage: node probe-4770-ring-gesture.js <cdpPort> <baseUrl> <email> <password>');
  process.exit(2);
}

const active = send => evaluate(send, `(() => {
  const a = document.querySelector('.fr-active-label');
  const cells = [...document.querySelectorAll('.fr-active-label, .fr-peek-label')].map(e => e.textContent.trim());
  return JSON.stringify({ active: a ? a.textContent.trim() : null, cells });
})()`);

const ringBox = send => evaluate(send, `(() => {
  const r = document.querySelector('.fr');
  if (!r) return null;
  const b = r.getBoundingClientRect();
  return JSON.stringify({ x: Math.round(b.x + b.width / 2), y: Math.round(b.y + b.height / 2) });
})()`);

async function drag(send, x, y, dx, dy) {
  await send('Input.dispatchMouseEvent', { type: 'mousePressed', x, y, button: 'left', clickCount: 1, buttons: 1 });
  for (let i = 1; i <= 6; i++) {
    await send('Input.dispatchMouseEvent', {
      type: 'mouseMoved', x: x + Math.round(dx * i / 6), y: y + Math.round(dy * i / 6), button: 'left', buttons: 1,
    });
    await sleep(20);
  }
  await send('Input.dispatchMouseEvent', { type: 'mouseReleased', x: x + dx, y: y + dy, button: 'left', clickCount: 1, buttons: 0 });
}

(async () => {
  const { ws, send } = await connect(port);
  const results = [];
  const record = (name, verdict, evidence) => {
    results.push({ name, verdict, evidence });
    console.log(`${verdict === 'PASS' ? '✓' : verdict === 'FAIL' ? '✗' : '?'} ${name} — ${evidence}`);
  };

  try {
    await setup(send, {});
    await setDeviceMetrics(send, 390, 844);

    await nav(send, `${base}/account/sign-in`, 2500);
    await fillAndSubmitLogin(send, email, pass);
    await sleep(3500);
    await passDisciplinesGate(send);
    await nav(send, `${base}/me/feed`, 4000);

    let state = JSON.parse(await active(send) || '{}');
    if (!state.active) {
      record('ring renders', 'INCONCLUSIVE', 'no .fr-active-label on /me/feed — cannot probe the gesture');
      throw new Error('no ring');
    }
    record('ring renders', 'PASS', `active=«${state.active}» cells=${JSON.stringify(state.cells)}`);

    const box = JSON.parse(await ringBox(send));

    // 1 — swipe left ratchets to the next cell.
    let before = state.active;
    await drag(send, box.x, box.y, -90, 0);
    await sleep(1600);
    let after = JSON.parse(await active(send)).active;
    record('swipe left ratchets', after && after !== before ? 'PASS' : 'FAIL', `«${before}» → «${after}»`);

    // 2 — a horizontal wheel ratchets. deltaX only; a vertical wheel is the feed's (probe 4's sibling).
    before = after;
    await send('Input.dispatchMouseEvent', { type: 'mouseWheel', x: box.x, y: box.y, deltaX: 140, deltaY: 0 });
    await sleep(1600);
    after = JSON.parse(await active(send)).active;
    record('horizontal wheel ratchets', after && after !== before ? 'PASS' : 'FAIL', `«${before}» → «${after}»`);

    // 3 — ArrowRight ratchets. The handler is on the ROOT, so focus it first; that is also the
    // arrangement under test (a focused peek does not survive its own ratchet).
    before = after;
    await evaluate(send, `document.querySelector('.fr').focus()`);
    await send('Input.dispatchKeyEvent', { type: 'rawKeyDown', key: 'ArrowRight', code: 'ArrowRight', windowsVirtualKeyCode: 39, nativeVirtualKeyCode: 39 });
    await send('Input.dispatchKeyEvent', { type: 'keyUp', key: 'ArrowRight', code: 'ArrowRight', windowsVirtualKeyCode: 39, nativeVirtualKeyCode: 39 });
    await sleep(1600);
    after = JSON.parse(await active(send)).active;
    record('ArrowRight ratchets', after && after !== before ? 'PASS' : 'FAIL', `«${before}» → «${after}»`);

    // 4 — THE CONTROL. A vertical drag over the band must leave the ring alone.
    before = after;
    await drag(send, box.x, box.y, 0, -110);
    await sleep(1600);
    after = JSON.parse(await active(send)).active;
    record('vertical drag does NOT ratchet', after === before ? 'PASS' : 'FAIL', `«${before}» → «${after}»`);
  } catch (e) {
    record('probe', 'INCONCLUSIVE', String(e && e.message || e));
  } finally {
    try { ws.close(); } catch { /* the socket is already gone — nothing left to close */ }
  }

  const failed = results.filter(r => r.verdict !== 'PASS');
  console.log(`\n${results.length - failed.length}/${results.length} PASS`);
  process.exit(failed.length ? 1 : 0);
})();
