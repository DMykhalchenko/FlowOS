# OpenSSF Best Practices — answers for the passing level (#12621)

Trace ID: TRC-PROC-QUALITY-001

The [OpenSSF Best Practices](https://www.bestpractices.dev/) badge is a self-assessment that a maintainer fills in
on bestpractices.dev, signed in with GitHub. Scorecard's `CII-Best-Practices` check reads it. This page holds the
answers to the **passing** level, each with the file or setting it rests on, so the form can be filled from here
and re-checked when something below changes. Read on 2026-12-11 against `main`.

Registering the project and submitting the form is the owner's step: it is an account and a public record in the
owner's name. Done on 2026-12-11: [project 18003](https://www.bestpractices.dev/projects/18003), passing; the badge is in
`README.md` and `README.uk.md`. When an answer below changes, edit it there too.

`Met` means the criterion holds today. **Two answers need the owner's own word** (marked **owner**), because they are
about a person, not the repository.

## Basics

| Criterion | Answer | Justification (paste) |
|---|---|---|
| `description_good` | Met | README.md, first section: what FlowOS is and who it is for. |
| `interact` | Met | Issues on GitHub, CONTRIBUTING.md, SECURITY.md. |
| `contribution` | Met | CONTRIBUTING.md: fork, branch, `git commit -s`, pull request against `main`. |
| `contribution_requirements` | Met | CONTRIBUTING.md (prerequisites, build and test, PR template, Definition of Done, code conventions). |
| `floss_license` | Met | Apache-2.0 for the kernel (`LICENSE`); `pro/` carries its own licence, stated per file by SPDX header. |
| `floss_license_osi` | Met | Apache-2.0 is OSI-approved. |
| `license_location` | Met | `LICENSE` at the repository root. |
| `documentation_basics` | Met | README.md, `docs/README.md` (map of the documentation), `docs/architecture/`. |
| `documentation_interface` | Met | The user-facing behaviour is documented in `docs/help/articles/`; the HTTP endpoints are described in `docs/architecture/`. |
| `sites_https` | Met | github.com and https://flowos.in.ua, both HTTPS only. |
| `discussion` | Met | GitHub issues and pull requests: searchable, addressable by URL, open to newcomers. |
| `english` | Met | Documentation and issues in English; README, CONTRIBUTING, SECURITY and CODE_OF_CONDUCT also in Ukrainian. |
| `maintained` | Met | Commits to `main` daily. |

## Change control

| Criterion | Answer | Justification (paste) |
|---|---|---|
| `repo_public` | Met | https://github.com/DMykhalchenko/FlowOS |
| `repo_track` | Met | git. |
| `repo_interim` | Met | Every change lands through a pull request; interim commits are kept. |
| `repo_distributed` | Met | git. |
| `version_unique` | Met | `VERSION` file plus a git tag per release. |
| `version_semver` | Met (SUGGESTED) | Versions are `MAJOR.MINOR.PATCH` (`0.5.0`). |
| `version_tags` | Met (SUGGESTED) | Releases are tagged (`v0.5.0`, …). |
| `release_notes` | Met | GitHub Releases carry notes per release; `docs/process/project-management/changelog.md`. |
| `release_notes_vulns` | N/A | No release has yet fixed a publicly known vulnerability. |

## Reporting

| Criterion | Answer | Justification (paste) |
|---|---|---|
| `report_process` | Met | GitHub issues (templates in `.github/ISSUE_TEMPLATE`). |
| `report_tracker` | Met (SUGGESTED) | GitHub issues. |
| `report_responses` | Met | Issues are triaged by the maintainers; most get an answer within days. |
| `enhancement_responses` | Met | Same tracker, same triage. |
| `report_archive` | Met | GitHub issues are public and kept. |
| `vulnerability_report_process` | Met | SECURITY.md. |
| `vulnerability_report_private` | Met | GitHub private vulnerability reporting is on; SECURITY.md links it. |
| `vulnerability_report_response` | Met | SECURITY.md promises an acknowledgement within a few business days (the criterion asks for 14 days). |

## Quality

| Criterion | Answer | Justification (paste) |
|---|---|---|
| `build` | Met | `./dev.ps1 fast` / `dotnet build FlowOS.sln` (CONTRIBUTING.md → Build and test). |
| `build_common_tools` | Met (SUGGESTED) | .NET SDK, PowerShell, npm, pip. |
| `build_floss_tools` | Met (SUGGESTED) | All of the above are FLOSS. |
| `test` | Met | xUnit suites under `tests/`; `./dev.ps1 test`, documented in CONTRIBUTING.md. |
| `test_invocation` | Met (SUGGESTED) | `dotnet test FlowOS.sln`. |
| `test_most` | Met (SUGGESTED) | Line coverage reported per run (Codecov, `docs/process/quality-gates.md`). |
| `test_continuous_integration` | Met (SUGGESTED) | `.github/workflows/ci.yml` on every pull request and push to `main`. |
| `test_policy` | Met | CONTRIBUTING.md → Pull requests: relevant tests are added or updated and run; `AGENTS.md` → Testing: every new domain behaviour has a unit test before the PR opens. |
| `tests_are_added` | Met | Recent pull requests add tests with their change (the PR template asks which ran). |
| `tests_documented_added` | Met (SUGGESTED) | CONTRIBUTING.md → Pull requests, Definition of Done. |
| `warnings` | Met | Roslyn analyzers, stylelint, eslint, ruff, shellcheck, markdownlint, yamllint, PSScriptAnalyzer in `ci`. |
| `warnings_fixed` | Met | `ci` builds with warnings as errors (`-p:FlowOsStrictWarnings=true`). |
| `warnings_strict` | Met (SUGGESTED) | Same. |

## Security

| Criterion | Answer | Justification (paste) |
|---|---|---|
| `know_secure_design` | **owner** | A question about the maintainer's own knowledge; answer it yourself. |
| `know_common_errors` | **owner** | Same. |
| `crypto_published` | Met | Only standard algorithms: TLS, ASP.NET Core Data Protection, ASP.NET Core Identity password hashing (PBKDF2). |
| `crypto_call` | Met | No cryptography implemented here; platform libraries are called. |
| `crypto_floss` | Met | .NET is FLOSS. |
| `crypto_keylength` | Met | Platform defaults (Data Protection AES-256-CBC + HMACSHA256). |
| `crypto_working` | Met | No broken algorithms in security use. |
| `crypto_weaknesses` | Met (SUGGESTED) | Same. |
| `crypto_pfs` | Met (SUGGESTED) | TLS terminates at Cloudflare with forward-secret suites. |
| `crypto_password_storage` | Met | ASP.NET Core Identity stores salted, iterated (PBKDF2) hashes. |
| `crypto_random` | Met | `RandomNumberGenerator` and the platform's token providers for security values. |
| `delivery_mitm` | Met | Code and images are delivered over HTTPS (GitHub, GHCR); the web image carries a signed build provenance attestation (`docs/process/security-scanning.md`). |
| `delivery_unsigned` | Met | No hash is fetched over HTTP. |
| `vulnerabilities_fixed_60_days` | Met | No publicly known vulnerability of medium or higher severity has been open for more than 60 days. |
| `vulnerabilities_critical_fixed` | Met (SUGGESTED) | Same; Dependabot and the dependency review gate watch the packages. |
| `no_leaked_credentials` | Met | gitleaks on every commit and weekly over the whole history (`.github/workflows/history-secrets.yml`). |

## Analysis

| Criterion | Answer | Justification (paste) |
|---|---|---|
| `static_analysis` | Met | GitHub CodeQL (default setup, C#, JS/TS, Python, Actions) on every push and pull request, plus the Roslyn security analyzers in the build. |
| `static_analysis_common_vulnerabilities` | Met (SUGGESTED) | CodeQL's default suite covers the common classes (injection, XSS, open redirect, sensitive data exposure). |
| `static_analysis_fixed` | Met | The first CodeQL triage fixed every real finding (`docs/process/security-scanning.md` → First CodeQL triage). |
| `static_analysis_often` | Met (SUGGESTED) | On every commit. |
| `dynamic_analysis` | Met (SUGGESTED) | DAST against staging (`.github/workflows/dast.yml`), the E2E suite (`e2e.yml`). |
| `dynamic_analysis_unsafe` | N/A (SUGGESTED) | C# is memory-safe. |
| `dynamic_analysis_enable_assertions` | Met (SUGGESTED) | The test suites run Debug builds with assertions. |
| `dynamic_analysis_fixed` | Met | Findings from DAST are filed and fixed (`docs/process/security-scanning.md` → DAST on staging). |
