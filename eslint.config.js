// SPDX-License-Identifier: Apache-2.0
//
// eslint over every tracked .js file (FlowOS#4206). 32 files today, in three populations that do not
// share a runtime — which is why this config is scoped by path rather than applied flat. Getting the
// scope wrong is not a style question: `globals.browser` over a service worker hides a real
// `no-undef`, and a module parsed as a script fails to parse at all.
//
// The rule set is eslint's own `recommended` and nothing else. No stylistic layer: there is no JS
// formatter in this repo (`dotnet format` does not touch .js), so a formatting rule here would be a
// standing manual chore with nothing to apply it.
//
// Baseline measured 2026-08-20: 21 findings, all real, all FIXED rather than suppressed — 17 unused
// `catch (e)` bindings (now optional-catch-binding `catch {`, which says "ignored on purpose" in the
// code instead of in a config exception), one empty catch block, and three that were scope bugs in
// the first draft of this file rather than in the sources: see the `crop-geometry` and verify-harness
// entries below. No rule is turned off.
const js = require('@eslint/js')
const globals = require('globals')

module.exports = [
  {
    ignores: [
      'node_modules/**',
      // Vendored third-party code (leaflet.js was added under wwwroot/lib on 2026-09-30, #6506) is not ours
      // to fix; 303 of the 345 findings on main were in it (FlowOS#7710).
      '**/wwwroot/lib/**',
      // Build output, including the Blazor scoped-CSS intermediates and any JS the SDK copies there.
      '**/obj/**',
      '**/bin/**',
      '_archive/**',
      'artifacts/**',
    ],
  },
  js.configs.recommended,

  // ── 1. The browser surface: wwwroot/js and the Telegram Mini App bundle. Classic scripts, loaded by
  // a <script src> tag, so `sourceType: 'script'` — top-level declarations are globals, not
  // module-private.
  {
    files: [
      'src/Web/FlowOS.Web/wwwroot/js/*.js',
      'src/Web/FlowOS.Web/wwwroot/telegram-miniapp/*.js',
      // #7251 — the booking widget's loader, which runs in a studio's own page (ADR-0024).
      'src/Web/FlowOS.Web/wwwroot/embed/v1/*.js',
    ],
    languageOptions: { ecmaVersion: 2023, sourceType: 'script', globals: globals.browser },
  },

  // The Blazor JS-interop modules, which ARE ES modules (`export function …`, imported by
  // `IJSRuntime.InvokeAsync<IJSObjectReference>("import", …)`). They have to be named: eslint has no
  // per-file autodetect. Forgetting to add the next one is a LOUD failure — an `import`/`export` under
  // `sourceType: 'script'` is a parse error, not a silent misread (flow-ring.js was missing here and
  // parsed as a syntax error until the workflow that actually runs this local-only gate caught it).
  {
    files: ['src/Web/FlowOS.Web/wwwroot/js/{ad-privacy,address-map-picker,calendar-prefs,chat-menu,chat-search,confirm-step,event-detail-step-scroll,feed-focus,feed-prefs,file-download,flow-calendar,flow-ring,banner-dismissed,flow-swipe-row,follow-intent,form-order,geo-suggest,guide-video,hall-days-swipe,key-menu,key-row-fit,launcher-sheet,motion,opt-overflow,option-popover,panel-focus,places-autocomplete,plan-intent,poster-print,qr-download,reveal,seek-intent,schedule-days,share,sheet-focus,sheet-swipe,slf-face,social-links,story-card,submit-form,team-mention,viewport}.js'],
    languageOptions: { sourceType: 'module' },
  },

  // crop-geometry.js is deliberately dual-host — it runs in the browser, in Jint (the server-side
  // arithmetic check), and under a CommonJS runner, and it guards with `typeof module !== 'undefined'`.
  // Declaring `module` readonly here is what makes that guard legible to eslint; without it the file
  // reports two `no-undef` for a reference the code has already proven safe.
  {
    files: ['src/Web/FlowOS.Web/wwwroot/js/crop-geometry.js'],
    languageOptions: { globals: { ...globals.browser, module: 'readonly' } },
  },

  // ── 2. The service worker: no `window`, no `document`, and its own globals (`self`, `caches`,
  // `clients`, `skipWaiting`). Under `globals.browser` a typo'd `clients` would pass as a `no-undef`
  // the browser set happens to define.
  {
    files: ['src/Web/FlowOS.Web/wwwroot/service-worker.js'],
    languageOptions: { ecmaVersion: 2023, sourceType: 'script', globals: globals.serviceworker },
  },

  // ── 3. Dev tooling, NOT shipped: the /verify CDP harness, the Lighthouse config, and this repo's own
  // lint configs. Node CommonJS — scoped separately from wwwroot exactly as this task's DoD asks,
  // because the runtime genuinely differs, not as a way to hold dev code to a lower standard: it runs
  // the same `recommended` rules.
  //
  // They carry BOTH global sets on purpose. A CDP harness is a node script that ships browser snippets
  // inside it — `pg.evaluate(() => localStorage.setItem(…))` is node code whose body executes in the
  // page. Node globals alone report those as undefined, which is a false finding about a real and
  // correct pattern.
  {
    // #7522 — the axe-core runner of the component tests is a Node CommonJS script, run by tests/Component's AxeAudit.
    files: ['.claude/skills/verify/scripts/**/*.js', 'scripts/tooling/*.js', 'scripts/tooling/walks/*.js', 'docs/ui/redesign/*.js', 'lighthouserc.js', '*.config.js', 'tests/Component/**/Accessibility/*.js'],
    languageOptions: {
      ecmaVersion: 2023,
      sourceType: 'commonjs',
      globals: { ...globals.node, ...globals.browser },
    },
  },
]
