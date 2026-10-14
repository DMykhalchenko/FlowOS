// #7606 / DEC-331 — GTM meta, cookie notice and the GTM script exist only on the marketing routes, and the
// boundary between a marketing route and the app is crossed with a full document load (a loaded GTM
// cannot be unloaded: its History Change trigger fires on pushState).
// Needs a dev server started with Analytics__Gtm__ContainerId set (without a container nothing renders at
// all, and every "absent" below would pass for the wrong reason — the positive half is asserted per run).
// Usage: node probe-7606-gtm-routes.js <wsPort> <baseUrl> <outDir>
const fs = require('fs');
const path = require('path');
const { connect, setup, nav, evaluate, setDeviceMetrics, fillAndSubmitLogin } = require('./_cdp.js');

const port = Number(process.argv[2] || 9222);
const base = process.argv[3] || 'http://host.containers.internal:5000';
const outDir = process.argv[4] || '.tmp/7606';
const sleep = ms => new Promise(r => setTimeout(r, ms));

const FACTS = `(() => JSON.stringify({
  path: location.pathname,
  meta: !!document.querySelector('meta[name="flowos-gtm-container"]'),
  notice: !!document.querySelector('[data-cookie-consent]'),
  gtmScript: !!document.querySelector('script[src*="googletagmanager.com/gtm.js"]'),
  appDocument: !!document.querySelector('script[src*="blazor.web.js"]'),
  consentApi: typeof window.flowosConsent === 'object',
  marker: window.__probeMarker || null,
}))()`;

(async () => {
  fs.mkdirSync(outDir, { recursive: true });
  const { send } = await connect(port);
  await setup(send, {});
  await setDeviceMetrics(send, 1440, 900);
  const out = [];
  const fail = [];
  const facts = async () => JSON.parse(await evaluate(send, FACTS));
  const shot = async name => {
    const s = await send('Page.captureScreenshot', { format: 'png' });
    const f = path.join(outDir, name + '.png');
    fs.writeFileSync(f, Buffer.from(s.data, 'base64'));
    return f;
  };
  const note = (label, f) => { out.push({ label, ...f }); console.log(label.padEnd(34), JSON.stringify(f)); };

  // 1) landing: positive control — the whole tag layer is here, and GTM loads after consent.
  await nav(send, base + '/', 3000);
  let f = await facts(); note('GET /', f);
  if (!f.meta || !f.notice) fail.push('/: meta/notice missing — positive control failed');
  await evaluate(send, `window.flowosConsent.accept({analytics:true,marketing:false})`);
  await sleep(1500);
  f = await facts(); note('/ after consent', f);
  if (!f.gtmScript) fail.push('/: GTM script not injected after consent');
  await shot('landing-1440');

  // 2) /pricing — same.
  await nav(send, base + '/pricing', 3000);
  f = await facts(); note('GET /pricing', f);
  if (!f.meta || !f.notice) fail.push('/pricing: meta/notice missing');
  await shot('pricing-1440');

  // 3) app route as first load — none of the three.
  await nav(send, base + '/calendar', 3500);
  f = await facts(); note('GET /calendar (anonymous)', f);
  if (!f.appDocument) fail.push('/calendar: not an app document');
  if (f.meta || f.notice || f.gtmScript) fail.push('/calendar: tag layer present on an app route');
  await shot('calendar-1440');
  await nav(send, base + '/s/demo-stand', 3000);
  f = await facts(); note('GET /s/demo-stand', f);
  if (!f.appDocument) fail.push('/s/demo-stand: not an app document (404/error page?) — the absence below would be void');
  if (f.meta || f.notice || f.gtmScript) fail.push('/s/demo-stand: tag layer present');
  await shot('storefront-1440');
  await nav(send, base + '/embed/s/demo-stand', 3000);
  f = await facts(); note('GET /embed/s/demo-stand', f);
  if (!f.appDocument) fail.push('/embed: not an app document — the absence below would be void');
  if (f.meta || f.notice || f.gtmScript) fail.push('/embed: tag layer present');

  // 4) in-circuit navigation: / → /calendar must be a full load (marker gone, tag layer gone).
  await nav(send, base + '/', 3000);
  await evaluate(send, `window.__probeMarker = 'same-document'`);
  f = await facts(); note('GET / (marker set)', f);
  if (f.marker !== 'same-document') fail.push('marker did not stick — the control is void');
  await evaluate(send, `Blazor.navigateTo('/calendar')`);
  await sleep(4000);
  f = await facts(); note('after Blazor.navigateTo(/calendar)', f);
  if (f.marker !== null) fail.push('/ → /calendar stayed in the same document: GTM would keep running');
  if (f.meta || f.notice || f.gtmScript) fail.push('/ → /calendar: tag layer survived the navigation');
  await shot('crossed-calendar-1440');

  // 5) within one side: / → /pricing keeps the document.
  await nav(send, base + '/', 3000);
  await evaluate(send, `window.__probeMarker = 'same-document'`);
  await evaluate(send, `Blazor.navigateTo('/pricing')`);
  await sleep(2500);
  f = await facts(); note('after Blazor.navigateTo(/pricing)', f);
  if (f.marker !== 'same-document') fail.push('/ → /pricing reloaded: it should stay in the circuit');
  if (f.path !== '/pricing') fail.push('/ → /pricing: did not arrive at /pricing (' + f.path + ')');

  // 6) the other direction: app → marketing is also a full load.
  await nav(send, base + '/calendar', 3500);
  await evaluate(send, `window.__probeMarker = 'same-document'`);
  await evaluate(send, `Blazor.navigateTo('/pricing')`);
  await sleep(4000);
  f = await facts(); note('after /calendar → /pricing', f);
  if (f.marker !== null) fail.push('/calendar → /pricing stayed in the same document');
  if (!f.meta || !f.notice) fail.push('/calendar → /pricing: tag layer missing after the full load');

  // 7) signed in: /pricing → /calendar (a real app route, not the sign-in door).
  const email = process.env.PROBE_EMAIL, pass = process.env.PROBE_PASSWORD;
  if (email && pass) {
    await nav(send, base + '/account/sign-in', 3000);
    const login = await fillAndSubmitLogin(send, email, pass);
    console.log('login:', login);
    await nav(send, base + '/pricing', 3500);
    await evaluate(send, `window.__probeMarker = 'same-document'`);
    f = await facts(); note('signed in, GET /pricing', f);
    if (!f.meta || !f.notice) fail.push('signed in /pricing: meta/notice missing');
    await evaluate(send, `Blazor.navigateTo('/calendar')`);
    await sleep(4500);
    f = await facts(); note('signed in, → /calendar', f);
    if (f.path !== '/calendar') fail.push('signed in: did not land on /calendar (' + f.path + ')');
    if (f.marker !== null) fail.push('signed in /pricing → /calendar stayed in the same document');
    if (f.meta || f.notice || f.gtmScript || !f.appDocument) fail.push('signed in /calendar: tag layer present or not an app document');
    await shot('signed-in-calendar-1440');
  }

  fs.writeFileSync(path.join(outDir, 'facts.json'), JSON.stringify(out, null, 2));
  console.log(fail.length ? '\nFAIL\n - ' + fail.join('\n - ') : '\nPASS');
  process.exit(fail.length ? 1 : 0);
})().catch(e => { console.error(e); process.exit(2); });
