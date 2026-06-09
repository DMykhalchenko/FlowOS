using System.Diagnostics;
using System.Text;
using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.Models;
using SysProcess = System.Diagnostics.Process;

namespace FlowOS.Tools.GitHub.Ci;

public sealed record CiTestParams(
    GitHubRepositoryRef Repository,
    int PrNumber,
    bool WithCoverage,
    bool PostComment,
    bool DryRun,
    string SourceRoot,
    string? CoverageXmlPath);

public sealed record CiTestResult(
    int Total,
    int Passed,
    int Failed,
    int Skipped,
    int ContainerExitCode,
    CoverletReport? Coverage,
    string CommentBody);

public sealed class CiTestOperation(IGitHubRestClient restClient)
{
    private const string CommentMarker = "<!-- flowos-ci-test-report -->";

    public async Task<Result<CiTestResult>> ExecuteAsync(CiTestParams command, CancellationToken cancellationToken)
    {
        var sourceRoot = Path.GetFullPath(command.SourceRoot);
        var coverageDir = Path.Combine(Path.GetTempPath(), $"flowos-ci-coverage-{Guid.NewGuid():N}");

        int containerExit;
        string testOutput;

        try
        {
            Directory.CreateDirectory(coverageDir);

            var podmanArgs = BuildPodmanArgs(sourceRoot, coverageDir, command.WithCoverage);

            if (command.DryRun)
            {
                Console.WriteLine("[DRY RUN] Would run:");
                Console.WriteLine($"  podman {podmanArgs}");
                Console.WriteLine();
                var dryComment = BuildCommentBody(0, 0, 0, 0, 0, null, command.DryRun);
                return Result<CiTestResult>.Success(new CiTestResult(0, 0, 0, 0, 0, null, dryComment));
            }

            (containerExit, testOutput) = RunPodman(podmanArgs);
        }
        finally
        {
            if (!command.DryRun)
            {
                try { Directory.Delete(coverageDir, recursive: true); }
                catch { }
            }
        }

        var (total, passed, failed, skipped) = ParseTestOutput(testOutput);

        CoverletReport? coverage = null;
        if (command.WithCoverage && command.CoverageXmlPath is not null)
            coverage = CoverletXmlParser.TryParse(command.CoverageXmlPath);

        var commentBody = BuildCommentBody(total, passed, failed, skipped, containerExit, coverage, command.DryRun);

        Console.WriteLine(commentBody);
        Console.WriteLine();

        if (command.PostComment && !command.DryRun)
        {
            var postResult = await PostOrUpdateCommentAsync(command.Repository, command.PrNumber, commentBody, cancellationToken)
                .ConfigureAwait(false);
            if (postResult.IsFailure)
                return Result<CiTestResult>.Failure(postResult.Errors);
        }

        if (!command.DryRun)
            CiNotifier.Notify(command.SourceRoot, command.PrNumber, passed, failed, total, success: failed == 0 && containerExit == 0);

        return Result<CiTestResult>.Success(new CiTestResult(total, passed, failed, skipped, containerExit, coverage, commentBody));
    }

    private static string BuildPodmanArgs(string sourceRoot, string coverageDir, bool withCoverage)
    {
        var sb = new StringBuilder();
        sb.Append("run --rm");
        sb.Append($" --volume \"{sourceRoot}:/src:ro\"");
        sb.Append($" --volume \"{coverageDir}:/coverage:rw\"");
        sb.Append(" --workdir /src");
        sb.Append(" mcr.microsoft.com/dotnet/sdk:10.0");

        if (withCoverage)
        {
            // Run dotnet test with Coverlet and write XML to the mounted volume.
            sb.Append(" dotnet test FlowOS.sln -c Release --nologo -v minimal");
            sb.Append(" --filter \"Category!=RequiresDocker\"");
            sb.Append(" --collect:\"XPlat Code Coverage\"");
            sb.Append(" --results-directory /coverage");
        }
        else
        {
            sb.Append(" dotnet test FlowOS.sln -c Release --nologo -v minimal");
            sb.Append(" --filter \"Category!=RequiresDocker\"");
        }

        return sb.ToString();
    }

    private static (int ExitCode, string Output) RunPodman(string args)
    {
        var psi = new ProcessStartInfo("podman", args)
        {
            RedirectStandardOutput = true,
            RedirectStandardError  = true,
            UseShellExecute        = false,
        };

        using var proc = SysProcess.Start(psi)
            ?? throw new InvalidOperationException("ci.podman_start_failed");

        var output = new StringBuilder();
        proc.OutputDataReceived += (_, e) => { if (e.Data is not null) { output.AppendLine(e.Data); Console.WriteLine(e.Data); } };
        proc.ErrorDataReceived  += (_, e) => { if (e.Data is not null) { output.AppendLine(e.Data); Console.Error.WriteLine(e.Data); } };
        proc.BeginOutputReadLine();
        proc.BeginErrorReadLine();
        proc.WaitForExit();

        return (proc.ExitCode, output.ToString());
    }

