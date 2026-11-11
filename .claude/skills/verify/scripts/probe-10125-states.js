// SPDX-License-Identifier: Apache-2.0
// #10125 — each seeded state of verification-stand-states, found by the account that sees it (references/credentials.md, «The stand's states»).
// Usage: node probe-10125-states.js <wsPort> <baseUrl> <email> <password> <student|host> [<outDir> <W>x<H>]   (390x844 by default)
//   student = vstand.student (bookings, messages, a moved class); host = vstand.host (typed rows of «Події», the class to mark, the moved class to answer).
// The probe asks the local database for a slot id by title (podman exec flowos_db_1, the way accounts.js does), opens the route as the account, and reads TEXT back.
// Negative control: a title no seed writes is looked for on the same pages and must NOT be found — a probe that finds everything proves nothing.
const { execFileSync } = require('child_process');
const H = require('./_harness');

const slotId = title => execFileSync('podman', ['exec', 'flowos_db_1', 'psql', '-U', 'flowos', '-d', 'flowos', '-Atc',
  `select id from scheduling.schedule_slots where title = '${title.replace(/'/g, "''")}' order by start_utc desc limit 1`], { encoding: 'utf8' }).trim();

H.run(async () => {
  const a = H.args(['port', 'base', 'email', 'pass', 'role', 'outDir', 'vp'], { vp: '390x844', role: 'student' });
  const s = await H.open({ ...a, mobile: true, theme: 'light' });
  const text = () => s.eval(`document.body.innerText`);
  const has = (t, needle) => t.includes(needle);

  if (a.role === 'host') {
    await s.goto('/me/notifications', { settle: 3000 });
    const events = await text();
    H.check('a typed row: «Надійшла оплата за ваше заняття» in «Події»', has(events, 'Надійшла оплата за ваше заняття'));
    H.check('a class moved after an alarm: «Обрати новий час» in «Події»', has(events, 'Обрати новий час'));
    H.check('negative control: a row nobody writes is not in «Події»', !has(events, 'Цього рядка ніхто не пише'));
  
    await s.goto('/me/feed', { settle: 3000 });
    const feed = await text();
    H.check('a class to mark: «Хатха · відмітьте» with the key «Відмітити» in «Потребує дії»', has(feed, 'Хатха · відмітьте') && has(feed, 'Відмітити'));
    H.check('a class moved after an alarm: «Обрати новий час» in «Потребує дії»', has(feed, 'Обрати новий час'));
  
  } else {
    await s.goto('/me/feed', { settle: 3000 });
    const feed = await text();
    H.check('a class tomorrow, booked: the feed has «Завтра» and the title «Хатха · завтра»', has(feed, 'Завтра') && has(feed, 'Хатха · завтра'));
    const paidAt = feed.indexOf('Хатха · оплачено');
    const paidRow = feed.slice(paidAt, feed.indexOf('Хатха · не оплачено', paidAt));
    H.check('a paid booking: its row is on the feed and carries no «Оплатіть» (the next class, the unpaid one, does)', paidRow.length > 0 && !paidRow.includes('Оплатіть'));
    H.check('an unpaid booking: «Оплатіть · 300 ₴» on the feed', /Оплатіть\s*·\s*300/.test(feed));
    H.check('a waitlist place: «у черзі» on the feed', has(feed, 'у черзі'));
    H.check('negative control: a title no seed writes is not on the feed', !has(feed, 'Хатха · такого заняття нема'));
  
    const unpaid = slotId('Хатха · не оплачено · перевірка');
    await s.goto('/me/event/' + unpaid, { settle: 3000 });
    const detail = await text();
    H.check('the pay key is offered on the unpaid class: «Оплатити» in the dock (a provider the pay flow counts)', has(detail, 'Оплатити'));
    H.check('the unpaid class names the person who leads it', has(detail, 'Ірина Верифікаційна'));
  
    const venue = slotId('Хатха · зал і ведуча · перевірка');
    await s.goto('/me/event/' + venue, { settle: 3000 });
    const venueText = await text();
    H.check('a class with a hall: the date line names «Зал «Верифікація»»', has(venueText, 'Зал «Верифікація»'));
    H.check('a class with a named teacher: «Ірина Верифікаційна» and «веде заняття»', has(venueText, 'Ірина Верифікаційна') && has(venueText, 'веде заняття'));
    H.check('negative control: a hall no seed writes is not on the venue class', !has(venueText, 'Зал «Не існує»'));

    const feedMoved = /перенесен/i.test(feed);
    H.check('a class moved after an alarm: the booked student\'s feed marks it «перенесено»', feedMoved);
  
    await s.goto('/me/messages', { settle: 3000 });
    const messages = await text();
    H.check('messages from another person: the list previews the last one', has(messages, 'Якщо не встигаєте'));
    H.check('messages from another person: an unread badge «3» sits in the row', await s.eval(`[...document.querySelectorAll('*')].some(e => e.children.length === 0 && e.textContent.trim() === '3' && e.closest('a, button, li, [role="listitem"]'))`));
    H.check('negative control: a message nobody sent is not previewed', !has(messages, 'Цього повідомлення ніхто не надсилав'));
  
  }
  s.close();
});
