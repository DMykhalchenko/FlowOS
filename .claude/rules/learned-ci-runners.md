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

### A Development-environment container cannot write ANY relative `.flowos/…` root: the keys, then the media store
- **Symptom:** (1) 90 of 91 E2E tests failed in 17 s with `net::ERR_TOO_MANY_REDIRECTS` (the DataProtection keys); (2) after that fix, every `/admin/*` page landed on the disciplines gate: eight demo seed scenarios threw at the first photo they saved and `SeedRunner` went on silently.
- **Cause / check:** `appsettings.Development.json` puts FOUR roots under a relative `.flowos/…` in `/app`, which the non-root user cannot write (`UnauthorizedAccessException: '/app/.flowos' is denied`): `DataProtection:KeyPath`, `Media:Filesystem:RootPath`, `Privacy:Export:Filesystem:RootPath`, `Signing:Artifacts:Filesystem:RootPath`. `compose.e2e.yaml` sends all four to `/tmp` (#11439, #11474). A new relative root there needs the same line. Read `artifacts/e2e-results/seed-failures.txt` (#11470) and the container's first exception, not the browser's error.
- 2026-11-25 · Brushka

### A suite that "hangs" is silent, not slow: find the last result line, and give the host a hang timeout
- **Symptom:** the owner cancelled two E2E runs by hand after 27 and 15 minutes; the second had printed nothing for six minutes after its ninth failure.
- **Cause / check:** each Playwright failure waits 15 s and prints, so slowness shows as a steady trickle; one test that never returns shows as silence. `dotnet test --blame-hang-timeout 5m` kills the host and writes a dump that names the test. A run cancelled before the timeout loses that name: say «do not cancel, it ends itself in five minutes».
- 2026-11-25 · Brushka
