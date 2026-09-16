// #5617 — the public footer: the company's social links in the Контакти cluster, at both widths and
// both themes, with the horizontal-overflow check #4013 made a precedent for this element.
//
// Shoots a CLIPPED footer rather than the page: the landing is tall enough that a full-page capture is
// unreliable on chromedp/headless-shell (verify skill, gate 5). It also MEASURES rather than trusting
// the picture — a link that renders off-screen or with an empty href looks fine in a screenshot.
//
// Usage: node probe-5617-footer.js <wsPort> <baseUrl> <outDir> <W>x<H> <light|dark>
const fs = require('fs');
const path = require('path');
const { connect, setup, setTheme, nav, sleep, evaluate, setDeviceMetrics } = require('./_cdp');

const [port, base, outDir, vp, theme] = process.argv.slice(2);
const [W, H] = vp.split('x').map(Number);

async function main() {
  const { send } = await connect(port);
  await setup(send);
  await setDeviceMetrics(send, W, H);
  const readTheme = await setTheme(send, base, theme);
  await nav(send, base + '/');
  await sleep(900);

  const applied = JSON.parse(await readTheme());
  if (applied.documentElement !== theme)
    throw new Error(`theme did not take: asked ${theme}, got ${applied.documentElement}`);

  // Seed a decided consent state the way claims.js does; the notice is fixed and would otherwise sit
  // over the footer at mobile width. Version must match consent.js's own or the seed is rejected.
  await evaluate(send, `(() => {
    const s = JSON.stringify({ essential: true, analytics: false, marketing: false, decided: true, v: 2 });
    try { localStorage.setItem('flowos-consent', s); } catch (e) {}
    document.cookie = 'flowos-consent=' + encodeURIComponent(s) + '; Path=/; Max-Age=15552000; SameSite=Lax';
    return true;
  })()`);
  await nav(send, base + '/');
  await sleep(900);

  const noticeShowing = await evaluate(send, `(() => { const n = document.querySelector('[data-cc-notice]');
    return String(!!n && !n.hidden && n.getBoundingClientRect().height > 0); })()`);
  if (noticeShowing === 'true') console.log('NOTE consent notice still showing — it may cover part of the shot');

  const facts = await evaluate(send, `(() => {
    const clusters = [...document.querySelectorAll('.lp-footer-group')].map(g => ({
      label: g.getAttribute('aria-label'),
      links: [...g.querySelectorAll('a.lp-link')].map(a => ({
        text: a.textContent.trim(),
        href: a.getAttribute('href'),
        // A link the eye cannot reach is not a link, however well it screenshots.
        visible: a.getBoundingClientRect().width > 0 && a.getBoundingClientRect().height > 0,
      })),
    }));
    const f = document.querySelector('.lp-footer').getBoundingClientRect();
    return { clusters,
             footer: { top: Math.round(f.top + scrollY), h: Math.round(f.height), w: Math.round(f.width) },
             docW: document.documentElement.scrollWidth, winW: innerWidth };
  })()`);

  // evaluate() already returns the deserialised value; JSON.parse on it fails on the first token.
  const parsed = facts;
  const contacts = parsed.clusters[parsed.clusters.length - 1];
  console.log(JSON.stringify({
    vp, theme,
    contactsCluster: contacts.label,
    contactsLinks: contacts.links.map(l => `${l.text} → ${l.href} (visible=${l.visible})`),
    everyLinkHasAnHref: parsed.clusters.every(c => c.links.every(l => l.href && l.href.length > 1)),
    overflow: parsed.docW > parsed.winW ? `HORIZONTAL SCROLL ${parsed.docW}>${parsed.winW}` : 'no h-scroll',
  }, null, 2));

  fs.mkdirSync(outDir, { recursive: true });
  const box = JSON.parse(await evaluate(send, `(() => { const b = document.querySelector('.lp-footer').getBoundingClientRect();
    return JSON.stringify({x: b.left + scrollX, y: b.top + scrollY, width: b.width, height: b.height}); })()`));
  const { data } = await send('Page.captureScreenshot',
    { format: 'png', captureBeyondViewport: true, clip: { ...box, scale: 1 } });
  const file = path.join(outDir, `footer-${W}-${theme}.png`);
  fs.writeFileSync(file, Buffer.from(data, 'base64'));
  console.log('captured', file, Math.round(box.height) + 'px tall');

  // connect() opens a websocket and hands back no closer, so the process would otherwise sit at the end
  // with an open handle and have to be killed by a timeout. That kill is not harmless: SIGTERM through a
  // pipe discards buffered stdout, so a run that did all its work correctly reports NOTHING and reads as
  // a hang. Exiting deliberately is what makes the output trustworthy.
  process.exit(0);
}
main().catch(e => { console.error('ERR', e.message); process.exit(1); });
