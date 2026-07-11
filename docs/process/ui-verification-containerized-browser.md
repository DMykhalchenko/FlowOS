# Containerized Browser for UI Verification (#2396)

Trace ID: TRC-FE-TESTING-001

**Recommendation: option (b) — run a pinned headless-Chrome *container* and let the existing
`cdpshot.js` connect to it over CDP, unchanged.** This removes the host-browser dependency that broke
`/verify` this session, without touching the already-proven raw-CDP shooter.

## The problem this fixes

`/verify`'s screenshot path (adopted in #1938 after Playwright broke) launched **whatever browser the
host happened to have**, then connected `cdpshot.js` to its `--remote-debugging-port`. That host
dependency failed two ways in one session:

1. `cdpshot.js`'s launch step referenced `/usr/bin/chromium`, which **no longer existed** on the host —
   had to be hand-substituted with `/usr/bin/google-chrome`.
2. Playwright's bundled `playwright-core` (1.38) **cannot launch the host Chromium (149/150)** — an
   `ERR_ASSERTION` browser/driver **version mismatch**. This is the exact failure Playwright's own
   Docker images exist to prevent, since they ship a browser build pinned to the driver.

## Options evaluated

| Option | What | Verdict |
|---|---|---|
| **(a)** Playwright official image (`mcr.microsoft.com/playwright`) | Pinned browser+driver | Fixes the version mismatch — but we do **not** use Playwright here (it's the broken tier). Adopting it means rewriting the proven `cdpshot.js` raw-CDP flow onto the Playwright API, a larger change than the problem needs, and a heavier image. |
| **(b)** Pinned headless-Chrome container + raw CDP (`cdpshot.js` over CDP) | `docker.io/chromedp/headless-shell` on the host network, exposing CDP on `:9222`; `cdpshot.js` connects to `127.0.0.1:9222` exactly as it already does | **Chosen.** Lowest-risk: the browser is pinned inside the image (no host binary), raw CDP is version-independent (no Playwright driver at all), and `cdpshot.js` / `shot-all.js` are **unchanged** — only the *launch* step (host binary → container) changes. |
| **(c)** Browser-as-a-service image (`browserless/chrome`) | Off-the-shelf CDP-over-ws service | Works, but heavier than needed (session manager, web UI, queueing) for a single-shooter dev workflow. Keep as a noted alternative; `chromedp/headless-shell` is the minimal fit. |

## Does (b) actually fix the failure (not paper over it)?

Yes, at the root:
- **No host browser binary** — the browser lives in the image (`chromedp/headless-shell` pins a specific
  Chrome; verified `Chrome/150.0.7871.115`). A missing/renamed `/usr/bin/chromium` can't break it.
- **No Playwright driver** — `cdpshot.js` speaks raw Chrome DevTools Protocol over a WebSocket, so there
  is no driver whose version must match the browser. The `playwright-core`-vs-Chromium mismatch cannot
  occur because there is no `playwright-core` in the path.

Verified end-to-end on this host: `podman run -d --rm --name flowos-cdp --network host
docker.io/chromedp/headless-shell` → `curl http://127.0.0.1:9222/json/version` returns a live CDP
endpoint (`Chrome/150.0.7871.115`), and unchanged `cdpshot.js` logged in as `s2.student@demo.flowos.ua`
and captured the **gated `/me/feed`** (real feed data — the #2412 Favorites·Latest·Discover lenses) at
**390px and 1440px** against a real `dotnet run` dev server.

**One launch-step nuance (not a `cdpshot.js` change).** The container starts with **no page target**
(the host recipe's trailing `about:blank` used to create the initial tab). `cdpshot.js`'s fallback
`/json/new` call uses HTTP **GET**, but Chrome ≥111 requires **PUT** for `/json/new`, so the tab is not
auto-created. The launch therefore seeds one explicitly, once, before the shooter:
`curl -s -X PUT "http://127.0.0.1:9222/json/new?about:blank"`. This lives in the *launch* step (where
the host↔container difference already is), so `cdpshot.js` / `shot-all.js` stay untouched — consistent
with option (b)'s promise. (Alternatively, re-supplying the debug flags plus a trailing `about:blank` as
container args also seeds a tab, but that overrides the image's own entrypoint defaults and is more
fragile than the one-line PUT.)

## How it works

`--network host` makes the container share the host's network namespace, so:
- the container's Chrome exposes CDP on the **host's** `127.0.0.1:9222` — `cdpshot.js` connects to it with
  no change (it already targets `127.0.0.1:<port>`);
- the container's Chrome reaches the **host's dev server** at `http://localhost:5000` directly (no
  `host.containers.internal` juggling).

Podman is the runtime (ADR-0008); no GitHub Actions (repo's no-Actions rule).

## Scope

Dev/agent-driven verification tooling (`/verify`) only — **not** a production feature. **CI-integrated
visual regression is a natural follow-on but explicitly out of scope here**: it would wrap this same
container in the daemon pipeline with baseline PNGs + a pixel-diff gate (the `VisualRegressionHelper`
pattern already in `tests/UI`), which is a separate, larger piece.
