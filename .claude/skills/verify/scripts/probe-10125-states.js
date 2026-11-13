// SPDX-License-Identifier: Apache-2.0
// #10125 — each seeded state of verification-stand-states, found by the account that sees it (references/credentials.md, «The stand's states»).
// Usage: node probe-10125-states.js <wsPort> <baseUrl> <email> <password> <student|host|teacher|renter> [<outDir> <W>x<H>]   (390x844 by default)
//   student = vstand.student (bookings, messages, a moved class); host = vstand.host (typed rows of «Події», the class to mark, the moved class to answer, the demand of three);
//   teacher = vstand.active (students with visits, the card with «Відвідування 2»); renter = vstand.renter (rent charges paid / waived / owed).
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

  if (a.role === 'teacher') {
    await s.goto('/practitioner/students', { settle: 3000 });
    const list = await text();
    H.check('students with visits: the three students are listed', ['Марія', 'Дарина', 'Софія'].every(n => has(list, n)));
    H.check('students with visits: the studio is the source line', has(list, 'Verification Stand · студія'));
    const id = require('child_process').execFileSync('podman', ['exec', 'flowos_db_1', 'psql', '-U', 'flowos', '-d', 'flowos', '-Atc', `select "Id" from "AspNetUsers" where "Email" = 'vstand.crowd1@vstand.flowos.ua'`], { encoding: 'utf8' }).trim();
    await s.goto('/practitioner/students/' + id, { settle: 3000 });
    const card = await text();
    H.check('a student\'s card shows the visits: «Відвідування» 2', /Відвідування\s*2/.test(card));
    H.check('negative control: a visit count nobody has is not on the card', !/Відвідування\s*9/.test(card));
    await s.goto('/settings', { settle: 3000 });
    const header = await s.eval(`!!document.querySelector('header img, .flow-header img, [class*=avatar] img')`);
    H.check('photos: the teacher\'s avatar is drawn in the header (a photo, not the initial)', header === true);
    H.check('negative control: a header image that no seed writes is not there', (await s.eval(`!!document.querySelector('img[src*="no-such-avatar"]')`)) === false);
  } else if (a.role === 'renter') {
    await s.goto('/practitioner/rent-charges', { settle: 3000 });
    const rent = await text();
    H.check('rent: one charge awaits («Очікує»)', has(rent, 'Очікує'));
    H.check('rent: one charge is waived («Списано»)', has(rent, 'Списано'));
    H.check('rent: one charge is paid («Оплачено»)', has(rent, 'Оплачено'));
    H.check('rent: the landlord is the stand and the sum is 300 ₴', has(rent, 'Verification Stand') && /300,00\s*₴/.test(rent));
    H.check('negative control: a state no charge has is not on the page', !has(rent, 'Повернено'));
  } else if (a.role === 'host') {
    await s.goto('/settings?active=space-profile', { settle: 3500 });
    const space = await text();
    H.check('photos: the space has a «Галерея» of 4 photos in one row', has(space, 'Галерея') && /4\s*фото/.test(space));
    await s.clickWhere(`() => [...document.querySelectorAll('button, a, [role=button]')].find(e => /^Логотип/.test(e.textContent.trim()))`, 'Логотип row');
    await s.sleep(1200);
    const logoSheet = await text();
    H.check('photos: the logo sheet of a space WITH a logo says «Завантажити інше» and «Прибрати»', has(logoSheet, 'Завантажити інше') && has(logoSheet, 'Прибрати'));
    H.check('negative control: the sheet does not say the empty state\'s caption «Завантажити логотип»', !has(logoSheet, 'Завантажити логотип'));

    await s.goto('/me/notifications', { settle: 3000 });
    const events = await text();
    H.check('a typed row: «Надійшла оплата за ваше заняття» in «Події»', has(events, 'Надійшла оплата за ваше заняття'));
    H.check('a class moved after an alarm: «Обрати новий час» in «Події»', has(events, 'Обрати новий час'));
    H.check('negative control: a row nobody writes is not in «Події»', !has(events, 'Цього рядка ніхто не пише'));
  
    await s.goto('/me/feed', { settle: 3000 });
    const feed = await text();
    H.check('a class to mark: «Хатха · відмітьте» with the key «Відмітити» in «Потребує дії»', has(feed, 'Хатха · відмітьте') && has(feed, 'Відмітити'));
    H.check('a class moved after an alarm: «Обрати новий час» in «Потребує дії»', has(feed, 'Обрати новий час'));

  await s.goto('/admin/demand', { settle: 3000 });
  const demand = await text();
  H.check('demand: a group of three asking for the same class — «понеділок · 15:00», «групове», «3 людини»', has(demand, 'понеділок · 15:00') && has(demand, 'групове') && has(demand, '3 людини'));
  H.check('demand: three students declared the same discipline — «Yin», «3 людини»', has(demand, 'Yin') && (demand.match(/3 людини/g) || []).length >= 2);
  H.check('negative control: a group nobody asked for is not on the demand page', !has(demand, 'четвер · 07:00'));
  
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
