using System.Diagnostics;
using FlowOS.Tools.GitHub.Common;
using SysProcess = System.Diagnostics.Process;

namespace FlowOS.Tools.GitHub.Deploy;

/// <summary>
/// Resolves the image version from local git and builds the OCI image with Podman.
/// No GitHub API and no token required — this runs on the build host (dev machine or VPS).
/// </summary>
public sealed class DeployBuildOperation
{
    private readonly Func<string, string?> _runGit;

    public DeployBuildOperation()
        : this(args => RunCapture("git", args)) { }

    /// <summary>Test seam: inject a fake git runner (args → stdout, or null on failure).</summary>
    public DeployBuildOperation(Func<string, string?> runGit) => _runGit = runGit;

    public ImageVersion ResolveVersion()
        => GitVersionResolver.Resolve(ProbeGit());

    /// <summary>Best-effort short SHA for labelling; returns "unknown" when git is unavailable.</summary>
    public string ShortShaOrUnknown()
    {
        try
        {
            return ProbeGit().ShortSha;
        }
        catch (InvalidOperationException)
        {
            return "unknown";
        }
    }

    public GitVersionInputs ProbeGit()
    {
        var sha = _runGit("rev-parse --short HEAD")?.Trim();
        if (string.IsNullOrWhiteSpace(sha))
            throw new InvalidOperationException("deploy.git_unavailable");

        var exactTag = PickExactTag(_runGit("tag --points-at HEAD --sort=-v:refname"));
        var latestTag = _runGit("describe --tags --abbrev=0")?.Trim();
        latestTag = string.IsNullOrWhiteSpace(latestTag) ? null : latestTag;

        int? ahead = null;
        if (latestTag is not null)
        {
            var count = _runGit($"rev-list --count {latestTag}..HEAD")?.Trim();
            if (int.TryParse(count, out var parsed))
                ahead = parsed;
        }

        var dirty = !string.IsNullOrWhiteSpace(_runGit("status --porcelain"));

        return new GitVersionInputs(exactTag, latestTag, sha, ahead, dirty);
    }

    /// <summary>
    /// Builds the image and, when <paramref name="push"/> is set, pushes its tags to the single GHCR
    /// package (ADR-0008 §3). With <paramref name="dryRun"/> it prints the plan instead. Returns the
    /// resolved version, the build/push plans, the build exit code, and whether the push ran.
    /// </summary>
    public Result<DeployBuildOutcome> Build(
        string image, string containerfile, string context, bool dryRun, bool push, DateTimeOffset createdUtc)
    {
        ImageVersion version;
        try
        {
            version = ResolveVersion();
        }
        catch (InvalidOperationException ex)
        {
            return Result<DeployBuildOutcome>.Failure(ex.Message);
        }

        var plan = PodmanBuildPlan.Create(image, version, createdUtc, containerfile, context);
        var pushPlan = PodmanPushPlan.For(image, version);

        if (dryRun)
            return Result<DeployBuildOutcome>.Success(new DeployBuildOutcome(version, plan, pushPlan, ExitCode: 0, DryRun: true, Pushed: false));

        var exit = RunForward("podman", plan.ToArguments());
        if (exit != 0 || !push)
            return Result<DeployBuildOutcome>.Success(new DeployBuildOutcome(version, plan, pushPlan, exit, DryRun: false, Pushed: false));

        foreach (var pushArgs in pushPlan.ToArgumentSets())
        {
            var pushExit = RunForward("podman", pushArgs);
            if (pushExit != 0)
                return Result<DeployBuildOutcome>.Failure($"deploy.push_failed (podman push exit {pushExit})");
        }

        return Result<DeployBuildOutcome>.Success(new DeployBuildOutcome(version, plan, pushPlan, exit, DryRun: false, Pushed: true));
    }

    /// <summary>
    /// Chooses the tag at HEAD that names the release. A release commit carries both a clean
    /// <c>vX.Y.Z</c> tag and a descriptive <c>vX.Y.Z-slug</c> tag, and git's version sort puts the
    /// slug first — so prefer the first clean-semver tag and only fall back to the first tag overall
    /// when none is a clean release (#1148).
    /// </summary>
    private static string? PickExactTag(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        var lines = value.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var release = Array.Find(lines, GitVersionResolver.IsReleaseTag);
        return release ?? (lines.Length > 0 ? lines[0] : null);
    }

    private static string? RunCapture(string file, string args)
    {
        try
        {
            var psi = new ProcessStartInfo(file, args)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };
            using var proc = SysProcess.Start(psi);
            if (proc is null)
                return null;
            var output = proc.StandardOutput.ReadToEnd();
            proc.WaitForExit();
            return proc.ExitCode == 0 ? output : null;
        }
        catch
        {
            return null;
        }
    }

    private static int RunForward(string file, IReadOnlyList<string> args)
    {
        var psi = new ProcessStartInfo(file) { UseShellExecute = false };
        foreach (var a in args)
            psi.ArgumentList.Add(a);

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
            Console.Error.WriteLine($"podman build failed to start: {ex.Message}");
            return 1;
        }
    }
}
