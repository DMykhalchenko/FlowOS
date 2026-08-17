#!/usr/bin/env node
// #4129 — does the rendered theme survive the login transition for a visitor who never toggled?
//
// This probe cannot use cdpshot's --theme: that sets the cookie AND localStorage, which is the
// EXPLICIT-choice path, and the explicit path was never the broken one. The case under test is the
// visitor with NO stored choice, whose theme comes only from prefers-color-scheme — so the run must
// clear both carriers and emulate the media query instead.
//
// It carries its own control, in two directions, because "the theme did not change" passes for every
// reason it could fail to change, including a probe that never applied the emulation and photographed
// the same default twice:
//   * the dark leg must report dark, the light leg light — so the emulation is proven to bite;
//   * each leg reads the PAINTED background, not only the data-theme attribute, so an attribute that
//     is set while the tokens never re-cascade cannot pass.
//
// Usage: node probe-4129-theme-at-login.js <cdpPort> <baseUrl> <email> <password>

const { connect, setup, nav, evaluate, sleep, fillAndSubmitLogin, passDisciplinesGate } = require('./_cdp.js');

const [, , port = '9222', baseUrl = 'http://host.containers.internal:5000',
  email = 's2.student@demo.flowos.ua', password = 'Demo!S2#2026'] = process.argv;

// Read the theme AT THE SURFACE ELEMENT, never at document.body — body sits ABOVE .lp-root, so its
// computed style reports <html>'s theme whether or not the surface below shadows it. The first
// version of this probe did exactly that and PASSED on the pre-fix build: it printed the drift
// (html=dark, lp-root=light) in its own evidence line and asserted on neither. What makes the
// measurement mean something is `--paper` resolved AT the surface: a custom property re-cascades
// from the nearest [data-theme] ancestor, which is the whole mechanism by which a shadow shows up.
const READ = `JSON.stringify((() => {
  const surface = document.querySelector('.lp-root') || document.querySelector('.account-shell') || document.body;
  return {
    path: location.pathname,
    surface: surface.className || 'body',
    documentElement: document.documentElement.getAttribute('data-theme'),
    lpRoot: document.querySelector('.lp-root') ? document.querySelector('.lp-root').getAttribute('data-theme') : null,
    accountShell: document.querySelector('.account-shell') ? document.querySelector('.account-shell').getAttribute('data-theme') : null,
    surfacePaper: getComputedStyle(surface).getPropertyValue('--paper').trim(),
    prefersDark: window.matchMedia('(prefers-color-scheme: dark)').matches,
  };
})())`;

async function leg(send, scheme) {
  // Both carriers cleared: this visitor has never toggled. The CDP profile is reused across runs and
  // keeps localStorage, so skipping this inherits the previous leg's answer (SKILL.md, #3543).
  await send('Network.clearBrowserCookies', {});
  await send('Page.addScriptToEvaluateOnNewDocument', {
    source: "localStorage.removeItem('flowos-theme');",
  });
  await send('Emulation.setEmulatedMedia', { features: [{ name: 'prefers-color-scheme', value: scheme }] });

  await nav(send, `${baseUrl}/`);
  const landing = JSON.parse(await evaluate(send, READ));

  await nav(send, `${baseUrl}/account/sign-in`);
  const auth = JSON.parse(await evaluate(send, READ));

  await fillAndSubmitLogin(send, email, password);
  await sleep(3000);
  await passDisciplinesGate(send);
  await sleep(1500);
  const authed = JSON.parse(await evaluate(send, READ));

  return { scheme, landing, auth, authed };
}

(async () => {
  const { send } = await connect(port);
  await setup(send, {});
  const results = [];
  for (const scheme of ['dark', 'light'])
    results.push(await leg(send, scheme));

  let failed = false;
  for (const r of results) {
    const ok = r.landing.prefersDark === (r.scheme === 'dark')
      && r.landing.documentElement === r.scheme
      && r.auth.documentElement === r.scheme
      && r.authed.documentElement === r.scheme
      && r.landing.surfacePaper === r.auth.surfacePaper
      && r.landing.surfacePaper === r.authed.surfacePaper;
    failed ||= !ok;
    console.log(`${ok ? 'PASS' : 'FAIL'} prefers-color-scheme=${r.scheme}`);
    console.log(`   landing ${r.landing.path}: html=${r.landing.documentElement} lp-root=${r.landing.lpRoot} --paper@surface=${r.landing.surfacePaper} prefersDark=${r.landing.prefersDark}`);
    console.log(`   auth    ${r.auth.path}: html=${r.auth.documentElement} account-shell=${r.auth.accountShell} --paper@surface=${r.auth.surfacePaper}`);
    console.log(`   authed  ${r.authed.path}: html=${r.authed.documentElement} lp-root=${r.authed.lpRoot} --paper@surface=${r.authed.surfacePaper}`);
  }

  // The control on the whole run: if the two legs painted the SAME background, the emulation never
  // bit and both legs are one measurement reported twice.
  const distinct = results[0].authed.surfacePaper !== results[1].authed.surfacePaper;
  console.log(`${distinct ? 'PASS' : 'FAIL'} control: the two legs resolved different --paper (${results[0].authed.surfacePaper} vs ${results[1].authed.surfacePaper})`);
  process.exit(failed || !distinct ? 1 : 0);
})().catch(e => { console.error(e); process.exit(1); });
