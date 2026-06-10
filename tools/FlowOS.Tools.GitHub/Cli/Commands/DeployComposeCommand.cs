using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.Deploy;

namespace FlowOS.Tools.GitHub.Cli.Commands;

/// <summary>Shared console reporting for the compose-lifecycle commands (<c>deploy down</c> / <c>deploy reset</c>).</summary>
internal static class DeployComposeCommand
{
    public static int Report(Result<DeployComposeOutcome> result, string verb)
    {
        if (result.IsFailure)
        {
            Console.Error.WriteLine($"deploy {verb} failed: {string.Join("; ", result.Errors)}");
            return 1;
        }

        var outcome = result.Value!;
        Console.WriteLine($"environment: {outcome.Target.Name}");
        Console.WriteLine($"compose:     {outcome.Target.ComposeFile}");

        if (!outcome.Executed)
        {
            Console.WriteLine("dry-run — would run, in order:");
            foreach (var step in outcome.Plan.Steps)
            {
                Console.WriteLine($"  • {step.Name}: {step.Description}");
                Console.WriteLine($"      {step.ToCommandLine()}");
            }

            return 0;
        }

        Console.WriteLine($"deploy {verb}: done.");
        return 0;
    }
}
