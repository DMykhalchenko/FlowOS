namespace FlowOS.Tools.GitHub.Cli.Menu;

/// <summary>
/// Maps a menu selection to the exact `flowos-github` argument vector — the same args the
/// non-interactive CLI takes. Pure and unit-tested; the menu dispatches the result, never
/// duplicating command logic.
/// </summary>
public static class MenuActionBuilder
{
    public static IReadOnlyList<string> Build(MenuSelection selection) => selection.Action switch
    {
        MenuAction.WorkStart => ["work", "start", "--issue", selection.Issue ?? string.Empty],
        MenuAction.WorkFinish => ["work", "finish", "--issue", selection.Issue ?? string.Empty],
        MenuAction.PrValidate => ["pr", "validate", "--pr", selection.Pr ?? string.Empty],
        MenuAction.DeployRun => selection.DryRun
            ? ["deploy", "run", "--env", selection.Env ?? "staging", "--dry-run"]
            : ["deploy", "run", "--env", selection.Env ?? "staging"],
        MenuAction.StateExport => ["state", "export"],
        MenuAction.DriftDetect => ["drift", "detect"],
        _ => [],
    };

    /// <summary>True for actions that run as local, token-free commands (the deploy family).</summary>
    public static bool IsOffline(MenuAction action) => action == MenuAction.DeployRun;

    public static string Label(MenuAction action) => action switch
    {
        MenuAction.WorkStart => "Work: start an issue (branch + context)",
        MenuAction.WorkFinish => "Work: finish (validate, push, open PR)",
        MenuAction.PrValidate => "PR: validate body sections",
        MenuAction.DeployRun => "Deploy: run (build → backup → up → health)",
        MenuAction.StateExport => "Read-only: export GitHub state snapshot",
        MenuAction.DriftDetect => "Read-only: detect governance drift",
        MenuAction.Quit => "Quit",
        _ => action.ToString(),
    };
}
