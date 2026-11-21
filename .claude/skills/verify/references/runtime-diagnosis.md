# Runtime diagnosis — logs, traces, metrics

Moved verbatim out of `SKILL.md` by FlowOS#4713 — the skill exceeded the 5,000-token
re-attach budget, so this material was silently dropped at the first compaction. Read it from
here when the router points you at it.

## Runtime diagnosis — logs, traces, metrics (a screenshot is not a diagnosis)

A screenshot shows what a surface *looks like*; it cannot show a query that threw server-side, a
`42P01` on a table that was never migrated, or a booking that committed under the wrong id. Those
live in the running app's telemetry. Two paths, in order of how fast they answer:

> **`ssh flowos` is STAGING, and nothing in the command says so (flowos-ops#1234).** It resolves to
> `$FLOWOS_STAGING_HOST` — the address is not written down in this repo (`AGENTS.md` → *Internal
> identifiers*); it is recorded in flowos-ops `docs/runbooks/`, and the alias resolves it for you
> without your ever needing to read it — on every agent host. **Production is a different
> machine**, live and public at `https://flowos.in.ua` since 2026-08-17. So a prod question answered
> with the command below is answered about staging, and the answer looks perfectly healthy.
>
> **Whether prod is shell-reachable depends on which host you are on — measure it, do not read it
> here.** `ssh -G flowos-prod` needs no network and answers "no" honestly: an unconfigured alias comes
> back as `hostname flowos-prod`, the alias echoed at you. On 2026-08-18 it resolved to a real address
> with a key on zenbook and answered first try; on flowos-dev-host only `flowos` and `github.com`
> exist. The prod address is in neither repo (`<ProdVpsHost>`).
>
> Where the path does exist, what stops you is the rule, not the absence: read prod through path 3 or
> ask the operator, and never run anything against it that `AGENTS.md` → *Production* forbids.

> A payment complaint («charged, nothing happened», «refund never came») has its own recipe — key, environment, the three kinds of line and how to read their order: `docs/process/tracing-a-payment.md`.

**1. Container logs — STAGING (the fast path — this is how the Telegram-bot outage was found, #2935).** The app
logs structured Serilog JSON, and every request/circuit line carries `CorrelationId` + `TenantId`.
On the staging VPS:

```bash
ssh flowos 'podman logs --since 1h flowos_web_1 2>&1 | grep -iE "error|exception|42P0|<keyword>"'
# a Telegram webhook that crashes, a scope-race (ADR-0014), a failed DbCommand — all surface here,
# with the SQL and the CorrelationId, when a screenshot shows only "empty cell / nothing happened".
```

> **In an agent session this `ssh` needs a grant for the session** (flowos-ops#2993; the `grant-check` hook,
> `.claude/rules/hooks.md`). Without one the call is refused with `ssh:staging needs a live grant`. Ask with
> `flowos grant request ssh:staging 60 --reason "<why>"` — the owner gets a card with Approve / Deny and his click
> grants it (flowos-ops#3045; a signed phrase pasted into the chat is only the fallback). A grant lasts at most
> 60 minutes for staging, 15 for prod, and never covers prod secrets. `ssh -G <alias>` needs none. `flowos grant check ssh:staging` says whether
> this session holds one (exit 0) or not (exit 1).

`podman logs flowos_web_1` output is large — always `grep`/`--since`-scope it, and delegate a wide
sweep to a subagent so only the matching lines return to the main context. Confirm which image the
container runs before trusting a fix is live: `podman ps --format '{{.Names}} {{.Image}}'` (the tag
is the git sha).

**2. The .NET Aspire dashboard (traces + metrics + logs, for a human).** Staging runs
`flowos_aspire-dashboard_1` (compose.staging.yaml, #2099): the app exports **traces/metrics** via the
OTel OTLP exporter and **logs** via a Serilog OTLP sink (both to `aspire-dashboard:18889`; kept in
sync by hand — there is no single shared logs pipeline, #2119). The dashboard UI is on `:18888`
(localhost-only, `BrowserToken` auth), fronted by the Cloudflare Tunnel **flowos-dashboard**
hostname — ask the operator for the URL + browser token (they are in the SOPS/VPS `.env`, not in the
repo). Use it to read a trace end-to-end (e.g. confirm a resolver's decision at runtime) or a metric
counter (e.g. `flowos_telegram_miniapp_auth_total`). It is **staging-only** — and so is path 1, so
neither answers a prod question; use path 3.

**3. Production telemetry — Grafana, not a shell.** Prod runs its own stack in its own compose project
(Prometheus + Loki + Tempo + Alloy behind an OTel collector, flowos-ops#1154/#1174), and the OTLP
endpoint carries all three signals as of #4144. It is served at **`https://grafana.flowos.in.ua`,
behind Cloudflare Access** — it renders real tenant data, so an anonymous request is redirected to the
Access login rather than served. Ask the operator for access; there is no agent-side shell path to
prod. Operating detail lives in flowos-ops `docs/runbooks/prod-observability.md`, promotion and
rollback in `docs/runbooks/production-promotion.md`. Prod's container names are recorded there and
**differ between those two runbooks** — resolve the name against the host you are on, never from memory.

**When to reach for this over a screenshot:** an "empty" feed cell, a booking that "didn't appear", a
button that "did nothing", a payment step that "didn't show" — anything where the DOM looks fine but
the *effect* is wrong. The DB (`podman exec flowos_db_1 psql …`) tells you the persisted state; the
logs tell you *why* the request produced it. Check the effect and the log, never just the pixels.

> **That `psql` is a SHARED LIVE database — read it, do not write it.** It is staging's, not a scratch
> copy: a peer's verification run, a scheduled E2E sweep and the demo stand all read the same rows, so
> an `UPDATE`/`DELETE`/`TRUNCATE` issued "just to test something" silently invalidates someone else's
> measurement and cannot be undone from here. Diagnose with `SELECT`; change state through the app's
> own action (which is what the Definition of Done asks for anyway) or through a seeded fixture. On
> **prod** the question does not arise, because there is no agent-side path to that database — and if
> one is ever handed to you, it holds real tenant data and the rules in `AGENTS.md` → *Production*
> apply before anything else.

