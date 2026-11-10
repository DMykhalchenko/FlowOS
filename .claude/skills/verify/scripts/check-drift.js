// check-drift.js — #4347: a static audit that the CSS selectors and repo-relative paths this skill's
// own scripts (and .claude/hooks/**) assert against STILL EXIST *and are still reachable from the
// component the selector's own first token names* — so the next FlowOS#4104 (a component swap that
// silently strands a selector in _cdp.js/claims.js/shot-all.js — or a hook line quoting an incantation
// the instructions have since retired) is a red build, not a wasted session discovered by someone
// auditing something unrelated.
//
// Scope, deliberately narrow: it extracts selector/path LITERALS from known call shapes in
// .claude/skills/verify/scripts/*.js and .claude/hooks/*.sh, not every string in those files — a checker that
// flags every quoted string is a checker nobody reads. It does not validate CSS syntax or click any
// page; it asks three much cheaper questions instead:
//   1. Does the selector's first class/id token still get rendered by SOME component under src/Web
//      (a literal `class="...token..."` in some .razor file)? If not, the surface itself is gone.
//   2. Starting from that component, following the `<ChildComponent>` tags it actually renders (up to
//      a few hops), does every OTHER token in the selector appear in that reachable subtree?
//   3. For a repo-relative path literal, does that path exist on disk?
//
// Step 2 is the one a naive "does this string exist ANYWHERE in src/**" check cannot do, and #4347's
// own dry run proved it: DisciplineChips.razor(.css) — the component FlowOS#4104 replaced — was never
// deleted, only unwired, so `.chip`/`.chips`/`.chip--on` are still real, live CSS rules somewhere in
// src/Web. A global substring search finds them and reports "still present", exactly the false
// negative that let SEED 1 survive undetected. Scoping the search to the component actually reachable
// from `.disc-gate` (DisciplineGate.razor → its rendered `<DisciplineMultiSelect>` → that component's
// own markup/CSS) is what makes the check answer the real question — not "does this string exist
// somewhere", but "does the component this selector is written against still render it".
//
// "Must be able to say NO before it is trusted" (docs/process/quality-gates.md, the probe rule this
// skill's own SKILL.md states for runtime probes, applied here to a static one): run with
// `--self-test` to seed one deliberately bogus selector and one deliberately bogus path through the
// SAME checking functions the real sweep uses, AND to replay the exact historical regression this
// task was filed over (the retired `.disc-gate .chips .chip:not(.chip--on)` selector, which a orphaned-
// but-undeleted DisciplineChips.razor.css makes a real trap for a checker that only asks "does this
// string exist anywhere"). `--self-test` exits non-zero if any of these is NOT correctly flagged.
//
// Usage:
//   node check-drift.js              — sweep .claude/skills/verify/scripts/*.js + .claude/hooks/*.sh, exit 2 on drift
//   node check-drift.js --self-test  — prove the checker can report a failure; exit 2 if it cannot

const fs = require('fs');
const path = require('path');

const REPO_ROOT = path.resolve(__dirname, '..', '..', '..', '..');
const SKILLS_VERIFY_DIR = path.join(REPO_ROOT, '.claude', 'skills', 'verify', 'scripts');
const HOOKS_DIR = path.join(REPO_ROOT, '.claude', 'hooks');
const SRC_WEB_DIR = path.join(REPO_ROOT, 'src', 'Web');

const MAX_CLOSURE_DEPTH = 4;

// ── Extraction from the swept skill/hook files ─────────────────────────────────────────────────────

// Call shapes known to carry a CSS selector as their (first) single-quoted string argument. Kept as
// an explicit allowlist rather than "any quoted string that looks like a selector" — the latter also
// matches route paths, error-message text, and JSON keys, which would make this checker noisier than
// the drift it exists to catch.
const SELECTOR_CALL_PATTERNS = [
  /document\.querySelectorAll?\('([^']+)'\)/g,
  /clickSelector\(\s*send\s*,\s*'([^']+)'/g,
  /ctx\.exists\('([^']+)'\)/g,
  /ctx\.click\('([^']+)'/g,
  /ctx\.reachable\('([^']+)'/g,
  /ctx\.waitFor\(`document\.querySelectorAll?\('([^']+)'\)/g,
];

// Repo-relative path literals, extracted from any string/comment in the swept files. Anchored to
// known top-level roots so this doesn't also match an unrelated quoted fraction like "src/100".
const PATH_PATTERN = /(?:^|[\s'"`(])((?:src|docs|tests|\.claude|pro)\/[\w./-]+\.\w+)/g;

