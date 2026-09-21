// SPDX-License-Identifier: Apache-2.0
// #5979 — suspend / reactivate / deactivate a studio from /platform/studios/{id}, against a LIVE database.
//
// What a screenshot cannot say, this asserts: every action is a REAL CDP mouse click (a synthetic el.click()
// is ignored by Blazor Server handlers), and after each one the DATABASE is read — the studio's status, and
// the operator audit entry the same transaction had to write (reason included). A page that says «призупинено»
// while platform.tenants still says Active is the failure this exists to catch.
//
// Each shot carries a positive assertion of the state it claims (a key that only that state renders), so
// "I photographed the suspend sheet" cannot pass for a run that never opened it.
//
// The one-way action (deactivate) is CONFIRMED exactly once, on a separate studio, at the end; every other
// combination only opens its sheet and cancels. The fixtures are local dev demo tenants; the run restores
// them by SQL on exit (a test-fixture reset on a local DB, not something the product can do).
//
// Usage: node probe-5979-studio-status.js <cdpPort> <baseUrl> <outDir> <operatorEmail> <operatorPassword> \
//          <activeStudioId> <deactivateStudioId> <studioSlug>
const path = require('path');
const fs = require('fs');
const { execSync } = require('child_process');
const { connect, setup, setTheme, nav, evaluate, clickSelector, fillAndSubmitLogin, setDeviceMetrics } = require('./_cdp');

const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const hostUrl = (u) => u.replace('host.containers.internal', '127.0.0.1');
const sql = (q) => execSync(`podman exec flowos_db_1 psql -U flowos -d flowos -Atc ${JSON.stringify(q)}`, { encoding: 'utf8' }).trim();

const VIEWPORTS = [
  { label: '390', width: 390, height: 844, mobile: true },
  { label: '1440', width: 1440, height: 900, mobile: false },
];
const THEMES = ['light', 'dark'];

let failures = 0;
const check = (ok, what) => {
  if (!ok) failures++;
  console.log(`${ok ? '  ✓' : '  ✗'} ${what}`);
  return ok;
};

