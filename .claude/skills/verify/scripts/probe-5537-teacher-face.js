// #5537 — the DoD's live half: does a LINKED teacher's own photo reach the studio front door?
const { connect, setup, nav, evaluate, sleep } = require('./_cdp.js');
const [, , port, base, slug] = process.argv;

const read = `(() => [...document.querySelectorAll('.sh-teacher')].map(r => ({
  name: r.querySelector('.sh-teacher-name')?.textContent?.trim() ?? null,
  img: r.querySelector('.sh-teacher-av img, .sh-teacher-av image')?.getAttribute('href')
       || r.querySelector('.sh-teacher-av img, .sh-teacher-av image')?.getAttribute('src') || null,
})))()`;

(async () => {
  const { send: cdp } = await connect(port);
  await setup(cdp);
  await nav(cdp, `${base}/s/${slug}`);
  await sleep(2500);
  const rows = JSON.parse(await evaluate(cdp, `JSON.stringify(${read})`));
  console.log(JSON.stringify(rows, null, 1));
  if (rows.length === 0) { console.log('FAIL — no teacher rows at all; the positive half is missing'); process.exit(2); }
  const withPhoto = rows.filter(r => r.img);
  console.log(`rows=${rows.length} withPhoto=${withPhoto.length}`);
  process.exit(withPhoto.length > 0 ? 0 : 2);
})().catch(e => { console.error(e); process.exit(1); });