function extractFromFile(filePath) {
  const text = fs.readFileSync(filePath, 'utf8');
  const selectors = new Set();
  for (const re of SELECTOR_CALL_PATTERNS) {
    re.lastIndex = 0;
    let m;
    while ((m = re.exec(text))) selectors.add(m[1]);
  }
  const paths = new Set();
  {
    const re = new RegExp(PATH_PATTERN);
    let m;
    while ((m = re.exec(text))) paths.add(m[1]);
  }
  return { selectors, paths };
}

function listFiles(dir, extensions) {
  if (!fs.existsSync(dir)) return [];
  return fs.readdirSync(dir)
    .filter((f) => extensions.some((ext) => f.endsWith(ext)))
    .map((f) => path.join(dir, f));
}

// The verify scripts are no longer one flat folder: claims.js keeps the runner and the claims sit in
// claims/<area>.js (#10046). One level of subdirectory is walked, so a split cannot move a stale
// selector out of the sweep's sight.
function listScriptFiles() {
  const top = listFiles(SKILLS_VERIFY_DIR, ['.js']);
  const nested = fs.existsSync(SKILLS_VERIFY_DIR)
    ? fs.readdirSync(SKILLS_VERIFY_DIR, { withFileTypes: true }).filter((e) => e.isDirectory()).flatMap((e) => listFiles(path.join(SKILLS_VERIFY_DIR, e.name), ['.js']))
    : [];
  return [...top, ...nested].filter((f) => path.basename(f) !== 'check-drift.js');
}

// ── src/Web index: every .razor file's text, its matching .razor.css, and the component tags it
//    references — built once, reused for every selector this run checks ──────────────────────────

