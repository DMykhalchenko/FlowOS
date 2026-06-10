using FlowOS.Tools.GitHub.Deploy;
using FlowOS.Tools.GitHub.Notifications;

namespace FlowOS.Tools.GitHub.Cli.Commands;

/// <summary>
/// Orchestrates a deploy on the VPS: pull (by tag, or by digest with --image-digest) → backup →
/// up (migrations on start) → health → record. The host never builds (ADR-0008 §3/§4); the image
/// comes from the single GHCR package.
/// Usage: flowos-github deploy run --env &lt;staging|production&gt; [--image-digest &lt;sha256:…&gt;]
///        [--dry-run] [--skip-backup] [--backup-dir &lt;dir&gt;] [--releases-dir &lt;dir&gt;]
/// </summary>
internal static class DeployRunCommand
{
    public static int Execute(string[] args)
    {
        var env = CommandHelper.GetOption(args, "--env");
        var imageDigest = CommandHelper.GetOption(args, "--image-digest");
        var dryRun = CommandHelper.HasFlag(args, "--dry-run");
        var skipBackup = CommandHelper.HasFlag(args, "--skip-backup");
        var backupDir = CommandHelper.Resolve(args, "--backup-dir", null, ".flowos-tooling/backups")!;
        var releasesDir = CommandHelper.Resolve(args, "--releases-dir", null, ".flowos-tooling/releases")!;

        var result = new DeployRunOperation().Run(env, dryRun, skipBackup, backupDir, releasesDir, DateTimeOffset.UtcNow, imageDigest);
        if (result.IsFailure)
        {
            var reason = string.Join("; ", result.Errors);
            Console.Error.WriteLine($"deploy run failed: {reason}");
            DesktopNotifier.Send(NotificationMessages.DeployResult(env ?? "?", version: "", success: false, detail: reason));
            return 1;
        }

        var outcome = result.Value!;
        Console.WriteLine($"environment: {outcome.Target.Name}");
        Console.WriteLine($"version:     {outcome.Version.SemVer}");
        Console.WriteLine($"image:       {outcome.ImageTag}");
        Console.WriteLine($"compose:     {outcome.Target.ComposeFile}");

        if (!outcome.Executed)
        {
            Console.WriteLine("dry-run — would run, in order:");
            foreach (var step in outcome.Plan.Steps)
            {
                Console.WriteLine($"  • {step.Name}: {step.Description}");
                Console.WriteLine($"      {step.ToCommandLine()}");
            }
            Console.WriteLine($"  {outcome.Record.RollbackHint()}");
            return 0;
        }

        Console.WriteLine($"release:     {outcome.Record.FileName()}");
        Console.WriteLine($"healthy:     {outcome.Target.HealthUrl}");
        Console.WriteLine(outcome.Record.RollbackHint());
        DesktopNotifier.Send(NotificationMessages.DeployResult(
            outcome.Target.Name, outcome.Version.SemVer, success: true, detail: "healthy"));
        return 0;
    }
}
