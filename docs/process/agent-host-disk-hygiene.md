# Agent host disk hygiene — what may be pruned, by whom

Trace ID: TRC-PROC-AGENT-DISK-001

On 2026-11-28 an agent host went to 0 MB free (217 GB volume, 99 % used) in the middle of a session: every shell command failed and a local database row was left in a changed state
(flowos-ops#3199). Nothing said who prunes what, when, or what is never pruned, and the session banner did not show free disk. This is that policy.

## What was measured (that host, 2026-11-28)

| What | Size | Note |
|---|---|---|
| podman storage | 56 GB | images 26 GB, of which 9.8 GB reclaimable; 19 of 21 volumes unused, 4.4 GB |
| `~/.nuget` | 4.3 GB | rebuilds with a restore, which needs the network |
| `~/.cache` | 2.7 GB | |
| `bin/` of the Web project and four test projects | about 450 MB each | rebuild with a build |
| pruning the 25 UNTAGGED images alone | freed 2.4 GB | enough to make the shell work again |

## The three tiers

### An agent may do this without asking

- **Prune untagged images:** `podman image prune` (no `-a`, no `--volumes`). It removes only images no tag points at. Read `podman system df` first and say what it freed.
- **Delete `bin/` and `obj/` of a project you are not working on**, in this checkout, when no build is running (`dotnet build` / `dotnet test` of another session). They are rebuilt by the
  next build; the cost is the build time of that project, not data.
- **Delete your own scratch files** (the session's scratchpad, `/tmp` files you made).

### Needs the owner — ask in chat, name what and how much

- **Any volume** (`podman volume prune`, `podman volume rm`, `rm` of a volume directory). A volume may hold the local database; «unused» means «no container uses it right now», not «nobody
  needs it». The 19 unused volumes of the measured host were never inspected.
- **Tagged images** (`podman image prune -a`, `podman rmi <tag>`), including those a compose stack would pull or rebuild. A rebuild of the application image is minutes of CPU.
- **`podman system prune`**, with or without flags, and anything that stops a container.
- **The package and tool caches** (`~/.nuget`, `~/.cache`): safe in principle, but the next restore needs the network and takes minutes; say what you free and what it costs.
- **Anything outside this repository and the session's own scratch space.**

### Never

- `podman system reset`, or deleting the podman storage directory by hand.
- Deleting a volume whose use you have not read (`podman volume inspect`, and which compose file mounts it).
- Pruning while a build, a test run or a compose stack you did not start is running.
- Reading free space as «fine» from a different volume: `df -h` the volume the work is on.

## When the disk is full (or nearly)

1. `df -h` and `podman system df` — look before you delete; do not run a blanket prune.
2. Prune untagged images (tier one). 3. Delete `bin/` and `obj/` of projects you are not working on. 4. Stop, say how much is free now, and ask for the rest.
5. **Check what the full disk interrupted.** A command that failed halfway may have left a change behind (a database row, a half-written file): after the shell works again, read `git status`
   and the local data you touched before going on.

## Where the repository says so

- **The SessionStart banner** prints one line when the free space on the working volume is under 10 GB (`FLOWOS_DISK_WARN_GB` changes the limit; `.claude/hooks/disk-line.py`). It is silent otherwise.
- **A failed command whose text says the disk is full** gets one line of context pointing here (`.claude/hooks/disk-full-hint.py`, `PostToolUseFailure` on `Bash`). The message of the Claude Code
  harness itself is not ours to change; this is the line the repository can put next to it, and it was exercised by tests with the failure shape from the docs, not by a real full disk.
- `disk.pressure` in the team chat is a different thing: the daemon's own host (flowos-ops#393), not an agent host.
