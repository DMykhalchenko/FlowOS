// shot-surfaces.js — временная копия shot-all.js (исходный скрипт не менялся) для инвентаризации
// поверхностей v3.1: 390×844 и 1440×900, светлая и тёмная тема, аккаунты демо-сида, cookie-баннер погашен.
// Запуск: node docs/ui/redesign/shot-surfaces.js <cdpPort> <baseUrl> <outDir>
// Результат: PNG + <outDir>/index.json (фактический URL после навигации, признак гейта, фактическая тема).
const fs = require('fs');
const path = require('path');
const { connect, setup, nav, sleep, evaluate, setTheme, fillAndSubmitLogin,
  isDisciplinesGateActive, passDisciplinesGate, setDeviceMetrics } = require(path.resolve(__dirname, '../../../.claude/skills/verify/scripts/_cdp'));

const [port, base, outDir, profile] = process.argv.slice(2);
if (!port || !base || !outDir) { console.error('usage: node shot-surfaces.js <port> <baseUrl> <outDir>'); process.exit(2); }

const ACCOUNTS = {
  public: null,
  student: { email: 's2.student@demo.flowos.ua', password: 'Demo!S2#2026' },
  teacher: { email: 's6.teacher@demo.flowos.ua', password: 'Demo!S6#2026' },
  hostnp: { email: 's5.host@demo.flowos.ua', password: 'Demo!S5#2026' },
  hostteacher: { email: 's7.host@demo.flowos.ua', password: 'Demo!S7#2026' },
};
const VIEWPORTS = [{ name: 'm390', w: 390, h: 844, mobile: true }, { name: 'd1440', w: 1440, h: 900, mobile: false }];
const THEMES = ['light', 'dark'];

const ROUTES = [
  // публичные: витрины, списки, auth, системные
  ['public', '/', 'D/A-01 landing'],
  ['public', '/practitioners', 'D-04 каталог (фильтр-бар)'],
  ['public', '/p/anhelina-myklashevska', 'D-01 публичный практик (foot action)'],
  ['public', '/s/demo-s7', 'D-02 публичная студия'],
  ['public', '/s/demo-s7/classes', 'D-03 публичное расписание (cls-filter-panel)'],
  ['public', '/account/sign-in', 'D-18 дверь входа'],
  ['public', '/pricing', 'D-12 pricing'],
  ['public', '/feedback', 'D-14 feedback (.fb-dock)'],
  ['public', '/error/404', 'F-01 404'],
  // ученик
  ['student', '/me/feed', 'A-20 Актуальне'],
  ['student', '/me/feed?group=discover', 'A-21 Досліджуйте (период, дисциплины)'],
  ['student', '/me/feed?group=favorites', 'A-22 Обране (под-виды)'],
  ['student', '/calendar', 'A-02 календарь (Consumer)'],
  ['student', '/me/profile', 'A-11 профиль ученика'],
  ['student', '/settings?active=disciplines', 'C-14 дисциплины ученика (гейт #6959)'],
  ['student', '/settings?active=student-people', 'C-16 Викладачі'],
  ['student', '/me/notifications', 'A-04 сповіщення'],
  ['student', '/me/whats-new', 'A-05 whats-new (?for=)'],
  // препод
  ['teacher', '/me/feed', 'A-20 Актуальне (teacher)'],
  ['teacher', '/me/feed?group=schedule', 'A-24 Розклад (teacher, под-виды)'],
  ['teacher', '/me/feed?group=bookings', 'A-34 Бронювання (teacher)'],
  ['teacher', '/calendar', 'A-02 календарь (Creator)'],
  ['teacher', '/practitioner/events/new', 'B-01 создание события'],
  ['teacher', '/settings?active=teacher-people', 'C-18 Контакти («Люди»)'],
  ['teacher', '/settings?active=teacher-bookings', 'C-20 Заняття (teacher)'],
  ['teacher', '/practitioner/schedule', 'B-25 расписание'],
  // хост (host+teacher)
  ['hostteacher', '/me/feed?group=studio', 'A-25 Розклад студії'],
  ['hostteacher', '/me/feed?group=clients', 'A-35 Клієнти (под-виды)'],
  ['hostteacher', '/admin/schedule/new', 'B-03 создание занятия'],
  ['hostteacher', '/settings?active=space-profile', 'C-27 StudioSettingsBody'],
  ['hostteacher', '/settings?active=space-people', 'C-31 Люди (#7154)'],
  ['hostteacher', '/settings?active=space-bookings', 'C-32 Заняття и политики'],
  ['hostteacher', '/settings?active=rooms', 'C-29 Приміщення'],
  ['hostteacher', '/practitioner/venues', 'B-22 зали'],
  // хост без профиля практика
  ['hostnp', '/practitioner/profile', 'C-3 профиль (host без PractitionerProfile)'],
  ['hostnp', '/settings?active=profile', 'C-10 Профіль'],
];

