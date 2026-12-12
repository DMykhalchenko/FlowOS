// SPDX-License-Identifier: Apache-2.0
// harness-selftest.js — the harness must be able to say NO (#10046). Each case below makes one of its
// assertions meet a page that contradicts it, and passes only if the harness REFUSES.
// Usage: node harness-selftest.js <cdpPort> <baseUrl>   (anonymous; needs only a served page)
const H = require('./_harness');
const { spawnSync } = require('child_process');

H.run(async () => {
  const a = H.args(['port', 'base']);
  const s = await H.open({ ...a, auth: 'none', public: false, vp: '390x844', theme: 'dark' });
  const refuses = async (name, fn) => {
    let threw = null;
    try { await fn(); } catch (e) { threw = e.message; }
    H.check(`refuses: ${name}`, threw !== null, threw ? threw.slice(0, 80) : 'it ACCEPTED the contradiction');
  };
  await s.goto('/account/sign-in');
  H.check('accepts: the width and theme that match', true);
  const W = s.W; s.W = 999;
  await refuses('an innerWidth that is not the width asked', () => s.assertWidth('self-test'));
  s.W = W;
  const t = s.theme; s.theme = 'light';
  await refuses('a theme that is not the theme asked', () => s.assertTheme('self-test'));
  s.theme = t;
  console.log('(the next FAIL line is the case under test — it is removed from the tally below)');
  await refuses('a missing element asked for by clickWhere is recorded as a FAILED check', async () => {
    const before = H.checks.length;
    await s.clickWhere(`() => null`, 'nothing', 1);
    const last = H.checks[H.checks.length - 1];
    if (H.checks.length === before || last.ok) throw new Error('recorded nothing');
    H.checks.pop();                       // the failure was the point; do not let it fail this run
    throw new Error('recorded as failed');
  });
  let loadMsg = null;
  try { await H.authenticate(s.send, { base: 'http://127.0.0.1:9' }); } catch (e) { loadMsg = e.message; }
  H.check('a base URL the browser cannot load is named as a failed load, not a missing sign-in door',
    /could not load http:\/\/127\.0\.0\.1:9/.test(loadMsg ?? ''), loadMsg ? loadMsg.slice(0, 80) : 'it did not throw');
  const r = spawnSync(process.execPath, ['-e', `const H=require('./_harness');H.run(async()=>{H.check('x',false)})`], { cwd: __dirname });
  H.check('a failed check() makes run() exit 1', r.status === 1, `exit ${r.status}`);
  s.close();
});
