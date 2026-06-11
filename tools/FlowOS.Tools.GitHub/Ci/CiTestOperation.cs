using System.Diagnostics;
using System.Text;
using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Ci.Models;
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
    string? CoverageXmlPath,
    int AnalyzerThreshold = 0);

public sealed record CiTestResult(
    int Total,
    int Passed,
    int Failed,
    int Skipped,
    int ContainerExitCode,
    CoverletReport? Coverage,
    RoslynWarningReport Warnings,
    FormatCheckResult Format,
    CiTestBreakdown Breakdown,
    string CommentBody);

internal sealed record FailedTest(string Name, string? Reason);

public sealed class CiTestOperation(IGitHubRestClient restClient)
{
    private const string CommentMarker    = "<!-- flowos-ci-test-report -->";
    private const string StatusContext    = "flowos-ci/test";

    // Exclude the container (Testcontainers) and browser (Playwright/axe/visual) suites — neither can
    // run inside this gate's headless SDK container. RequiresContainer tests spin up their own Postgres
    // container via the Docker-compatible socket, which isn't reachable from within the nested CI
    // container ("container-in-container"); they run on the host via `./dev.ps1 integration`. Enabling
    // them in the gate (mount the host Podman socket) is tracked in #954. RequiresE2E needs a browser
    // and a running app. Must match dev.ps1's gate filter so the two never drift (#909).
    //
    // RequiresDocker is the pre-rename name of RequiresContainer (#952). It is excluded too so a tool
    // image / source built across the rename can't leak the suite either way — remove the RequiresDocker
    // clause once the rename has fully propagated (main + the daemon's tool image on RequiresContainer).
    private const string TestCategoryFilter = "Category!=RequiresContainer&Category!=RequiresDocker&Category!=RequiresE2E";

