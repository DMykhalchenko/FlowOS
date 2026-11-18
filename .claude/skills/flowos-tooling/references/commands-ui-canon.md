# flowos CLI reference — UI canon

Moved **verbatim** out of `SKILL.md` → *Primary CLI* (FlowOS#10807): the skill had grown to 25.5 KB, past the ~5k-token budget Claude Code re-attaches after a compaction, so the tail of it was silently lost (`compact-skill-guard`, #4713). The headings below are unchanged; `--help` still wins over this file.

### UI canon (`docs/ui` ↔ `src/Web`)

Three commands, and they answer three different questions — using the wrong one is how FlowOS#3299 got to a studio owner on staging:

| Purpose | Command |
|---------|---------|
| Resolve a component/route to its canon (spec, mockup, §, эталон) | `flowos canon <Component\|/route>` |
| **Drift** — did this *change* touch the canon that describes it? | `flowos ui canon-check --staged` (or explicit paths) · `--strict` to fail |
| **Staleness** — is a spec's *Discrepancies* claim older than the page it describes? | `flowos ui canon-freshness` (exit 2 on findings) |
| **Non-conformance** — does *already-shipped* code contradict what its canon says? | `flowos ui canon-audit` · `--all` · `--rule <id>` · `--strict` |

**`canon-audit` (flowos-ops#841) is the one that needs no diff.** `canon-check` is blind by construction to a divergence nobody is currently editing: FlowOS#3299 shipped a feed ring inside the master pane — which collapses to a fixed 340px when a detail opens — while `docs/ui/pages/me/feed/spec.md` said in plain words *"the ring stays full-width above the split … never squeezed to fit beside the pane"*. Both files sat untouched, so every gate passed and the divergence was found by a human looking at the running app.

It checks only canon sentences a deterministic rule can actually settle, classifies each `conform` / `diverge` / `needs-review`, and quotes the canon sentence with the file+line on both sides:

- `layout.above-split` — a spec asserting something is *full-width above the split* (either phrasing the live specs use) must not render that element inside a `<Master>` fragment. Follows one level into a shell component (`SettingsShell`), because checking only the page would clear the shell without ever looking at the ring it holds.
- `layout.breakpoint` — a spec naming a wide breakpoint (`≥880px`) must have CSS that switches there. A surface with **no** breakpoint of its own has delegated the law to a primitive, which is conformant, not wrong — that is `needs-review`, never a failure.

Which components count as **rings** is not a list this tool keeps: it is derived from each component spec's own `**Canon**`/`**Vocabulary**` header row (§6a, "ring of feeds"), so a new ring is covered the day its spec lands and a retired one stops being checked. The audit prints what it resolved (`rings resolved from component canon: …`) — a subject-resolution you cannot see is one you cannot correct when it silently covers nothing.

Exit 0 by default (report-only), 2 with `--strict` — so it is **schedulable as a non-blocking audit** and safe on demand. It is deliberately *not* in the pre-commit hook: this class of finding is about code nobody is touching, so it belongs in a sweep, not in the path of an unrelated commit.

Prose that needs judgment is out of scope on purpose. A checker that cries wolf gets switched off, and the gap is then worse than before — because everyone believes it is covered.

---

Branch naming: `<prefix>/<slug>-<issue-number>`, prefix = `task|feat|fix|chore|epic` by issue type label. Never call `gh pr create` directly — always `flowos issue finish` / `flowos pr open`.

Config: `$env:APPDATA\flowos-ops\config.json` (Windows) or `~/.config/flowos-ops/config.json`. Override daemon URL per-session with `$env:FLOWOS_DAEMON_URL`.

---
