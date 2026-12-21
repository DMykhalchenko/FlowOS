# EF Core migrations — how to add one, and what to do when two branches both did

Trace ID: TRC-PLAN-NET11-HYBRID-001

FlowOS has about 440 migrations in 21 folders (23 `DbContext`), and pairs of agents open migrations in the same
module at the same time. This page is the procedure. Section 2 describes a change that arrives with EF Core 11; the
build SDK stays .NET 10 until decision В7 of `docs/planning/milestone-net11-blazor-hybrid.md`, so until then only
sections 1, 4 and 5 apply to a real branch.

## 1. Adding a migration (today, EF 10)

1. One module per migration. A change that touches two modules is two migrations in two PRs of a stack, because a
   migration belongs to the `DbContext` of one module.
2. `pwsh ./dev.ps1 migration -Module <Module> -Name <Name>`. The wrapper runs `dotnet ef migrations add` against the
   module's own design-time factory (no `--startup-project`) and strips the UTF-8 BOM that `dotnet ef` always writes.
3. `pwsh ./scripts/tooling/license-headers.ps1` straight after: the regenerated `<Module>DbContextModelSnapshot.cs`
   has lost its SPDX line (`.claude/rules/learned-modules.md`).
4. Run the Architecture project: the license-header guard (LIC-002) reads the snapshot and the migration files.
5. Read the generated `Up` before committing. A migration that changes rows by SQL raises no domain event.

## 2. What EF 11 changes (Д7)

Source: the EF Core 11 release notes as quoted in the milestone document, section 6, row Д7 — **not measured in this
repository yet**; check it against the first real conflict.

- The class name of a **new** migration includes its migration id. The names of the existing ones do not change.
- The model snapshot records the id of the **last** migration.

The consequence is deliberate: two branches that each add a migration to the same module now conflict in
`<Module>DbContextModelSnapshot.cs`. Before, such branches merged silently and the merged snapshot described neither
chain correctly. A conflict in a snapshot file is therefore **normal** after the move to .NET 11, not a rare event.

## 3. Resolving a snapshot conflict: one chain wins, the other is generated again

Never edit the snapshot by hand to keep both sides. A snapshot is the model as of the last migration; a hand-merged one
describes a model no migration produced.

Worked example (names are illustrative). Branch `A` merged first and added `AddSlotNote` to Scheduling. Your branch
`B` added `AddSlotColour` to Scheduling, and `git merge origin/main` reports a conflict in
`SchedulingDbContextModelSnapshot.cs`.

1. Keep the merge open and take main's side of the snapshot. `--ours`/`--theirs` is easy to get backwards in a
   merge, so name the ref: `git checkout origin/main -- <path to SchedulingDbContextModelSnapshot.cs>`.
2. Delete your migration's two files, `<id>_AddSlotColour.cs` and `<id>_AddSlotColour.Designer.cs`. Do not use
   `dotnet ef migrations remove` here: it checks the snapshot against the last migration and refuses a snapshot that
   does not match yet.
3. If you applied it to a local database, bring that database back first (`dotnet ef database update <previous
   migration>`) or drop the scratch database; otherwise its history table lists a migration that no longer exists.
4. Make your entity or mapping change again if the merge touched it, then
   `pwsh ./dev.ps1 migration -Module Scheduling -Name AddSlotColour`. It is generated on top of main's chain, so its id is
   later than `AddSlotNote`'s.
5. `pwsh ./scripts/tooling/license-headers.ps1`, build, Architecture project, and read the new `Up` again: the model
   difference it computes is now relative to both changes.
6. Commit the merge. Say in the PR body that the migration was regenerated, and why.

A migration that is already on `main` is never renumbered or regenerated: only your own, unmerged one is.

## 4. Checklist for an agent that touches a migration

- [ ] The change is one module; the migration was made with `dev.ps1 migration`, not a bare `dotnet ef`.
- [ ] `license-headers.ps1` ran after it; the Architecture project is green.
- [ ] `git fetch origin main` and a look at `git log origin/main -- <module>/**/Migrations` before opening the PR: a
      migration that landed in the same module meanwhile is a conflict to resolve **now** (section 3), not at merge.
- [ ] A conflict in a snapshot was resolved by section 3, never by editing the snapshot.
- [ ] No migration that has been applied on staging or prod was edited or removed; a correction is a new migration.

## 5. `.config/dotnet-ef.json`

`dotnet-ef` 11 reads `.config/dotnet-ef.json`. Measured on 21.12 with `dotnet-ef` 11.0.1:

- the file is searched upward from the current directory (found from a subfolder);
- paths in it are relative to the folder that holds `.config`;
- the keys it knows: `project`, `startupProject`, `context`, `framework`, `configuration`, `runtime`, `verbose`,
  `noColor`, `prefixOutput`; an unreadable file stops the command with a message naming it.

The repository file therefore sets **only** `noColor`. It must not set `project`, `startupProject` or `context`: there
are 21 projects and no default among them, and `"context": "*"` would turn a plain `migrations add` into one that runs
for every context. The command for all contexts is written out when it is meant: `dotnet ef migrations list --context "*"`
(run it in a module's Infrastructure folder). The `dotnet-ef` 10 that is pinned today ignores the file.
