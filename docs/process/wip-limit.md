# WIP limit — avoid hitting it, see it coming, and what to let go of when you have

Trace ID: TRC-PROC-WIP-LIMIT-001

`flowos issue start` refuses a new issue when the agent already holds too many. The refusal reads
`WIP limit: 3/3 issues in progress. Finish one first.` and names only one way out. This page is the rest of the
procedure. Facts below are from the daemon source (`IssueGrpcService.WipRefusal`, `IssueParking`, flowos-ops) and
the CLI help, read 2026-11-18; where a point is not established it says so.

## What counts

- The limit is `MaxWipPerAgent` (flowos-ops `appsettings.json` → `Gate`; **3** at the time of writing — read
  the refusal's `N/M`, not this file, if it moved), **per agent name and per repository**.
- A slot is an issue **you hold with status `in_progress`** that is not parked.
- **Not counted:** an issue that is *parked* — labelled `status:blocked`, `status:deferred` or `status:needs-info`
  (#890: parking is the honest move when the next step is somebody else's, so it must not cost a slot);
  an issue already in review; a closed one; and the issue you are *resuming* (it is not charged twice).
- **A merged PR does not free the slot until the cache catches up** — but before refusing, the daemon asks GitHub
  whether the counted issues were closed, so a closed one does not block you. If it still refuses with a closed issue
  in the list, `flowos sync --repo <owner/name>` and retry.
- A claim by `flowos plan next --agent <name>` is a local `TakenBy` write; whether it charges a slot before
  `issue start` is **not established** here — count it as one.

## Avoid the limit

1. **One task at a time.** Start the next only after the PR of the current one is open (`flowos issue finish` /
   `flowos pr open` moves it to in review, which frees the slot). Waiting for CI or review is not a reason to hold
   a second `in_progress` issue.
2. **Look before you claim:** `flowos issue list --status in_progress` — your rows are the ones with your name in
   *Taken by*. The session banner and the hint after `issue start` print your count once it reaches 2 of 3.
3. **Do not claim speculatively.** Do not `plan next --agent` "to see what is next", and do not start an issue you
   will not touch in this session — a claim is a slot and also hides the issue from every peer's `plan next`.
4. **Work on an issue you do not hold** (a follow-up PR, a doc fix that relates to it) with
   `flowos pr open --issue <N> --relates` — it references the issue without claiming it.
5. **Park at once when you are waiting on a person**, not after you hit 3/3 (below).

## When it has happened — what to let go of, in this order

List what you hold, then for each row pick the first line that fits:

| The issue is… | Do this | Effect |
|---|---|---|
| already merged or closed, still listed | `flowos sync --repo <owner/name>`, retry | cache catches up |
| your PR is open (waiting for CI or review) but the row is still `in_progress` | `flowos pr checks <PR>`; if the issue was never moved to review, finish it with `flowos issue finish <N>` | leaves `in_progress` |
| waiting for the owner, a peer or something outside your hands | `flowos issue block <N> --reason "<what you are waiting for>"` (or `--by <issue>`) and say it in chat | parked, **not counted**, still yours |
| not started in earnest and not going to be soon | `flowos issue release <N>` | back to the queue, `plan next` may offer it |
| to be postponed on purpose | `flowos issue release <N> --defer --reason "<why>"` | `status:deferred`, `plan next` will not offer it |
| being worked by a live session of yours | leave it; finish or park one of the others | — |

Rules for letting go:

- **Release only what is yours**, and only what no live session of yours is working on. A peer's issue is the
  peer's: ask in chat, never `release` it to get a slot. (`release` exists for a session that died mid-work.)
- **Release or park, do not hide.** Do not start under a second agent name, do not edit `TakenBy`, do not raise the
  limit in config to get past it — each moves the cost onto a peer and leaves the board lying.
- **Say what you did** — `flowos msg send -t work "released #N (<why>)"` — so the next agent knows the issue is free
  and why.
- A released issue keeps its branch and commits; push any work first so it is not stranded.

## Where the limit's own message should do better

The refusal names no issue. A better one lists what you hold, each with its state, its PR and which rule above
fits — that is a `flowos-ops` change, filed as flowos-ops#2831; until then this table is the list.
