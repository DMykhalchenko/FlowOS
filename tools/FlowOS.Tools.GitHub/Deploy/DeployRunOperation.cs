using FlowOS.Tools.GitHub.Common;

namespace FlowOS.Tools.GitHub.Deploy;

/// <summary>
/// Orchestrates a deploy on the VPS: pull the image from GHCR (the host never builds — ADR-0008
/// §3/§4), back up the DB, bring the stack up with migrations applied on start, verify health, and
/// record the release. Production deploys either a clean release tag or a digest-pinned image
/// promoted from staging. Planning + record formatting are pure; only the real run shells out.
/// </summary>
public sealed class DeployRunOperation
{
    private const int BackupKeepDefault = 14;

    private readonly DeployBuildOperation _build;
    private readonly BackupOperation _backup;
    private readonly SecretsManager _secrets;

    public DeployRunOperation() : this(new DeployBuildOperation(), new BackupOperation(), new SecretsManager()) { }

    public DeployRunOperation(DeployBuildOperation build) : this(build, new BackupOperation(), new SecretsManager()) { }

    public DeployRunOperation(DeployBuildOperation build, BackupOperation backup)
        : this(build, backup, new SecretsManager()) { }

    public DeployRunOperation(DeployBuildOperation build, BackupOperation backup, SecretsManager secrets)
    {
        _build = build;
        _backup = backup;
        _secrets = secrets;
    }

    public Result<DeployRunOutcome> Run(
        string? env, bool dryRun, bool skipBackup, string backupDir, string releasesDir, DateTimeOffset now,
        string? imageDigest = null)
    {
        var target = DeployTarget.Resolve(env);
        if (target is null)
            return Result<DeployRunOutcome>.Failure("deploy.unknown_environment (use --env staging|production)");

        if (imageDigest is not null)
        {
            imageDigest = imageDigest.Trim();
            if (!IsValidDigest(imageDigest))
                return Result<DeployRunOutcome>.Failure("deploy.invalid_image_digest (expected sha256:<64 hex chars>)");
            imageDigest = imageDigest.ToLowerInvariant();
        }

        // Resolve the deployed version. With a digest the identity is the digest itself — the host
        // needs no git, and the local checkout is irrelevant to the promoted image. Otherwise the
        // version comes from the build host's git, and production must be a clean release tag.
        ImageVersion version;
        if (imageDigest is not null)
        {
            var shortDigest = imageDigest["sha256:".Length..][..12];
            version = new ImageVersion($"promoted-{shortDigest}", shortDigest, IsRelease: true, []);
        }
        else
        {
            try
            {
                version = _build.ResolveVersion();
            }
            catch (InvalidOperationException ex)
            {
                return Result<DeployRunOutcome>.Failure(ex.Message);
            }

            if (target.Name == "production" && !version.IsRelease)
                return Result<DeployRunOutcome>.Failure(
                    "deploy.production_requires_release_tag (tag a clean vX.Y.Z commit, or promote a staging image with --image-digest)");
        }

        var imageRef = imageDigest is not null ? GhcrImage.WithDigest(imageDigest) : target.DefaultImageTag;
        var backupPath = skipBackup ? null : Path.Combine(backupDir, BackupNaming.LocalFileName(target.Name, now, version.ShortSha));
        var plan = DeployRunPlan.Build(target, imageRef, backupPath ?? "(skipped)", skipBackup);
        var record = ReleaseRecord.From(target, version, imageRef, backupPath, now, imageDigest);

        if (dryRun)
            return Result<DeployRunOutcome>.Success(new DeployRunOutcome(target, version, imageRef, plan, record, Executed: false, ExitCode: 0));

        // 1. Pull the image from GHCR — registry-backed envs only (local builds via compose.yaml's
        //    build: directive on compose up). The host never builds for staging/production.
        bool pinnedToDigest = imageDigest is not null;
        if (target.PullsFromRegistry)
        {
            var pullExit = DeployProcess.RunForward("podman", ["pull", imageRef]);
            if (pullExit != 0)
                return Result<DeployRunOutcome>.Failure($"deploy.pull_failed (podman pull {imageRef} exit {pullExit})");

            // Pin the bring-up to the pulled image's immutable digest. Compose only recreates a
            // container when its image *reference* changes; a moving tag like ':dev' keeps the same
            // string across pushes, so `up` would keep the stale container even though the pull
            // fetched a new digest (#1145). Pinning to the digest changes the reference — Compose
            // recreates the app container, and the release record captures the digest deployed.
            if (imageDigest is null)
            {
                var pulledDigest = ResolvePulledDigest(imageRef);
                if (pulledDigest is not null)
                {
                    imageRef = GhcrImage.WithDigest(pulledDigest);
                    record = ReleaseRecord.From(target, version, imageRef, backupPath, now, pulledDigest);
                    pinnedToDigest = true;
                }
            }
        }

        // 2. Pre-migration backup (uploads to R2 + prunes when configured; local dump otherwise).
        if (!skipBackup)
        {
            var backup = _backup.Run(target, backupDir, version.ShortSha, BackupKeepDefault, dryRun: false, now);
            if (backup.IsFailure)
                return Result<DeployRunOutcome>.Failure(backup.Errors);
        }

        // 3. Decrypt tool-managed secrets (SOPS) and inject them into the compose environment so the
        //    `${VAR}` substitutions resolve. Absent file → empty set (host .env stays the fallback).
        var secrets = _secrets.Decrypt(target);
        if (secrets.IsFailure)
            return Result<DeployRunOutcome>.Failure(secrets.Errors);

        // 4. Bring the stack up — migrations are applied by the web container on start. Build-from-source
        //    envs (local/demo) add --build so `up` rebuilds the image from the current checkout. The
        //    computed FLOWOS_* values win over any same-named secret.
        var composeEnv = new Dictionary<string, string>(secrets.Value!, StringComparer.Ordinal)
        {
            ["FLOWOS_IMAGE_TAG"] = imageRef,
            ["FLOWOS_APPLY_MIGRATIONS"] = "true",
        };
        var upArgs = BuildUpArgs(target, pinnedToDigest);
        var upExit = DeployProcess.RunForward("podman", upArgs, composeEnv);
        if (upExit != 0)
            return Result<DeployRunOutcome>.Failure($"deploy.up_failed (podman compose up exit {upExit})");

        // 5. Health verification — abort if it never becomes ready.
        if (!WaitForHealthy(target.HealthUrl, TimeSpan.FromMinutes(2)))
            return Result<DeployRunOutcome>.Failure($"deploy.unhealthy ({target.HealthUrl} never became ready)");

        // 6. Release record.
        Directory.CreateDirectory(releasesDir);
        File.WriteAllText(Path.Combine(releasesDir, record.FileName()), record.ToJson());

        return Result<DeployRunOutcome>.Success(new DeployRunOutcome(target, version, imageRef, plan, record, Executed: true, ExitCode: 0));
    }

