# Delivery and iteration planning

Moved out of `SKILL.md` by FlowOS#4713: the skill was 150% of the 5,000-token
re-attach budget, so this material was silently dropped at the first compaction.

## Delivery and iteration planning — when to use

Use delivery and iteration commands when reasoning about scope, capacity, or planning — not as part of the implementation lifecycle gates. Typical workflows:

- **Before starting a new iteration:** run `flowos sync`, then `flowos plan create --milestone <name>` to generate a ranked candidate slice.
- **To pick the next issue to work on:** `flowos plan next [--slice <name>]` reads the local store (after `flowos sync`).
- **Release readiness:** run `flowos drift --milestone <name>` before closing a milestone. (The old committed `docs/reports/release-readiness.md` was a frozen M0 snapshot, never daemon-maintained — removed in FlowOS#3247.)
- **Capacity units:** size points (XS=1 S=2 M=3 L=5 XL=8). Missing size defaults to M=3 with a warning.

---

