using System.Diagnostics;
using FlowOS.Tools.GitHub.Common;
using SysProcess = System.Diagnostics.Process;

namespace FlowOS.Tools.GitHub.Deploy;

/// <summary>
/// Orchestrates a deploy: build the image (on the host), back up the DB, bring the stack up with
/// migrations applied on start, verify health, and record the release. No GitHub, no registry,
/// no Actions — runs on the VPS. Planning + record formatting are pure; only the real run shells out.
/// </summary>
public sealed class DeployRunOperation
{
    private const string Image = "flowos-web";
    private const string Containerfile = "Containerfile";
    private const string Context = ".";
    private const int BackupKeepDefault = 14;

    private readonly DeployBuildOperation _build;
    private readonly BackupOperation _backup;

    public DeployRunOperation() : this(new DeployBuildOperation(), new BackupOperation()) { }

    public DeployRunOperation(DeployBuildOperation build) : this(build, new BackupOperation()) { }

    public DeployRunOperation(DeployBuildOperation build, BackupOperation backup)
    {
        _build = build;
        _backup = backup;
    }

    public Result<DeployRunOutcome> Run(
        string? env, bool dryRun, bool skipBackup, string backupDir, string releasesDir, DateTimeOffset now)
    {
        var target = DeployTarget.Resolve(env);
        if (target is null)
            return Result<DeployRunOutcome>.Failure("deploy.unknown_environment (use --env staging|production)");

        ImageVersion version;
        try
        {
            version = _build.ResolveVersion();
        }
        catch (InvalidOperationException ex)
        {
            return Result<DeployRunOutcome>.Failure(ex.Message);
        }

        // Production must deploy a tagged release, never a dev/dirty build.
        if (target.Name == "production" && !version.IsRelease)
            return Result<DeployRunOutcome>.Failure(
                "deploy.production_requires_release_tag (tag a clean vX.Y.Z commit before deploying production)");

        var imageTag = target.DefaultImageTag;
        var backupPath = skipBackup ? null : Path.Combine(backupDir, BackupNaming.LocalFileName(target.Name, now, version.ShortSha));
        var plan = DeployRunPlan.Build(target, imageTag, backupPath ?? "(skipped)", skipBackup);
        var record = ReleaseRecord.From(target, version, imageTag, backupPath, now);

        if (dryRun)
            return Result<DeployRunOutcome>.Success(new DeployRunOutcome(target, version, imageTag, plan, record, Executed: false, ExitCode: 0));

        // 1. Build the image on the host.
        var build = _build.Build(Image, Containerfile, Context, dryRun: false, now);
        if (build.IsFailure)
            return Result<DeployRunOutcome>.Failure(build.Errors);
        if (build.Value!.ExitCode != 0)
            return Result<DeployRunOutcome>.Failure($"deploy.build_failed (podman build exit {build.Value.ExitCode})");

        // 2. Pre-migration backup (uploads to R2 + prunes when configured; local dump otherwise).
        if (!skipBackup)
        {
            var backup = _backup.Run(target, backupDir, version.ShortSha, BackupKeepDefault, dryRun: false, now);
            if (backup.IsFailure)
                return Result<DeployRunOutcome>.Failure(backup.Errors);
        }

        // 3. Bring the stack up — migrations are applied by the web container on start.
        var upExit = RunForward("podman", ["compose", "-f", target.ComposeFile, "up", "-d"], new()
        {
            ["FLOWOS_IMAGE_TAG"] = imageTag,
            ["FLOWOS_APPLY_MIGRATIONS"] = "true",
        });
        if (upExit != 0)
            return Result<DeployRunOutcome>.Failure($"deploy.up_failed (podman compose up exit {upExit})");

        // 4. Health verification — abort if it never becomes ready.
        if (!WaitForHealthy(target.HealthUrl, TimeSpan.FromMinutes(2)))
            return Result<DeployRunOutcome>.Failure($"deploy.unhealthy ({target.HealthUrl} never became ready)");

        // 5. Release record.
        Directory.CreateDirectory(releasesDir);
        File.WriteAllText(Path.Combine(releasesDir, record.FileName()), record.ToJson());

        return Result<DeployRunOutcome>.Success(new DeployRunOutcome(target, version, imageTag, plan, record, Executed: true, ExitCode: 0));
    }

    private static bool WaitForHealthy(string url, TimeSpan timeout)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            try
            {
                var response = http.GetAsync(url).GetAwaiter().GetResult();
                if (response.IsSuccessStatusCode)
                    return true;
            }
            catch
            {
                // not up yet
            }

            Thread.Sleep(TimeSpan.FromSeconds(3));
        }

        return false;
    }

    private static int RunForward(string file, IReadOnlyList<string> args, Dictionary<string, string> env)
    {
        var psi = new ProcessStartInfo(file) { UseShellExecute = false };
        foreach (var a in args)
            psi.ArgumentList.Add(a);
        foreach (var (k, v) in env)
            psi.Environment[k] = v;

        try
        {
            using var proc = SysProcess.Start(psi);
            if (proc is null)
                return 1;
            proc.WaitForExit();
            return proc.ExitCode;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"command failed to start: {ex.Message}");
            return 1;
        }
    }
}
