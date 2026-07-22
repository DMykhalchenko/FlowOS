# /_archive — retired, superseded, and draft docs (out of the `docs/` tree)

**What this is.** Historical and non-authoritative documents relocated out of
`docs/` so they stop polluting the documentation maps and the generated
context-index. Nothing here is authoritative. Nothing here is deleted — it is
preserved for provenance and history.

**Why it moved (2026-07-22, FlowOS#3247 / epic #3246, Track 1 of the
docs-findability initiative — flowos-ops#808).** The audit found 57
`_archive`/`_drafts` files living *inside* `docs/` (21% of the tree). Because the
doc maps and the generated context-index glob `docs/**`, every one of them
competed for attention with the live, authoritative docs. Moving them to a
single repo-root `/_archive` removes them from those maps in one step while
keeping them in the working tree.

## Layout (mirrors the pre-move locations)

| Here | Was |
|------|-----|
| `general/`    | `docs/_archive/` — non-product historical docs (milestones, bootstrap, handoffs) |
| `product/`    | `docs/product/_archive/` — superseded product resolution logs, personas, market thesis |
| `ui/`         | `docs/ui/_archive/` — declined/superseded UI specs and catalogs |
| `ui-drafts/`  | `docs/ui/_drafts/` — time-boxed briefs, audits, speculative P3 specs |

## Rules

- **Do not** cite anything here as a current source of truth. Live sources live
  under `docs/`.
- **Do not** add new documents here. New authoritative docs go under `docs/`;
  a doc that becomes obsolete is moved here (with a reason) rather than deleted.
- A document here may still hold the *decision history* behind a live doc — a
  live doc that depends on that history links to the specific file here.