    public async Task<Result<CiTestResult>> ExecuteAsync(CiTestParams command, CancellationToken cancellationToken)
    {
        var sourceRoot = Path.GetFullPath(command.SourceRoot);

        // When running inside the tool container (FLOWOS_IN_CONTAINER=1) the SDK is already
        // present — dotnet commands run directly without spawning a nested Podman container.
        var inContainer = string.Equals(
            Environment.GetEnvironmentVariable("FLOWOS_IN_CONTAINER"), "1",
            StringComparison.Ordinal);

        if (command.DryRun)
        {
            var mode = inContainer ? "in-container" : "podman";
            Console.WriteLine($"[DRY RUN] Would run: {mode} with build + test + format steps");
            Console.WriteLine($"  Source: {sourceRoot}");
            Console.WriteLine($"  Coverage: {command.WithCoverage}");
            Console.WriteLine($"  Analyzer threshold: {command.AnalyzerThreshold}");
            Console.WriteLine();
            var emptyWarnings = new RoslynWarningReport(0, []);
            var emptyFormat = new FormatCheckResult(false, []);
            var dryComment = BuildCommentBody(0, 0, 0, 0, 0, null, emptyWarnings, emptyFormat, command.AnalyzerThreshold, dryRun: true, [], CiTestBreakdown.Empty);
            return Result<CiTestResult>.Success(new CiTestResult(0, 0, 0, 0, 0, null, emptyWarnings, emptyFormat, CiTestBreakdown.Empty, dryComment));
        }

        var coverageDir = Path.Combine(Path.GetTempPath(), $"flowos-ci-coverage-{Guid.NewGuid():N}");

        string? headSha = null;
        if (command.PostComment)
        {
            var shaResult = await restClient.GetPullRequestHeadShaAsync(command.Repository, command.PrNumber, cancellationToken).ConfigureAwait(false);
            if (shaResult.IsSuccess && shaResult.Value is { Length: > 0 } sha)
            {
                headSha = sha;
                await restClient.PostCommitStatusAsync(command.Repository, headSha, "pending", StatusContext, "Running…", cancellationToken).ConfigureAwait(false);
            }
            else
            {
                Console.Error.WriteLine($"[ci status] Could not resolve PR HEAD SHA: {string.Join("; ", shaResult.Errors)}");
            }
        }

        int containerExit;
        string testOutput;
        string buildLog;
        string buildWarningsLog;
        string formatLog;
        int formatExitCode;
        CoverletReport? coverage = null;
        CiTestBreakdown breakdown = CiTestBreakdown.Empty;

        try
        {
            Directory.CreateDirectory(coverageDir);

            if (inContainer)
            {
                var script = BuildScript(command.WithCoverage, coverageDir);
                (containerExit, testOutput) = RunScript(script, sourceRoot);
            }
            else
            {
                var argList = BuildPodmanArgList(sourceRoot, coverageDir, command.WithCoverage);
                (containerExit, testOutput) = RunPodman(argList);
            }

            buildLog        = TryReadFile(Path.Combine(coverageDir, "build.log"));
            buildWarningsLog = TryReadFile(Path.Combine(coverageDir, "build-warnings.log"));
            formatLog       = TryReadFile(Path.Combine(coverageDir, "format.log"));
            formatExitCode  = TryReadExitCode(Path.Combine(coverageDir, "format.exitcode"));

            // Parse the trx(s) before the finally deletes the results directory.
            breakdown = TrxParser.ParseDirectory(coverageDir);

            if (command.WithCoverage)
            {
                if (command.CoverageXmlPath is not null)
                {
                    // Explicit single-file override — honour it as-is.
                    coverage = CoverletXmlParser.TryParse(command.CoverageXmlPath);
                }
                else
                {
                    // Merge all per-project cobertura files into one solution-wide report.
                    // Exclude the trx attachment copies ("…/In/…") that VSTest writes alongside the
                    // originals so the same data is never counted twice (#952).
                    var xmlPaths = Directory.EnumerateFiles(
                            coverageDir, "coverage.cobertura.xml", SearchOption.AllDirectories)
                        .Where(p => !p.Replace('\\', '/').Contains("/In/", StringComparison.Ordinal));
                    coverage = CoverletXmlParser.MergeAll(xmlPaths);
                }
            }
        }
        finally
        {
            try { Directory.Delete(coverageDir, recursive: true); }
            catch { }
        }

        // Prefer the structured trx totals; fall back to the console summary when no trx was produced.
        var (total, passed, failed, skipped) = breakdown.IsEmpty
            ? ParseTestOutput(testOutput)
            : (breakdown.Total, breakdown.Passed, breakdown.Failed, breakdown.Skipped);
        var failedTests = ParseFailedTests(testOutput);
        var warnings = RoslynWarningParser.Parse(
            string.IsNullOrWhiteSpace(buildWarningsLog) ? buildLog : buildWarningsLog);
        var format = FormatCheckParser.Parse(formatLog, formatExitCode);

        var commentBody = BuildCommentBody(
            total, passed, failed, skipped, containerExit,
            coverage, warnings, format, command.AnalyzerThreshold, dryRun: false, failedTests, breakdown);

        Console.WriteLine(commentBody);
        Console.WriteLine();

        var overallSuccess = failed == 0 && containerExit == 0
            && warnings.TotalCount <= command.AnalyzerThreshold
            && !format.HasViolations;

        CiNotifier.Notify(
            command.SourceRoot, command.PrNumber, passed, failed, skipped, total, overallSuccess,
            warnings.TotalCount, !format.HasViolations, breakdown);

        if (command.PostComment)
        {
            var postResult = await PostOrUpdateCommentAsync(command.Repository, command.PrNumber, commentBody, cancellationToken)
                .ConfigureAwait(false);
            if (postResult.IsFailure)
                return Result<CiTestResult>.Failure(postResult.Errors);

            if (headSha is not null)
            {
                var statusState = overallSuccess ? "success" : "failure";
                var statusDesc  = overallSuccess
                    ? $"{passed}/{total} passed"
                    : $"{failed} failed — see PR comment";
                await restClient.PostCommitStatusAsync(command.Repository, headSha, statusState, StatusContext, statusDesc, cancellationToken)
                    .ConfigureAwait(false);
            }
        }

        return Result<CiTestResult>.Success(
            new CiTestResult(total, passed, failed, skipped, containerExit, coverage, warnings, format, breakdown, commentBody));
    }

