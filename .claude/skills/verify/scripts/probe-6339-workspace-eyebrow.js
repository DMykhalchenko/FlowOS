// One-off probe for #6339 — measure whether .ws-up/.ws-up-eb actually overflows the viewport
// at narrow widths, rather than eyeballing a screenshot. Not part of any routine run.
const { connect, setup, nav, evaluate, fillAndSubmitLogin, setDeviceMetrics } = require('./_cdp.js');

async function main() {
  const [port, base, email, pass, wStr, hStr] = process.argv.slice(2);
  const w = +wStr, h = +hStr;
  const { ws, send } = await connect(+port);
  try {
    await setup(send);
    await setDeviceMetrics(send, w, h);
    await nav(send, base);
    await fillAndSubmitLogin(send, email, pass);
    await nav(send, `${base}/me/workspace`, 5000);
    const metrics = await evaluate(send, `(() => {
      const html = document.documentElement;
      const up = document.querySelector('.ws-up');
      const eb = document.querySelector('.ws-up-eb');
      const card = document.querySelector('.ws-up flow-card, .ws-up [class*="fc-"]');
      const r = el => el ? (({x,y,width,height,right,left}) => ({x,y,width,height,right,left}))(el.getBoundingClientRect()) : null;
      return {
        innerWidth: window.innerWidth,
        scrollWidth: html.scrollWidth,
        clientWidth: html.clientWidth,
        htmlOverflowsX: html.scrollWidth > html.clientWidth,
        up: r(up),
        upEb: r(eb),
        ebText: eb ? eb.textContent : null,
        ebScrollWidth: eb ? eb.scrollWidth : null,
        ebClientWidth: eb ? eb.clientWidth : null,
        ebOverflows: eb ? eb.scrollWidth > eb.clientWidth : null,
      };
    })()`);
    console.log(JSON.stringify(metrics, null, 2));
  } finally {
    ws.close();
  }
}

main().catch(e => { console.error('ERR', e.message); process.exit(1); });
