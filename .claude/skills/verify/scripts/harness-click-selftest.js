// SPDX-License-Identifier: Apache-2.0
// harness-click-selftest.js — a click whose effect matters is CHECKED, and the check can say NO (#3113).
// No browser: `s` is a stub whose page decides, per case, which of the two clicks moves the state.
// Usage: node harness-click-selftest.js
const H = require('./_harness');

const cases = [
  { name: 'real click moves the state', real: true, synthetic: false, expect: 'real', ok: true },
  { name: 'real click moves it only after a slow render: no second press', real: false, synthetic: false, late: true, expect: 'real', ok: true },
  { name: 'only el.click() moves the state', real: false, synthetic: true, expect: 'synthetic', ok: false },
  { name: 'neither click moves the state', real: false, synthetic: false, expect: 'none', ok: false },
];

(async () => {
  let bad = 0;
  for (const c of cases) {
    let state = c.real;                                   // the real click already happened when confirmClick runs
    let synthetic = 0;
    let reads = 0;
    const s = {
      eval: async expr => {
        if (expr.includes('el.click()')) { synthetic++; state = state || c.synthetic; return ''; }
        reads++;
        return state || (c.late === true && reads >= 2);  // the effect probe; a slow circuit shows it from the second read
      },
    };
    const before = H.checks.length;
    const got = await H.confirmClick(s, '() => state', c.name, 1);
    const recorded = H.checks[H.checks.length - 1];
    const right = got === c.expect && H.checks.length === before + 1 && recorded.ok === c.ok && synthetic === (c.real || c.late ? 0 : 1);
    H.checks.pop();                                       // the recorded FAILs are the cases under test, not this run's verdict
    console.log(`${right ? 'PASS' : 'FAIL'} ${c.name} -> ${got}, check ${recorded.ok ? 'ok' : 'FAILED'}, el.click() ${synthetic}x`);
    if (!right) bad++;
  }
  console.log(`harness-click-selftest: ${cases.length - bad} passed, ${bad} failed`);
  process.exit(bad ? 1 : 0);
})();