// Профиль сида `mockups` (#7289, docs/ui/redesign/mockup-wave-1.md): все аккаунты — пароль DemoPeople.Password.
if (profile === 'mockups') {
  const pw = 'Demo!People#2026';
  for (const k of Object.keys(ACCOUNTS)) delete ACCOUNTS[k];
  Object.assign(ACCOUNTS, {
    public: null,
    host: { email: 'mock.host@mockups.flowos.ua', password: pw },
    passkey: { email: 'mock.passkey@mockups.flowos.ua', password: pw },
    teacher: { email: 'mock.teacher@mockups.flowos.ua', password: pw },
    student: { email: 'mock.student@mockups.flowos.ua', password: pw },
    hostnp: { email: 'mock.hostnp@mockups.flowos.ua', password: pw },
  });
  ROUTES.length = 0;
  ROUTES.push(
    ['host', '/me/feed?group=studio', 'M1 лента «Розклад» студии'],
    ['host', '/calendar', 'M1/M8 календарь (Creator)'],
    ['host', '/settings', 'M6 список групп настроек'],
    ['host', '/settings?active=space-bookings', 'M6 «Заняття й політики»'],
    ['host', '/admin/schedule/new', 'M5 форма занятия (студия)'],
    ['teacher', '/me/feed', 'M1 лента (teacher)'],
    ['teacher', '/calendar', 'M1 календарь, «Роль»'],
    ['teacher', '/practitioner/events/new', 'M5 форма «я сам»'],
    ['student', '/me/feed', 'O-1 лента ученика'],
    ['student', '/me/profile', 'I2 профиль ученика'],
    ['passkey', '/me/feed', 'M1-8 нижняя зона: PasskeyPrompt включён только у этого аккаунта'],
    ['hostnp', '/practitioner/profile', 'O-1 профиль хоста без PractitionerProfile'],
    ['public', '/practitioners', 'M1-7 каталог'],
    ['public', '/p/mariia-bondar', 'M7 публичный практик'],
    ['public', '/s/mock-prostir', 'M7 публичная студия'],
    ['public', '/s/mock-prostir/classes', 'M1 публичное расписание'],
    ['public', '/s/mock-prostir-empty', 'M7-4 студия без занятий'],
  );
}

const slug = s => s.replace(/[^a-z0-9]+/gi, '-').replace(/^-|-$/g, '').toLowerCase() || 'root';
const CONSENT = JSON.stringify({ essential: true, analytics: false, marketing: false, decided: true, v: 2 });

