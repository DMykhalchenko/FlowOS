# Measurement traps — how a verification run lies to you

Moved verbatim out of `SKILL.md` by FlowOS#4713 — the skill exceeded the 5,000-token
re-attach budget, so this material was silently dropped at the first compaction. Read it from
here when the router points you at it.

### Before every screenshot run: prove the server is the build you just made

A screenshot gate on a stale server is a **false-negative generator**, and its output is convincing. During #2964 a dev-server with ~2h uptime kept serving pre-refactor markup while the scoped-CSS bundle *was* regenerated — so twelve screenshots plus a clean-rebuild recheck all showed the new sheets "broken and unstyled". Nothing was broken. It nearly caused a real fix for a non-existent bug (flowos-ops#686).

Do not reason about uptime — ask the kernel:

```bash
PID=$(ss -ltnp | grep ':5000 ' | grep -oP 'pid=\K[0-9]+' | head -1)
readlink "/proc/$PID/exe"
```

- ends with **`(deleted)`** → **STALE, definitively.** A rebuild replaced the executable on disk, and Linux marks it so; the process is still running the old image from memory. `kill -9 $PID`, assert `:5000` free, start again.
- a real path → compare start time against that binary's mtime; if the binary is *newer*, same conclusion:

```bash
STARTED=$(( $(date +%s) - $(ps -o etimes= -p "$PID" | tr -d ' ') ))   # etimes, not lstart — lstart is locale-formatted
BUILT=$(stat -c %Y "$(readlink /proc/$PID/exe).dll")
[ "$BUILT" -gt "$STARTED" ] && echo "STALE — rebuilt after this server started"
```

**If either value can't be read, refuse to screenshot** rather than assume fresh. The first version of this check parsed `ps -o lstart=`, which failed under a non-English locale and printed `FRESH` — a check that silently passes when it cannot check is the same defect it exists to catch.

All three states were verified live before this was written: a server matching its binary (`FRESH`), the same server after a rebuild underneath it (`(deleted)` → `STALE`), and a cleared port (`FREE`).

### The other half: a fresh server can still be photographed through a stale BROWSER (#3013)

The check above proves the *server* is current and says nothing about the *browser*. The Chrome container is deliberately reused across runs, so it keeps serving `FlowOS.Web.styles.css` **from its HTTP cache** after a rebuild — and a brand-new `.razor.css` rule then appears **not to work at all**, while `curl` shows the server serving it correctly.

This is worse than an ordinary flake because the failure is convincing and cuts both ways: it looks exactly like CSS that does not apply, so the reflex is to rewrite working code chasing a phantom; and equally it lets you screenshot a change that never applied and call it verified. It cost most of an hour on #2944 — the `::deep` rule was right the entire time.

