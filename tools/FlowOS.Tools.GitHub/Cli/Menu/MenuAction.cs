namespace FlowOS.Tools.GitHub.Cli.Menu;

/// <summary>The curated set of workflows the interactive menu exposes (minimal first cut).</summary>
public enum MenuAction
{
    WorkStart,
    WorkFinish,
    PrValidate,
    DeployRun,
    StateExport,
    DriftDetect,
    Quit,
}
