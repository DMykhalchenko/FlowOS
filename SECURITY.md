# Security Policy

**English** · [Українська](SECURITY.uk.md) — the English text governs; the Ukrainian one is a translation.

## Reporting a Vulnerability

**Do not open a public GitHub issue for a security vulnerability.**

Report it privately via [GitHub Security Advisories](https://github.com/DMykhalchenko/FlowOS/security/advisories/new)
for this repository, or by email to the maintainer listed in
[`.github/CODEOWNERS`](.github/CODEOWNERS). Ukrainian or English, either is fine.

Include:

- A description of the vulnerability and its potential impact
- Steps to reproduce, or a proof-of-concept if available
- The affected component/module (`src/Modules/<Name>`, `src/BuildingBlocks`,
  `src/Web`, etc.)

You should expect an initial acknowledgement within a few business days. We'll
follow up with an assessment and, where applicable, a remediation timeline before
any public disclosure.

## Supported Versions

FlowOS does not yet have tagged releases with a formal support window — the
`main` branch is the actively maintained line. Report vulnerabilities against
`main` unless otherwise noted.

## Scope

This policy covers the FlowOS application (`src/`) and its infrastructure
configuration (`compose*.yaml`, `Containerfile`) as committed to this
repository. It does not cover third-party dependencies — report those directly
to the upstream project, though we'd appreciate a heads-up if it affects FlowOS.
