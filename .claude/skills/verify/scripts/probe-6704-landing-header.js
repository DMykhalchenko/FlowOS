// SPDX-License-Identifier: Apache-2.0
// #6704 — landing + header pass. Asserts on the LIVE page at 390px and 1440px in both themes:
// header order (switchers · Викладачі · Увійти rightmost since #6730, no «Почати»), the divider's contrast, the
// hero note gone, the three instrument titles gone, step body beside its number, «Карате».
// Every absence carries its positive half in the same run (SKILL.md gate 3).
const fs = require('fs');
const path = require('path');
const { connect, setup, setTheme, nav, evaluate, setDeviceMetrics } = require('./_cdp.js');

const port = Number(process.argv[2] || 9222);
const base = process.argv[3] || 'http://host.containers.internal:5000';
const outDir = process.argv[4] || '.tmp/6704';
const VIEWPORTS = [[360, 800], [390, 844], [1440, 900]];
const THEMES = ['light', 'dark'];

(async () => {
  fs.mkdirSync(outDir, { recursive: true });
  const { send } = await connect(port);
  await setup(send, {});
  const fail = [];

  for (const theme of THEMES) {
    const effective = await setTheme(send, base, theme);
    for (const [w, h] of VIEWPORTS) {
      await setDeviceMetrics(send, w, h);
      await nav(send, base + '/', 4500);
      const at = `${w}px/${theme}`;
      const themeState = JSON.parse(await effective());
      const f = JSON.parse(await evaluate(send, `(() => {
        const q = s => [...document.querySelectorAll(s)];
        const R = e => e ? e.getBoundingClientRect() : null;
        const vis = e => e && getComputedStyle(e).display !== 'none';
        const browse = document.querySelector('.lp-nav-browse'), signin = document.querySelector('.lp-nav-signin');
        const lang = document.querySelector('header .flow-lang-switch'), toggle = document.querySelector('header [data-theme-toggle]');
        const sep = document.querySelector('header .flow-lang-sep');
        const rgb = c => (c.match(/[\\d.]+/g) || []).map(Number);
        const lum = ([r,g,b]) => { const f = v => { v/=255; return v<=.03928 ? v/12.92 : Math.pow((v+.055)/1.055,2.4); }; return .2126*f(r)+.7152*f(g)+.0722*f(b); };
        const ratio = (a,b) => { const x = lum(a), y = lum(b); return (Math.max(x,y)+.05)/(Math.min(x,y)+.05); };
        const sepColor = sep ? getComputedStyle(sep) : null;
        const navBg = rgb(getComputedStyle(document.querySelector('.lp-root')).backgroundColor);
        const step = document.querySelector('.lp-step');
        const num = step.querySelector('.lp-step-num'), h3 = step.querySelector('h3'), p = step.querySelector('p');
        const cta = R(document.querySelector('.lp-role-entries')), b3 = R(document.querySelector('#lp-b3-title'));
        const browseBg = browse ? getComputedStyle(browse).backgroundColor : null;
        return JSON.stringify({
          headerPresent: !!document.querySelector('header.lp-nav'),
          headerTexts: q('header.lp-nav nav a').map(a => a.textContent.trim()),
          browseX: R(browse) && Math.round(R(browse).left), langX: R(lang) && Math.round(R(lang).left),
          toggleX: R(toggle) && Math.round(R(toggle).left),
          signinVisible: vis(signin), signinRight: signin && vis(signin) ? Math.round(R(signin).right) : null,
          toggleRight: R(toggle) && Math.round(R(toggle).right),
          browseBg, browseH: (() => { if (!browse) return 0; const r = R(browse), cx = r.left + r.width / 2, cy = r.top + r.height / 2; let n = 0; for (let d = -30; d <= 30; d++) if (document.elementFromPoint(cx, cy + d) === browse) n++; return n; })(), browsePad: browse ? ['Top','Right','Bottom','Left'].map(k => getComputedStyle(browse)['padding' + k]).join(' ') : null, browseBox: browse ? Math.round(R(browse).width) + 'x' + Math.round(R(browse).height) : null, signinGap: browse && signin && vis(signin) ? Math.round(R(signin).left - R(browse).right) : null,
          sepOpacity: sepColor && sepColor.opacity, sepColor: sepColor && sepColor.color,
          sepContrast: sepColor ? +(ratio(rgb(sepColor.color), navBg) * 1).toFixed(2) : null,
          heroTitle: !!document.querySelector('#lp-hero-title'),
          heroNote: q('.lp-hero-note').length, faqItems: q('.lp-faq-item').length, lede: q('.lp-lede').length, promise: q('.lp-hero-promise').length, barrierEyebrow: q('.lp-barrier .lp-label--section').length,
          heroTextHasOldNote: document.querySelector('.lp-hero').textContent.includes('Без студії й без комісії'),
          gapHeroToB3: b3 && cta ? Math.round(b3.top - cta.bottom) : null,
          instruments: q('.lp-instrument').length, instrumentH3: q('.lp-instrument h3').length,
          instrumentLabels: q('.lp-instrument .lp-label').length,
          allText: document.body.innerText,
          stepNumRight: Math.round(R(num).right), stepH3Left: Math.round(R(h3).left), stepPLeft: Math.round(R(p).left),
          stepNumTop: Math.round(R(num).top), stepH3Top: Math.round(R(h3).top), stepPTop: Math.round(R(p).top),
          stepNumH: Math.round(R(num).height),
          scrollWidth: document.documentElement.scrollWidth, innerWidth: innerWidth,
        });
      })()`));
      const t = f.allText;
      delete f.allText;
      f.hasKarate = t.includes('Карате'); f.hasKrav = t.includes('Крав-мага'); f.hasScope = t.includes('Йога. Скрипка. Мови. Гончарство. Усе, що передається особисто.');
      f.oldTitles = ['Вас видно за справами', 'Чесно, бо не напоказ', 'Довіра йде за вами'].filter(x => t.includes(x));
      f.hasStart = t.includes('Почати') ;
      console.log(`\n── ${at} theme=${themeState.documentElement}`);
      console.log(JSON.stringify(f, null, 1).replace(/\n\s*/g, ' '));

      if (!f.headerPresent || !f.heroTitle) fail.push(`${at}: positive control failed (header=${f.headerPresent}, hero=${f.heroTitle})`);
      if (theme !== themeState.documentElement) fail.push(`${at}: theme not applied (${themeState.documentElement})`);
      if (f.headerTexts.some(x => x === 'Почати')) fail.push(`${at}: header still has «Почати»`);
      // #6730 — «Викладачі» moved beside the entry key: language · theme · Викладачі · Увійти.
      if (!(f.langX < f.toggleX && f.toggleX < f.browseX)) fail.push(`${at}: order wrong browse=${f.browseX} lang=${f.langX} toggle=${f.toggleX}`);
      console.log(`${at}: browse box=${f.browseBox} padding=${f.browsePad} hit=${f.browseH}px gapToSignin=${f.signinGap} signinRight=${f.signinRight}`);
      if (!(f.signinVisible && f.signinRight > f.toggleRight)) fail.push(`${at}: «Увійти» is not rightmost`);
      if (f.browseBg === 'rgba(0, 0, 0, 0)') fail.push(`${at}: «Викладачі» has no colour wash`);
      if (f.browseH < 44) fail.push(`${at}: «Викладачі» hit area ${f.browseH}px`);
      if (f.sepOpacity !== '1' || f.sepContrast < 3) fail.push(`${at}: divider opacity=${f.sepOpacity} contrast=${f.sepContrast}`);
      if (f.heroNote || f.heroTextHasOldNote) fail.push(`${at}: hero note survives`);
      if (f.instrumentH3 !== 0 || f.instruments !== 3 || f.instrumentLabels !== 3) fail.push(`${at}: instruments h3=${f.instrumentH3} cards=${f.instruments} labels=${f.instrumentLabels}`);
      if (f.oldTitles.length) fail.push(`${at}: old instrument titles survive ${f.oldTitles}`);
      if (!f.hasScope || f.hasKarate || f.hasKrav) fail.push(`${at}: scope=${f.hasScope} karate=${f.hasKarate} krav=${f.hasKrav}`);
      if (f.faqItems !== 5 || f.lede || f.promise || f.barrierEyebrow) fail.push(`${at}: faq=${f.faqItems} lede=${f.lede} promise=${f.promise} eyebrow=${f.barrierEyebrow}`);
      if (!(f.stepH3Left > f.stepNumRight && f.stepPLeft > f.stepNumRight)) fail.push(`${at}: step text is not right of the number`);
      if (Math.abs(f.stepH3Top - f.stepNumTop) > 6) fail.push(`${at}: step title not level with the number (${f.stepH3Top} vs ${f.stepNumTop})`);
      if (f.scrollWidth > f.innerWidth) fail.push(`${at}: horizontal overflow ${f.scrollWidth}>${f.innerWidth}`);

      const metrics = await send('Page.getLayoutMetrics');
      const contentH = Math.min(Math.ceil((metrics.cssContentSize || metrics.contentSize).height), 16000);
      await setDeviceMetrics(send, w, contentH, { deviceScaleFactor: 1 });
      const shot = await send('Page.captureScreenshot', { format: 'png' });
      if (!shot || !shot.data) throw new Error(`no screenshot at ${at}`);
      fs.writeFileSync(path.join(outDir, `landing-${w}-${theme}.png`), Buffer.from(shot.data, 'base64'));
    }
  }
  console.log(fail.length ? `\nFAIL\n - ${fail.join('\n - ')}` : '\nALL CLAIMS PASS');
  process.exit(fail.length ? 2 : 0);
})().catch(e => { console.error(e); process.exit(1); });
