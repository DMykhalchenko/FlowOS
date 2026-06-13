# Open Core — Resolution: kernel/Pro boundary (GitLab-style mono-repo)

Trace ID: TRC-OPEN-CORE-RES-001
Status: Resolves the structural half of GAP-6 (kernel boundary). Touches licensing
strategy (licensing-and-monetization.md TRC-PRODUCT-LICENSING-001) — update flagged,
not silently edited. Checked against constitution II.5 (kernel permanently open) and
market-thesis (return power; charge for amplification, not rent).
Note: licensing doc exists in TWO copies, same Trace ID — reconcile canonical before editing.

---

## Decision — GitLab-style boundary: one repo, directory-scoped Pro license

The kernel/Pro boundary is drawn **GitLab-style**:
- **One repository.**
- **Kernel = Apache 2.0**, open forever (constitution II.5 — irreversible).
- **Pro/commercial code isolated in a dedicated directory** (GitLab's `ee/` pattern)
  under a **separate commercial license**. The license boundary runs by **directory**,
  not by repository.
- Each file/area knows its license; the boundary is explicit and visible.

This was chosen over the two alternatives, with reasons:

| Option | Verdict |
|---|---|
| (A) All Apache, monetise only by hosting/service | Rejected — owner wants part of the code protected. |
| (B) Open kernel + Pro as **separate codebases/repos** | Deferred, not rejected — the clean end-state, but its engineering cost (stable kernel↔module API, separate builds) is premature before release / before a real fork threat. |
| (C) Source-available Pro (BSL) in one tree | Rejected — ambiguous "visible but forbidden" signal, corrosive for a trust product; mixed licenses in one tree legally murky; doc already rejects BSL complexity. |
| **GitLab-style: one repo, directory boundary, Pro under separate license** | **Accepted** — kernel honestly open (Apache), Pro protected (directory license, not source-available-on-all), no premature two-repo cost, boundary visible and honest. |

## Why this fits FlowOS specifically
- **Constitution II.5:** kernel stays fully open; only code *beyond* the kernel is
  protected. "Part of the code protected" = the Pro directory, never the kernel. The
  "what is in the kernel" line is the act of returning power (market-thesis) and does
  NOT move. Guard against scope-creep: the more is hidden, the less power is returned.
- **Fork threat is hypothetical pre-release:** defending against a hosting-fork *now*
  via BSL (C) solves a problem that does not yet exist, at the cost of an ambiguous
  signal. GitLab-model defers that defense until a fork threat is real.
- **Migration path to (B) preserved:** because FlowOS is *already* a modular monolith
  with strict module boundaries and "no cross-module references," extracting the Pro
  directory into separate codebases later is cheaper here than for GitLab's monolith.
  Start mono-repo with a directory boundary; promote Pro to separate repos IF/WHEN it
  grows and a fork threat materialises.

## Engineering implications (to author)
- Pro directory (name TBD — e.g. `pro/` or `ee/`) with its own LICENSE; build/packaging
  must keep Apache kernel installable and runnable **without** the Pro directory
  (kernel is independently complete — constitution: free tier is permanent and whole).
- Feature flags (§9 of licensing doc) remain for **packaging/rollout**, NOT as the
  license boundary — the directory + license is the boundary; flags are runtime
  toggles. (Corrects the earlier conflation: a flag does not protect code; the
  directory license does.)
- The kernel must be genuinely usable standalone (practitioner free tier, §16) — the
  Pro directory is additive, never required for the kernel to function.

## What is NOT yet decided (remaining GAP-6 / Open Core)
- **CLA** — still open, and it is the predicate for the (deferred) governance transfer:
  to ever transfer/relicense the project to the community, rights must be collected via
  CLA **from the first external contribution**. "CLA later" (§13) conflicts with the
  intent to transfer power. **This is the next Open Core node to resolve.**
- Reconcile §3–5 (studio-centric editions) with §16 (practitioner-first freemium) —
  §16 is canonical; §3–5 to be updated/superseded. (Cleanup, Claude Code.)
- Remove dangling Щаблі reference in §16 ("Щаблі earned") — Щаблі was removed
  (trust ≠ mastery). (Cleanup.)
- Resolve duplicate licensing doc (two copies, one Trace ID). (Cleanup.)

## Net
Kernel/Pro boundary = **GitLab-style mono-repo, directory-scoped Pro license, Apache
kernel runnable standalone.** Structural half of GAP-6 resolved. Next: **CLA** (the
node that links Open Core to the deferred governance transfer).
