// #7377 — the hybrid class asks «У залі» / «Онлайн»: pick online, book through the dock with a real click, read the stored mode from the
// booking's own table, move back to the hall on the booked sheet and read it again.
//
// Usage: SLOT=<SlotId> node probe-7377-hybrid-choice.js <wsPort> <baseUrl> '' '' <outDir> --cookie=<name>=<value>   (the stored mode is read from the dev DB, container flowos_db_1)
const H = require('./_harness');
const { execSync } = require('child_process');
const { evaluate, sleep, clickSelector } = H;

// The dock is position:fixed, so offsetParent is null and clickSelector skips it: a real click at the key's own centre instead.
async function clickFixed(send, selector) {
  const v = await evaluate(send, `(() => { const el = [...document.querySelectorAll(${JSON.stringify(selector)})].find(e => e.getBoundingClientRect().width > 0); if (!el) return ''; const b = el.getBoundingClientRect(); return JSON.stringify({ x: b.left + b.width / 2, y: b.top + b.height / 2 }); })()`);
  if (!v) return false;
  const { x, y } = JSON.parse(v);
  await send('Input.dispatchMouseEvent', { type: 'mousePressed', x, y, button: 'left', clickCount: 1 });
  await send('Input.dispatchMouseEvent', { type: 'mouseReleased', x, y, button: 'left', clickCount: 1 });
  return true;
}

const a = H.args(['port', 'base', 'email', 'pass', 'outDir']);
const slot = process.env.SLOT;
const out = a.outDir;

const mode = () => execSync(`podman exec flowos_db_1 psql -U flowos -d flowos -Atc "select attendance_mode from booking.bookings where slot_id='${slot}' and status=1"`).toString().trim();

H.run(async () => {
  const c = { check: H.check };
  for (const vp of ['390x844', '1440x900']) {
    const s = await H.open({ ...a, vp, dom: true, outDir: out, loginSettleMs: 2000 });
    const { send } = s;
    await s.goto('/me/event/' + slot);
    await sleep(2500);
    const radios = () => evaluate(send, `document.querySelectorAll('[data-testid=attendance-choice] [role=radio]').length`);
    c.check('the segment is drawn for a hybrid class (two radios)', Number(await radios()) === 2);
    await s.shot('hybrid-notbooked');
    if (vp === '390x844') {
      c.check('picking «Онлайн» with a real click', await clickSelector(send, '[data-testid=attendance-choice] [role=radio]:nth-of-type(2)'));
      await sleep(500);
      c.check('the row follows the choice', (await evaluate(send, `document.querySelector('[data-testid=attendance-row]')?.textContent || ''`)).includes('Google Meet'));
      await s.shot('hybrid-online-chosen');
      c.check('the dock key «Записатися» was clicked', await clickFixed(send, 'button.ar-key--main[aria-label="Записатися"]'));
      await sleep(3500);
      c.check('the booking stores AttendanceMode Online (1)', mode() === '1');
      await s.goto('/me/event/' + slot); await sleep(2500);
      await s.shot('hybrid-booked-online');
      c.check('the booked sheet offers the change (two radios)', Number(await radios()) === 2);
      c.check('moving to the hall with a real click', await clickSelector(send, '[data-testid=attendance-choice] [role=radio]:nth-of-type(1)'));
      await sleep(2500);
      c.check('the booking now stores InPerson (0)', mode() === '0');
      await s.shot('hybrid-booked-hall');
    }
    s.ws.close();
  }
});
