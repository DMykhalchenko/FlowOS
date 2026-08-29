#!/usr/bin/env node
/*
 * FlowOS reusable screenshot helper (Playwright via Node).
 *
 * Why Node + system chromium: the `playwright` pip module is not installed, and the
 * Playwright-MCP / bundled-browser versions drift from the cached chromium. Driving the
 * system chromium directly (CHROMIUM=/usr/bin/chromium) sidesteps both. See SKILL.md.
 *
 * Usage:
 *   node .claude/skills/verify/scripts/screenshot.js [options] <route> [<route> ...]
 *
 *   <route>          app path(s) to capture, e.g. /me/feed /me/settings/disciplines
 * Options (env or flags):
 *   --base URL       default http://<LAN-IP>:5000   (env BASE)
 *   --theme t        light|dark (default light)      (env THEME)
 *   --viewports v    csv of WxH (default 390x844,1440x900)
 *   --out DIR        output dir (default .tmp)        (env OUT)
 *   --no-login       skip the dev-seed login
 *   --email / --pass override creds (env FLOWOS_EMAIL / FLOWOS_PASSWORD)
 *
 * Prereqs: dev server running (see SKILL.md), Postgres up (podman start flowos_db_1).
 * Output PNGs land in --out, gitignored; send them with SendUserFile.
 */
const { chromium } = require('/usr/share/nodejs/playwright');

function flag(name, def) {
  const i = process.argv.indexOf(`--${name}`);
  return i !== -1 && process.argv[i + 1] ? process.argv[i + 1] : def;
}
const BASE = flag('base', process.env.BASE || 'http://192.168.50.121:5000');
const THEME = flag('theme', process.env.THEME || 'light');
const OUT = flag('out', process.env.OUT || '.tmp');
const EMAIL = flag('email', process.env.FLOWOS_EMAIL || 'dev-owner@flowos.local');
const PASS = flag('pass', process.env.FLOWOS_PASSWORD || 'DevOwner!2026');
const EXEC = process.env.CHROMIUM || '/usr/bin/chromium';
const noLogin = process.argv.includes('--no-login');
const viewports = flag('viewports', '390x844,1440x900')
  .split(',').map(s => { const [w, h] = s.split('x').map(Number); return { w, h, tag: w < 700 ? 'mobile' : 'desktop' }; });
const routes = process.argv.slice(2).filter(a => a.startsWith('/'));
if (routes.length === 0) routes.push('/me/feed');

async function login(page) {
  await page.goto(`${BASE}/me/feed`, { waitUntil: 'networkidle', timeout: 20000 });
  if (page.url().includes('sign-in')) {
    await page.fill('input[name="Email"]', EMAIL);
    await page.fill('input[name="Password"]', PASS);
    await page.click('button.adk-confirm');          // AuthDock confirm key (type=submit, form=af)
    await page.waitForLoadState('networkidle', { timeout: 15000 });
  }
}

(async () => {
  const b = await chromium.launch({ headless: true, executablePath: EXEC, args: ['--no-sandbox', '--disable-setuid-sandbox'] });
  const out = [];
  for (const { w, h, tag } of viewports) {
    const pg = await b.newPage({ viewport: { width: w, height: h } });
    await pg.goto(`${BASE}/`, { waitUntil: 'domcontentloaded' });
    await pg.evaluate((t) => localStorage.setItem('flowos-theme', t), THEME);  // theme.js reads this on load → sets <html data-theme>

    if (!noLogin) await login(pg);
    for (const route of routes) {
      await pg.goto(`${BASE}${route}`, { waitUntil: 'networkidle', timeout: 20000 });
      const slug = route.replace(/[^a-z0-9]+/gi, '-').replace(/^-|-$/g, '') || 'root';
      const f = `${OUT}/v-${slug}-${tag}-${THEME}.png`;
      await pg.screenshot({ path: f });
      out.push(`${f} <- ${pg.url()}`);
    }
    await pg.close();
  }
  await b.close();
  console.log(out.join('\n'));
})().catch(e => { console.error('ERR:', e.message); process.exit(1); });
