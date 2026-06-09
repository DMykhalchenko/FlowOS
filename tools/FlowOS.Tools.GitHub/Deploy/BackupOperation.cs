using System.Diagnostics;
using FlowOS.Tools.GitHub.Common;
using SysProcess = System.Diagnostics.Process;

namespace FlowOS.Tools.GitHub.Deploy;

/// <summary>
/// Dumps the running Postgres (via the compose stack) to a local file and, when R2 is configured,
/// uploads the dump and prunes old backups per retention. Used by `deploy backup` (nightly cron)
/// and by `deploy run`'s pre-migration backup. R2 is best-effort: a configured-but-failing upload
/// does not destroy the local dump.
/// </summary>
public sealed class BackupOperation
{
    private readonly Func<R2Settings?> _r2Provider;

    public BackupOperation() : this(R2Settings.FromEnvironment) { }

    public BackupOperation(Func<R2Settings?> r2Provider) => _r2Provider = r2Provider;

    public Result<BackupOutcome> Run(
        DeployTarget target, string backupDir, string shortSha, int keep, bool dryRun, DateTimeOffset now)
    {
        var key = BackupNaming.Key(target.Name, now, shortSha);
        var localPath = Path.Combine(backupDir, BackupNaming.LocalFileName(target.Name, now, shortSha));
        var r2 = _r2Provider();

        if (dryRun)
            return Result<BackupOutcome>.Success(new BackupOutcome(localPath, r2 is not null ? key : null, r2 is not null, Pruned: 0, Executed: false));

        Directory.CreateDirectory(backupDir);
        if (!DumpToFile(target, localPath))
            return Result<BackupOutcome>.Failure("deploy.backup_failed (pg_dump did not complete)");

        if (r2 is null)
            return Result<BackupOutcome>.Success(new BackupOutcome(localPath, R2Key: null, R2Configured: false, Pruned: 0, Executed: true));

        var pruned = 0;
        try
        {
            using var client = new R2BackupClient(r2);
            client.UploadAsync(localPath, key, CancellationToken.None).GetAwaiter().GetResult();

            var existing = client.ListKeysAsync(BackupNaming.Prefix(target.Name), CancellationToken.None).GetAwaiter().GetResult();
            var toDelete = BackupRetention.SelectForDeletion(existing, keep);
            client.DeleteAsync(toDelete, CancellationToken.None).GetAwaiter().GetResult();
            pruned = toDelete.Count;
        }
        catch (Exception ex)
        {
            // R2 is best-effort: keep the local dump, surface the failure, don't abort the caller.
            Console.Error.WriteLine($"R2 upload/prune failed (local dump kept at {localPath}): {ex.Message}");
            return Result<BackupOutcome>.Success(new BackupOutcome(localPath, R2Key: null, R2Configured: true, Pruned: 0, Executed: true));
        }

        return Result<BackupOutcome>.Success(new BackupOutcome(localPath, key, R2Configured: true, pruned, Executed: true));
    }

    private static bool DumpToFile(DeployTarget target, string outputPath)
    {
        var psi = new ProcessStartInfo("podman") { RedirectStandardOutput = true, UseShellExecute = false };
        foreach (var a in new[]
        {
            "compose", "-f", target.ComposeFile, "exec", "-T", "db",
            "pg_dump", "-U", EnvOr("POSTGRES_USER", "flowos"), "-d", EnvOr("POSTGRES_DB", "flowos"),
        })
        {
            psi.ArgumentList.Add(a);
        }

        try
        {
            using var proc = SysProcess.Start(psi);
            if (proc is null)
                return false;
            using (var outFile = File.Create(outputPath))
            {
                proc.StandardOutput.BaseStream.CopyTo(outFile);
            }
            proc.WaitForExit();
            return proc.ExitCode == 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"pg_dump failed to run: {ex.Message}");
            return false;
        }
    }

    private static string EnvOr(string name, string fallback)
    {
        var v = Environment.GetEnvironmentVariable(name);
        return string.IsNullOrWhiteSpace(v) ? fallback : v;
    }
}