    private static (int Total, int Passed, int Failed, int Skipped) ParseTestOutput(string output)
    {
        // xUnit summary line: "Failed: 3, Passed: 42, Skipped: 1, Total: 46"
        int total = 0, passed = 0, failed = 0, skipped = 0;
        foreach (var line in output.Split('\n'))
        {
            if (!line.Contains("Total:") && !line.Contains("Failed:"))
                continue;

            Extract(line, "Total:", ref total);
            Extract(line, "Passed:", ref passed);
            Extract(line, "Failed:", ref failed);
            Extract(line, "Skipped:", ref skipped);
        }

        return (total, passed, failed, skipped);
    }

    private static void Extract(string line, string key, ref int target)
    {
        var idx = line.IndexOf(key, StringComparison.Ordinal);
        if (idx < 0) return;
        var rest = line[(idx + key.Length)..].TrimStart();
        var end = 0;
        while (end < rest.Length && (char.IsDigit(rest[end]) || rest[end] == '-')) end++;
        if (int.TryParse(rest[..end], out var v)) target = v;
    }

    private static string BuildCommentBody(
        int total, int passed, int failed, int skipped, int exitCode,
        CoverletReport? coverage, bool dryRun)
    {
        var sb = new StringBuilder();
        sb.AppendLine(CommentMarker);
        sb.AppendLine();

        if (dryRun)
        {
            sb.AppendLine("## CI Test Report (dry-run preview)");
            sb.AppendLine();
            sb.AppendLine("_Dry-run — no tests were executed._");
            return sb.ToString();
        }

        var status = failed > 0 || exitCode != 0 ? "FAILED" : "PASSED";
        var icon   = failed > 0 || exitCode != 0 ? "❌" : "✅";

        sb.AppendLine($"## {icon} CI Test Report — {status}");
        sb.AppendLine();
        sb.AppendLine($"| Tests | Passed | Failed | Skipped |");
        sb.AppendLine($"|------:|-------:|-------:|--------:|");
        sb.AppendLine($"| {total} | {passed} | {failed} | {skipped} |");

        if (coverage is not null)
        {
            sb.AppendLine();
            sb.AppendLine("### Coverage");
            sb.AppendLine();
            sb.AppendLine($"**Total** — Line: {Pct(coverage.TotalLineRate)} · Branch: {Pct(coverage.TotalBranchRate)}");
            sb.AppendLine();

            if (coverage.Modules.Count > 0)
            {
                sb.AppendLine("| Module | Line | Branch |");
                sb.AppendLine("|--------|-----:|-------:|");
                foreach (var m in coverage.Modules.OrderBy(m => m.Name))
                    sb.AppendLine($"| `{m.Name}` | {Pct(m.LineRate)} | {Pct(m.BranchRate)} |");
            }
        }

        sb.AppendLine();
        sb.AppendLine($"_Generated by `flowos-github ci test` at {DateTimeOffset.UtcNow:yyyy-MM-dd HH:mm} UTC_");

        return sb.ToString();
    }

    private static string Pct(double rate) => $"{rate * 100:F1}%";

    private async Task<Result> PostOrUpdateCommentAsync(
        GitHubRepositoryRef repo, int prNumber, string body, CancellationToken cancellationToken)
    {
        var findResult = await restClient.FindCommentByMarkerAsync(repo, prNumber, CommentMarker, cancellationToken)
            .ConfigureAwait(false);
        if (findResult.IsFailure)
            return Result.Failure(findResult.Errors);

        var existingId = findResult.Value;
        if (existingId.HasValue)
        {
            var update = await restClient.UpdateCommentAsync(repo, existingId.Value, body, cancellationToken)
                .ConfigureAwait(false);
            if (update.IsSuccess)
                Console.Error.WriteLine($"CI comment updated (id={existingId.Value}).");
            return update;
        }
        else
        {
            var post = await restClient.PostCommentAsync(repo, prNumber, body, cancellationToken)
                .ConfigureAwait(false);
            if (post.IsSuccess)
                Console.Error.WriteLine($"CI comment posted (id={post.Value}).");
            return post.IsSuccess ? Result.Success() : Result.Failure(post.Errors);
        }
    }
}
