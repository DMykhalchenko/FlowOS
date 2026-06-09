using FlowOS.Tools.GitHub.Deploy;

namespace FlowOS.Tools.GitHub.Cli.Commands;

/// <summary>
/// Builds the FlowOS OCI image from the Containerfile (tagged and labelled with the git-derived
/// version) and pushes its tags to the single GHCR package (ADR-0008 §3). Runs on the build host
/// (dev machine or CI) and needs a GHCR push token; <c>--no-push</c> skips the push for offline or
/// local-only builds. The production VPS never builds — it pulls (see <c>deploy run</c>).
/// Usage: flowos-github deploy build [--image &lt;name&gt;] [--containerfile &lt;path&gt;] [--context &lt;dir&gt;] [--no-push] [--dry-run]
/// </summary>
internal static class DeployBuildCommand
{
    public static int Execute(string[] args)
    {
        var image = CommandHelper.Resolve(args, "--image", null, GhcrImage.Repository)!;
        var containerfile = CommandHelper.Resolve(args, "--containerfile", null, "Containerfile")!;
        var context = CommandHelper.Resolve(args, "--context", null, ".")!;
        var dryRun = CommandHelper.HasFlag(args, "--dry-run");
        var push = !CommandHelper.HasFlag(args, "--no-push");

        var result = new DeployBuildOperation().Build(image, containerfile, context, dryRun, push, DateTimeOffset.UtcNow);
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
            if (push)
            {
                Console.WriteLine(outcome.Push.ToCommandLines());
            }
            else
            {
                Console.WriteLine("(push skipped: --no-push)");
            }

            return 0;
        }

        if (outcome.ExitCode != 0)
        {
            Console.Error.WriteLine($"podman build exited with code {outcome.ExitCode}");
            return outcome.ExitCode;
        }

        Console.WriteLine(outcome.Pushed
            ? $"pushed:  {image} ({string.Join(", ", outcome.Version.Tags)})"
            : "pushed:  (skipped)");

        return 0;
    }
}