    private static IReadOnlyList<string> BuildPodmanArgList(string sourceRoot, string coverageDir, bool withCoverage)
    {
        var args = new List<string> { "run", "--rm" };
        args.Add("--volume"); args.Add($"{sourceRoot}:/src:ro");
        args.Add("--volume"); args.Add($"{coverageDir}:/coverage:rw");
        args.Add("--workdir"); args.Add("/src");
        args.Add("--env"); args.Add("REPO_ROOT=/src");
        args.Add("mcr.microsoft.com/dotnet/sdk:10.0");
        args.Add("sh");
        args.Add("-c");
        args.Add(BuildScript(withCoverage, "/coverage"));
        return args;
    }

    // Generates the sh script that builds, tests, and format-checks the solution.
    // coverageDir is the path where build.log, format.log, format.exitcode, and coverage XML land.
    // In Podman mode this is "/coverage" (container-side mount); in-container it is a host temp dir.
    private static string BuildScript(bool withCoverage, string coverageDir)
    {
        var sb = new StringBuilder();

        // Redirect all MSBuild obj/bin writes to a container-ephemeral directory so the source
        // volume can stay read-only and the host working tree is never touched.
        const string artifacts = "--artifacts-path /tmp/artifacts";

        // --artifacts-path relocates the test binaries outside the source tree, so guard tests that
        // resolve the repo root by walking up from AppContext.BaseDirectory can't find FlowOS.sln and
        // their static initializers throw. They honour REPO_ROOT first — point it at the mounted
        // source root (the script's working directory) so source-reading tests pass (#918).
        sb.Append("export REPO_ROOT=\"$(pwd)\"; ");

        // Roslyn analyzer/compiler warnings go to a dedicated file logger (warningsonly) for a clean,
        // structured parse — independent of the full build console log. Single-quoted so sh does not
        // split on the ';' separating the flp parameters.
        sb.Append($"dotnet build FlowOS.sln -c Release --nologo {artifacts} '-flp:logfile={coverageDir}/build-warnings.log;warningsonly;verbosity=normal' > {coverageDir}/build.log 2>&1; ");

        // Always emit a trx (default unique name per project) into the results dir so results can be
        // parsed and categorised by project/namespace. Coverage collection is added on top when asked.
        sb.Append($"dotnet test FlowOS.sln -c Release --nologo -v minimal {artifacts}");
        sb.Append($" --filter '{TestCategoryFilter}'");
        sb.Append($" --logger trx --results-directory {coverageDir}");
        if (withCoverage)
            sb.Append(" --collect:'XPlat Code Coverage'");

        sb.Append("; TEST_EXIT=$?; ");

        // --property redirects MSBuild internals so format's own restore doesn't need to write to source.
        sb.Append("dotnet format FlowOS.sln --verify-no-changes --verbosity normal");
        sb.Append(" --property ArtifactsPath=/tmp/artifacts");
        sb.Append($" > {coverageDir}/format.log 2>&1; ");
        sb.Append($"echo $? > {coverageDir}/format.exitcode; ");

        sb.Append("exit $TEST_EXIT");

        return sb.ToString();
    }

