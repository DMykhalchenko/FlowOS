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

        var exactTag = FirstLine(_runGit("tag --points-at HEAD --sort=-v:refname"));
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
    /// Builds (or, with <paramref name="dryRun"/>, prints) the image. Returns the resolved version and
    /// the process exit code (0 for a successful build or any dry run).
    /// </summary>
    public Result<DeployBuildOutcome> Build(
        string image, string containerfile, string context, bool dryRun, DateTimeOffset createdUtc)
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

        if (dryRun)
            return Result<DeployBuildOutcome>.Success(new DeployBuildOutcome(version, plan, ExitCode: 0, DryRun: true));

        var exit = RunForward("podman", plan.ToArguments());
        return Result<DeployBuildOutcome>.Success(new DeployBuildOutcome(version, plan, exit, DryRun: false));
    }

    private static string? FirstLine(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        var line = value.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .FirstOrDefault();
        return string.IsNullOrWhiteSpace(line) ? null : line;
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
