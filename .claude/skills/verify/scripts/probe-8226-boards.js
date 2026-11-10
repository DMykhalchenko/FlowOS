// SPDX-License-Identifier: Apache-2.0
// #8226 — shots of canvas boards served by `python3 -m http.server 8099` from docs/ui/redesign/canvas.
// Usage: node probe-8226-boards.js <wsPort> <boardBase> <outDir> <W>x<H> <Board,Board,...>
const H = require('./_harness');
H.run(async () => {
  const a = H.args(['port', 'base', 'outDir', 'vp', 'boards']);
  const s = await H.open({ ...a, auth: 'none', mobile: false, settle: 1500 });
  for (const b of a.boards.split(',')) {
    await s.goto(`${a.base}/${b}.html`, { checkWidth: false });
    s.check(`board ${b} has content`, (await s.eval('document.body.innerText.length')) > 0);
    await s.fullShot(`board-${b}`);
  }
  s.close();
});
