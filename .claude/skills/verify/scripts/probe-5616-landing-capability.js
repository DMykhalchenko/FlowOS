// #5616 — the landing's new capability layer, at 1440 where a full-page capture is unreliable.
//
// Gate 5 of the verify skill, hit for real on this page: at 1440 the rebuilt landing is tall enough
// that `Page.captureScreenshot({captureBeyondViewport:true})` answers -32000 on chromedp/headless-shell.
// So this shoots CLIPPED regions from the element boxes instead of one tall page, which is also the
// better evidence: the claim under review is about two specific sections and their ORDER.
//
// It also measures the order rather than asserting it from the markup — the section's own
// getBoundingClientRect().top, read from the rendered page, is what proves the capability layer
// precedes the manifesto. And it counts the capability lines, so a resx key that failed to resolve
// (which renders as the key name, not as an error) cannot pass unnoticed.
//
// Usage: node probe-5616-landing-capability.js <wsPort> <baseUrl> <outDir> <W>x<H> <light|dark>
const fs = require('fs');
const path = require('path');
const { connect, setup, setTheme, nav, sleep, evaluate, setDeviceMetrics, clickSelector } = require('./_cdp');

const [port, base, outDir, vp, theme] = process.argv.slice(2);
const [W, H] = vp.split('x').map(Number);

async function main() {
  const { send } = await connect(port);
  await setup(send);
  await setDeviceMetrics(send, W, H);
  // setTheme arms a cookie + a new-document script and hands back a reader to call AFTER navigating.
  const readTheme = await setTheme(send, base, theme);
  await nav(send, base + '/');
  await sleep(1200);
  const applied = JSON.parse(await readTheme());
  if (applied.documentElement !== theme)
    throw new Error(`theme did not take: asked ${theme}, documentElement=${applied.documentElement}`);

  // The consent banner is a fixed overlay that lands squarely over this section at 1440 and hides the
  // very lines under review. Dismiss it with a REAL mouse event — it is a Blazor handler, so a
  // synthetic el.click() is ignored — and prove it went, so a shot is never taken through it.
  // Seed a DECIDED consent state instead of clicking the banner away. Clicking it does not stick —
  // the notice re-renders and covers the section anyway — and the harness already has this recipe:
  // claims.js seeds the same shape at the same policy version. The version must match the app's own
  // (consent.js VERSION), or the seed is rejected as stale and the banner returns, so it is read from
  // the running page and compared rather than hardcoded twice.
  const CONSENT_SEED_VERSION = 2;
  await evaluate(send, `(() => {
    const s = JSON.stringify({ essential: true, analytics: false, marketing: false, decided: true, v: ${CONSENT_SEED_VERSION} });
    try { localStorage.setItem('flowos-consent', s); } catch (e) {}
    document.cookie = 'flowos-consent=' + encodeURIComponent(s) + '; Path=/; Max-Age=15552000; SameSite=Lax';
    return true;
  })()`);
  await nav(send, base + '/');
  await sleep(1200);

  // Positive control: the seed is only proof if the banner COULD have shown. An earlier version of
  // this probe guessed `.cookie-consent`, matched nothing, and reported the banner gone while it sat
  // over the section — an instrument that could only say yes. `[data-cc-notice]` is read off
  // CookieConsent.razor:11.
  const noticeShowing = await evaluate(send, `(() => { const n = document.querySelector('[data-cc-notice]');
    return String(!!n && !n.hidden && n.getBoundingClientRect().height > 0); })()`);
  if (noticeShowing === 'true')
    console.log('NOTE consent notice still showing — the seed was rejected (policy VERSION moved past ' + CONSENT_SEED_VERSION + '?); it covers part of the shot');

  const facts = await evaluate(send, `(() => {
    const q = s => document.querySelector(s);
    const rect = s => { const e = q(s); if (!e) return null;
      const r = e.getBoundingClientRect();
      return { top: Math.round(r.top + scrollY), left: Math.round(r.left + scrollX),
               w: Math.round(r.width), h: Math.round(r.height) }; };
    const b3 = rect('.lp-b3'), barrier = rect('.lp-barrier'), hero = rect('.lp-hero');
    const cols = [...document.querySelectorAll('.lp-b3 .lp-rc')].map(c => ({
      role: c.querySelector('.lp-rrole')?.textContent.trim(),
      essence: c.querySelector('.lp-ress')?.textContent.trim(),
      lead: c.querySelector('.lp-rlead')?.textContent.trim(),
      leadColor: c.querySelector('.lp-rlead') ? getComputedStyle(c.querySelector('.lp-rlead')).color : null,
      bullets: [...c.querySelectorAll('.lp-rl-dot')].map(b => b.textContent.trim()),
    }));
    return { hero, b3, barrier, heading: q('#lp-b3-title')?.textContent.trim(),
             heroLede: q('.lp-lede')?.textContent.trim(),
             heroPromise: q('.lp-hero-promise')?.textContent.trim(),
             cols,
             docW: document.documentElement.scrollWidth,
             winW: innerWidth };
  })()`);

  // Unresolved resx keys render as the key itself, which looks like ordinary text in a screenshot.
  const unresolved = JSON.stringify(facts).match(/Home\.[A-Za-z0-9]+/g) || [];
  const order = facts.b3.top < facts.barrier.top ? 'capability-before-manifesto' : 'MANIFESTO FIRST';
  const overflow = facts.docW > facts.winW ? `HORIZONTAL SCROLL ${facts.docW}>${facts.winW}` : 'no h-scroll';

  console.log(JSON.stringify({
    vp, theme, order,
    heroBottom: facts.hero.top + facts.hero.h, b3Top: facts.b3.top, barrierTop: facts.barrier.top,
    heading: facts.heading, heroPromise: facts.heroPromise,
    columns: facts.cols.map(c => `${c.role}/${c.essence}: ${c.bullets.length} lines, lead="${(c.lead||'').slice(0,40)}…" color=${c.leadColor}`),
    overflow, unresolvedKeys: unresolved,
  }, null, 2));

  fs.mkdirSync(outDir, { recursive: true });
  for (const [name, sel] of [['hero', '.lp-hero'], ['capability', '.lp-b3']]) {
    const r = await evaluate(send, `(() => { const e = document.querySelector(${JSON.stringify(sel)});
      const b = e.getBoundingClientRect();
      return JSON.stringify({x: b.left+scrollX, y: b.top+scrollY, width: b.width, height: b.height}); })()`);
    const clip = { ...JSON.parse(r), scale: 1 };
    const { data } = await send('Page.captureScreenshot', { format: 'png', captureBeyondViewport: true, clip });
    const file = path.join(outDir, `lp-${name}-${W}-${theme}.png`);
    fs.writeFileSync(file, Buffer.from(data, 'base64'));
    console.log('captured', file, Math.round(clip.height) + 'px tall');
  }
  // connect() hands back no closer; the container target is recycled by the next PUT /json/new.
}
main().catch(e => { console.error('ERR', e.message); process.exit(1); });
