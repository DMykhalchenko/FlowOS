// SPDX-License-Identifier: Apache-2.0
// #5855 — does the serif Cyrillic range actually render from Spectral, or still from Georgia?
//
// The measurement has to be able to answer NO. Canvas measureText on the SAME string at the SAME
// px size is the discriminator: if --serif's Cyrillic still falls through, its advance width is
// identical to Georgia's. A nonexistent family is measured alongside as the negative control — it
// MUST land on the generic serif, and if it instead matches --serif then the canvas is ignoring
// font-family entirely and none of the other numbers mean anything.
const { connect, setup, nav, evaluate, sleep } = require('./_cdp.js');

const PORT = process.argv[2] || 9222;
const BASE = process.argv[3] || 'http://host.containers.internal:5000';

const UK = 'Знання передається ґєї';   // exercises Ukrainian-specific ґ є ї
const LAT = 'FlowOS';

const PROBE = `(() => {
  const c = document.createElement('canvas').getContext('2d');
  const serif = getComputedStyle(document.documentElement).getPropertyValue('--serif').trim();
  const at = (fam, text, px = 64, w = 600) => { c.font = w + ' ' + px + 'px ' + fam; return c.measureText(text).width; };
  const uk = ${JSON.stringify(UK)}, lat = ${JSON.stringify(LAT)};
  const bogus = '"NoSuchFontXYZ", serif';
  return {
    serifToken: serif,
    cyr: {
      serifToken: at(serif, uk),
      georgia:    at('Georgia, serif', uk),
      mincho:     at('"Zen Old Mincho", serif', uk),
      controlBogus: at(bogus, uk),
    },
    lat: {
      serifToken: at(serif, lat),
      georgia:    at('Georgia, serif', lat),
      mincho:     at('"Zen Old Mincho", serif', lat),
      controlBogus: at(bogus, lat),
    },
    fontsCheck: {
      cyr: document.fonts.check('600 16px "Zen Old Mincho"', 'Знання'),
      lat: document.fonts.check('600 16px "Zen Old Mincho"', 'FlowOS'),
    },
    resources: performance.getEntriesByType('resource')
      .filter(r => /fonts\\//.test(r.name))
      .map(r => ({ name: r.name.split('/').pop(), transferSize: r.transferSize, encoded: r.encodedBodySize })),
  };
})()`;

// Line-box check: does a Cyrillic heading get different leading than a Latin one? Both are measured
// in the SAME element, so only the script differs.
const LINEBOX = `(() => {
  const el = document.createElement('h2');
  el.style.cssText = 'position:absolute;left:-9999px;top:0;font-family:var(--serif);font-weight:600;font-size:64px;line-height:1.35;margin:0;white-space:nowrap';
  document.body.appendChild(el);
  const m = t => { el.textContent = t; const r = el.getBoundingClientRect(); return { h: +r.height.toFixed(2), w: +r.width.toFixed(2) }; };
  const out = { latin: m('FlowOS'), cyrillic: m('Знання'), mixed: m('FlowOS Знання') };
  el.remove();
  return out;
})()`;

