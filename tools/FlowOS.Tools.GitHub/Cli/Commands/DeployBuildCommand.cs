using FlowOS.Tools.GitHub.Deploy;

namespace FlowOS.Tools.GitHub.Cli.Commands;

/// <summary>
/// Builds the FlowOS OCI image from the Containerfile, tagged and labelled with the git-derived
/// version. Runs on the build host (dev machine or VPS) — no registry, no GitHub token.
/// Usage: flowos-github deploy build [--image &lt;name&gt;] [--containerfile &lt;path&gt;] [--context &lt;dir&gt;] [--dry-run]
/// </summary>
internal static class DeployBuildCommand
{
    public static int Execute(string[] args)
    {
        var image = CommandHelper.Resolve(args, "--image", null, "flowos-web")!;
        var containerfile = CommandHelper.Resolve(args, "--containerfile", null, "Containerfile")!;
        var context = CommandHelper.Resolve(args, "--context", null, ".")!;
        var dryRun = CommandHelper.HasFlag(args, "--dry-run");

        var result = new DeployBuildOperation().Build(image, containerfile, context, dryRun, DateTimeOffset.UtcNow);
        if (result.IsFailure)
        {
            Console.Error.WriteLine($"deploy build failed: {string.Join("; ", result.Errors)}");
            return 1;
        }

        var outcome = result.Value!;
        Console.WriteLine($"version: {outcome.Version.SemVer}");
        Console.WriteLine($"tags:    {string.Join(", ", outcome.Version.Tags.Select(t => $"{image}:{t}"))}");

        if (outcome.DryRun)
        {
            Console.WriteLine("dry-run — would run:");
            Console.WriteLine(outcome.Plan.ToCommandLine());
            return 0;
        }

        if (outcome.ExitCode != 0)
            Console.Error.WriteLine($"podman build exited with code {outcome.ExitCode}");

        return outcome.ExitCode;
    }
}
