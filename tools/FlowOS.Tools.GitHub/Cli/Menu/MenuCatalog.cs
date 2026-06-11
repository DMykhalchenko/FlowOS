namespace FlowOS.Tools.GitHub.Cli.Menu;

/// <summary>
/// Declarative catalog of the commands the interactive menu exposes. Add a command by adding one
/// entry here — the menu prompts and dispatch are generic. Flags mirror the non-interactive CLI.
/// </summary>
public static class MenuCatalog
{
    private const string Snapshot = ".tmp/flowos/state/github-state.json";

    private static readonly IReadOnlyList<string> Envs = ["local", "staging", "production"];

    private static MenuInput Issue() => new("--issue", "Issue number:", MenuInputKind.Number);
    private static MenuInput Pr() => new("--pr", "PR number:", MenuInputKind.Number);
    private static MenuInput DryRun() => new("--dry-run", "Dry run?", MenuInputKind.Flag, DefaultOn: true);
    private static MenuInput SnapshotInput() => new("--snapshot", "Snapshot path:", MenuInputKind.Path, Default: Snapshot);

    public static IReadOnlyList<MenuCommandSpec> All { get; } =
    [
        // Work
        new("Work", "Start an issue (branch + context)", ["work", "start"], [Issue()]),
        new("Work", "Finish (validate, push, open PR)", ["work", "finish"], [Issue()]),

        // Issue
        new("Issue", "Audit readiness", ["issue", "audit"], [Issue()]),
        new("Issue", "Normalize (preview)", ["issue", "normalize"], [Issue(), DryRun()]),
        new("Issue", "Sync to project", ["issue", "sync"], [Issue()]),
        new("Issue", "Export to file", ["issue", "export"],
            [Issue(), new("--out", "Output path:", MenuInputKind.Path, Default: ".tmp/flowos/issue.json")]),

        // PR
        new("PR", "Open PR from issue", ["pr", "open"], [Issue()]),
        new("PR", "Validate PR body", ["pr", "validate"], [Pr()]),
        new("PR", "Collect PR evidence", ["pr", "evidence"],
            [Pr(), new("--out", "Output path:", MenuInputKind.Path, Default: ".tmp/flowos/pr-evidence.md")]),
        new("PR", "Mark PR merged (post-merge sync)", ["pr", "merged"], [Pr()]),

        // Relations
        new("Relations", "Ensure parent → child", ["relation", "ensure"],
            [new("--parent", "Parent issue number:", MenuInputKind.Number),
             new("--child", "Child issue number:", MenuInputKind.Number), DryRun()]),
        new("Relations", "Repair relations (preview)", ["relation", "repair"], []),

        // Project & backlog
        new("Project & backlog", "Project sync (preview)", ["project", "sync"], [DryRun()]),
        new("Project & backlog", "Backlog normalize (report)", ["backlog", "normalize"], []),
        new("Project & backlog", "Backlog sync (preview)", ["backlog", "sync"], [DryRun()]),
        new("Project & backlog", "Drift detect (read-only)", ["drift", "detect"], []),
        new("Project & backlog", "Milestone normalize (preview)", ["milestone", "normalize"], []),

        // Planning (snapshot-based)
        new("Planning", "Export GitHub state snapshot", ["state", "export"], []),
        new("Planning", "Capacity calculate", ["capacity", "calculate"], [SnapshotInput()]),
        new("Planning", "Capacity forecast", ["capacity", "forecast"],
            [SnapshotInput(), new("--iterations", "Iterations:", MenuInputKind.Number, Default: "3")]),
        new("Planning", "Iteration candidates", ["iteration", "candidates"], [SnapshotInput()]),
        new("Planning", "Iteration plan", ["iteration", "plan"],
            [SnapshotInput(), new("--capacity", "Capacity (points):", MenuInputKind.Number)]),
        new("Planning", "Release readiness evaluate", ["release", "evaluate"],
            [SnapshotInput(), new("--milestone", "Milestone name:", MenuInputKind.Text)]),

        // Reports
        new("Reports", "Project health report", ["health", "report"], [SnapshotInput()]),
        new("Reports", "Traceability audit", ["trace", "audit"], [SnapshotInput()]),
        new("Reports", "Process audit", ["process", "audit"], []),
        new("Reports", "Auth capability check", ["auth", "check"], []),
        new("Reports", "CI route decision", ["ci", "route"], []),

        // Deploy (build pushes to GHCR, run pulls — needs GHCR auth; ADR-0008 §3/§4)
        new("Deploy", "Image version (git-derived)", ["deploy", "version"], []),
        new("Deploy", "Build + push image (preview)", ["deploy", "build"],
            [new("--no-push", "Skip GHCR push (offline/local)?", MenuInputKind.Flag, DefaultOn: false), DryRun()]),
        new("Deploy", "Run deploy", ["deploy", "run"],
            [new("--env", "Environment:", MenuInputKind.Choice, Choices: Envs),
             new("--image-digest", "Promote image digest (sha256:…, blank to skip):", MenuInputKind.Text), DryRun()]),
        new("Deploy", "Backup Postgres → R2", ["deploy", "backup"],
            [new("--env", "Environment:", MenuInputKind.Choice, Choices: Envs),
             new("--keep", "Keep newest N:", MenuInputKind.Number, Default: "14")]),

        // Daemon (long-running; foreground — Ctrl-C returns to the menu)
        new("Daemon", "Start daemon (event polling + scheduled reports)", ["daemon"],
            [new("--poll-interval", "Poll interval (seconds):", MenuInputKind.Number, Default: "300"),
             new("--check-prs", "Auto-run CI on PR open/push?", MenuInputKind.Flag, DefaultOn: false)]),
    ];

    public static IReadOnlyList<string> Groups { get; } =
        All.Select(c => c.Group).Distinct().ToList();
}
