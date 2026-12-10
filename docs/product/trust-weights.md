# Trust weights — the values production uses

**English** · [Українська](trust-weights.uk.md) — the Ukrainian text explains each weight in plain words.

Trace ID: TRC-PROD-TRUST-WEIGHTS-001

Article III-B.1 of the [Product Constitution](product-constitution.md) requires that every act weight is
published in a versioned, auditable configuration. This page is that publication: where the values live, that
production reads exactly them, what each one means, and how the file has changed.

## The file and how production reads it

The values live in one file: [`config/trust/weights.neutral-v1.json`](../../config/trust/weights.neutral-v1.json).

- **Loaded at startup, nothing else.** `PractitionerInfrastructureExtensions` reads
  `config/trust/weights.neutral-v1.json` from the application's own folder and refuses to start without it. There is
  no database table, environment variable or admin screen that overrides a value.
- **Shipped in the image.** `src/Web/FlowOS.Web/FlowOS.Web.csproj` copies the file into the published output, and
  the `Containerfile` copies `config/` into the build. `TrustWeightConfigPackagingGuardTests` fails the build if
  either link breaks.
- **Production, checked 2026-12-10.** Production runs commit `f76017a5ce0c`, promoted 2026-12-10 13:03 UTC
  (`flowos release history --stand prod`). At that commit the file is git blob `ebec7913b75f`: identical to `main`,
  and unchanged since 2026-08-13. The loader and the `COPY config/` line are present at that commit too.
  Limit: this is proved from the release record and the build inputs, not by reading the file inside the running
  container.

## The weights (neutral-v1)

`multiplier` is `1.0`: during the pre-community phase no act is scaled (DEC-027).

| Act (`baseDelta` key) | Value | What it records | Emitted by the product today |
|---|---|---|---|
| `AttendanceConfirmed` | +1 | A participant's attendance at a class is confirmed: the host closes the class, or the participant confirms it afterwards. One entry for the teacher or the space. | Yes |
| `PorukaGranted` | +1 | A studio vouches for a teacher it works with (Порука). The entry is on the studio's ledger. | Yes |
| `KnowledgeStrengthened` | +1 | After a class, a student says the teacher strengthened their trust in the teacher's knowledge. | Yes |
| `KnowledgeWeakened` | −1 | After a class, a student says it weakened that trust. | Yes |
| `SpaceStrengthened` | +1 | After a class, a student says the space strengthened their trust. | Yes |
| `SpaceWeakened` | −1 | After a class, a student says it weakened that trust. | Yes |
| `BookingMadeOnTime` | +1 | Planned: a student books and keeps the booking on time; credits the student. | No — priced, not emitted |
| `SessionCompleted` | +1 | Planned: a teacher delivers the session; credits the teacher. | No — priced, not emitted; only the demo seed writes it, and seeding is off in production |
| `ReviewLeftForSession` | +1 | Planned: a student leaves a review of a session. | No — priced, not emitted |
| `CancellationWithSufficientNotice` | +1 | Planned: a cancellation made with the notice the class asks for. | No — priced, not emitted |
| `SubstitutionHandledWithNotice` | +1 | Planned: a studio arranges a replacement teacher with notice. | No — priced, not emitted |
| `ModulePublished` | +1 | Planned: a developer publishes a module. | No — priced, not emitted |
| `ModuleInstalled` | +1 | Planned: a space installs a module. | No — priced, not emitted |
| `ModuleDeprecatedWithNotice` | +1 | Planned: a developer retires a module with notice. | No — priced, not emitted |

«Planned» rows describe the act as the design documents define it (`docs/architecture/domain/domain-scenarios-blueprint.md`); nothing records them yet.

Three more act types exist in the code and have **no value**: `LateCancellation`, `NoShow` and
`ModuleAbandonedWithoutNotice`. The code refuses them outright during the pre-community phase (DEC-053), so adding
a value to the file would not switch them on. An act with no value is withheld, never guessed
(`trust.weight_not_configured_for_act`).

Why the strengthened/weakened pairs are ±1: equal size with opposite sign is the absence of a value judgment, which
is what «neutral» means here (DEC-078). Any other ratio would say that breaking trust weighs differently from
keeping it, and that is the community's call (III-B.2).

## Version and changelog

| Date | Change | Commit |
|---|---|---|
| 2026-06-14 | File created: ten acts at +1, `multiplier` 1.0 (DEC-030 A). | `0d863c103` (#1124) |
| 2026-07-14 | Added `KnowledgeStrengthened` and `SpaceStrengthened` at +1, when student reflections were wired to the ledger. | `b569bd96d` (#2744) |
| 2026-08-13 | Added `KnowledgeWeakened` and `SpaceWeakened` at −1 (DEC-078). | `8a8db61aa` (#4032) |

`weightVersion` stayed `neutral-v1` through all three changes, so the name alone does not tell these states apart;
the table and the commits do. `TrustWeightsPublishedGuardTests` fails the build when a key or value in the file is
missing from this page or its Ukrainian twin, so the file cannot change without this publication changing with it.

## What III-B.4 promised, and what happened

III-B.4 says that before a community exists, the founding team proposes initial values openly and publishes them
for community review before activation. That did not happen in that order. The file entered this repository on
2026-06-14, while the repository was private, and production went live on 2026-08-17 with these values. No
community could review them before they were active. This page is the first open publication. It is written to
say so plainly, not to imply the review took place.

All values are neutral: every recorded act counts the same, and the multiplier is 1.0. Changing any of them is
governed by III-B.2.
