// probe-7008-release-keys.js — FlowOS#7008 / DEC-137 §9. Drives the «Звільнити ключі» repair action on
// /platform/users against a LIVE database, as the PlatformAdmin (dev-owner). The DoD's "real click on a
// live DB" gate: a screenshot proves the key exists, never that it works.
//
// Requires the seeded flowos-ops#1984 shape (see the task's seed SQL):
//   E  olena.7008@example.com  (email-keyed, holds Host role, shares +380671239999) — merge is role-blocked
//   P  +380671239999           (phone-keyed, EMPTY, no role)                         — release candidate
//
// Positive controls in the SAME run (SKILL.md gate 3): the merge key must be PRESENT and DISABLED with its
// role-conflict reason (not merely absent), and P's emptiness pill must read «Порожній» (not «Невідомо» —
// that would mean the emptiness control failed, and the release would be refused for a reason unrelated to
// the feature). The verdict is printed; the DB side-effect is asserted by the caller after this exits.
const { connect, setup, nav, sleep, evaluate, fillAndSubmitLogin, setDeviceMetrics, clickSelector } = require('./_cdp');

const PORT = Number(process.argv[2] || 9222);
const BASE = process.argv[3] || 'http://host.containers.internal:5000';
const EMAIL = process.env.PROBE_EMAIL || 'dev-owner@flowos.local';
const PASS = process.env.PROBE_PASS || 'DevOwner!2026';
const REASON = 'empty phone-keyed duplicate of the role-holding account, flowos-ops#1984 live verify #7008';

// A real CDP mouse click on the first visible element whose text equals `text` (Blazor Server ignores
// synthetic el.click()). Returns false if no such element is visible.
async function clickByText(send, selector, text) {
  const v = await evaluate(send, `(() => {
    const el = [...document.querySelectorAll(${JSON.stringify(selector)})]
      .filter(e => e.offsetParent !== null)
      .find(e => e.textContent.trim() === ${JSON.stringify(text)});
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

(async () => {
  const { send, ws } = await connect(PORT);
  const out = {};
  try {
    await setup(send);
    await setDeviceMetrics(send, 1440, 900);
    await nav(send, `${BASE}/account/sign-in`, 2500);
    if (await fillAndSubmitLogin(send, EMAIL, PASS) === 'already-signed-in')
      throw new Error('no sign-in door — run as a known account, not whoever the session already is');

    await nav(send, `${BASE}/platform/users`, 3500);
    await sleep(2500); // the duplicates report loads in OnAfterRenderAsync

    out.deniedOrGated = await evaluate(send, `JSON.stringify({
      denied: !!document.querySelector('.us-state b') && /лише для платформи|Access/i.test(document.body.innerText),
      discGate: !!document.querySelector('.disc-gate'),
      onUsersPage: !!document.querySelector('section.us'),
    })`);

    // Read the duplicate-group state before acting.
    out.before = await evaluate(send, `(() => {
      const group = [...document.querySelectorAll('.us-dv')].find(g => g.textContent.includes('99 99') || g.querySelector('.us-dv-val')?.textContent.includes('99'));
      const scope = group || document;
      const pills = [...scope.querySelectorAll('.us-pill')].map(p => p.textContent.trim());
      const keys = [...scope.querySelectorAll('.us-act .us-key')].map(b => ({ t: b.textContent.trim(), disabled: b.hasAttribute('disabled') }));
      const whys = [...scope.querySelectorAll('.us-act-why')].map(w => w.textContent.trim());
      return JSON.stringify({ found: !!group, pills, keys, whys });
    })()`);

    // Click «Звільнити ключі» (real CDP click), then the sheet opens.
    out.clickedRelease = await clickByText(send, '.us-act .us-key', 'Звільнити ключі');
    await sleep(900);

    out.sheet = await evaluate(send, `JSON.stringify({
      open: !!document.querySelector('.reds-primary'),
      primaryDisabledBeforeReason: !!document.querySelector('.reds-primary')?.hasAttribute('disabled'),
    })`);

    // Fill the reason. The reason input is @oninput-bound; a synthetic input event drives the Blazor
    // handler (CLAUDE.md: synthetic value+input works for Blazor inputs, unlike clicks).
    await evaluate(send, `(() => {
      const i = document.querySelector('.reds-fld-in');
      if (!i) return;
      const setter = Object.getOwnPropertyDescriptor(window.HTMLInputElement.prototype, 'value').set;
      setter.call(i, ${JSON.stringify(REASON)});
      i.dispatchEvent(new Event('input', { bubbles: true }));
      i.dispatchEvent(new Event('change', { bubbles: true }));
    })()`);
    await sleep(700);

    out.primaryEnabledAfterReason = await evaluate(send, `!document.querySelector('.reds-primary')?.hasAttribute('disabled')`);

    // Confirm — real CDP click on the destructive primary.
    out.clickedConfirm = await clickSelector(send, '.reds-primary');
    await sleep(2500); // release runs synchronously, then the report re-reads

    out.after = await evaluate(send, `JSON.stringify({
      notice: document.querySelector('.flow-inline-message')?.textContent.trim() || null,
      stillHasReleaseKey: [...document.querySelectorAll('.us-act .us-key')].some(b => b.textContent.trim() === 'Звільнити ключі'),
      groupStillThere: [...document.querySelectorAll('.us-dv-val')].some(v => v.textContent.includes('99')),
      sheetClosed: !document.querySelector('.reds-primary'),
    })`);

    console.log(JSON.stringify(out, null, 2));
  } finally {
    ws.close();
  }
})().catch(e => { console.error('PROBE ERROR:', e.message); process.exit(1); });
