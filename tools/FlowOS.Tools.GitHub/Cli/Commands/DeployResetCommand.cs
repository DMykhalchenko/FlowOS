using FlowOS.Tools.GitHub.Deploy;

namespace FlowOS.Tools.GitHub.Cli.Commands;

/// <summary>
/// Resets a build-from-source stack: `down -v` (drop the DB volume) then `up -d --build` (fresh DB →
/// migrate → reseed). Refused for staging/production. Usage: flowos-github deploy reset --env
/// &lt;local|demo&gt; [--dry-run]
/// </summary>
internal static class DeployResetCommand
{
    public static int Execute(string[] args)
    {
        var env = CommandHelper.GetOption(args, "--env");
        var dryRun = CommandHelper.HasFlag(args, "--dry-run");

        var result = new DeployComposeOperation().Reset(env, dryRun);
        return DeployComposeCommand.Report(result, "reset");
    }
}