function stripComments(text) {
  return text
    .replace(/@\*[\s\S]*?\*@/g, ' ')   // Razor comments
    .replace(/\/\*[\s\S]*?\*\//g, ' '); // CSS/JS block comments
}

function walk(dir, onFile) {
  for (const entry of fs.readdirSync(dir, { withFileTypes: true })) {
    if (entry.name === 'obj' || entry.name === 'bin' || entry.name === 'node_modules') continue;
    const full = path.join(dir, entry.name);
    if (entry.isDirectory()) walk(full, onFile);
    else onFile(full);
  }
}

function buildIndex() {
  // componentName -> { razorPath, razorText (comments stripped), cssText (comments stripped, '' if
  // no scoped .razor.css), childTags: Set<componentName> }
  const byComponent = new Map();
  walk(SRC_WEB_DIR, (file) => {
    if (!file.endsWith('.razor')) return;
    const name = path.basename(file, '.razor');
    const razorText = stripComments(fs.readFileSync(file, 'utf8'));
    const cssPath = file + '.css';
    const cssText = fs.existsSync(cssPath) ? stripComments(fs.readFileSync(cssPath, 'utf8')) : '';
    const childTags = new Set();
    const tagRe = /<([A-Z][A-Za-z0-9]*)\b/g;
    let m;
    while ((m = tagRe.exec(razorText))) {
      if (m[1] !== name) childTags.add(m[1]);
    }
    byComponent.set(name, { razorPath: file, razorText, cssText, childTags });
  });
  return byComponent;
}

// Also index every non-.razor .css/.js file under src/Web (component-independent stylesheets and the
// small amount of hand-written JS), so a class defined only there (not inside any .razor/.razor.css
// pair) is still found by the anchor search below.
function buildLooseFiles() {
  const files = [];
  walk(SRC_WEB_DIR, (file) => {
    if (file.endsWith('.razor') || file.endsWith('.razor.css')) return;
    if (!/\.(css|js)$/.test(file)) return;
    files.push({ path: file, text: stripComments(fs.readFileSync(file, 'utf8')) });
  });
  return files;
}

// `\b` (word boundary) is the wrong delimiter for hyphenated class names: hyphen is a NON-word
// character, so `\bdisc-gate\b` matches inside "disc-gate-error" too — a boundary exists right after
// "gate" whether or not the name is actually longer. That false match is what let "disc-gate" find an
// anchor in DisciplineChips.razor.css's UNRELATED `.disc-gate-error` rule, pulling the whole retired
// component into the reachability closure and silently defeating the self-test below. Class/id tokens
// in this codebase use `-` freely (BEM-ish), so the real "is this a whole token" boundary is
// "neither side is a word character OR a hyphen" — a negative lookaround, not `\b`.
//
// `sigil` ('.' or '#') picks WHICH attribute/selector kind to look for — a class token is real if it
// appears in a `class="..."` attribute or a `.token` CSS rule, an id token only if it appears in an
// `id="..."` attribute or a `#token` CSS rule. Checking a class attribute for an id token (or vice
// versa) would report every real `#id` selector as missing regardless of whether the id exists (#5282).
function tokenDefined(text, sigil, token) {
  const escaped = token.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
  const boundary = '(?<![\\w-])';
  const boundaryEnd = '(?![\\w-])';
  const sigilEscaped = sigil === '.' ? '\\.' : '#';
  const attrName = sigil === '#' ? 'id' : 'class';
  const cssSelectorRe = new RegExp(`${sigilEscaped}${boundary}${escaped}${boundaryEnd}`);
  const attrRe = new RegExp(`${attrName}="[^"]*${boundary}${escaped}${boundaryEnd}[^"]*"`);
  return cssSelectorRe.test(text) || attrRe.test(text);
}

function tokensOf(selector) {
  const tokens = [];
  const re = /([.#])([\w-]+)/g;
  let m;
  while ((m = re.exec(selector))) tokens.push({ sigil: m[1], name: m[2] });
  return tokens;
}

// BFS from each anchor component, following <ChildComponent> tags, up to MAX_CLOSURE_DEPTH hops.
// Returns the combined razorText + cssText of every component in the closure.
function closureText(byComponent, anchorNames) {
  const seen = new Set();
  const queue = anchorNames.map((n) => [n, 0]);
  let combined = '';
  while (queue.length) {
    const [name, depth] = queue.shift();
    if (seen.has(name) || depth > MAX_CLOSURE_DEPTH) continue;
    seen.add(name);
    const entry = byComponent.get(name);
    if (!entry) continue;
    combined += entry.razorText + '\n' + entry.cssText + '\n';
    for (const child of entry.childTags) queue.push([child, depth + 1]);
  }
  return combined;
}

function findAnchorComponents(byComponent, looseFiles, sigil, token) {
  const names = [];
  for (const [name, entry] of byComponent) {
    if (tokenDefined(entry.razorText, sigil, token) || tokenDefined(entry.cssText, sigil, token)) names.push(name);
  }
  const looseHits = looseFiles.filter((f) => tokenDefined(f.text, sigil, token)).map((f) => path.relative(REPO_ROOT, f.path));
  return { names, looseHits };
}

// Returns null if the selector's tokens are all reachable, or a finding object describing the first
// one that is not.
function checkSelectorScoped(selector, byComponent, looseFiles) {
  const tokens = tokensOf(selector);
  if (tokens.length === 0) return null; // no class/id token to check (e.g. a bare tag or attribute selector)

  const [anchor, ...rest] = tokens;
  const { names: anchorComponents, looseHits: anchorLooseHits } = findAnchorComponents(byComponent, looseFiles, anchor.sigil, anchor.name);
  if (anchorComponents.length === 0 && anchorLooseHits.length === 0) {
    const kind = anchor.sigil === '#' ? 'id' : 'class';
    return { missingToken: anchor.name, detail: `no component or stylesheet under src/Web renders/defines this ${kind} at all` };
  }
  if (rest.length === 0) return null; // single-token selector — anchor existing anywhere is enough

  // If the anchor is only found in loose (non-component) files, there is no component closure to walk
  // — fall back to checking the remaining tokens against the whole src/Web corpus (still real files,
  // just not scoped to a reachability graph).
  const scopeText = anchorComponents.length > 0
    ? closureText(byComponent, anchorComponents)
    : looseFiles.map((f) => f.text).join('\n');

  for (const token of rest) {
    if (!tokenDefined(scopeText, token.sigil, token.name)) {
      const globalHit = [...byComponent.values()].some((e) => tokenDefined(e.razorText, token.sigil, token.name) || tokenDefined(e.cssText, token.sigil, token.name))
        || looseFiles.some((f) => tokenDefined(f.text, token.sigil, token.name));
      return {
        missingToken: token.name,
        detail: globalHit
          ? `not reachable from "${anchor.name}" (component: ${anchorComponents.join(', ') || '—'}) within ${MAX_CLOSURE_DEPTH} hops — the token exists elsewhere in src/Web, which usually means the component that used to wire them together was swapped out (the FlowOS#4104 shape)`
          : `not reachable from "${anchor.name}" and not found anywhere else under src/Web either`,
      };
    }
  }
  return null;
}

function checkPath(relPath) {
  return fs.existsSync(path.join(REPO_ROOT, relPath));
}

// ── Sweep ───────────────────────────────────────────────────────────────────────────────────────

function sweep() {
  // Excludes itself: the self-test fixtures below are deliberately-bogus literals, not assertions
  // about the app, and would otherwise flag as drift against its own checker.
  const files = [
    ...listScriptFiles(),
    ...listFiles(HOOKS_DIR, ['.sh']),
  ];
  const byComponent = buildIndex();
  const looseFiles = buildLooseFiles();
  const findings = [];

  for (const file of files) {
    const rel = path.relative(REPO_ROOT, file);
    const { selectors, paths } = extractFromFile(file);
    for (const sel of selectors) {
      const finding = checkSelectorScoped(sel, byComponent, looseFiles);
      if (finding) {
        findings.push({ file: rel, kind: 'selector', value: sel, detail: `token "${finding.missingToken}" — ${finding.detail}` });
      }
    }
    for (const p of paths) {
      if (!checkPath(p)) {
        findings.push({ file: rel, kind: 'path', value: p, detail: 'does not exist on disk' });
      }
    }
  }
  return findings;
}

// ── Self-test ───────────────────────────────────────────────────────────────────────────────────

function selfTest() {
  const byComponent = buildIndex();
  const looseFiles = buildLooseFiles();

  const bogusSelector = '.definitely-does-not-exist-check-drift-selftest-4347';
  const bogusIdSelector = '#definitely-does-not-exist-check-drift-selftest-5282';
  const bogusPath = '.claude/skills/verify/scripts/definitely-does-not-exist-4347.js';
  const knownGoodSelector = '.dms-row';
  const knownGoodPath = '.claude/skills/verify/scripts/_cdp.js';
  // #5282: an #id selector's anchor token was resolved as a class regardless of sigil, so it was
  // checked against `class="..."` attributes and `.token` CSS rules instead of `id="..."` and
  // `#token` — a real id could never satisfy that check, and every #id selector reported stale
  // permanently. This is the exact live selector cited in the bug report
  // (probe-5267-sheet-email-detail.js, SignInPage.razor's `<form id="af-email" ...>`).
  const knownGoodIdSelector = '#af-email input[name="Email"]';
  // knownGoodIdSelector above is a single-token selector — the anchor path, not the "rest" loop
  // (checkSelectorScoped's per-non-anchor-token check). No selector actually swept from
  // .claude/skills/verify/scripts/*.js exercises an #id as a NON-anchor token today (the only other
  // real #id usage, in _cdp.js, is passed through JSON.stringify(variable) and never extracted by
  // SELECTOR_CALL_PATTERNS at all), so these two synthetic cases cover that branch directly: anchor
  // `.auth-fields` is the real class on SignInPage.razor's `<form id="af-email" class="auth-fields …">`,
  // so `#af-email` as the non-anchor token must resolve within that same component's reachability
  // closure, and a bogus non-anchor id must still be reported missing.
  const knownGoodCompoundIdSelector = '.auth-fields #af-email';
  const knownBadCompoundIdSelector = '.auth-fields #definitely-does-not-exist-check-drift-selftest-5282-nested';
  // The exact historical regression #4347 was filed over: this selector's anchor (.disc-gate) is real
  // (DisciplineGate.razor), but FlowOS#4104 swapped its child from DisciplineChips to
  // DisciplineMultiSelect — DisciplineChips.razor(.css) still exists on disk, UNWIRED, so `.chip`/
  // `.chips` are still real CSS rules somewhere in src/Web. A checker that only asks "does this string
  // exist anywhere" reports this as fine; that false "fine" is what let the stale selector survive
  // undetected in production for #4346/#4347 to find by hand.
  const knownStaleSelector = '.disc-gate .chips .chip:not(.chip--on)';
  const knownWiredSelector = '.auth-fields .pw-forgot a.auth-forgot';

  const results = [
    { name: 'bogus selector is reported missing', ok: checkSelectorScoped(bogusSelector, byComponent, looseFiles) !== null },
    { name: 'bogus #id selector is reported missing', ok: checkSelectorScoped(bogusIdSelector, byComponent, looseFiles) !== null },
    { name: 'bogus path is reported missing', ok: checkPath(bogusPath) === false },
    { name: 'known-good selector is NOT reported missing', ok: checkSelectorScoped(knownGoodSelector, byComponent, looseFiles) === null },
    { name: 'known-good #id selector is NOT reported missing (#5282)', ok: checkSelectorScoped(knownGoodIdSelector, byComponent, looseFiles) === null },
    { name: 'compound selector, non-anchor #id token: known-good is NOT reported missing (#5282)', ok: checkSelectorScoped(knownGoodCompoundIdSelector, byComponent, looseFiles) === null },
    { name: 'compound selector, non-anchor #id token: unknown id IS reported missing (#5282)', ok: checkSelectorScoped(knownBadCompoundIdSelector, byComponent, looseFiles) !== null },
    { name: 'known-good path is NOT reported missing', ok: checkPath(knownGoodPath) === true },
    { name: 'the sweep reaches the split layout: claims/consent.js and claims/index.js are scanned (#10046)', ok: ['consent.js', 'index.js'].every((n) => listScriptFiles().some((f) => f.endsWith(path.join('claims', n)))) },
    { name: 'the actual #4346/#4347 stale selector IS reported missing (reachability, not global search)', ok: checkSelectorScoped(knownStaleSelector, byComponent, looseFiles) !== null },
    { name: 'the CURRENT wired selector is NOT reported missing', ok: checkSelectorScoped(knownWiredSelector, byComponent, looseFiles) === null },
  ];

  let allOk = true;
  for (const r of results) {
    console.log(`${r.ok ? 'PASS' : 'FAIL'} — ${r.name}`);
    if (!r.ok) allOk = false;
  }
  if (!allOk) {
    console.error('\nSELF-TEST FAILED: this checker cannot be trusted to report a real drift — fix it before relying on `node check-drift.js`.');
  } else {
    console.log('\nSelf-test passed, including a replay of the actual historical regression this task was filed over.');
  }
  return allOk;
}

// ── Entry point ─────────────────────────────────────────────────────────────────────────────────

if (process.argv.includes('--self-test')) {
  process.exit(selfTest() ? 0 : 2);
}

const findings = sweep();
if (findings.length === 0) {
  console.log('check-drift: no stale selector/path assertions found in .claude/skills/verify/scripts/**.js or .claude/hooks/*.sh.');
  process.exit(0);
}

console.error(`check-drift: ${findings.length} stale assertion(s) found:\n`);
for (const f of findings) {
  console.error(`  ${f.file}\n    ${f.kind}: ${f.value}\n    ${f.detail}\n`);
}
process.exit(2);
