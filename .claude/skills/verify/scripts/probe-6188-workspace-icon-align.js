// #6188 — measure whether a 2-line-label tile's icon (.ws-sq) sits level with a 1-line sibling's
// icon in the same wrap row, or higher (the reported defect). Uses getBoundingClientRect, not a
// screenshot, because the defect is a few px of vertical offset that a screenshot can show but not
// quantify precisely.
const { connect, setup, nav, sleep, fillAndSubmitLogin, evaluate, setDeviceMetrics } = require('./_cdp');

const [port, base, email, pass] = process.argv.slice(2);

(async () => {
  const { send } = await connect(Number(port));
  await setup(send);
  await setDeviceMetrics(send, 390, 844);
  await nav(send, `${base}/account/sign-in`);
  await fillAndSubmitLogin(send, email, pass);
  await nav(send, `${base}/me/workspace`);
  await sleep(1500);

  const report = await evaluate(send, `
    (() => {
      const tiles = [...document.querySelectorAll('.ws-tile')];
      const mp = tiles.find(t => t.getAttribute('href')?.includes('group=membership-plans'));
      if (!mp) return { error: 'membership-plans tile not found', tileCount: tiles.length };
      const mpRect = mp.getBoundingClientRect();
      const mpIcon = mp.querySelector('.ws-sq').getBoundingClientRect();
      const mpLbl = mp.querySelector('.ws-lbl');
      // A same-row sibling: robust to which edge align-items flushes to (top or bottom), so it
      // works identically before and after a fix that flips align-items — two tiles sharing a flex
      // line always vertically OVERLAP (they share the line's reserved height), regardless of how
      // align-items sub-positions each one inside it.
      const overlaps = (a, b) => a.top < b.bottom && b.top < a.bottom;
      const siblings = tiles.filter(t => t !== mp && overlaps(t.getBoundingClientRect(), mpRect));
      const sibling = siblings.find(t => t.querySelector('.ws-lbl').getBoundingClientRect().height < mpLbl.getBoundingClientRect().height - 5);
      if (!sibling) return { error: 'no 1-line sibling in same row', mpRect, siblingCount: siblings.length };
      const sibIcon = sibling.querySelector('.ws-sq').getBoundingClientRect();
      return {
        mpLabel: mp.querySelector('.ws-lbl').textContent,
        mpIconTop: mpIcon.top,
        siblingLabel: sibling.querySelector('.ws-lbl').textContent,
        siblingIconTop: sibIcon.top,
        deltaPx: mpIcon.top - sibIcon.top,
      };
    })()
  `);
  console.log(JSON.stringify(report, null, 2));
})().catch(e => { console.error(e); process.exit(1); });
