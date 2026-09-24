// probe-6132-step-scroll.js — verify the #6132 fix: opening EventDetail's booking step on a class
// with a tall body (long description) brings .ev-step into view inside .fmd-detail's own scroll
// pane, without the student scrolling manually.
//
// Usage: node probe-6132-step-scroll.js <cdp-port> <base-url> <email> <password> <slotId> [width] [height]
const { connect, setup, setDeviceMetrics, evaluate, nav, sleep, fillAndSubmitLogin, passDisciplinesGate } = require('./_cdp');

const [,, port, base, email, pass, slotId, w, h] = process.argv;
const WIDTH = Number(w) || 390, HEIGHT = Number(h) || 844;

async function realClick(send, x, y) {
  await send('Input.dispatchMouseEvent', { type: 'mouseMoved', x, y });
  await send('Input.dispatchMouseEvent', { type: 'mousePressed', x, y, button: 'left', clickCount: 1 });
  await sleep(80);
  await send('Input.dispatchMouseEvent', { type: 'mouseReleased', x, y, button: 'left', clickCount: 1 });
}

async function clickByText(send, re) {
  const c = await evaluate(send, `(() => {
    const btns = [...document.querySelectorAll('button')].filter(b => b.offsetParent !== null);
    const b = btns.find(x => ${re}.test(x.textContent));
    if (!b) return '';
    const r = b.getBoundingClientRect();
    return JSON.stringify({x: r.left+r.width/2, y: r.top+r.height/2, text: b.textContent.trim()});
  })()`);
  if (!c) return null;
  const { x, y, text } = JSON.parse(c);
  await realClick(send, x, y);
  return text;
}

async function stepVisibility(send) {
  return JSON.parse(await evaluate(send, `(() => {
    const step = document.querySelector('.ev-step');
    function findScroller(el) {
      for (let n = el.parentElement; n && n !== document.body; n = n.parentElement) {
        const oy = getComputedStyle(n).overflowY;
        if (oy === 'auto' || oy === 'scroll') return n;
      }
      return null;
    }
    const scroller = step ? findScroller(step) : null;
    if (!step || !scroller) return JSON.stringify({found: false, stepFound: !!step, scrollerFound: !!scroller});
    const sr = step.getBoundingClientRect();
    const cr = scroller.getBoundingClientRect();
    return JSON.stringify({
      found: true,
      scrollerClass: scroller.className,
      scrollerScrollTop: scroller.scrollTop,
      stepTopRelViewport: sr.top,
      stepBottomRelViewport: sr.bottom,
      viewportHeight: window.innerHeight,
      fullyVisible: sr.top >= cr.top && sr.bottom <= cr.bottom,
    });
  })()`));
}

async function shot(send, name) {
  const r = await send('Page.captureScreenshot', { format: 'png' });
  require('fs').writeFileSync(`.tmp/step-${name}.png`, Buffer.from(r.data, 'base64'));
}

(async () => {
  const { send } = await connect(Number(port));
  await setup(send);
  await setDeviceMetrics(send, WIDTH, HEIGHT, { mobile: true });

  await nav(send, `${base}/me/feed`);
  console.log('login:', await fillAndSubmitLogin(send, email, pass));
  await sleep(1200);
  await passDisciplinesGate(send);

  await nav(send, `${base}/me/event/${slotId}`);
  await sleep(1500);
  await clickByText(send, '/Прийняти всі/');
  await sleep(500);
  await shot(send, 'closed');

  const t1 = await clickByText(send, '/Записатися|Долучитись/');
  console.log('opened booking step via:', t1);
  // Give OnAfterRenderAsync's JS-interop call a moment to run after the render that shows the step.
  await sleep(900);
  await shot(send, 'booking-step-open');
  console.log('step visibility after open:', await stepVisibility(send));
})().catch(e => { console.error('FATAL:', e.message); process.exit(1); });
