# Starting the dev server

Moved out of SKILL.md (#10046) — the commands and the reasons are unchanged.


**For screenshots and UI verification, use `dotnet run` directly (below)** — fast iteration, hot rebuild, no image build, port **5000**. For a production-like container run instead (rare — only when you specifically need the packaged image), `flowos deploy web` builds/pulls the web image and recreates the container locally (**admin-gated**: on a non-admin CLI the `deploy` verb is absent entirely rather than hidden, so `flowos deploy --help` describes nothing — since flowos-ops#1241 it says so and exits non-zero instead of printing the root help at exit 0; see `flowos-tooling`). For remote staging/prod deploys, see the `flowos-deploy` skill's `podman build`/`podman-compose` commands — it lives in the `flowos-ops` repo (moved by flowos-ops#909) and cannot be invoked from a FlowOS session; read it from a `flowos-ops` checkout instead.

**Postgres must be up first** — the app applies migrations on startup and crashes (HTTP 000 / 500) without it:

```bash
podman start flowos_db_1                      # local dev DB (Host=localhost;Port=5432)
podman exec flowos_db_1 pg_isready -U flowos  # → accepting connections
```

Always set `ASPNETCORE_ENVIRONMENT=Development` — without it the app tries to write DataProtection keys to `/var/flowos` (no permission) and returns 500 on every request.

```bash
# 0) CLEAR :5000 BY THE PORT'S OWNER PID. `pkill -f FlowOS.Web.dll` is NOT enough — it exits 144
#    without killing, the follow-up `dotnet run` then silently fails to bind, and the OLD server keeps
#    serving (flowos-ops#686). Kill what actually holds the port, then assert the port is free.
PID=$(ss -ltnp | grep ':5000 ' | grep -oP 'pid=\K[0-9]+' | head -1)
[ -n "$PID" ] && kill -9 "$PID"
sleep 1; ss -ltnp | grep -q ':5000 ' && echo ":5000 STILL HELD — do not screenshot"
# 1) BUILD FIRST — a cold build takes ~2 min on this host, and .NET's terminal-logger writes
#    NOTHING to a redirected (non-TTY) stream while it runs. Skip this and background a bare
#    `dotnet run` and the log stays empty + the port stays unbound for the WHOLE build; a poll
#    shorter than the build gives up, the orphan is later signal-killed, and .NET exits 144 —
#    which reads as a crash, not "the build wasn't finished yet" (#2794).
dotnet build src/Web/FlowOS.Web/FlowOS.Web.csproj          # ~2 min cold, seconds warm; watch it finish
# 2) run with --no-build so it binds in SECONDS; backgrounded for same-session screenshotting:
ASPNETCORE_ENVIRONMENT=Development ASPNETCORE_URLS="http://0.0.0.0:5000" \
  dotnet run --no-build --project src/Web/FlowOS.Web/FlowOS.Web.csproj > .tmp/devserver.log 2>&1 &
# 3) poll the PORT until it answers (migrations run on startup, so 200 also confirms the DB):
curl -s --retry 40 --retry-delay 2 --retry-connrefused -o /dev/null -w "%{http_code}" http://<LAN-IP>:5000/   # → 200
```

> **Why build-first (#2794).** With a bare `dotnet run`, step 3's ~80 s retry window is *shorter than the
> ~2 min cold build*, so it times out before the server ever binds — the classic "dev server won't start
> / exit-144, empty log" symptom (a backgrounded orphan that never became a server, then signal-killed).
> Building first collapses the run to a few seconds so the poll always wins. If you must skip the separate
> build, size the poll for a cold build (`--retry 90`) and expect a silent, empty log until it finishes.

The dev server reads `appsettings.Development.json` which overrides `DataProtection.KeyPath` to `.flowos/dp-keys` (relative, writable).


## The staging flags, and a local stand — `staging-flags.js` (#10121)

The local server starts with every `Release.*` flag OFF; staging runs `appsettings.Staging.json` → `Release` (24 flags
on, `Account.TelegramSignIn` is explicitly off). A measurement on the flag-off path is a measurement of a screen
staging does not show (#10083: a false defect; «no rail» at 1440: a wrong conclusion). Start the server with them, and
prove it on the process, not on the shell that launched it:

```bash
env $(node .claude/skills/verify/scripts/staging-flags.js) dotnet run --no-build --project src/Web/FlowOS.Web/FlowOS.Web.csproj
node .claude/skills/verify/scripts/staging-flags.js --check <pid>     # 24/24 staging Release flags are set on pid …  (exit 1 otherwise)
```

`--stand` adds `VerificationStand__Enabled` and a throwaway secret kept in `~/.flowos/stand-secret-local` (mode 600), so
`scripts/tooling/stand-session.ps1` can sign in as a seeded account with no password typed and no lockout after three
wrong ones: `FLOWOS_SEED_PROFILE=demo env $(…staging-flags.js) $(…staging-flags.js --stand) dotnet run …`, then
`pwsh scripts/tooling/stand-session.ps1 -BaseUrl http://localhost:5000 -Email <account>`
and hand the printed `--cookie=` to `cdpshot.js`. The script reads `~/.flowos/stand-secret-local` itself — never `cat` it into
`FLOWOS_STAND_SECRET`, `secret-guard` refuses that (flowos-ops#3218). The `vstand.*` accounts exist only under
`FLOWOS_SEED_PROFILE=demo` (or `reference`); on a fresh database without it the sign-in answers HTTP 404 (flowos-ops#3219). The accounts are in the generated table of `references/credentials.md`
(`node scripts/accounts.js --write` rebuilds it, `--check` fails when it is stale).

## The browser container and the table row

`node scripts/chrome-up.js [--force]` probes the container (the CDP port answers, a page evaluates, a screenshot of a page
that draws a red field and text is not one colour) and restarts it when any step fails. Since #10121 a capture that
decodes to ONE colour makes `_harness.js` throw instead of writing a white file (`FLOWOS_ALLOW_BLANK=1` keeps it); a
page that scrolls inside the app shell (every signed-in route at 1440) is captured as one screen by `fullShot` — its
`scrollHeight` is the window's, and only a document-scrolling page (the public landing, 7346 px) is stitched. A
viewport taller than about 2000 px fails with `-32000` in this container: say so, do not retry it.

`node scripts/table-set.js '<route>' --checker=Name --state='…' --note='…' [--apply]` changes ONE row of the #8226
table (dry run by default; the guard re-reads `updated_at` and refuses on a change; `--list` prints rows).
