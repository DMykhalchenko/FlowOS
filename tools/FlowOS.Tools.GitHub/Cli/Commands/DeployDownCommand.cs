using FlowOS.Tools.GitHub.Deploy;

namespace FlowOS.Tools.GitHub.Cli.Commands;

/// <summary>
/// Stops a compose stack: `podman compose -f &lt;file&gt; down` (containers + network; the DB volume is kept).
/// Usage: flowos-github deploy down --env &lt;local|demo|staging|production&gt; [--dry-run]
/// </summary>
internal static class DeployDownCommand
{
    public static int Execute(string[] args)
    {
        var env = CommandHelper.GetOption(args, "--env");
        var dryRun = CommandHelper.HasFlag(args, "--dry-run");

        var result = new DeployComposeOperation().Down(env, dryRun);
        return DeployComposeCommand.Report(result, "down");
    }
}
