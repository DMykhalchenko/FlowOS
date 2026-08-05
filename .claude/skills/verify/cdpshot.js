// Raw CDP screenshot — version-independent (bypasses the playwright/chromium version drift).
// Usage: node cdpshot.js <wsPort> <baseUrl> <email> <password> <outDir> <W>x<H> [--theme=light|dark] <route1> ...
// Launch chromium first:  chromium --headless=new --no-sandbox --remote-debugging-port=<wsPort> --user-data-dir=/tmp/cdp about:blank &
//
// --theme (#3577) — the self-review checklist has always demanded "both themes", and until now this
// shooter could not set one: the two-carrier logic lived only inside claims.js, so every "both themes"
// screenshot taken with cdpshot.js was actually two shots of whatever theme the reused browser profile
// happened to be holding. Omit the flag to shoot in the profile's current theme (the old behaviour);
// pass it and the run ASSERTS the theme took effect and aborts rather than mislabelling a shot.
// --public (#3599) — shoot as an ANONYMOUS visitor: no login, no gate-pass. The shooter used to log in
// unconditionally, so a public route could only ever be photographed with a session attached — which is
// not what a visitor sees (LandingLayout renders differently for an authenticated user, and `/` may
// redirect away entirely). Combined with --theme this is the only way to get an anonymous dark shot,
// which is exactly what the public-surface epic (#3598) needs. Pass an empty email/password ('' '')
// alongside it, or any placeholder — both are ignored.
const fs = require('fs');
const { connect, setup, nav, sleep, fillAndSubmitLogin, isDisciplinesGateActive, passDisciplinesGate, setDeviceMetrics, setTheme } = require('./_cdp');

const args = process.argv.slice(2);
const themeArg = args.find(a => a.startsWith('--theme='));
const theme = themeArg ? themeArg.slice('--theme='.length) : null;
const isPublic = args.includes('--public');
const [port, base, email, pass, outDir, vp, ...routes] =
  args.filter(a => a !== themeArg && a !== '--public');
const [W, H] = vp.split('x').map(Number);

if (theme !== null && theme !== 'light' && theme !== 'dark') {
  console.error(`ERR --theme must be light or dark, got "${theme}"`);
  process.exit(1);
}

async function main() {
  // The shooter used to require the caller to have created outDir, and failed at WRITE time with a bare
  // ENOENT after doing the whole login + navigation — the work was done and thrown away.
  fs.mkdirSync(outDir, { recursive: true });

  const { ws, send } = await connect(port);
  await setup(send);

  let readTheme = null;
  if (theme !== null)
    readTheme = await setTheme(send, base, theme);

  if (isPublic) {
    // An anonymous run must PROVE it is anonymous — a reused browser profile can carry a live session
    // cookie, and a signed-in shot of a public page looks entirely normal. Clearing cookies is the only
    // step here, and it is also the assertion: nothing below establishes a session.
    await send('Network.clearBrowserCookies');
    if (theme !== null)
      readTheme = await setTheme(send, base, theme);   // re-set: the theme cookie was just cleared
    console.log('public mode: cookies cleared, no login attempted');
  } else {
    // 1) go somewhere that requires auth → app redirects to the login page
    await nav(send, base + '/me/feed');
    await sleep(1500);
    // 2) fill + submit the login form (works for a standard POST form; also dispatches input events for Blazor)
    await fillAndSubmitLogin(send, email, pass);
    await sleep(3500);

    // 2b) disciplines hard-gate (#176) — see _cdp.js's passDisciplinesGate for the click sequence and
    //     why it verifies .disc-gate is actually gone instead of assuming the click worked.
    if (await isDisciplinesGateActive(send)) {
      const cleared = await passDisciplinesGate(send);
      if (!cleared)
        console.error('WARNING: disciplines gate-pass did not clear — screenshots below may still show the gate. Consider FLOWOS_SEED_PROFILE=demo + a pre-seeded account instead (see SKILL.md).');
    }
  }

  // 3) mobile viewport
  await setDeviceMetrics(send, W, H, { mobile: true });

  for (const route of routes) {
    await nav(send, base + route);
    await sleep(1800);

    // Assert the theme BEFORE capturing, per route — a redirect (the disciplines gate, an admin
    // tenant gate) reloads the document, and this is the only moment the claim "this PNG is dark" can
    // still be checked against the page it is about. A run that cannot confirm the state it claims to
    // be testing must abort, not shoot: a mislabelled screenshot gets cited as evidence later.
    if (readTheme !== null) {
      const t = JSON.parse(await readTheme());
      // An authed shell carries the theme on documentElement; a public surface renders it onto
      // .lp-root server-side, and an AUTHED landing page leaves .lp-root unset on purpose (#1990) —
      // so either carrier agreeing is enough, and neither agreeing is a failure.
      if (t.documentElement !== theme && t.lpRoot !== theme) {
        console.error(`ERR theme not applied on ${route}: asked ${theme}, documentElement=${t.documentElement}, .lp-root=${t.lpRoot} — refusing to shoot a mislabelled screenshot`);
        process.exit(1);
      }
      console.log(`theme ok on ${route}: ${theme} (documentElement=${t.documentElement}, .lp-root=${t.lpRoot})`);
    }

    const shot = await send('Page.captureScreenshot', { format: 'png', captureBeyondViewport: true });
    const name = route.replace(/\//g, '-').replace(/^-/, '') || 'root';
    const out = `${outDir}/live-${name}${theme ? `-${theme}` : ''}.png`;
    fs.writeFileSync(out, Buffer.from(shot.data, 'base64'));
    console.log('captured', out);
  }
  ws.close();
  process.exit(0);
}
main().catch(e => { console.error('ERR', e.message); process.exit(1); });
