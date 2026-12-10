# `pro/` — Commercial (Pro) directory

This directory holds FlowOS **Pro/commercial** code. It is the license boundary of the
open-core model defined in
[`docs/architecture/domain/open-core-boundary-blueprint.md`](../docs/architecture/domain/open-core-boundary-blueprint.md)
(TRC-OPEN-CORE-BOUNDARY-001).

## The boundary (summary — the blueprint governs)

- The **kernel** (`src/**`) is **Apache 2.0**, open forever (Constitution II.5). It builds
  and runs **without this directory** — the free tier is permanent and whole.
- **This directory** is under a **separate commercial license** ([`LICENSE`](./LICENSE)).
  The license boundary runs by **directory**, not by repository or by feature flag.
- The line between free and Pro is **functional + capacity** (licensing §18), not modular:
  the *manual* right to gather/present/keep-a-base/run-a-session is free (kernel, for
  practitioners and hosts); **automation of organizing** and **capacity beyond a base**
  are Pro and live here.

## Two guards on the same line

The boundary is a **directory**, which means a file changes license by being moved — an operation with
no compiler error and no failing test. Two guards make that observable, and they cover different halves:

- **References** — kernel must never reference `pro/` (the hard rule below,
  `ArchitectureComplianceTests.Kernel_DoesNotReference_Pro`, #1306).
- **License** — every authored source file here carries `SPDX-License-Identifier: LicenseRef-FlowOS-Pro`
  on its first line (the kernel's files say `Apache-2.0`), and
  `LicenseHeaderBoundaryGuardTests` asserts that a file's identifier equals the license of the directory
  it sits in (DEC-083, #4181). A file moved across this line therefore contradicts itself and fails the
  build until the change of license is stated in the diff. Apply with
  `pwsh ./scripts/tooling/license-headers.ps1`; a mismatch is never resolved by rewriting the identifier
  — the mismatch is the finding.

## The one hard rule

**Kernel code (`src/**`) must never reference `pro/**`.** `pro/ → kernel` is allowed (Pro
extends the kernel); `kernel → pro/` is forbidden and enforced by the kernel-isolation
architecture test (`ArchitectureComplianceTests.Kernel_DoesNotReference_Pro`). This keeps
the kernel independently runnable and preserves the migration path to separate Pro repos.

Pro code extends the kernel only through the kernel's published seams — domain events,
application command/query contracts, and the capability catalog's extension points — the
same contract model the modular monolith already uses between modules.

## Status

Scaffold (#1306). Pro capability slices are added under this directory as they are built.
The license terms are set (#12542, 2026-12-10; a lawyer's review follows later): source available —
anyone may read the code and run it for development, testing and evaluation; production use only
under a paid subscription; no rights to the FlowOS marks. Still open, as owner decisions tracked in the blueprint §7 and
the CLA node (#1308): this directory's exact contents and the base-capacity thresholds.
