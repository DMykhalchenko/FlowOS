# Security

Trace ID: TRC-SEC-ARCH-001

## Authentication Model

- ASP.NET Core Identity + OpenIddict
- Local credentials + social providers

### Session & circuit lifetime (#6474)

Neither the Identity auth cookie nor the Blazor Server circuit has an explicit lifetime configured
anywhere in this codebase (`Program.cs`, `SecurityExtensions.cs`,
`PlatformInfrastructureExtensions.cs` all grepped clean of `ExpireTimeSpan`/`SlidingExpiration`/
`CircuitOptions`/`DisconnectedCircuitRetentionPeriod` — #6474). Both run on ASP.NET Core's own
defaults:

| Mechanism | Default | Measured against |
|---|---|---|
| Identity auth cookie (`Identity.Application`) `ExpireTimeSpan` | 14 days, `SlidingExpiration: true` | framework default, not locally re-measured — no override exists to check |
| Blazor Server `CircuitOptions.DisconnectedCircuitRetentionPeriod` | 3 minutes | reflected live against `net10.0`'s resolved **ASP.NET Core Runtime 10.0.12** (`RuntimeInformation.FrameworkDescription`; not the SDK, which is `10.0.300` on this host — the two version independently) — `new CircuitOptions().DisconnectedCircuitRetentionPeriod == 00:03:00`. The staging `flowos_web_1` container runs this exact same runtime build (`10.0.12`, confirmed via `dotnet --list-runtimes` in-container), so the reproduction below and this reflection target the same binary. |
| Blazor Server `CircuitOptions.DisconnectedCircuitMaxRetained` | 100 | same measurement |

**The reported symptom — "session closed a couple of minutes after backgrounding the app" — is
NOT the circuit-retention window above, and raising it would not fix the report.** Reproduced live
against staging (`$FLOWOS_STAGING_HOST`) via raw CDP `Page.setWebLifecycleState`
(the same Page Lifecycle transition a mobile browser uses to freeze a backgrounded tab — not a
synthetic `visibilitychange` event, which a frozen page's own JS could not act on anyway):

- Freezing the page kills the live `_blazor` WebSocket almost immediately (observed: a
  `webSocketFrameError` within ~50ms of freeze in every run) — the transport does not survive a
  frozen tab regardless of how long the freeze lasts.
- On unfreeze, the client (`blazor.web.js`) does **not** resume the existing circuit — it boots an
  entirely new one (a different `_blazor?id=`), discarding all in-memory component/UI state. This
  reproduced identically at freeze durations of **10 seconds** and **~190 seconds** — i.e. well
  inside the 3-minute retention window as well as well past it. The circuit loss is not gated by
  that window at all: nothing in the observed timeline shows the client ever attempting to resume
  the still-retained old circuit before giving up and rebooting.
- The Identity auth cookie is unaffected: the same account is served the same route with no
  sign-in redirect after the reboot. What the user experiences as "session closed" is **circuit/
  component-state loss, not an authentication expiry** — no re-login is required, but any
  in-progress client-side state (unsaved input, scroll position, a multi-step flow) is silently
  reset.

Follow-up (the fix itself, out of this investigation's scope — see the task's own DoD): filed as
#6475, since neither of the two candidate mechanisms in the original hypothesis is the actual
cause and no config-only change is known to address a circuit that never attempts to resume.

#### Measurement (#7239)

Four rounds on this symptom (#6474, #6475, #6622, #6932) were each worked from a complaint; none
could say how many sessions see the reconnect banner or how long they wait. Meter `FlowOS.Circuit`
(exported through the same OTLP pipeline as the other app meters, so prod reads it in Grafana):

| Metric | Source | Answers |
|---|---|---|
| `flowos_circuit_events_total{event}` — `opened`, `closed`, `connection_down`, `connection_up` | `CircuitLifecycleHandler` (server) | how many circuits drop per circuit opened |
| `flowos_circuit_disconnect_seconds` | server, `connection_down` → `connection_up` | how long a dropped connection takes to come back |
| `flowos_circuit_lifetime_seconds` | server, at close | how long circuits live |
| `flowos_circuit_client_episodes_total{outcome,banner,standalone,hidden_start}` | `circuit-telemetry.js` → `POST /api/telemetry/circuit` | share of sessions that see the banner; recovered vs rejected vs resume-failed; PWA vs browser |
| `flowos_circuit_client_episode_seconds{outcome}` | same | how long the person waited with the app in view |

An episode opens on the first non-`hide` reconnect state and ends on `hide` (recovered) or a terminal
state. Time spent in the background is excluded — the clock restarts when the page becomes visible.
A fifth outcome, `unanswered` (#7243), covers the case no state event ever
reports: a half-dead socket (a phone asleep with the radio off) raises no close event, so no episode opens.
When the person returns to the app (visible after ≥ 5 s away, or the `online` event), `circuit-telemetry.js`
times one `DotNet.invokeMethodAsync` call to `CircuitProbe.Ping` over the circuit; one that takes longer than
3 s is reported as `unanswered` with the time it took. A framework episode opened meanwhile wins and the
probe stays silent, so a hang is never counted twice.
No user, tenant, circuit id, IP or user agent is a label; the endpoint accepts a closed outcome list
and clamps the duration, so it cannot mint series. **Not measured yet:** cold-start time to first
interactivity (separate from resume — see #7239) and device/OS breakdown, which needs the analytics
consent path rather than this operational channel.

#### Mitigation (#6475)

Traced against the actual shipped client (`blazor.web.js`, `Microsoft.AspNetCore.App.Internal.Assets`
10.0.8 — the app's target framework's runtime build): the SignalR `HubConnection` **does** listen for
the Page Lifecycle `freeze` event, but its listener only logs a warning
(`"The page is being frozen, this will likely lead to the connection being closed..."`) — it never
calls `Blazor.pauseCircuit()` itself. The framework separately ships a first-class, opt-in
pause/resume circuit mechanism (`Blazor.pauseCircuit()` / `Blazor.resumeCircuit()`, the
`PauseCircuit`/`ResumeCircuit` hub RPCs, persisted render/application state, and dedicated
`components-reconnect-paused`/`components-reconnect-resume-failed` states on the reconnect display)
purpose-built to survive exactly this kind of abrupt, expected disconnect — but nothing wires it to
the `freeze`/`resume` events automatically. Because that call never happened, the freeze-triggered
socket death went through the *ordinary* `reconnect()` retry loop (an unplanned-disconnect path)
instead of the resume-with-persisted-state path, which is what produced the fresh circuit boot #6474
observed.

**Fix:** `js/circuit-pause-resume.js` wires `document.addEventListener('freeze', ...)` to
`Blazor.pauseCircuit()` and `document.addEventListener('resume', ...)` to `Blazor.resumeCircuit()`,
scoped to exactly the Page Lifecycle events #6474 reproduced against — not the broader
`visibilitychange`, which would pause on every ordinary tab switch. `App.razor`'s reconnect modal
gained the two states the framework already drives but this app never styled:
`components-reconnect-paused` (deliberately renders nothing — the tab is frozen, there is no user to
show a banner to) and `components-reconnect-resume-failed` (the one edge needing a visible prompt:
the persisted state was gone by the time `resumeCircuit()` ran, e.g. the retention window elapsed
during a very long freeze — same reload prompt as the pre-existing `rejected` state).

**Terminal states reload themselves on a clean screen (#6622).** `rejected` and `resume-failed` mean
the circuit is gone for good (measured: a server restart makes the old circuit unknown, so the
reconnect ends in `rejected`). `circuit-reconnect.js` reloads the page without a tap when no field
has been edited by a real user (a trusted `input`/`change` event) and keeps the warning banner when
one has, so nothing typed is discarded. One auto-reload per 30 s per tab (`sessionStorage`), so a
server that keeps rejecting the fresh circuit ends at the banner, not in a reload loop.

**The modal ships empty (#7236).** The four banner messages used to be element text inside
`#components-reconnect-modal`, hidden by `display: none`; a crawler, reader mode or AI reader takes
`textContent` as the page and quoted them as visible errors on the production landing. The strings now
sit in `data-text-*` attributes on the empty modal, and `circuit-reconnect.js` builds the panel for the
state the framework reports (`show`/`failed`/`rejected`/`resume-failed`) and clears it on `hide`/`paused`.
Same class names, same CSS, same buttons (delegated click) — only the moment the text exists moved.
Guarded by `ReconnectModalShipsNoTextGuardTests`.

**Not fixed by this change:** client-side field edits made after the last `@bind` round-trip to the
server but before freeze (normal Blazor Server latency window, unrelated to freezing) are not part of
the persisted render tree and are not restored by `resumeCircuit()` either — that is a pre-existing,
general Blazor Server limitation, not something this task's DoD scoped in.

**Verified live (2026-09-28, PR review follow-up):** `pauseCircuit()` requires its own async
round-trip SignalR invoke (`await this._connection.invoke("PauseCircuit")`) that has to complete
*after* `freeze` fires but *before* the socket actually dies — the exact ~50ms window measured
above. Its `catch` block swallows a failed invoke and resolves anyway, so a lost race would
silently fall through to the pre-fix behavior (fresh circuit, discarded state) with no visible
error. Reproduced against a local dev server via raw CDP `Page.setWebLifecycleState`
(`/platform/users`'s search field, `@bind:event="oninput"` — every keystroke is a real server
round-trip, not client-only state): typed a marker value, froze, resumed, read the field back.
**5/5 trials preserved the typed value**, and `Network.webSocketFrameError`/`webSocketClosed`
events confirmed the socket genuinely died each run (not a freeze too brief to matter) — the
reconnect modal only ever reached `components-reconnect-paused`, never `rejected`/`failed`. This
confirms the round trip reliably wins the race **on this measured host** (near-zero loopback
latency); it does not rule out losing the race under real-world network latency between a mobile
client and the server, which a local repro cannot reproduce. If a losing race is ever observed
live, the failure is silent by design (`pause()`'s own catch swallows it) — watch for a
`resume-failed`/plain-reconnect state paired with a freeze rather than expecting an error.

**Resume has to be verified, not assumed (#6932).** The wiring above called `Blazor.resumeCircuit()`
and dropped its result — fine while the pause round trip wins the race, silent death when it loses,
which the note above already predicted for real mobile latency. Measured with
`.claude/skills/verify/scripts/probe-6932-resume-timeline.js` (freeze 8–20 s → unfreeze, a timeline of
modal state and `_blazor` socket events): the socket died on freeze before the server heard the pause,
the browser delivered `resume` **before** the socket's close event, `resumeCircuit()` resolved `false`
and `reconnect()` resolved `true` against the already-dead socket; the close (1006) landed a
millisecond later, the framework was still in `paused` (a state that renders nothing) and started no
retry. Result: **no new socket, no banner, no recovery for 75 s+ — the "app is unresponsive after I
come back and I cannot tell why" report.** `circuit-pause-resume.js` now treats the framework's own
modal state as the health signal (`paused`/`show`/… present = not back, `hide` = back): it retries
resume/reconnect after the pending close is processed, shows «reconnecting» while it does, goes
straight to `resume-failed` when the server explicitly refuses the reconnect (the circuit is gone —
no retry can bring it back), and falls through to `circuit-reconnect.js`'s clean-screen self-reload /
dirty-screen warning. Measured after the change on the same scenario: failure is detected in ~6 ms and
a clean screen reloads into a live circuit instead of staying dead.

#### Superseded: the pause/resume wiring was the cause (#7239)

A fifth round of the same complaint measured the opposite of what #6475 and #6932 assumed. With the
wiring in place, every freeze of 10 s or more — on an anonymous page and on `/me/feed`, local dev server
and raw CDP `Page.setWebLifecycleState` — ended `show → paused → (resume) → resume-failed`, a reload on a
visible tab. Traced with the `Blazor.*` calls wrapped (`pauseCircuit()` threw `WebSocket closed 1006`;
`resumeCircuit()` → `false`; `reconnect()` → `false`): a frozen page cannot deliver `PauseCircuit`, so the
server never persisted anything, and `resumeCircuit()` looks for persisted state — it does not reconnect a
circuit that is still retained.

| Variant | Result after a 10 s freeze |
|---|---|
| Wiring as shipped (#6475/#6932) | `resume-failed`; taps dead; reload on a visible tab |
| No `pauseCircuit()`, our `restoreCircuit()` kept | modal `hide` **but taps dead** — two concurrent connect attempts left a zombie circuit |
| Nothing of ours — framework's own reconnect | `show → retrying → hide` in ~20 ms; taps work (60 s freeze too) |

So `circuit-pause-resume.js` is removed and the reconnect is left to `blazor.web.js`. `circuit-reconnect.js`
(#6622) stays: it is what answers the states the framework still reaches — `rejected` and `resume-failed`
after a retention-window miss or a server restart.

**Not established by this measurement:** (1) behaviour on a real phone, where the OS suspends the socket and
the server learns of the disconnect via its keep-alive timeout, after which the 3-minute
`DisconnectedCircuitRetentionPeriod` runs — an absence longer than that will still end in `rejected` and a
reload; (2) staging and prod behind Cloudflare, which this host could not reach. #6474's "a different
`_blazor?id=` means a new circuit" does not hold: that id is the SignalR connection token and changes on
every reconnect. The `flowos_circuit_client_episodes_total{outcome}` series (#7239, above) is how the
change is judged after deploy: `resume-failed` should fall to the retention-window misses.

## Authorization Model

Two orthogonal dimensions — see `authorization-model.md` (TRC-AUTHZ-001) for the full model:

Platform authorization roles (infra rights, no trust):
- PlatformOwner
- PlatformAdmin
- BillingAdmin
- SupportAdmin

Facet identity (trust-bearing, self-activated, not an authorization grant — a person may
hold several at once):
- Student
- Teacher (`Practitioner`)
- Host

There are no tenant-scoped authorization roles. The legacy "Studio roles" (StudioOwner,
StudioAdmin, Instructor, Receptionist, Client) are dissolved.

## Tenant Isolation

- `TenantId` required for tenant-owned data
- tenant-scoped reads/writes by default
- explicit elevation path for cross-tenant operations

## Webhook and Payment Security

- Verify signatures before state changes
- Idempotent webhook handling
- Reconciliation for uncertain states

## Secret Management

- no secrets in source code
- environment/secret store managed configuration
- key rotation policy

## Audit Requirements

- append-only audit trails
- actor, action, tenant, before/after, correlation id
- controlled access by role and scope

## Rate Limiting and Cloudflare

- protect auth, booking, payment, webhook routes
- WAF + bot protection + TLS strict mode

### No zone feature may inject inline script (DEC-076, #3626)

Our CSP carries `script-src 'self'` with **no `'unsafe-inline'` and no nonce**, and every FlowOS script
is an external file under `/js/`. So any Cloudflare zone feature that works by injecting an inline
`<script>` into the served page is **blocked by the browser** — it does not degrade, it does not run,
and it leaves a CSP violation on every page for every visitor.

That combination is worse than not having the feature, in two ways that are easy to miss:

- **The control is believed to be on and is not.** JS Detections was enabled and had never executed.
- **It disarms a verification signal.** A "zero CSP violations" assertion — the shape the `/verify`
  skill's worked example relies on so a stray client call fails loudly instead of quietly succeeding —
  reads 1 on every Cloudflare-fronted page regardless of what is under test. Whoever writes such a
  check next either hand-filters `/cdn-cgi/` or, more likely, accepts 1 as the baseline and stops
  counting.

**JS Detections is therefore off** (DEC-076). Before enabling any other zone feature, ask whether it
injects inline script; if it does, it needs a CSP decision *first*, not afterwards.

Verifying that the edge is clean has one trap worth stating, because it was hit while investigating
#3626: **a scripted fetch from the VPS gets a 403 challenge page, not our page.** Grepping that body
finds `challenge-platform` and concludes the injection is live, when what was actually measured is
Cloudflare's own interstitial. Always carry a positive control — `blazor.web.js` must appear in the
same fetch — and treat its absence as "this response is not our page", not as evidence about the app.

**That 403 is a property of the VPS, not of the method.** From a dev host the same fetch returns 200
and the control passes, so the edge *is* verifiable — the first version of this note generalised one
host's result into a limitation and very nearly left the fix with no acceptance criterion at all:

```bash
B=$(curl -s -m 20 -A "Mozilla/5.0 (X11; Linux x86_64) Chrome/151.0.0.0" https://staging.mykhalchenko.org/)
printf "%s" "$B" | grep -c blazor.web.js      # must stay 1 — the control
printf "%s" "$B" | grep -c challenge-platform # 1 = JS Detections is injected; 0 = clean
```

Both numbers are the reading. `0` on the second line with `0` on the first is a request that never
reached the app, and passes for the wrong reason.

## Attack Surfaces

- auth endpoints
- webhooks
- admin operations
- integration credentials

## Trust Boundaries

- public edge (Cloudflare)
- application boundary
- data boundary (PostgreSQL)
- external integration boundary

## Security-Sensitive Operations

- role changes
- payment/refund transitions
- integration configuration changes
- tenant suspension/activation
