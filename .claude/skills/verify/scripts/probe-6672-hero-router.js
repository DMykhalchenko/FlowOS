// SPDX-License-Identifier: Apache-2.0
// #6672 — the landing hero as an intent router, anonymous, at 1440 and 390, light and dark.
//
// Measured on the RENDERED page, not the stylesheet: one filled key per section (hero, final) whose
// computed background is an opaque fill and whose weight is 500; two role entries with no fill, equal
// weight to each other; every key's hit area at least 44px (48px for the fill); a focus-visible ring
// on all three; no «Увійти» in the hero or the final block; header «Почати» at its siblings' weight.
//
// Controls, so an absence cannot pass for the wrong reason: the header still offers sign-in at 1440
// (the key that left the hero exists somewhere), and the ghost key's background is asserted
// transparent in the same run that asserts the fill opaque — a scanner that read every background as
// transparent would fail the first, one that read every background as opaque would fail the second.
//
// Then the action itself: a REAL CDP mouse click on each of the three hero keys, and the landing
// URL read back, so "lands where its label says" is a navigation, not an href.
//
// Usage: node probe-6672-hero-router.js <cdpPort> <base> <outDir>
const fs = require('fs');
const path = require('path');
const { connect, setup, nav, evaluate, sleep, setDeviceMetrics, setTheme } = require('./_cdp.js');

const PORT = process.argv[2] || 9222;
const BASE = process.argv[3] || 'http://host.containers.internal:5000';
const OUT = process.argv[4] || '.tmp';
const VIEWPORTS = [[1440, 900], [390, 844]];
const THEMES = ['light', 'dark'];

const MEASURE = `(() => {
  const box = el => { const r = el.getBoundingClientRect(); return { w: r.width, h: r.height, x: r.x + r.width / 2, y: r.y + r.height / 2 }; };
  const key = el => {
    const cs = getComputedStyle(el);
    el.focus();
    const focus = el.matches(':focus-visible') ? getComputedStyle(el).outlineStyle + ' ' + getComputedStyle(el).outlineWidth : 'none';
    el.blur();
    return { href: el.getAttribute('href'), text: el.textContent.trim(), bg: cs.backgroundColor, weight: cs.fontWeight, focus, ...box(el) };
  };
  const section = sel => {
    const root = document.querySelector(sel);
    if (!root) return null;
    return {
      fills: [...root.querySelectorAll('.lp-btn-fill')].map(key),
      entries: [...root.querySelectorAll('.lp-role-entries a')].map(key),
      signIn: root.querySelectorAll('a[href="/account/sign-in"]').length,
    };
  };
  const nav = document.querySelector('.lp-nav-actions');
  const start = nav && nav.querySelector('.lp-btn-primary');
  const signin = nav && nav.querySelector('.lp-nav-signin');
  return {
    theme: document.documentElement.getAttribute('data-theme'),
    hero: section('.lp-hero'),
    final: section('.lp-final'),
    headerStartWeight: start ? getComputedStyle(start).fontWeight : null,
    headerSignInWeight: signin ? getComputedStyle(signin).fontWeight : null,
    headerSignInShown: !!signin && getComputedStyle(signin).display !== 'none',
  };
})()`;

const opaque = bg => /^rgb\(/.test(bg) || (/^rgba\(/.test(bg) && !/,\s*0\)$/.test(bg));

async function realClick(send, x, y) {
  for (const type of ['mouseMoved', 'mousePressed', 'mouseReleased'])
    await send('Input.dispatchMouseEvent', { type, x, y, button: 'left', clickCount: 1 });
}

(async () => {
  const { send, ws } = await connect(PORT);
  let failed = 0;
  const check = (label, ok) => { console.log((ok ? '  PASS  ' : '  FAIL  ') + label); if (!ok) failed++; };
  try {
    await setup(send, {});
    for (const theme of THEMES) {
      await setTheme(send, BASE, theme);
      for (const [w, h] of VIEWPORTS) {
        await setDeviceMetrics(send, w, h);
        await nav(send, BASE + '/', 3000);
        await evaluate(send, 'document.fonts.ready.then(()=>1)', { awaitPromise: true });
        await sleep(1200); // lp-reveal entrance animation
        const m = await evaluate(send, MEASURE);
        console.log(`\n── ${w}px ${theme} (data-theme=${m.theme}) ──`);
        console.log(JSON.stringify({ hero: m.hero, header: [m.headerStartWeight, m.headerSignInWeight, m.headerSignInShown] }));

        check(`control: the page rendered in the ${theme} theme`, m.theme === theme);
        for (const [name, s] of [['hero', m.hero], ['final', m.final]]) {
          check(`${name}: exactly one filled key, to intent=teach`, !!s && s.fills.length === 1 && s.fills[0].href === '/account/sign-in?mode=register&intent=teach');
          const f = s && s.fills[0];
          check(`${name}: the fill is opaque, weight 500, ≥48px tall`, !!f && opaque(f.bg) && f.weight === '500' && f.h >= 48);
          check(`${name}: two role entries — learn, then host`, !!s && s.entries.map(e => e.href).join(' ') === '/practitioners?intent=learn /account/sign-in?mode=register&intent=host');
          check(`${name}: entries are unfilled (control for the fill check), equal weight, ≥44px`, !!s && s.entries.length === 2 && s.entries.every(e => !opaque(e.bg) && e.h >= 44) && s.entries[0].weight === s.entries[1].weight);
          check(`${name}: no «Увійти»`, !!s && s.signIn === 0);
        }
        check('hero: focus-visible ring on all three keys', !!m.hero && [...m.hero.fills, ...m.hero.entries].every(k => k.focus.startsWith('solid 2px')));
        check('header «Почати» is weight 500', m.headerStartWeight === '500');
        if (w >= 1440) check('control: the header still offers «Увійти» at the same weight', m.headerSignInShown && m.headerSignInWeight === m.headerStartWeight);

        await send('Runtime.evaluate', { expression: 'window.scrollTo(0,0)' });
        await sleep(300);
        const shot = await send('Page.captureScreenshot', { format: 'png' });
        const file = path.join(OUT, `6672-hero-${w}-${theme}.png`);
        fs.writeFileSync(file, Buffer.from(shot.data, 'base64'));
        console.log('  shot  ' + file);
      }
    }

    console.log('\n── real clicks, 390px light ──');
    await setTheme(send, BASE, 'light');
    await setDeviceMetrics(send, 390, 844);
    const targets = [
      ['.lp-hero .lp-btn-fill', '/account/sign-in?mode=register&intent=teach'],
      ['.lp-hero .lp-role-entries a:nth-child(1)', '/practitioners?intent=learn'],
      ['.lp-hero .lp-role-entries a:nth-child(2)', '/account/sign-in?mode=register&intent=host'],
    ];
    for (const [sel, expected] of targets) {
      await nav(send, BASE + '/', 3000);
      await sleep(1200);
      const c = await evaluate(send, `(() => { const el = document.querySelector(${JSON.stringify(sel)}); el.scrollIntoView({block:'center'}); const r = el.getBoundingClientRect(); return { x: r.x + r.width/2, y: r.y + r.height/2 }; })()`);
      await sleep(300);
      await realClick(send, c.x, c.y);
      await sleep(3000);
      const landed = await evaluate(send, 'location.pathname + location.search');
      console.log(`  ${sel} → ${landed}`);
      check(`click lands on ${expected}`, landed === expected);
    }

    console.log(failed ? `\n${failed} check(s) FAILED` : '\nall checks passed');
    process.exitCode = failed ? 2 : 0;
  } finally {
    ws.close();
  }
})();