    private static (int ExitCode, string Output) RunPodman(IReadOnlyList<string> argList)
    {
        var psi = new ProcessStartInfo("podman")
        {
            RedirectStandardOutput = true,
            RedirectStandardError  = true,
            UseShellExecute        = false,
        };
        foreach (var arg in argList)
            psi.ArgumentList.Add(arg);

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

    private static (int ExitCode, string Output) RunScript(string script, string workingDir)
    {
        var psi = new ProcessStartInfo("sh")
        {
            RedirectStandardOutput = true,
            RedirectStandardError  = true,
            UseShellExecute        = false,
            WorkingDirectory       = workingDir,
        };
        psi.ArgumentList.Add("-c");
        psi.ArgumentList.Add(script);

        using var proc = SysProcess.Start(psi)
            ?? throw new InvalidOperationException("ci.script_start_failed");

        var output = new StringBuilder();
        proc.OutputDataReceived += (_, e) => { if (e.Data is not null) { output.AppendLine(e.Data); Console.WriteLine(e.Data); } };
        proc.ErrorDataReceived  += (_, e) => { if (e.Data is not null) { output.AppendLine(e.Data); Console.Error.WriteLine(e.Data); } };
        proc.BeginOutputReadLine();
        proc.BeginErrorReadLine();
        proc.WaitForExit();

        return (proc.ExitCode, output.ToString());
    }

    private static string TryReadFile(string path)
    {
        try { return File.Exists(path) ? File.ReadAllText(path) : string.Empty; }
        catch { return string.Empty; }
    }

    private static int TryReadExitCode(string path)
    {
        try
        {
            var text = TryReadFile(path).Trim();
            return int.TryParse(text, out var code) ? code : 0;
        }
        catch { return 0; }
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
        if (int.TryParse(rest[..end], out var v)) target += v;
    }

    // dotnet console logger prints each failure as "  Failed <FQN> [12 ms]" followed by an
    // "Error Message:" block. Pull the test name + first error line so a reviewer can tell a real
    // failure from a flaky one without opening logs.
    internal static IReadOnlyList<FailedTest> ParseFailedTests(string output)
    {
        var lines = output.Split('\n');
        var result = new List<FailedTest>();
        var seen = new HashSet<string>();
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].TrimStart();
            if (!line.StartsWith("Failed ", StringComparison.Ordinal) || line.StartsWith("Failed!", StringComparison.Ordinal))
                continue;

            var rest = line["Failed ".Length..].Trim();
            var bracket = rest.IndexOf(" [", StringComparison.Ordinal);
            var name = (bracket >= 0 ? rest[..bracket] : rest).Trim();
            if (name.Length == 0 || !seen.Add(name))
                continue;

            string? reason = null;
            for (var j = i + 1; j < Math.Min(i + 8, lines.Length); j++)
            {
                if (!lines[j].Contains("Error Message:", StringComparison.Ordinal))
                    continue;
                for (var k = j + 1; k < Math.Min(j + 4, lines.Length); k++)
                {
                    var r = lines[k].Trim();
                    if (r.Length > 0) { reason = r; break; }
                }
                break;
            }

            result.Add(new FailedTest(name, reason));
        }