(async () => {
  const { send, ws } = await connect(PORT);
  try {
    await setup(send, {});
    await nav(send, BASE + '/', 3500);
    // fonts load lazily; make sure the faces the page needs are resolved before measuring
    await evaluate(send, 'document.fonts.ready.then(()=>1)', { awaitPromise: true });
    await sleep(800);

    const r = await evaluate(send, PROBE);
    const lb = await evaluate(send, LINEBOX);

    const d = (a, b) => +Math.abs(a - b).toFixed(2);
    const near = (a, b, tol = 0.75) => d(a, b) <= tol;

    console.log('--serif token:', r.serifToken);
    console.log('\n[1] CYRILLIC "' + UK + '" @600 64px');
    for (const [k, v] of Object.entries(r.cyr)) console.log('   ', k.padEnd(13), v.toFixed(2));

    const controlSane = near(r.cyr.controlBogus, r.cyr.georgia, 40);
    console.log('    control(bogus) vs georgia  Δ' + d(r.cyr.controlBogus, r.cyr.georgia),
      controlSane ? '— control sane (bogus falls to a system serif)' : '— CONTROL SUSPECT');

    // This step can only falsify — it proves the Cyrillic is NOT the old Georgia fall-through.
    // It cannot name what IS rendering: no face is declared under the family name "Spectral"
    // (the files ship under 'Zen Old Mincho'), so asking the canvas for "Spectral" measures a
    // system serif and would read as a failure no matter what the page actually does.
    // Step [6] does the positive identification, against the real .woff2 under a private name.
    const isGeorgia = near(r.cyr.serifToken, r.cyr.georgia);
    console.log('    serif vs georgia   Δ' + d(r.cyr.serifToken, r.cyr.georgia));
    console.log('    => CYRILLIC:', isGeorgia
      ? 'FAIL (still Georgia)'
      : 'not Georgia — see [6] for which font it actually is');

    console.log('\n[2] LATIN "' + LAT + '" @600 64px');
    for (const [k, v] of Object.entries(r.lat)) console.log('   ', k.padEnd(13), v.toFixed(2));
    const latMincho = near(r.lat.serifToken, r.lat.mincho);
    const latGeorgia = near(r.lat.serifToken, r.lat.georgia);
    console.log('    serif vs mincho    Δ' + d(r.lat.serifToken, r.lat.mincho));
    console.log('    serif vs georgia   Δ' + d(r.lat.serifToken, r.lat.georgia));
    console.log('    => LATIN:', latMincho && !latGeorgia ? 'PASS (unchanged, Zen Old Mincho)' : 'FAIL');

    console.log('\n[3] font resources fetched by this page');
    let total = 0;
    for (const f of r.resources) { total += f.transferSize || f.encoded || 0; console.log('   ', String(f.transferSize).padStart(7), f.name); }
    const spectral = r.resources.filter(f => /^spectral-/.test(f.name));
    console.log('    total font bytes:', total, '(' + (total / 1024).toFixed(1) + ' KB) across', r.resources.length, 'files');
    console.log('    spectral fetched:', spectral.length ? spectral.map(s => s.name).join(', ') : 'NONE');

    console.log('\n[4] document.fonts.check("600 16px Zen Old Mincho")');
    console.log('    Знання:', r.fontsCheck.cyr, '| FlowOS:', r.fontsCheck.lat);

    console.log('\n[5] line box (same element, same size/line-height, only script differs)');
    console.log('    latin   ', JSON.stringify(lb.latin));
    console.log('    cyrillic', JSON.stringify(lb.cyrillic));
    console.log('    mixed   ', JSON.stringify(lb.mixed));
    console.log('    height Δ latin↔cyrillic:', d(lb.latin.h, lb.cyrillic.h),
      near(lb.latin.h, lb.cyrillic.h, 0.5) ? '— PASS (leading does not shift with script)' : '— FAIL (leading shifts)');
    // Positive identification. Measuring '"Spectral", serif' proves nothing: no face is declared
    // under that NAME — the Spectral files ship under the 'Zen Old Mincho' family — so it falls to
    // the generic serif and lands on Georgia's number by coincidence of fallback, not by identity.
    // Load the actual .woff2 under a private family name and compare against what --serif renders.
    const ident = await evaluate(send, `(async () => {
      const load = async (name, url) => { const f = new FontFace(name, 'url(' + url + ')'); await f.load(); document.fonts.add(f); };
      await load('P5855Spectral', '/fonts/spectral-600-cyrillic.woff2');
      await load('P5855Mincho',   '/fonts/zen-old-mincho-600-latin.woff2');
      const c = document.createElement('canvas').getContext('2d');
      const at = (fam, t) => { c.font = '600 64px ' + fam; return c.measureText(t).width; };
      const serif = getComputedStyle(document.documentElement).getPropertyValue('--serif').trim();
      return {
        cyr_serif:        at(serif, ${JSON.stringify(UK)}),
        cyr_spectralFile: at('P5855Spectral', ${JSON.stringify(UK)}),
        lat_serif:        at(serif, ${JSON.stringify(LAT)}),
        lat_minchoFile:   at('P5855Mincho', ${JSON.stringify(LAT)}),
      };
    })()`, { awaitPromise: true });

    console.log('\n[6] positive identification (real files loaded under private family names)');
    console.log('    cyrillic: --serif', ident.cyr_serif.toFixed(2), 'vs spectral-600 file', ident.cyr_spectralFile.toFixed(2),
      '  Δ' + d(ident.cyr_serif, ident.cyr_spectralFile),
      near(ident.cyr_serif, ident.cyr_spectralFile, 1.5) ? '— IDENTIFIED as Spectral' : '— NOT Spectral');
    console.log('    latin:    --serif', ident.lat_serif.toFixed(2), 'vs mincho-600 file  ', ident.lat_minchoFile.toFixed(2),
      '  Δ' + d(ident.lat_serif, ident.lat_minchoFile),
      near(ident.lat_serif, ident.lat_minchoFile, 1.5) ? '— IDENTIFIED as Zen Old Mincho' : '— NOT Mincho');
  } finally { ws.close(); }
})().catch(e => { console.error('PROBE ERROR', e); process.exit(1); });
