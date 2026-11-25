// SPDX-License-Identifier: Apache-2.0
// harness-click-selftest.js — a click whose effect matters is CHECKED, and the check can say NO (#3113).
// No browser: `s` is a stub whose page decides, per case, which of the two clicks moves the state.
// Usage: node harness-click-selftest.js
const H = require('./_harness');

const cases = [
  { name: 'real click moves the state', real: true, synthetic: false, expect: 'real', ok: true },
  { name: 'only el.click() moves the state', real: false, synthetic: true, expect: 'synthetic', ok: false },
  { name: 'neither click moves the state', real: false, synthetic: false, expect: 'none', ok: false },
];

(async () => {
  let bad = 0;
  for (const c of cases) {
    let state = c.real;                                   // the real click already happened when confirmClick runs
    let synthetic = 0;
    const s = {
      eval: async expr => {
        if (expr.includes('el.click()')) { synthetic++; state = state || c.synthetic; return ''; }
        return state;                                     // the effect probe
      },
    };
    const before = H.checks.length;
    const got = await H.confirmClick(s, '() => state', c.name, 1);
    const recorded = H.checks[H.checks.length - 1];
    const right = got === c.expect && H.checks.length === before + 1 && recorded.ok === c.ok && synthetic === (c.real ? 0 : 1);
    H.checks.pop();                                       // the recorded FAILs are the cases under test, not this run's verdict
    console.log(`${right ? 'PASS' : 'FAIL'} ${c.name} -> ${got}, check ${recorded.ok ? 'ok' : 'FAILED'}, el.click() ${synthetic}x`);
    if (!right) bad++;
  }
  console.log(`harness-click-selftest: ${cases.length - bad} passed, ${bad} failed`);
  process.exit(bad ? 1 : 0);
})();
