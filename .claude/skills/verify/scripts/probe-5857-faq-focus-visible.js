// SPDX-License-Identifier: Apache-2.0
// #5857 — when a keyboard user tabs onto a landing FAQ question, does the row draw the BRAND focus
// ring, or does it fall through to whatever the browser happens to supply?
//
// The state only exists while a real keyboard focus is held, so the probe drives the page the way a
// keyboard user does: genuine Tab key events through CDP until the active element is a
// `.lp-faq-item summary`, and only then is the computed outline read.
//
// Two premises this probe had to correct before it could be trusted, both measured:
//
//   - **`outline-width` alone is not a signal.** An UNfocused row computes `outline-width: 3px`
//     (the UA `medium` default) with `outline-style: none`. A check on width would have passed on
//     the broken page. Style is the discriminator; width is read only alongside it.
//   - **The issue's own premise was slightly wrong, and it is corrected rather than repeated.** The
//     row was not drawing *nothing*: with no authored rule it fell back to Chrome's `1px auto
//     rgb(16,16,16)` ring. The defect is that this is the BROWSER's ring, not the product's — every
//     other interactive element on the landing (`.lp-btn`, `a`) draws `2px solid var(--take)`, and
//     the UA fallback does not vary between light and dark theme while the page's background does.
//
// The control that gives the assertion meaning: the same sweep reads a focused `.lp-btn`, which has
// carried the brand ring all along. If the FAQ row and the button report the same outline, the rule
// is really there; if the probe could not read a ring off the button either, nothing it says about
// the FAQ row means anything.
const { connect, setup, nav, evaluate, sleep } = require('./_cdp.js');

const PORT = process.argv[2] || 9222;
const BASE = process.argv[3] || 'http://host.containers.internal:5000';
const SUMMARY = '.lp-faq-item summary';

async function tab(send) {
  await send('Input.dispatchKeyEvent', { type: 'rawKeyDown', key: 'Tab', code: 'Tab', windowsVirtualKeyCode: 9, nativeVirtualKeyCode: 9 });
  await send('Input.dispatchKeyEvent', { type: 'keyUp', key: 'Tab', code: 'Tab', windowsVirtualKeyCode: 9, nativeVirtualKeyCode: 9 });
}

const readFocused = sel => `(() => {
  const a = document.activeElement;
  if (!a || !a.matches(${JSON.stringify(sel)})) return null;
  const cs = getComputedStyle(a);
  return { width: cs.outlineWidth, style: cs.outlineStyle, color: cs.outlineColor,
           focusVisible: a.matches(':focus-visible'), text: (a.textContent || '').trim().slice(0, 26) };
})()`;

async function tabUntil(send, sel, limit = 90) {
  await evaluate(send, '(document.activeElement && document.activeElement.blur(), 1)');
  for (let i = 0; i < limit; i++) {
    await tab(send);
    const r = await evaluate(send, readFocused(sel));
    if (r) return r;
  }
  return null;
}

(async () => {
  const { send, ws } = await connect(PORT);
  try {
    await setup(send, {});
    let failed = 0;

    for (const theme of ['light', 'dark']) {
      await nav(send, BASE + '/', 3000);
      await evaluate(send, `document.documentElement.setAttribute('data-theme', ${JSON.stringify(theme)}), 1`);
      await evaluate(send, 'document.fonts.ready.then(()=>1)', { awaitPromise: true });
      await sleep(400);

      const rows = await evaluate(send, `document.querySelectorAll(${JSON.stringify(SUMMARY)}).length`);
      const resting = await evaluate(send, `(() => { const e = document.querySelector(${JSON.stringify(SUMMARY)});
        const cs = getComputedStyle(e); return { width: cs.outlineWidth, style: cs.outlineStyle }; })()`);
      const row = await tabUntil(send, SUMMARY);
      const btn = await tabUntil(send, '.lp-btn', 40);

      console.log(`\n── ${theme} ── ${rows} FAQ rows; resting outline ${resting.width} ${resting.style}`);
      console.log(`  FAQ row focused : ${row ? `${row.width} ${row.style} ${row.color}  :focus-visible=${row.focusVisible}  «${row.text}»` : 'NEVER REACHED'}`);
      console.log(`  .lp-btn focused : ${btn ? `${btn.width} ${btn.style} ${btn.color}` : 'NEVER REACHED'}`);

      const checks = [
        ['control: the page has FAQ rows to test', rows >= 1],
        ['control: a resting row has outline-style none (the ring is a state, not the default)', resting.style === 'none'],
        ['control: Tab reached a FAQ row and Chrome calls it :focus-visible', !!row && row.focusVisible === true],
        ['control: the reference .lp-btn ring is readable (else nothing here means anything)',
          !!btn && btn.style === 'solid' && parseFloat(btn.width) >= 2],
        ['THE FIX: the focused FAQ row draws a SOLID ring, not the UA auto ring', !!row && row.style === 'solid'],
        ['THE FIX: it is at least 2px', !!row && parseFloat(row.width) >= 2],
        ['THE FIX: it is the brand take colour — identical to the button beside it, per theme',
          !!row && !!btn && row.color === btn.color],
      ];
      for (const [label, ok] of checks) { console.log((ok ? '  PASS  ' : '  FAIL  ') + label); if (!ok) failed++; }
    }

    console.log(failed ? `\n${failed} check(s) FAILED` : '\nall checks passed in both themes');
    process.exitCode = failed ? 2 : 0;
  } finally {
    ws.close();
  }
})();
