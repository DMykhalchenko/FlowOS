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
const H = require('./_harness');

const SETTLE_MS = Number(process.env.FLOWOS_SHOT_SETTLE) || 1800;

H.run(async () => {
  const a = H.args(['port', 'base', 'email', 'pass', 'outDir', 'vp', '...routes']);
  // mobile:true is the shooter's long-standing behaviour at every width (touch emulation, dpr 2).
  const s = await H.open({ ...a, mobile: true, settle: SETTLE_MS });
  for (const route of a.routes) {
    // goto asserts innerWidth and the theme on THIS document, before the capture: a redirect (the
    // disciplines gate, an admin tenant gate) reloads it, and a run that cannot confirm the state it
    // claims to be testing must abort, not shoot — a mislabelled screenshot gets cited as evidence.
    await s.goto(route);
    console.log(`width ok on ${route}: innerWidth=${a.W}${a.theme ? `, theme ok: ${a.theme}` : ''}`);
    const name = route.replace(/\//g, '-').replace(/^-/, '') || 'root';
    // flowos-ops#1092: captureBeyondViewport is unreliable on tall pages; fullShot stitches one viewport at a time.
    await s.fullShot(`live-${name}${a.theme ? `-${a.theme}` : ''}${a.hover ? `-hover-${a.hover}` : ''}`, { exact: true });
  }
  s.close();
});
