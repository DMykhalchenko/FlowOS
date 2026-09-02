# Browser containers — the pinned headless Chrome, and the one that can hover

Moved verbatim out of `SKILL.md` by FlowOS#4713 — the skill exceeded the 5,000-token
re-attach budget, so this material was silently dropped at the first compaction. Read it from
here when the router points you at it.

## Prerequisites — the browser (containerized, default)

**Drive a pinned headless-Chrome _container_ over CDP — this is the default (#2396).** It removes the host-browser dependency that broke `/verify` twice in one session: the host binary got renamed (`/usr/bin/chromium` → `/usr/bin/google-chrome`), and Playwright's driver couldn't launch the host Chromium (version drift). The container pins the browser inside the image, and raw CDP needs no driver, so neither failure can recur. Rationale + options evaluated: [`docs/process/ui-verification-containerized-browser.md`](../../../docs/process/ui-verification-containerized-browser.md).

```bash
# 1) start the pinned headless-Chrome container. Publish ONLY the CDP port — never --network host
#    (flowos-ops#690, see below). --add-host gives its Chrome a name for the host it can reach.
podman run -d --rm --name flowos-cdp -p 127.0.0.1:9222:9222 \
  --add-host=host.containers.internal:host-gateway docker.io/chromedp/headless-shell
# 2) seed an initial page target — the container starts with NO tab, and cdpshot.js's /json/new
#    uses GET (Chrome ≥111 requires PUT), so create one explicitly:
curl -s -X PUT "http://127.0.0.1:9222/json/new?about:blank" >/dev/null
# 3) verify CDP is live:
curl -s http://127.0.0.1:9222/json/version   # → "Browser":"Chrome/151…"
```

**Address the dev server as `http://host.containers.internal:5000`, not `http://localhost:5000`.** Inside the container `localhost` is the *container*, so a `localhost` base URL now navigates nowhere. This is the only change the shooters see — pass the new base URL as their `<baseUrl>` argument.

**Never `--network host` (flowos-ops#690).** It puts Chrome in the *host's* network namespace, where it holds ephemeral ports for the whole verification — minutes. Every machine here is a registered build node, so a concurrent CI job asks rootlessport for a random high port (the fleet is paused as of 2026-09-02, FlowOS#4951 — which makes this hazard DORMANT, not gone: the registrations stand and un-pausing restores it without touching this file, so the rule holds either way), loses it to Chrome, and every Testcontainers test dies with `rootlessport listen tcp 0.0.0.0:NNNNN: bind: address already in use`. That surfaces as `ci failed: test` on a UI-only change, which reads exactly like a bug in your own diff — it cost a re-pushed commit and two red runs on FlowOS#2978 before anyone opened the step output. Chrome never needed the host namespace, only reachability, and `--add-host` gives it that.

**Pass the image no `--remote-debugging-*` arguments of your own.** `headless-shell` has its own entrypoint: Chrome listens on **9223** inside the container and `socat` forwards 9222 to it. Your arguments override the image's `CMD`, Chrome then binds `9222` directly (on `::1`), socat still knocks on 9223, and every CDP call fails with connection refused. The bare `-p` launch above is the one that works — verified independently on both hosts.

`cdpshot.js` / `shot-all.js` are **unchanged** — they still connect to `127.0.0.1:9222`; only the *launch* flags and the base URL changed. Re-seed a page target (step 2) before each shooter run, since a shot navigates and closes its target.

### The second container — a browser that can hover (#4053)

**The default container above reports `hover: none` AND `pointer: none`** — not touch, not desktop, but *no pointing device at all*. Since component-canon §1a puts every `:hover` rule in `src/Web` behind `@media (hover: hover)`, **every hover rule in the app is inert in it**, and a run there measures a correct guarded rule exactly like a rule that does not exist. That is not a hypothetical: a guard written for #4047 was measured as indistinguishable from the dead #3997 rule it replaced, and removed on that evidence.

**`Emulation.setEmulatedMedia` does not fix this, and fails silently.** It *accepts* `{name:'hover',value:'hover'}`, returns `{}`, and changes nothing — measured 2026-08-13 on Chrome 151, with `prefers-color-scheme=dark` flipping through the identical call as the control, and a bogus feature name accepted just as quietly (so "no protocol error" is not evidence the emulation applied). Do not reach for it here.

The lever that works is a **launch flag**, so there are two container configurations:

```bash
# desktop-pointer container — (hover: hover) matches, (pointer: fine) matches.
# Publish the SOCAT port (container-internal 9222) and give Chrome the port socat forwards to (9223);
# the entrypoint prepends its own args to yours, so this keeps the forward intact — see the
# "no --remote-debugging-* arguments" note above for what breaks when the two disagree.
podman run -d --rm --name flowos-cdp-hover -p 127.0.0.1:9224:9222 \
  --add-host=host.containers.internal:host-gateway docker.io/chromedp/headless-shell \
  --no-sandbox --use-gl=angle --use-angle=swiftshader \
  --remote-debugging-address=0.0.0.0 --remote-debugging-port=9223 \
  --blink-settings=primaryHoverType=2,availableHoverTypes=2,primaryPointerType=4,availablePointerTypes=4
curl -s -X PUT "http://127.0.0.1:9224/json/new?about:blank" >/dev/null
```

Measured on the two, with a page carrying one guarded and one unguarded hover rule and a real CDP mouse-move:

| container | `(hover: hover)` | `(pointer: …)` | guarded rule | unguarded rule |
|---|---|---|---|---|
| `flowos-cdp` (default, 9222) | false | `none` | **dead** | fires |
| `flowos-cdp-hover` (9224) | **true** | `fine` | **fires** | fires |

The unguarded column is the control — it fires in both, so "the guarded rule did nothing" in the default container is a fact about the browser, not about the CSS.

**Assert it, never assume it.** `cdpshot.js` takes `--hover=hover|none`: it reads `matchMedia` before logging in and **refuses to shoot** on a mismatch (the same assert-don't-mislabel contract as `--theme`), and stamps `-hover-<value>` into the filename. `claims.js` claims declare `requiresHover: true`; the runner then reports **INCONCLUSIVE with the launch line** in a non-hovering browser instead of a verdict that is really about the container. A screenshot or claim run that does not assert which container it talked to **is not evidence about a hover rule.**

```bash
node .claude/skills/verify/scripts/cdpshot.js 9224 http://host.containers.internal:5000 <email> '<password>' \
  .tmp 1440x900 --theme=dark --hover=hover /me/feed
```

**Fallback — host binary (loud-degrade only).** If podman is unavailable, drive the system chromium directly via a `--remote-debugging-port` + raw `ws` connection. This is the pre-#2396 path and is version-fragile (it broke this session) — use it only when the container can't run, and say so in the output:

```bash
/usr/bin/chromium --headless=new --no-sandbox --remote-debugging-port=9222 --user-data-dir=/tmp/cdp about:blank &
#   (substitute /usr/bin/google-chrome if chromium is absent; passing about:blank seeds the initial tab)
```

