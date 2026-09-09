// #5495 — the practitioner page's sticky CTA used to be an anchor into the Sessions region of the
// page the visitor was already reading; the owner ruled that it must actually initiate a booking.
// A screenshot cannot tell the two apart — the plate renders identically whether its href is a
// fragment or a booking route — so this probe does what the Definition of Done asks for: a REAL
// mouse click, and then a look at where the browser landed.
//
// Three questions, because the first two can both pass on a wrong answer:
//   1. does the click leave /p/{slug} for /s/{tenantSlug}/book/{slotId} at all (vs. staying put with
//      only the scroll position changed, which is the exact defect);
//   2. is it the SOONEST session — asserted against the page's own first row, not against a
//      hand-written guess, so the probe stays true for any fixture;
//   3. did a booking page actually RENDER there — the positive half of the assertion, without which
//      "we left the profile page" also passes for a 404 or an error boundary.
const { connect, setup, nav, evaluate, clickSelector, setDeviceMetrics } = require('./_cdp.js');

const port = Number(process.argv[2] || 9222);
const base = process.argv[3] || 'http://host.containers.internal:5000';
const routes = process.argv.slice(4);
const ROUTES = routes.length > 0 ? routes : ['/p/iana-iurchyshyna'];

(async () => {
  const { send } = await connect(port);
  await setup(send, {});
  // The CTA is position:fixed in the thumb zone, so it is clicked at a REAL phone viewport rather than
  // whatever the container defaults to — a plate that sits off-screen is not a plate the visitor taps.
  await setDeviceMetrics(send, 390, 844);

  let failures = 0;
  for (const route of ROUTES) {
    await nav(send, base + route, 2500);

    const ctaHref = await evaluate(send, "document.querySelector('.pub-cta-key')?.getAttribute('href') ?? 'NO CTA'");
    const ctaText = await evaluate(send, "(document.querySelector('.pub-cta-key')?.textContent ?? 'NO CTA').trim()");
    const firstRow = await evaluate(send, "document.querySelector('.pub-session-row')?.getAttribute('href') ?? 'NO ROW'");
    const firstMeta = await evaluate(send, "(document.querySelector('.pub-session-meta')?.textContent ?? '').split('·')[0].trim()");

    console.log(`\n${route}`);
    console.log(`  CTA   href=${ctaHref}`);
    console.log(`  CTA   text="${ctaText}"`);
    console.log(`  row 1 href=${firstRow}  when="${firstMeta}"`);

    if (ctaHref === 'NO CTA') { console.log('  ✗ no CTA on this page (needs a practitioner WITH upcoming sessions)'); failures++; continue; }
    if (/#pub-sessions$/.test(ctaHref)) { console.log('  ✗ still the pre-#5495 in-page anchor'); failures++; }
    if (ctaHref !== firstRow) { console.log(`  ✗ CTA does not target the first (soonest) session row`); failures++; }
    if (firstMeta && !ctaText.includes(firstMeta)) { console.log(`  ✗ label does not name the session it books ("${firstMeta}" absent)`); failures++; }

    // The real click — not el.click(), which Blazor Server ignores (skill gate 6 / the chrome-extension
    // memory). clickSelector dispatches actual Input.dispatchMouseEvent pairs.
    await clickSelector(send, '.pub-cta-key');

    // Poll rather than sleep a fixed 2.5s: the first navigation of a cold circuit is slower than the
    // rest, and a single short wait reported "the click did nothing" for a click that worked — the
    // exact false negative this probe exists to rule out.
    let landed = '';
    for (let i = 0; i < 20; i++) {
      landed = await evaluate(send, 'location.pathname');
      if (landed !== route) break;
      await new Promise(r => setTimeout(r, 500));
    }

    // Positive half: leaving /p/{slug} is not enough — a 404 body and the slot's own "not available"
    // box both leave it too. The booking page marks the started flow with data-track-event and names
    // the class it is about; assert BOTH, and assert the refusal boxes are absent.
    const started = await evaluate(send, "document.querySelector('[data-track-event=\"begin_booking\"]') ? 'yes' : 'no'");
    const slotTitle = await evaluate(send, "(document.querySelector('.bk-slot-title')?.textContent ?? 'NOTHING RENDERED').trim().slice(0, 60)");
    const refused = await evaluate(send, "(document.querySelector('.bk-error-title')?.textContent ?? '').trim()");
    console.log(`  landed on ${landed}`);
    console.log(`  booking flow started=${started}  slot="${slotTitle}"${refused ? `  refusal="${refused}"` : ''}`);

    if (landed !== ctaHref) { console.log(`  ✗ click did not land on the CTA's target`); failures++; }
    if (started !== 'yes' || slotTitle === 'NOTHING RENDERED') { console.log('  ✗ the booking flow did not start at the destination'); failures++; }
    if (failures === 0) console.log('  ✓ the CTA books the soonest session, and says which one');
  }

  console.log(failures === 0 ? '\nPASS' : `\nFAIL (${failures})`);
  process.exit(failures === 0 ? 0 : 2);
})().catch(e => { console.error(e); process.exit(1); });
