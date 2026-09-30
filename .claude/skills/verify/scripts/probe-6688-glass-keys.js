// SPDX-License-Identifier: Apache-2.0
// #6688 — the landing's keys are frosted glass: a green-tinted primary and two clear-glass role entries, and
// the consent notice's «Прийняти всі» on the same green glass. Two widths × two themes, anonymous.
//
// Each shot asserts what it claims from COMPUTED style, not from the class list: all three hero keys carry a
// blurred backdrop and a translucent plate, the primary's plate is green and the entries' plates are not, and
// the consent primary matches the hero primary. A stylesheet that failed to load would fail every row here.
//
// Usage: node probe-6688-glass-keys.js <cdpPort> <baseUrl> <outDir>
const path = require('path');
const fs = require('fs');
const { connect, setup, setTheme, nav, evaluate, setDeviceMetrics } = require('./_cdp');

const VIEWPORTS = [
  { label: '390', width: 390, height: 844, mobile: true },
  { label: '1440', width: 1440, height: 900, mobile: false },
];

const THEMES = ['light', 'dark'];

const READ = `(() => {
  const read = el => {
    if (!el) return null;
    const cs = getComputedStyle(el);
    return { bg: cs.backgroundColor, blur: (cs.backdropFilter || cs.webkitBackdropFilter || ''), h: el.getBoundingClientRect().height };
  };
  return JSON.stringify({
    primary: read(document.querySelector('.lp-hero .lp-btn-fill')),
    entries: [...document.querySelectorAll('.lp-hero .lp-role-entries .lp-btn-glass')].map(read),
    consent: read(document.querySelector('.cc-key-primary')),
  });
})()`;

// rgba()/color(srgb …) with an alpha below 1 — the plate is glass, not paint.
const translucent = bg => /rgba\(.*,\s*0?\.\d+\)$/.test(bg) || /color\(srgb [^)]*\/ 0?\.\d+\)$/.test(bg);
const greenish = bg => {
  const n = (bg.match(/[\d.]+/g) || []).map(Number);
  const [r, g, b] = bg.startsWith('color(') ? n.slice(0, 3).map(x => x * 255) : n;
  return g > r && g > b;
};

(async () => {
  const [, , port, baseUrl, outDir] = process.argv;
  if (!port || !baseUrl || !outDir) {
    console.error('usage: probe-6688-glass-keys.js <cdpPort> <baseUrl> <outDir>');
    process.exit(2);
  }
  fs.mkdirSync(outDir, { recursive: true });

  const { send, ws } = await connect(port);
  await setup(send, {});
  const host = new URL(baseUrl).hostname;

  let failures = 0;

  for (const theme of THEMES) {
    await setTheme(send, baseUrl, theme);
    for (const vp of VIEWPORTS) {
      await setDeviceMetrics(send, vp.width, vp.height, { mobile: vp.mobile });
      // No consent cookie, so the notice is on screen and its key can be read in the same shot.
      await send('Network.clearBrowserCookies');
      await send('Network.setCookie', { name: '.AspNetCore.Culture', value: 'c=uk|uic=uk', domain: host, path: '/' });
      await send('Network.setCookie', { name: 'flowos-theme', value: theme, domain: host, path: '/' });
      await nav(send, `${baseUrl}/`, 2500);

      const k = JSON.parse(await evaluate(send, READ));
      const problems = [];
      if (!k.primary) problems.push('no hero primary');
      if (k.entries.length !== 2) problems.push(`${k.entries.length} role entries`);
      for (const [name, key] of [['primary', k.primary], ...k.entries.map((e, i) => [`entry${i}`, e])]) {
        if (!key) continue;
        if (!/blur\(10px\)/.test(key.blur)) problems.push(`${name} no blur (${key.blur})`);
        if (!translucent(key.bg)) problems.push(`${name} opaque (${key.bg})`);
        if (key.h < 48) problems.push(`${name} ${key.h}px tall`);
      }
      if (k.primary && !greenish(k.primary.bg)) problems.push(`primary not green (${k.primary.bg})`);
      if (k.entries.some(e => greenish(e.bg))) problems.push('an entry is green');
      if (!k.consent) problems.push('no consent key');
      else if (k.consent.bg !== k.primary?.bg || !/blur\(10px\)/.test(k.consent.blur)) problems.push(`consent key differs (${k.consent.bg} ${k.consent.blur})`);

      const ok = problems.length === 0;
      if (!ok) failures++;
      console.log(`${ok ? 'ok  ' : 'FAIL'} ${vp.label} ${theme} — primary ${k.primary?.bg} · entries ${k.entries.map(e => e.bg).join(' | ')}${ok ? '' : ' — ' + problems.join('; ')}`);

      const shot = await send('Page.captureScreenshot', { format: 'png' });
      fs.writeFileSync(path.join(outDir, `6688-${vp.label}-${theme}.png`), Buffer.from(shot.data, 'base64'));
    }
  }

  ws.close();
  console.log(failures === 0 ? 'ALL OK' : `${failures} FAILED`);
  process.exit(failures === 0 ? 0 : 1);
})().catch(e => { console.error(e); process.exit(1); });