async function main() {
  fs.mkdirSync(outDir, { recursive: true });
  const { ws, send } = await connect(port);
  await setup(send);
  // cookie-баннер погашен до загрузки документа (как PI §7); версия — consent.js:29
  await send('Page.addScriptToEvaluateOnNewDocument', { source: `try{localStorage.setItem('flowos-consent', ${JSON.stringify(CONSENT)});}catch(e){}` });

  const results = [];
  const byAcct = {};
  for (const r of ROUTES) (byAcct[r[0]] ??= []).push(r);

  for (const [acctName, routes] of Object.entries(byAcct)) {
    console.log(`# ${acctName}: ${routes.length} routes`);
    const acct = ACCOUNTS[acctName];
    for (const theme of THEMES) {
      await send('Network.clearBrowserCookies');
      const effective = await setTheme(send, base, theme);
      await setDeviceMetrics(send, 390, 844, { mobile: true, deviceScaleFactor: 1 });
      let loginNote = '';
      if (acct) {
        await nav(send, base + '/me/feed'); await sleep(1200);
        try {
          const lr = await fillAndSubmitLogin(send, acct.email, acct.password);
          if (lr === 'already-signed-in') loginNote = 'no-door';
        } catch (e) { loginNote = 'login-failed: ' + e.message; console.error('  ' + loginNote); }
        await sleep(3000);
        if (!(await passDisciplinesGate(send))) loginNote += ' gate-not-cleared';
      }
      for (const [, p, label] of routes) {
        for (const vp of VIEWPORTS) {
          await setDeviceMetrics(send, vp.w, vp.h, { mobile: vp.mobile, deviceScaleFactor: 1 });
          // Данные страницы приходят проекциями и местами нестабильно (календарь хоста по измерению 2026-10-12 одну и ту же
          // страницу отдаёт то с чипом «Закриті», то без — при том же аккаунте и теме). Поэтому грузим, пока два
          // подряд снимка текста не совпадут, и берём самый полный вариант (по длине текста), а не первый.
          const hashOf = () => evaluate(send, `(() => { const t = (document.body.innerText || '').replace(/\\s+/g, ' ').trim();
            let h = 2166136261; for (let i = 0; i < t.length; i++) { h ^= t.charCodeAt(i); h = Math.imul(h, 16777619) >>> 0; }
            return h.toString(16) + ':' + t.length; })()`);
          let best = null, seen = 0, loads = 0;
          for (; loads < 6; loads++) {
            await nav(send, base + p, 2200);
            await sleep(profile === 'mockups' ? 5500 : 1200);   // проекции и календарь догружаются позже первого кадра
            const h = await hashOf();
            const len = parseInt(h.split(':')[1], 10);
            if (!best || len > best.len) { best = { h, len }; seen = 1; }
            else if (h === best.h) seen++;
            if (seen >= 2 && h === best.h) break;
          }
          const shot = await send('Page.captureScreenshot', { format: 'png' });
          const finalUrl = await evaluate(send, 'location.pathname + location.search');
          let theme_eff = '';
          try { theme_eff = await effective(); } catch (e) { theme_eff = 'ERR'; }
          const onGate = await isDisciplinesGateActive(send);
          // Контрольная сумма ДАННЫХ (текст без разметки и темы): две темы одного маршрута и вьюпорта из одного прогона сида
          // обязаны дать одну сумму; расхождение = другие данные, а не другая тема.
          const dataHash = best.h + (seen >= 2 ? '' : '!unstable') ;
          const file = `${acctName}-${slug(p)}-${vp.name}-${theme}.png`;
          fs.writeFileSync(path.join(outDir, file), Buffer.from(shot.data, 'base64'));
          results.push({ file, account: acctName, route: p, label, viewport: vp.name, theme, finalUrl, onGate, themeEffective: theme_eff, loginNote, dataHash });
          console.log(`  ${file}  -> ${finalUrl}${onGate ? '  [GATE]' : ''}`);
        }
      }
    }
  }
  fs.writeFileSync(path.join(outDir, 'index.json'), JSON.stringify(results, null, 1));
  const groups = {};
  for (const r of results) (groups[`${r.account} ${r.route} ${r.viewport}`] ??= []).push(r);
  const mismatched = Object.entries(groups).filter(([, rs]) => new Set(rs.map(r => r.dataHash)).size > 1);
  for (const [k, rs] of mismatched) console.error(`DATA MISMATCH between themes: ${k} -> ${rs.map(r => `${r.theme}=${r.dataHash}`).join(' ')}`);
  console.log(`DONE ${results.length} shots; ${mismatched.length} route/viewport pairs differ in data between themes`);
  ws.close();
  process.exit(mismatched.length ? 3 : 0);
}
main().catch(e => { console.error('ERR', e.message); process.exit(1); });
