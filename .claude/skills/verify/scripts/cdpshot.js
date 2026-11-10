// Raw CDP screenshot — version-independent (bypasses the playwright/chromium version drift).
// Usage: node cdpshot.js <wsPort> <baseUrl> <email> <password> <outDir> <W>x<H> [--theme=light|dark] <route1> ...
// Launch chromium first:  chromium --headless=new --no-sandbox --remote-debugging-port=<wsPort> --user-data-dir=/tmp/cdp about:blank &
//
// --theme (#3577) — the self-review checklist has always demanded "both themes", and until now this
// shooter could not set one: the two-carrier logic lived only inside claims.js, so every "both themes"
// screenshot taken with cdpshot.js was actually two shots of whatever theme the reused browser profile
// happened to be holding. Omit the flag to shoot in the profile's current theme (the old behaviour);
// pass it and the run ASSERTS the theme took effect and aborts rather than mislabelling a shot.
// --hover (#4053) — ASSERT which pointer the browser has before shooting, and name it in the filename.
// component-canon §1a puts every hover rule behind `@media (hover: hover)`, and the default Chrome
// container reports `hover: none` / `pointer: none`, so a guarded rule is dead in it and a shot taken
// there says nothing about hover. `--hover=hover` refuses to shoot unless the browser can actually
// hover (point it at the desktop-pointer container — SKILL.md → "the browser"); `--hover=none` asserts
// the touch side. Omit it and the shot is silent about hover, which is the old behaviour and correct
// for anything that is not about a hover rule. Emulation.setEmulatedMedia cannot substitute: it accepts
// the hover feature and ignores it (measured, see _cdp.js's readPointerMedia).
// --public (#3599) — shoot as an ANONYMOUS visitor: no login, no gate-pass. The shooter used to log in
// unconditionally, so a public route could only ever be photographed with a session attached — which is
// not what a visitor sees (LandingLayout renders differently for an authenticated user, and `/` may
// redirect away entirely). Combined with --theme this is the only way to get an anonymous dark shot,
// which is exactly what the public-surface epic (#3598) needs. Pass an empty email/password ('' '')
// alongside it, or any placeholder — both are ignored.
// --cookie=name=value (repeatable, #10040) — shoot a signed-in route WITHOUT typing a password into the
// script: the operator hands in the session cookie (copy it from the browser's own signed-in tab) and the
// login + gate-pass steps are skipped. The email/password arguments are then ignored (pass '' ''). The
// cookie goes in over CDP only, never into the URL; it is set Secure when the base URL is https.
// innerWidth is ASSERTED against <W> before every capture, as --theme is: the Claude-in-Chrome window
// ignores resize_window (measured 2026-11-10, #10039: innerWidth stayed 1850), and a wide page shot
// under a "390px" label is the same mislabelled evidence a wrong theme is.
const fs = require('fs');
const { connect, setup, nav, sleep, fillAndSubmitLogin, isDisciplinesGateActive, passDisciplinesGate, setDeviceMetrics, setTheme, evaluate, assertPointerMedia, captureFullPage } = require('./_cdp');

const args = process.argv.slice(2);
const SETTLE_MS = Number(process.env.FLOWOS_SHOT_SETTLE) || 1800;
const themeArg = args.find(a => a.startsWith('--theme='));
const theme = themeArg ? themeArg.slice('--theme='.length) : null;
const hoverArg = args.find(a => a.startsWith('--hover='));
const hover = hoverArg ? hoverArg.slice('--hover='.length) : null;
const isPublic = args.includes('--public');
const cookieArgs = args.filter(a => a.startsWith('--cookie='));
const [port, base, email, pass, outDir, vp, ...routes] =
  args.filter(a => a !== themeArg && a !== hoverArg && a !== '--public' && !cookieArgs.includes(a));
const [W, H] = vp.split('x').map(Number);

if (theme !== null && theme !== 'light' && theme !== 'dark') {
  console.error(`ERR --theme must be light or dark, got "${theme}"`);
  process.exit(1);
}

if (hover !== null && hover !== 'hover' && hover !== 'none') {
  console.error(`ERR --hover must be hover or none, got "${hover}"`);
  process.exit(1);
}

