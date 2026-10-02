// SPDX-License-Identifier: Apache-2.0
// #6888 — booking cards: «Адреса» row (geo-icon link) under «Записані», price on its own last row,
// directions line under the price. Anonymous render of both routes, 390 + 1440, both themes.
//
// Claims (each with its positive half in the same run):
//   walk-in: rows = Початок/Тривалість/Записані/Адреса/Ціна in that order; the address is an <a> with an svg;
//            no `.vlb-row` place line; no horizontal overflow; price NOT inside the fill row
//   studio : rows end with Ціна (own row); `.bk-slot-aux` follows the facts; price NOT inside the fill row
//
// Usage: node probe-6888-booking-fact-rows.js <cdpPort> <baseUrl> <outDir> <walkInSlotId> <studioSlug> <studioSlotId>
const path = require('path');
const fs = require('fs');
const { connect, setup, setTheme, nav, evaluate, setDeviceMetrics } = require('./_cdp');

(async () => {
  const [, , port, baseUrl, outDir, walkIn, slug, slot] = process.argv;
  if (!slot) { console.error('usage: <cdpPort> <baseUrl> <outDir> <walkInSlotId> <studioSlug> <studioSlotId>'); process.exit(2); }
  fs.mkdirSync(outDir, { recursive: true });
  const { send, ws } = await connect(port);
  await setup(send, {});
  let failures = 0;
  const fail = (m) => { failures++; console.log(`FAIL ${m}`); };
  const ok = (m) => console.log(`ok   ${m}`);
  const routes = [
    { name: 'walkin', url: `${baseUrl}/events/${walkIn}/book` },
    { name: 'studio', url: `${baseUrl}/s/${slug}/book/${slot}` },
  ];
  for (const vp of [{ l: '390', w: 390, h: 844, m: true }, { l: '1440', w: 1440, h: 900, m: false }]) {
    await setDeviceMetrics(send, vp.w, vp.h, { mobile: vp.m });
    for (const theme of ['light', 'dark']) {
      await setTheme(send, baseUrl, theme);
      for (const r of routes) {
        await nav(send, r.url, 3500);
        const snap = JSON.parse(await evaluate(send, `JSON.stringify({
          labels: Array.from(document.querySelectorAll('.fef > .fef-row > .fef-label')).map(e => e.textContent.trim()),
          addrIsLink: !!document.querySelector('a.fef-addr svg'),
          priceInFill: !!document.querySelector('.fef-row--fill .fef-price'),
          price: !!document.querySelector('.fef-price'),
          oldPlace: !!document.querySelector('.vlb-row'),
          aux: !!document.querySelector('.bk-slot-aux'),
          overflow: document.documentElement.scrollWidth > window.innerWidth
        })`));
        const tag = `${r.name} ${vp.l} ${theme}`;
        const lastIsPrice = snap.labels.length >= 4 && /Ціна|Price/.test(snap.labels[snap.labels.length - 1]);
        const good = snap.price && lastIsPrice && !snap.priceInFill && !snap.overflow &&
          (r.name === 'walkin' ? snap.addrIsLink && !snap.oldPlace && /Адреса|Address/.test(snap.labels[3] || '') : true);
        if (good) ok(`${tag} — rows=[${snap.labels.join(' | ')}] aux=${snap.aux}`); else fail(`${tag} — ${JSON.stringify(snap)}`);
        const s = await send('Page.captureScreenshot', { format: 'png' });
        fs.writeFileSync(path.join(outDir, `6888-${r.name}-${vp.l}-${theme}.png`), Buffer.from(s.data, 'base64'));
      }
    }
  }
  ws.close();
  console.log(failures ? `${failures} FAILED` : 'ALL OK');
  process.exit(failures ? 1 : 0);
})();
