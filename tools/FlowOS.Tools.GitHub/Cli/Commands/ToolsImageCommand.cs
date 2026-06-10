using FlowOS.Tools.GitHub.Deploy;

namespace FlowOS.Tools.GitHub.Cli.Commands;

/// <summary>
/// Builds and pushes the flowos-github tool image to GHCR with a shifting <c>latest</c> tag
/// plus an immutable <c>sha-{short}</c> tag for traceability.
/// Usage: flowos-github tools image [--no-push] [--dry-run]
/// </summary>
internal static class ToolsImageCommand
{
    private const string ContainerFile = "tools/Dockerfile.flowos-github";

    public static int Execute(string[] args)
    {
        var dryRun = CommandHelper.HasFlag(args, "--dry-run");
        var noPush = CommandHelper.HasFlag(args, "--no-push");

        var sha    = GetGitShortSha() ?? "unknown";
        var shaRef = GhcrToolImage.WithTag($"sha-{sha}");

        var buildArgs = new List<string>
        {
            "build",
            "--file", ContainerFile,
            "--tag", GhcrToolImage.Latest,
            "--tag", shaRef,
            ".",
        };

        Console.WriteLine($"[tools image] Building {GhcrToolImage.Latest} ({shaRef})...");

        if (dryRun)
        {
            Console.WriteLine($"[tools image] DRY RUN — would run: podman {string.Join(' ', buildArgs)}");
            if (!noPush)
            {
                Console.WriteLine($"[tools image] DRY RUN — would run: podman push {GhcrToolImage.Latest}");
                Console.WriteLine($"[tools image] DRY RUN — would run: podman push {shaRef}");
            }
            return 0;
        }

        var buildExit = RunPodman(buildArgs);
        if (buildExit != 0)
        {
            Console.Error.WriteLine($"[tools image] podman build failed (exit {buildExit}).");
            return buildExit;
        }

        Console.WriteLine($"[tools image] Build complete: {GhcrToolImage.Latest}");

        if (noPush)
        {
            Console.WriteLine("[tools image] Skipping push (--no-push).");
            return 0;
        }

        Console.WriteLine($"[tools image] Pushing {GhcrToolImage.Latest}...");
        var exitLatest = RunPodman(["push", GhcrToolImage.Latest]);
        if (exitLatest != 0)
        {
            Console.Error.WriteLine($"[tools image] push {GhcrToolImage.Latest} failed (exit {exitLatest}).");
            return exitLatest;
        }

        Console.WriteLine($"[tools image] Pushing {shaRef}...");
        var exitSha = RunPodman(["push", shaRef]);
        if (exitSha != 0)
        {
            Console.Error.WriteLine($"[tools image] push {shaRef} failed (exit {exitSha}).");
            return exitSha;
        }

        Console.WriteLine($"[tools image] Pushed: {GhcrToolImage.Latest}, {shaRef}");
        return 0;
    }

    private static int RunPodman(IEnumerable<string> args)
    {
        var psi = new System.Diagnostics.ProcessStartInfo("podman")
        {
            UseShellExecute = false,
        };
        foreach (var a in args)
            psi.ArgumentList.Add(a);

        using var proc = System.Diagnostics.Process.Start(psi)
            ?? throw new InvalidOperationException("Failed to start podman.");
        proc.WaitForExit();
        return proc.ExitCode;
    }

    private static string? GetGitShortSha()
    {
        try
        {
            var psi = new System.Diagnostics.ProcessStartInfo("git")
            {
                RedirectStandardOutput = true,
                UseShellExecute        = false,
            };
            psi.ArgumentList.Add("rev-parse");
            psi.ArgumentList.Add("--short");
            psi.ArgumentList.Add("HEAD");
            using var proc = System.Diagnostics.Process.Start(psi);
            var sha = proc?.StandardOutput.ReadToEnd().Trim();
            proc?.WaitForExit();
            return string.IsNullOrWhiteSpace(sha) ? null : sha;
        }
        catch { return null; }
    }
}