async function main() {
  // The shooter used to require the caller to have created outDir, and failed at WRITE time with a bare
  // ENOENT after doing the whole login + navigation — the work was done and thrown away.
  fs.mkdirSync(outDir, { recursive: true });

  const { ws, send } = await connect(port);
  await setup(send);

  // Assert the pointer FIRST — before the login, the gate-pass and the navigation. It is a property of
  // the container, not of the page, so it cannot change later, and failing here costs two seconds
  // instead of a whole run whose output would then be labelled with a hover claim it never tested.
  if (hover !== null) {
    try {
      const m = await assertPointerMedia(send, hover);
      console.log(`pointer ok: hover=${m.hover} any-hover=${m.anyHover} pointer=${m.pointer}`);
    } catch (e) {
      console.error(`ERR ${e.message}`);
      process.exit(1);
    }
  }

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
  } else if (cookieArgs.length > 0) {
    const url = new URL(base);
    for (const c of cookieArgs) {
      const kv = c.slice('--cookie='.length);
      const i = kv.indexOf('=');
      if (i < 1) { console.error('ERR --cookie must be name=value'); process.exit(1); }
      await send('Network.setCookie', { name: kv.slice(0, i), value: kv.slice(i + 1), domain: url.hostname, path: '/', secure: url.protocol === 'https:', httpOnly: true });
    }
    console.log(`cookie mode: ${cookieArgs.length} cookie(s) set, login skipped`);
  } else {
    // 1) go somewhere that requires auth → app redirects to the login page
    await nav(send, base + '/me/feed');
    await sleep(1500);
    // 2) sign in through the auth sheet. #5281 — the return value is READ now: this line used to
    //    discard it, so when DEC-121 moved the email field the helper reported 'no-form' every run and
    //    every PNG this shooter produced was of the sign-in page, with nothing said. The helper throws
    //    on a door it cannot drive; 'already-signed-in' here means the redirect never reached one,
    //    which is worth naming rather than shooting past.
    const loginResult = await fillAndSubmitLogin(send, email, pass);
    if (loginResult === 'already-signed-in')
      console.warn(`WARNING: no sign-in door at /me/feed — shooting as whoever the session already is, NOT as ${email}`);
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
    // A page whose data arrives after the settle is photographed MID-LOAD, and the photo then reads as
    // the page — #5122's editor dock was captured as the nav dock this way, contradicting a probe that
    // had measured it correctly. Raise it per-run for a route that loads over the circuit rather than
    // slowing every shot: FLOWOS_SHOT_SETTLE=4000 node cdpshot.js …
    await sleep(SETTLE_MS);

    const innerWidth = await evaluate(send, 'window.innerWidth');
    if (innerWidth !== W) {
      console.error(`ERR innerWidth is ${innerWidth} on ${route}, asked ${W} — refusing to shoot a mislabelled screenshot`);
      process.exit(1);
    }
    console.log(`width ok on ${route}: innerWidth=${innerWidth}`);

    // Assert the theme BEFORE capturing, per route — a redirect (the disciplines gate, an admin
    // tenant gate) reloads the document, and this is the only moment the claim "this PNG is dark" can
    // still be checked against the page it is about. A run that cannot confirm the state it claims to
    // be testing must abort, not shoot: a mislabelled screenshot gets cited as evidence later.
    if (readTheme !== null) {
      const t = JSON.parse(await readTheme());
      // #4129 — <html data-theme> is the ONLY carrier now, on every surface. `.lp-root` is expected
      // to be null and is still read for the message alone: a run against an older build, where the
      // public surface shadowed <html> with its own theme, would otherwise abort with no clue why.
      if (t.documentElement !== theme) {
        console.error(`ERR theme not applied on ${route}: asked ${theme}, documentElement=${t.documentElement}, .lp-root=${t.lpRoot} — refusing to shoot a mislabelled screenshot`);
        process.exit(1);
      }
      console.log(`theme ok on ${route}: ${theme} (documentElement=${t.documentElement}, .lp-root=${t.lpRoot})`);
    }

    // flowos-ops#1092: captureBeyondViewport:true is unreliable past some page height on
    // chromedp/headless-shell (throws, times out, or once returned a corrupted-but-valid PNG with no
    // error). captureFullPage never rasterizes more than one viewport at a time — see _cdp.js.
    const data = await captureFullPage(send, W, H);
    const name = route.replace(/\//g, '-').replace(/^-/, '') || 'root';
    const out = `${outDir}/live-${name}${theme ? `-${theme}` : ''}${hover ? `-hover-${hover}` : ''}.png`;
    fs.writeFileSync(out, Buffer.from(data, 'base64'));
    console.log('captured', out);
  }
  ws.close();
  process.exit(0);
}
main().catch(e => { console.error('ERR', e.message); process.exit(1); });
