---
paths:
  - ".github/workflows/**"
  - "dev.ps1"
  - "compose*.yaml"
  - "scripts/security/**"
---

# Learned gotchas — scheduled workflows and the self-contained stack on a runner

Trace ID: TRC-PROC-LEARNED-RULES-001

Scoped to the workflows, `dev.ps1` and the compose files: loaded when one is opened. Same entry contract as `learned-gotchas.md` (symptom, cause with the check that proves it, date · who; no host, address or token). Context: `e2e.yml` and `dast.yml` bring `compose.yaml` + `compose.e2e.yaml` up on a GitHub runner (#11439).

## Entries

### A workflow can be dispatched only from `main`, so its first real run is the measurement — and the run's log is the instrument
- **Symptom:** four dispatches of `e2e.yml` on 25.11 each failed for a different reason, each only visible in the run: the image build, the redirect loop, a silent hang.
- **Cause / check:** `gh workflow run <file> --ref main` needs the file on `main`; nothing local reproduces a runner (docker, no podman, a non-root container user). Write what the run needs to explain itself BEFORE it goes down: `dev.ps1` writes the web log to `artifacts/e2e-web.log` before `compose down`, the workflow uploads it `if: always()`. Read a cancelled run too: `gh run view <id> --log` is partial but kept; sort the lines by time and look for the last result line before a silence.
- 2026-11-25 · Brushka

### Docker reads `.dockerignore`, not `.containerignore`: the host's `obj/` lands in the image and `dotnet publish --no-restore` fails with NETSDK1047
- **Symptom:** the image build of `compose.yaml` failed on the runner only («Assets file … does not have a target for linux-x64»); it built on podman.
- **Cause / check:** `COPY . .` pulled the host's `bin/` and `obj/` (left by an earlier `dev.ps1 build`) over the restore done in the image. `dev.ps1` now copies `.containerignore` to a git-ignored `.dockerignore` before `docker compose up`; `ls -a | grep ignore` on the runner shows which file exists.
- 2026-11-25 · Brushka

### A Development-environment container cannot write the DataProtection keys: every antiforgery token throws and each page redirects to itself
- **Symptom:** 90 of 91 E2E tests failed in 17 s with `net::ERR_TOO_MANY_REDIRECTS` on every page; a bare `dotnet run` was fine.
- **Cause / check:** `appsettings.Development.json` points the keys at the relative `.flowos/dp-keys`, under `/app`, which the non-root user cannot write (`UnauthorizedAccessException: '/app/.flowos' is denied` in the web log). `compose.e2e.yaml` sets `DataProtection__KeyPath: /tmp/flowos-dp-keys`. Read the container's own log for the first exception, not the browser's error.
- 2026-11-25 · Brushka

### A suite that "hangs" is silent, not slow: find the last result line, and give the host a hang timeout
- **Symptom:** the owner cancelled two E2E runs by hand after 27 and 15 minutes; the second had printed nothing for six minutes after its ninth failure.
- **Cause / check:** each Playwright failure waits 15 s and prints, so slowness shows as a steady trickle; one test that never returns shows as silence. `dotnet test --blame-hang-timeout 5m` kills the host and writes a dump that names the test. A run cancelled before the timeout loses that name: say «do not cancel, it ends itself in five minutes».
- 2026-11-25 · Brushka