(async () => {
  const [, , port, baseUrl, outDir, email, password, activeId, deactId, slug] = process.argv;
  if (!slug) {
    console.error('usage: probe-5979-studio-status.js <cdpPort> <baseUrl> <outDir> <email> <password> <activeStudioId> <deactivateStudioId> <slug>');
    process.exit(2);
  }
  fs.mkdirSync(outDir, { recursive: true });

  const { send, ws } = await connect(port);
  await setup(send, {});

  const status = (id) => Number(sql(`select status from platform.tenants where id='${id}'`));
  const auditCount = (id, action) => Number(sql(`select count(*) from platform.operator_audit_entries where subject_studio_id='${id}' and action='${action}'`));
  const lastAudit = (id, action) => sql(`select coalesce(reason,'<null>') from platform.operator_audit_entries where subject_studio_id='${id}' and action='${action}' order by occurred_at_utc desc limit 1`);
  const restore = () => { sql(`update platform.tenants set status=0 where id in ('${activeId}','${deactId}')`); };

  const text = () => evaluate(send, `document.body.innerText`);
  const has = (sel) => evaluate(send, `!!document.querySelector(${JSON.stringify(sel)})`);
  const keyTexts = () => evaluate(send, `JSON.stringify([...document.querySelectorAll('button.sd-act')].map(b => b.textContent.trim()))`).then(JSON.parse);
  const keyIndex = async (label) => (await keyTexts()).indexOf(label);
  const setValue = (sel, v) => evaluate(send, `(() => {
    const el = document.querySelector(${JSON.stringify(sel)}); if (!el) return false;
    el.focus(); el.value = ${JSON.stringify(v)};
    el.dispatchEvent(new Event('input', { bubbles: true })); el.dispatchEvent(new Event('change', { bubbles: true }));
    return true; })()`);
  const shot = async (name) => {
    const s = await send('Page.captureScreenshot', { format: 'png' });
    if (!check(!!s?.data, `screenshot ${name}`)) return;
    fs.writeFileSync(path.join(outDir, name), Buffer.from(s.data, 'base64'));
  };
  const openDetail = async (id) => {
    await nav(send, `${baseUrl}/platform/studios/${id}`, 3200);
    await evaluate(send, `new Promise(r => { const t = Date.now(); const i = setInterval(() => { if (document.querySelector('h2.sd-group') || Date.now() - t > 8000) { clearInterval(i); r(); } }, 100); })`);
  };

  try {
    restore();
    console.log('sign in as the platform operator');
    await nav(send, `${baseUrl}/account/sign-in`, 2500);
    console.log(`  login: ${await fillAndSubmitLogin(send, email, password)}`);

    // A first-visit browser profile carries the cookie-consent banner over the bottom of the page — over a bottom
    // sheet too. A real operator accepts it once; photographing WITH it would hide the sheet's own fields.
    await nav(send, `${baseUrl}/platform/studios`, 2500);
    const accepted = await evaluate(send, `(() => {
      const b = [...document.querySelectorAll('button')].find(x => /Прийняти всі|Accept all/i.test(x.textContent));
      if (!b) return '';
      const r = b.getBoundingClientRect(); return JSON.stringify({ x: r.left + r.width / 2, y: r.top + r.height / 2 }); })()`);
    if (accepted) {
      const { x, y } = JSON.parse(accepted);
      await send('Input.dispatchMouseEvent', { type: 'mousePressed', x, y, button: 'left', clickCount: 1 });
      await send('Input.dispatchMouseEvent', { type: 'mouseReleased', x, y, button: 'left', clickCount: 1 });
      await sleep(600);
    }
    check(!(await evaluate(send, `[...document.querySelectorAll('button')].some(x => /Прийняти всі|Accept all/i.test(x.textContent) && x.offsetParent !== null)`)),
      `cookie banner is cleared (${accepted ? 'accepted with a real click' : 'was not shown'})`);

    for (const theme of THEMES) {
      await setTheme(send, baseUrl, theme);
      for (const vp of VIEWPORTS) {
        const tag = `${vp.label}-${theme}`;
        console.log(`\n== ${tag} ==`);
        await setDeviceMetrics(send, vp.width, vp.height, { mobile: vp.mobile });

        // --- an ACTIVE studio: Suspend + Deactivate, never Reactivate -------------------------------
        await openDetail(activeId);
        const keys = await keyTexts();
        check(JSON.stringify(keys) === JSON.stringify(['Suspend', 'Deactivate']) || JSON.stringify(keys) === JSON.stringify(['Призупинити', 'Деактивувати']),
          `active studio offers Suspend + Deactivate only → ${JSON.stringify(keys)}`);
        await shot(`5979-1-active-${tag}.png`);

        // --- open the suspend sheet, real click; the primary is disabled until the reason is real ---
        check(await clickSelector(send, 'button.sd-act', 0), 'clicked the first key (suspend)');
        await sleep(600);
        check(await has('[role=dialog]'), 'suspend sheet is open');
        check(await evaluate(send, `document.querySelector('.ss-primary').disabled`), 'primary is DISABLED with an empty reason');
        await setValue('#ss-reason', 'short');
        await sleep(300);
        check(await evaluate(send, `document.querySelector('.ss-primary').disabled`), 'primary is still disabled with a 5-char reason');
        check(await has('.ss-err'), 'the too-short reason says so inline');
        await shot(`5979-2-suspend-sheet-invalid-${tag}.png`);
        await evaluate(send, `document.activeElement && document.activeElement.blur && document.activeElement.blur()`);

        // --- the REAL change: only in the first combination of each theme+viewport, and undone below -
        const reason = `verify 5979 ${tag} ${Date.now()}`;
        await setValue('#ss-reason', reason);
        await sleep(300);
        check(await evaluate(send, `!document.querySelector('.ss-primary').disabled`), 'primary is enabled once the reason is real');
        const auditBefore = auditCount(activeId, 'platform.tenants.suspend');
        check(await clickSelector(send, '.ss-primary'), 'clicked the primary (Suspend)');
        await sleep(2500);
        check(status(activeId) === 1, `DATABASE: platform.tenants.status = ${status(activeId)} (expected 1 = Suspended)`);
        check(auditCount(activeId, 'platform.tenants.suspend') === auditBefore + 1, 'DATABASE: exactly one suspend audit entry was written');
        check(lastAudit(activeId, 'platform.tenants.suspend') === reason, `DATABASE: the audit entry carries the reason → ${lastAudit(activeId, 'platform.tenants.suspend')}`);
        check(!(await has('[role=dialog]')), 'the sheet closed');
        const afterKeys = await keyTexts();
        check(afterKeys.length === 2 && !afterKeys.includes('Suspend') && !afterKeys.includes('Призупинити'), `after suspending: keys → ${JSON.stringify(afterKeys)} (no Suspend)`);
        check(await has('.sd-done'), 'the result line is on screen');
        check(await has('.sd-hist .sd-why'), 'the history gained the reason line');
        await shot(`5979-3-suspended-${tag}.png`);

        if (tag === '390-light') {
          // What a suspension DOES — measured, not asserted from reading the middleware.
          const anon = execSync(`curl -s -o /dev/null -w "%{http_code} %{redirect_url}" ${hostUrl(baseUrl)}/s/${slug}`, { encoding: 'utf8' });
          console.log(`  MEASURED anonymous GET /s/${slug} while SUSPENDED → ${anon}`);
        }

        // --- reactivate (no reason field), real click -------------------------------------------------
        const reIdx = await keyIndex('Reactivate') >= 0 ? await keyIndex('Reactivate') : await keyIndex('Відновити');
        check(reIdx >= 0, 'suspended studio offers Reactivate');
        await clickSelector(send, 'button.sd-act', reIdx);
        await sleep(600);
        check(!(await has('#ss-reason')), 'reactivate sheet has NO reason field');
        check(await evaluate(send, `!document.querySelector('.ss-primary').disabled`), 'reactivate primary is enabled at once');
        const actBefore = auditCount(activeId, 'platform.tenants.activate');
        await clickSelector(send, '.ss-primary');
        await sleep(2500);
        check(status(activeId) === 0, `DATABASE: status back to ${status(activeId)} (expected 0 = Active)`);
        check(auditCount(activeId, 'platform.tenants.activate') === actBefore + 1, 'DATABASE: exactly one activate audit entry was written');

        if (tag === '390-light') {
          const anon = execSync(`curl -s -o /dev/null -w "%{http_code} %{redirect_url}" ${hostUrl(baseUrl)}/s/${slug}`, { encoding: 'utf8' });
          console.log(`  MEASURED anonymous GET /s/${slug} after REACTIVATION → ${anon}`);
        }

        // --- the deactivate sheet: reason AND the studio's name; open, screenshot, cancel -------------
        const dIdx = await keyIndex('Deactivate') >= 0 ? await keyIndex('Deactivate') : await keyIndex('Деактивувати');
        await clickSelector(send, 'button.sd-act', dIdx);
        await sleep(600);
        check(await has('#ss-name'), 'deactivate sheet asks for the studio name');
        await setValue('#ss-reason', 'Owner closed the studio, confirmed by email');
        await setValue('#ss-name', 'wrong name');
        await sleep(300);
        check(await evaluate(send, `document.querySelector('.ss-primary').disabled`), 'deactivate primary stays disabled with the wrong name');
        const realName = await evaluate(send, `document.querySelector('.sd-title').textContent.trim()`);
        await setValue('#ss-name', realName.toUpperCase());
        await sleep(300);
        check(await evaluate(send, `!document.querySelector('.ss-primary').disabled`), 'deactivate primary enables for the name in any case');
        await evaluate(send, `document.activeElement && document.activeElement.blur && document.activeElement.blur()`);
        await shot(`5979-4-deactivate-sheet-ready-${tag}.png`);
        await clickSelector(send, '.ss-key:not(.ss-primary)');
        await sleep(400);
        check(!(await has('[role=dialog]')), 'Cancel closes the sheet');
        check(status(activeId) === 0, 'DATABASE: cancelling changed nothing');
      }
    }

    // --- the one-way action, CONFIRMED once, on its own studio ------------------------------------------
    console.log('\n== deactivate (confirmed once) ==');
    await setTheme(send, baseUrl, 'light');
    await setDeviceMetrics(send, 390, 844, { mobile: true });
    await openDetail(deactId);
    const dKeys = await keyTexts();
    const di = dKeys.findIndex((k) => k === 'Deactivate' || k === 'Деактивувати');
    await clickSelector(send, 'button.sd-act', di);
    await sleep(600);
    const dName = await evaluate(send, `document.querySelector('.sd-title').textContent.trim()`);
    await setValue('#ss-reason', 'verify 5979 deactivate, local fixture');
    await setValue('#ss-name', dName);
    await sleep(300);
    const deBefore = auditCount(deactId, 'platform.tenants.deactivate');
    await clickSelector(send, '.ss-primary');
    await sleep(2500);
    check(status(deactId) === 2, `DATABASE: status = ${status(deactId)} (expected 2 = Deactivated)`);
    check(auditCount(deactId, 'platform.tenants.deactivate') === deBefore + 1, 'DATABASE: exactly one deactivate audit entry');
    check((await keyTexts()).length === 0, 'a deactivated studio offers NO keys');
    check((await text()).includes('Deactivation is final') || (await text()).includes('Деактивація остаточна'), 'the row says WHY there are no keys');

    for (const theme of THEMES) {
      await setTheme(send, baseUrl, theme);
      for (const vp of VIEWPORTS) {
        await setDeviceMetrics(send, vp.width, vp.height, { mobile: vp.mobile });
        await openDetail(deactId);
        check((await keyTexts()).length === 0 && (await has('.sd-line')), `terminal state ${vp.label}-${theme}`);
        await shot(`5979-5-deactivated-${vp.label}-${theme}.png`);
      }
    }
  } finally {
    restore();
    console.log('\nfixtures restored (status=0) on the two local demo tenants');
    ws.close();
  }

  console.log(failures ? `\n${failures} check(s) FAILED` : '\nall checks passed');
  process.exit(failures ? 2 : 0);
})().catch((e) => {
  console.error(e);
  process.exit(1);
});