All six shooters send `Network.setCacheDisabled` at startup via the shared [`_cdp.js`](_cdp.js) transport module (#800), so this is handled for you and a new shooter cannot forget it. Two things still worth knowing:

- **Diagnosing "my CSS doesn't work", in order** — don't touch the CSS first. (1) `cat src/Web/FlowOS.Web/obj/Debug/net10.0/scopedcss/**/<Component>.razor.rz.scp.css` — did the rule compile? (`::deep .x` becomes `.parent[b-scope] .x`). (2) `curl -s localhost:5000/FlowOS.Web.styles.css | grep <selector>` — is the server serving it? If both say yes, it is the browser, not your selector.
- **The tell** — if *another* rule from the **same new file** also fails to apply, the whole file isn't reaching the page (cache). One rule failing alone is a real selector problem.

And prefer an assertion over an eyeball: read the computed value over CDP (`getComputedStyle(el).whiteSpace`) rather than deciding from a PNG. A screenshot cannot distinguish "the rule didn't apply" from "the rule applied and I misread the pixels".

### A tall page can fail the shot OR come back visibly corrupted, with no error either way (flowos-ops#1092)

`Page.captureScreenshot({captureBeyondViewport:true})` — the call every shooter used for a
full-page capture — is unreliable on `chromedp/headless-shell` past some page height. Bisected on a
fresh container each time, at 1440px wide: `captureBeyondViewport:false` with an explicit
`Emulation.setDeviceMetricsOverride` height of 2000 succeeds every time; height 3939 (a real page's
actual height) fails every time, deterministically, on the very first call against a clean
container/target — not a resource-leak or flakiness pattern.

**The failure is not always an error, which is the sharper trap.** One capture past the threshold
returned `data` with no error at all — decodable, valid PNG bytes — and was still **wrong**: the
hero rendered twice and the rest of the page was blank. So a check of the shape "did
`Page.captureScreenshot` throw" is not sufficient; a returned `data` field is not proof of a
correct capture, only proof that *some* bytes came back.

**The other half was a masked instrument, not the capture itself.** Every CDP call in this repo
goes through `_cdp.js`'s shared `send()`, which used to resolve `msg.result` unconditionally —
so a refusal (`{id, error: {code, message}}`, no `result` key) silently became `undefined`, and the
next line to touch it threw `Cannot read properties of undefined (reading 'data')` instead of
surfacing the real CDP error. `send()` now rejects on `msg.error` with the actual message, so a
future capture failure (or any other CDP refusal) names itself instead of hiding behind a generic
type error.

**Fixed: `cdpshot.js` no longer calls `captureBeyondViewport:true` at all.** `_cdp.js` now exports
`captureFullPage(send, w, h)` — the scroll-and-stitch path described above, made automatic. It never
asks the browser to rasterize more than one viewport at a time: for a page taller than the viewport it
scrolls to each position, takes an ordinary viewport-clipped shot, and composites the slices with the
BROWSER's own `<canvas>` (`drawImage` + `toDataURL`) — there is no Node-side PNG encoder/decoder
anywhere in this toolkit, and canvas already does that job for free. A page that fits in one viewport
takes the single-shot path unchanged. Verified live against a page taller than the failure threshold
(the fix produced a correct, non-corrupted composite where the old call either errored or returned the
doubled-hero corruption described above).

**Known, deliberate trade-off — not solved by this fix:** a `position: fixed`/`sticky` header or dock
is still visible in the browser during every slice, so it appears once **per slice** in the composite
rather than once at the top. The manual workaround this replaces had the same property. Deduplicating
a repeated fixed element is future work if it turns out to matter for a specific claim.

Any caller still doing its own `captureBeyondViewport:true` (several one-off `probe-*.js` scripts do,
predating this fix) is unaffected — this issue's scope was the two general-purpose shooters
(`cdpshot.js`; `shot-all.js` was checked and never used `captureBeyondViewport`, so needed no change).
A probe hitting the same corruption should switch to `captureFullPage` rather than re-deriving the
scroll-and-stitch logic inline.

### The third shape, and the one an assertion does NOT save you from: reading a representation that transforms what you are measuring (#3543)

The staleness traps above (stale server, stale browser) are about the **subject** being stale — the tall-page
capture trap immediately before this one is a capture failure, not staleness. This one is about the
**observation**: the check
reads something that *looks like* the thing it is asserting on, but has already changed it. The verdict is
then confident, precise, and about something else. The first three landed in a single session, the fourth
months later, the fifth months after that — each found by accident, none by the check that was supposedly
guarding it. The fifth is the sharpest form of the family: there, **two instruments disagreed and both were
correct**, so there was no broken tool to find and nothing to notice — only a question that had never been
asked precisely enough to have one answer.

- **A "dark" screenshot of a light page.** This one has since been fixed at the source (#4129) and is
  kept because the *shape* recurs and the fix is instructive. A public surface used to render its theme
  **server-side onto `.lp-root`**, shadowing `<html>`: setting `localStorage` alone left the page light
  and photographed it while `document.documentElement` reported `dark`, so the run *labelled* the light
  page dark. The reader's rule at the time was "read the element that actually carries the theme for
  this surface" — and the surfaces differed, so the same check then **FAILED on a working feature**
  (an *authenticated* landing page deliberately left `.lp-root` unset, #1990). A conditional carrier
  makes every reader of it conditional too. #4129 removed the shadow instead: **`<html data-theme>` is
  the one carrier on every surface**, so `documentElement` is now simply the answer, and `.lp-root` is
  `null` everywhere.

  The second, older half composes with this and is **not** fixed: the CDP browser profile is **reused
  across runs and keeps `localStorage['flowos-theme']`**, so a run that sets no theme at all inherits
  the previous one — after a dark pass, the next "light" shot is still dark and looks entirely normal
  (`cdpshot.js` clears **cookies** on start, not localStorage). Both *inputs* still matter even though
  there is one carrier: the cookie is what the server reads for first paint, localStorage is what
  theme.js reads on load. So set **both** every run and then **assert** what took effect.
- **A unit test failing on correct code.** `Uri.ToString()` renders the **decoded** form, so an assertion
  that a query is escaped can never pass through it, however correct the escaping. `OriginalString` is the
  thing that was built.
- **A fourth carrier, found later (#3623/#3624): CONSENT, which persists exactly like the theme.**
  `flowos-consent` lives in `localStorage` **plus a cookie mirror** (`wwwroot/js/consent.js`), so the
  reused CDP profile keeps a dismissal across runs — and a run of your own that clicked the banner away
  silently removes the banner from every run after it. The half that turns this from an annoyance into a
  **false verdict** is that a dismissed banner **stays in the DOM at 0×0**. So
  `!!document.querySelector('.cc')` reports `true`, a rect-overlap computes `0`, and the check returns a
  confident *"not occluded"* for a state that never existed. That is exactly what happened while
  measuring #3623: the real answer was **100% occlusion of the save dock**, recovered only by clearing
  both carriers and re-running. Two rules follow, and they generalise past this banner:
  **(1)** clear `flowos-consent` from **both** carriers before measuring anything it can overlap —
  `localStorage.removeItem('flowos-consent')` **and** `document.cookie = 'flowos-consent=; Max-Age=0; path=/'`;
  **(2)** make the precondition a **non-zero rect**, never element presence. A collapsed element makes an
  **untested** state look tested — the same empty-guard shape as *"an absence assertion needs its positive
  half"* below, one level down: there the mechanism never ran, here the *state* never existed.
- **A fifth, and the one that makes bUnit and the browser disagree while BOTH are right (#3849): a
  bUnit/AngleSharp DOM is the PARSE-TIME DOM, and Blazor's circuit can repair what the parser threw away.**
  `FlowLanguageSwitcher` is itself a `<form>`; nested inside a page's `<form>` the HTML **parser** drops it,
  so in the *server-rendered* DOM its EN|UA keys belong to the enclosing form and pressing one submits the
  password form. Once the circuit connects, Blazor re-inserts the node through **DOM APIs**, which permit
  the nesting the parser refuses — and the page silently becomes correct. So the same fact reads FAIL in a
  component test and PASS in a live probe that waited 2s, and neither instrument is broken: they are
  answering about **different windows**, and the pre-interactive one is the window a real visitor sees
  first (and the only one, with JS off, on pages whose forms deliberately post without a circuit).
  Measure the window you mean: `Emulation.setScriptExecutionDisabled` before the navigation gives you the
  parse-only DOM, and — since reading it needs script — re-enable *after* the parse, to read, never before.
  Verify the parser behaviour with a hand-written nested-`<form>` `data:` document in the **same** browser,
  or you cannot tell a real parser rule from an AngleSharp quirk. Generalises past forms: anything the
  parser is allowed to move or drop (a `<div>` inside `<table>`, a stray `</p>`) has this two-window shape.

**The check that catches all five is the same:** before trusting a verdict, ask *what would this read if
the feature were working perfectly?* If the answer is "the same thing", the observation is measuring the
wrong object. And when a run cannot confirm the state it claims to be testing — the requested theme, the
configured provider — it must **abort, not shoot**. A mislabelled screenshot is worse than a missing one:
it gets cited as evidence later, and by then nobody remembers which channel was set.

### An absence assertion needs its positive half in the SAME run

Any check whose verdict is *"X did not happen"* passes for every reason X could fail to happen — including
"the mechanism never ran". So it must carry, in the same run, an assertion that the mechanism **did** run.

The live example is #3537's proxy check. *"Zero requests to the third-party geocoder"* is exactly what a
silently broken autocomplete produces. What made the run mean something was asserting four things
together: **0** geocoder requests, **>0** requests to our own endpoint, **>0** rows rendered in the menu,
and **0** CSP violations in the console (the host had just been removed from `connect-src`, so a stray
client call would now fail *loudly* rather than quietly succeed — enable the CDP `Log` domain and read
`Log.entryAdded`). Any one of those alone is satisfiable by a dead feature.

