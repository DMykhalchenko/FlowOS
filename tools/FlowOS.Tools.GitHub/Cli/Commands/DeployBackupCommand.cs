using FlowOS.Tools.GitHub.Deploy;

namespace FlowOS.Tools.GitHub.Cli.Commands;

/// <summary>
/// Backs up the Postgres of a running environment to a local dump and (when R2 is configured)
/// uploads it and prunes old backups. Token-free; intended for nightly host cron.
/// Usage: flowos-github deploy backup --env &lt;staging|production&gt; [--keep N] [--backup-dir &lt;dir&gt;] [--dry-run]
/// </summary>
internal static class DeployBackupCommand
{
    public static int Execute(string[] args)
    {
        var target = DeployTarget.Resolve(CommandHelper.GetOption(args, "--env"));
        if (target is null)
        {
            Console.Error.WriteLine("deploy backup failed: deploy.unknown_environment (use --env staging|production)");
            return 1;
        }

        var keepRaw = CommandHelper.Resolve(args, "--keep", null, "14")!;
        if (!int.TryParse(keepRaw, out var keep) || keep < 0)
        {
            Console.Error.WriteLine("deploy backup failed: --keep must be a non-negative integer");
            return 1;
        }

        var backupDir = CommandHelper.Resolve(args, "--backup-dir", null, ".flowos-tooling/backups")!;
        var dryRun = CommandHelper.HasFlag(args, "--dry-run");

        // sha is only used for the file/object name; deploy backup doesn't build, so derive it cheaply.
        var sha = new DeployBuildOperation().ShortShaOrUnknown();

        var result = new BackupOperation().Run(target, backupDir, sha, keep, dryRun, DateTimeOffset.UtcNow);
        if (result.IsFailure)
        {
            Console.Error.WriteLine($"deploy backup failed: {string.Join("; ", result.Errors)}");
            return 1;
        }

        var outcome = result.Value!;
        Console.WriteLine($"environment: {target.Name}");
        Console.WriteLine($"local:       {outcome.LocalPath}");
        Console.WriteLine($"r2:          {(outcome.R2Configured ? outcome.R2Key ?? "(configured; upload skipped/failed — see stderr)" : "(not configured — local only)")}");
        if (outcome.Executed && outcome.R2Configured)
            Console.WriteLine($"pruned:      {outcome.Pruned} old backup(s) beyond --keep {keep}");
        if (!outcome.Executed)
            Console.WriteLine("dry-run — no dump taken.");
        return 0;
    }
}