        return result;
    }

    private static string ShortTestName(string fqn)
    {
        var parts = fqn.Split('.');
        return parts.Length >= 2 ? $"{parts[^2]}.{parts[^1]}" : fqn;
    }

    private static string Truncate(string s, int max)
        => s.Length <= max ? s : s[..max].TrimEnd() + "…";

    private static string BuildCommentBody(
        int total, int passed, int failed, int skipped, int exitCode,
        CoverletReport? coverage,
        RoslynWarningReport warnings, FormatCheckResult format, int analyzerThreshold,
        bool dryRun, IReadOnlyList<FailedTest> failedTests, CiTestBreakdown breakdown)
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

        var testsFailed    = failed > 0 || exitCode != 0;
        var analyzerFailed = warnings.TotalCount > analyzerThreshold;
        var overallFailed  = testsFailed || analyzerFailed || format.HasViolations;

        var status = overallFailed ? "FAILED" : "PASSED";
        var icon   = overallFailed ? "❌" : "✅";

        sb.AppendLine($"## {icon} CI Test Report — {status}");
        sb.AppendLine();
        sb.AppendLine("| Tests | Passed | Failed | Skipped |");
        sb.AppendLine("|------:|-------:|-------:|--------:|");
        sb.AppendLine($"| {total} | {passed} | {failed} | {skipped} |");

        AppendCategorySection(sb, breakdown);
        AppendFailedTestsSection(sb, failedTests);
        AppendAnalyzerSection(sb, warnings, analyzerThreshold, analyzerFailed);
        AppendFormatSection(sb, format);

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

    // Suites the gate filter (TestCategoryFilter) deliberately skips — surfaced in the report so a
    // reader sees what did NOT run here and how to run it, rather than silently omitting them. These
    // run on the host (the headless CI container has no nested container runtime or browser).
    private static readonly (string Label, string Trait, string RunWith, string Why)[] ExcludedSuites =
    [
        ("Container (Testcontainers / Postgres)", "RequiresContainer", "./dev.ps1 integration",
            "can't start a nested container inside the CI container (#954)"),
        ("UI / E2E (Playwright)", "RequiresE2E", "./dev.ps1 e2e",
            "needs a browser and a running app"),
    ];

    private static void AppendCategorySection(StringBuilder sb, CiTestBreakdown breakdown)
    {
        if (breakdown.IsEmpty)
            return;

        sb.AppendLine();
        sb.AppendLine("### Tests by suite");
        sb.AppendLine();
        sb.AppendLine("| Suite | Passed | Failed | Skipped |");
        sb.AppendLine("|-------|-------:|-------:|--------:|");
        foreach (var c in breakdown.NonEmpty)
            sb.AppendLine($"| {c.Category} | {c.Passed} | {c.Failed} | {c.Skipped} |");

        sb.AppendLine();
        sb.AppendLine("**Excluded by gate filter** (not run here — run on the host):");
        foreach (var e in ExcludedSuites)
            sb.AppendLine($"- {e.Label} — `Category={e.Trait}`, via `{e.RunWith}` ({e.Why})");
    }

    private static void AppendFailedTestsSection(StringBuilder sb, IReadOnlyList<FailedTest> failedTests)
    {
        if (failedTests.Count == 0)
            return;

        const int cap = 25;
        sb.AppendLine();
        sb.AppendLine($"### Failed tests ({failedTests.Count})");
        sb.AppendLine();
        foreach (var ft in failedTests.Take(cap))
        {
            sb.AppendLine(ft.Reason is { Length: > 0 } reason
                ? $"- `{ShortTestName(ft.Name)}` — {Truncate(reason, 160)}"
                : $"- `{ShortTestName(ft.Name)}`");
        }

        if (failedTests.Count > cap)
            sb.AppendLine($"- _…and {failedTests.Count - cap} more_");
    }

    private static void AppendAnalyzerSection(
        StringBuilder sb, RoslynWarningReport warnings, int threshold, bool analyzerFailed)
    {
        sb.AppendLine();
        sb.AppendLine("### Analyzer Warnings");
        sb.AppendLine();

        if (warnings.TotalCount == 0)
        {
            sb.AppendLine("✅ No analyzer warnings.");
            return;
        }

        var icon = analyzerFailed ? "❌" : "⚠️";
        var topStr = warnings.TopCodes.Count > 0
            ? string.Join(", ", warnings.TopCodes.Select(t => $"`{t.Code}` ({t.Count})"))
            : "—";

        sb.AppendLine("| Total | Top Codes |");
        sb.AppendLine("|------:|-----------|");
        sb.AppendLine($"| {icon} {warnings.TotalCount} | {topStr} |");

        if (analyzerFailed)
        {
            sb.AppendLine();
            sb.AppendLine($"> **Gate:** {warnings.TotalCount} warning(s) exceed threshold of {threshold}. Resolve before merging.");
        }
    }

    private static void AppendFormatSection(StringBuilder sb, FormatCheckResult format)
    {
        sb.AppendLine();
        sb.AppendLine("### Format Check");
        sb.AppendLine();

        if (!format.HasViolations)
        {
            sb.AppendLine("✅ No formatting violations.");
            return;
        }

        if (format.ViolatedFiles.Count == 0)
        {
            sb.AppendLine("❌ Formatting violations detected. Run `dotnet format` locally to fix.");
            return;
        }

        sb.AppendLine($"❌ {format.ViolatedFiles.Count} file(s) with formatting violations:");
        sb.AppendLine();
        foreach (var file in format.ViolatedFiles)
            sb.AppendLine($"- `{file}`");
        sb.AppendLine();
        sb.AppendLine("> Run `dotnet format` locally to fix violations.");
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