    /// <summary>
    /// The <c>podman compose up</c> arguments. Build-from-source envs (local/demo) rebuild the image
    /// on up. Registry envs run the pulled image: when the ref is digest-pinned, Compose recreates the
    /// app container on its own (changed reference); otherwise we force-recreate so a moving tag still
    /// applies — at the cost of also recreating db/cloudflared, which is why the digest pin is preferred.
    /// See #1145.
    /// </summary>
    internal static string[] BuildUpArgs(DeployTarget target, bool pinnedToDigest)
        => target.BuildsFromSource
            ? ["compose", "-f", target.ComposeFile, "up", "-d", "--build"]
            : pinnedToDigest
                ? ["compose", "-f", target.ComposeFile, "up", "-d"]
                : ["compose", "-f", target.ComposeFile, "up", "-d", "--force-recreate"];

    private static bool IsValidDigest(string digest)
        => System.Text.RegularExpressions.Regex.IsMatch(digest, "^sha256:[0-9a-fA-F]{64}$");

    /// <summary>
    /// Reads the manifest digest of the just-pulled local image (<c>podman image inspect --format
    /// {{.Digest}}</c>). Returns the validated <c>sha256:…</c> digest, or null if podman is
    /// unavailable or the output is not a digest — in which case the caller force-recreates instead.
    /// </summary>
    private static string? ResolvePulledDigest(string imageRef)
    {
        var (exit, output) = DeployProcess.RunCapture(
            "podman", ["image", "inspect", imageRef, "--format", "{{.Digest}}"]);
        if (exit != 0)
            return null;

        var digest = output.Trim();
        return IsValidDigest(digest) ? digest.ToLowerInvariant() : null;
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
}
