using System.Text;
using System.Text.Json;
using FlowOS.Tools.GitHub.Config;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Notifications;
using FlowOS.Tools.GitHub.Operations;
using FlowOS.Tools.GitHub.StateExport.Models;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace FlowOS.Tools.GitHub.Daemon;

internal sealed class ScheduledReportService(
    DaemonStateStore stateStore,
    FlowOSGitHubConfig config,
    BulkSyncOperation bulkSyncOperation,
    ExportGitHubStateOperation exportOperation,
    GenerateProjectHealthReportOperation healthReportOperation,
    EvaluateIterationCandidatesOperation iterationCandidatesOperation,
    ILogger<ScheduledReportService> logger) : BackgroundService
{
    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan DailyThreshold = TimeSpan.FromHours(23);
    private static readonly TimeSpan WeeklyThreshold = TimeSpan.FromHours(167); // 6d 23h
    private static readonly TimeSpan HealthSummaryThreshold = TimeSpan.FromHours(12); // twice daily

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private const string SnapshotPath = ".tmp/flowos/state/github-state.json";
    private const string HealthReportPath = "docs/reports/project-health.md";
    private const string IterationReportPath = "docs/reports/current-iteration.md";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Scheduled report service started. Check interval: {Interval}s.", CheckInterval.TotalSeconds);

        using var timer = new PeriodicTimer(CheckInterval);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await TickAsync(stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Unhandled error in scheduled report tick.");
            }

            await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false);
        }

        logger.LogInformation("Scheduled report service stopped.");
    }

    private async Task TickAsync(CancellationToken ct)
    {
        var state = await stateStore.LoadAsync(ct).ConfigureAwait(false);
        var now = DateTimeOffset.UtcNow;

        var dailyDue = state.LastBacklogSync is null || (now - state.LastBacklogSync.Value) > DailyThreshold;
        var weeklyDue = state.LastHealthReport is null || (now - state.LastHealthReport.Value) > WeeklyThreshold;
        var healthSummaryDue = state.LastHealthSummary is null || (now - state.LastHealthSummary.Value) > HealthSummaryThreshold;

        if (!dailyDue && !weeklyDue && !healthSummaryDue)
            return;

        if (dailyDue)
            state = await RunDailyTasksAsync(state, ct).ConfigureAwait(false);

        // The health report and summary publish from the snapshot — refresh it just-in-time so the
        // figures are current, not up to a day stale. Skipped when the daily task already exported a
        // fresh snapshot this tick.
        if ((weeklyDue || healthSummaryDue) && !dailyDue)
            await ExportSnapshotAsync(ct).ConfigureAwait(false);

        if (weeklyDue)
            state = await RunWeeklyTasksAsync(state, ct).ConfigureAwait(false);

        if (healthSummaryDue)
            state = await RunHealthSummaryAsync(state, ct).ConfigureAwait(false);
    }

    private async Task ExportSnapshotAsync(CancellationToken ct)
    {
        var repo = new GitHubRepositoryRef(config.Repository.Owner, config.Repository.Name);
        Directory.CreateDirectory(Path.GetDirectoryName(SnapshotPath)!);
        await RunTaskAsync("state-export", async () =>
        {
            var result = await exportOperation.ExecuteAsync(
                new ExportGitHubStateCommand(repo, config.Project.Title, SnapshotPath), ct).ConfigureAwait(false);
            if (result.IsFailure)
                throw new InvalidOperationException(string.Join("; ", result.Errors));
            logger.LogInformation("State export written to: {Path}.", SnapshotPath);
        }).ConfigureAwait(false);
    }

    private async Task<DaemonState> RunDailyTasksAsync(DaemonState state, CancellationToken ct)
    {
        logger.LogInformation("Daily tasks starting.");
        var repo = new GitHubRepositoryRef(config.Repository.Owner, config.Repository.Name);
        var project = config.Project.Title;
        var now = DateTimeOffset.UtcNow;

        await RunTaskAsync("backlog-sync", async () =>
        {
            var result = await bulkSyncOperation.ExecuteAsync(
                new BulkSyncCommand(repo, project), ct).ConfigureAwait(false);
            if (result.IsFailure)
                throw new InvalidOperationException(string.Join("; ", result.Errors));
            logger.LogInformation("Backlog sync: {Total} issues scanned, {Changed} changed.", result.Value!.Total, result.Value.Changed);
        }).ConfigureAwait(false);

        await ExportSnapshotAsync(ct).ConfigureAwait(false);

        await RunTaskAsync("context-index", async () =>
        {
            await RebuildContextIndexAsync(ct).ConfigureAwait(false);
        }).ConfigureAwait(false);

        state = state with { LastBacklogSync = now, LastStateExport = now };
        await stateStore.SaveAsync(state, CancellationToken.None).ConfigureAwait(false);
        logger.LogInformation("Daily tasks complete.");
        return state;
    }

    private async Task<DaemonState> RunWeeklyTasksAsync(DaemonState state, CancellationToken ct)
    {
        logger.LogInformation("Weekly tasks starting.");
        var now = DateTimeOffset.UtcNow;

        await RunTaskAsync("health-report", async () =>
        {
            var snapshot = await LoadSnapshotAsync(ct).ConfigureAwait(false);
            if (snapshot is null) return;

            var result = healthReportOperation.Execute(new GenerateProjectHealthReportCommand(snapshot, SnapshotPath));
            if (result.IsFailure)
                throw new InvalidOperationException(string.Join("; ", result.Errors));

            Directory.CreateDirectory(Path.GetDirectoryName(HealthReportPath)!);
            await File.WriteAllTextAsync(HealthReportPath, BuildHealthMarkdown(result.Value!), ct).ConfigureAwait(false);
            logger.LogInformation("Health report written to: {Path}.", HealthReportPath);
        }).ConfigureAwait(false);

        await RunTaskAsync("iteration-candidates", async () =>
        {
            var snapshot = await LoadSnapshotAsync(ct).ConfigureAwait(false);
            if (snapshot is null) return;

            var result = iterationCandidatesOperation.Execute(new EvaluateIterationCandidatesCommand(snapshot));
            if (result.IsFailure)
                throw new InvalidOperationException(string.Join("; ", result.Errors));

            Directory.CreateDirectory(Path.GetDirectoryName(IterationReportPath)!);
            await File.WriteAllTextAsync(IterationReportPath, BuildIterationMarkdown(result.Value!), ct).ConfigureAwait(false);
            logger.LogInformation("Iteration candidates report written to: {Path}.", IterationReportPath);
        }).ConfigureAwait(false);

        state = state with { LastHealthReport = now };
        await stateStore.SaveAsync(state, CancellationToken.None).ConfigureAwait(false);
        logger.LogInformation("Weekly tasks complete.");
        return state;
    }

    private async Task<DaemonState> RunHealthSummaryAsync(DaemonState state, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;

        await RunTaskAsync("health-summary-notify", async () =>
        {
            var snapshot = await LoadSnapshotAsync(ct).ConfigureAwait(false);
            if (snapshot is null) return;

            var result = healthReportOperation.Execute(new GenerateProjectHealthReportCommand(snapshot, SnapshotPath));
            if (result.IsFailure)
                throw new InvalidOperationException(string.Join("; ", result.Errors));

            DesktopNotifier.Send(NotificationMessages.HealthSummary(result.Value!));
            logger.LogInformation("Health-summary notification sent (verdict: {Verdict}).", result.Value!.Summary.Verdict);
        }).ConfigureAwait(false);

        // Advance the cursor even when the snapshot is missing, so a perpetually-absent snapshot does
        // not recompile-and-fail on every tick. The next snapshot export reopens the 12h window.
        state = state with { LastHealthSummary = now };
        await stateStore.SaveAsync(state, CancellationToken.None).ConfigureAwait(false);
        return state;
    }

    private async Task RunTaskAsync(string taskName, Func<Task> task)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            await task().ConfigureAwait(false);
            logger.LogInformation("Task '{Task}' completed in {Elapsed}ms.", taskName, sw.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Task '{Task}' failed after {Elapsed}ms. Continuing.", taskName, sw.ElapsedMilliseconds);
        }
    }

    private async Task RebuildContextIndexAsync(CancellationToken ct)
    {
        var contextTool = FindContextToolPath();
        if (contextTool is null)
        {
            logger.LogWarning("flowos-context not found on PATH; skipping context index rebuild.");
            return;
        }

        await RunProcessAsync(contextTool, "index build", ct).ConfigureAwait(false);
        await RunProcessAsync(contextTool, "guide build", ct).ConfigureAwait(false);
    }

    private async Task RunProcessAsync(string exe, string arguments, CancellationToken ct)
    {
        var psi = new System.Diagnostics.ProcessStartInfo(exe, arguments)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };

        using var process = System.Diagnostics.Process.Start(psi)
            ?? throw new InvalidOperationException($"Failed to start process: {exe} {arguments}");

        await process.WaitForExitAsync(ct).ConfigureAwait(false);

        if (process.ExitCode != 0)
        {
            var stderr = await process.StandardError.ReadToEndAsync(ct).ConfigureAwait(false);
            throw new InvalidOperationException($"'{exe} {arguments}' exited with code {process.ExitCode}: {stderr.Trim()}");
        }
    }

    private static string? FindContextToolPath()
    {
        var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        var separator = Path.PathSeparator;
        var candidates = new[] { "flowos-context", "flowos-context.exe" };

        foreach (var dir in pathEnv.Split(separator, StringSplitOptions.RemoveEmptyEntries))
        {
            foreach (var name in candidates)
            {
                var full = Path.Combine(dir, name);
                if (File.Exists(full))
                    return full;
            }
        }

        return null;
    }

    private async Task<FlowOSGitHubStateSnapshot?> LoadSnapshotAsync(CancellationToken ct)
    {
        if (!File.Exists(SnapshotPath))
        {
            logger.LogWarning("Snapshot not found at {Path}; skipping snapshot-dependent tasks.", SnapshotPath);
            return null;
        }

        try
        {
            var json = await File.ReadAllTextAsync(SnapshotPath, ct).ConfigureAwait(false);
            return JsonSerializer.Deserialize<FlowOSGitHubStateSnapshot>(json, JsonOptions);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to deserialize snapshot from {Path}.", SnapshotPath);
            return null;
        }
    }

    private static string BuildHealthMarkdown(Health.Models.ProjectHealthReport report)
    {
        var s = report.Summary;
        var sb = new StringBuilder();
        sb.AppendLine("# FlowOS Project Health Dashboard");
        sb.AppendLine();
        sb.AppendLine($"**Generated:** {report.GeneratedAt}  ");
        sb.AppendLine($"**Snapshot:** `{report.Snapshot}`  ");
        sb.AppendLine($"**Verdict:** `{s.Verdict}`");
        sb.AppendLine();
        sb.AppendLine("## Summary");
        sb.AppendLine();
        sb.AppendLine("| Metric | Count |");
        sb.AppendLine("|--------|-------|");
        sb.AppendLine($"| Open issues | {s.TotalOpenIssues} |");
        sb.AppendLine($"| Open pull requests | {s.TotalOpenPullRequests} |");
        sb.AppendLine($"| Critical findings | {s.CriticalCount} |");
        sb.AppendLine($"| Warning findings | {s.WarningCount} |");
        sb.AppendLine();
        AppendHealthSection(sb, "Missing Parent Relations", "critical", report.MissingParentRelations);
        AppendHealthSection(sb, "Blocked Issues", "critical", report.BlockedIssues);
        AppendHealthSection(sb, "Open Issues in Closed Milestones", "critical", report.IssuesInClosedMilestones);
        AppendHealthSection(sb, "Missing Traceability", "warning", report.MissingTraceability);
        AppendHealthSection(sb, "Missing Milestones", "warning", report.MissingMilestones);
        AppendHealthSection(sb, "Missing Project Assignments", "warning", report.MissingProjectAssignments);
        AppendHealthSection(sb, "Stale Issues (needs-info)", "warning", report.StaleIssues);
        AppendHealthSection(sb, "Orphaned Pull Requests", "warning", report.OrphanedPullRequests);
        sb.AppendLine("---");
        sb.AppendLine("_Generated by `flowos-github daemon` scheduled report._");
        return sb.ToString();
    }

    private static void AppendHealthSection(StringBuilder sb, string heading, string kind,
        IReadOnlyList<Health.Models.HealthFinding> findings)
    {
        var emoji = kind == "critical" ? "🔴" : "🟡";
        sb.AppendLine($"## {emoji} {heading} ({findings.Count})");
        sb.AppendLine();
        if (findings.Count == 0)
        {
            sb.AppendLine("_No findings._");
        }
        else
        {
            sb.AppendLine("| # | Detail |");
            sb.AppendLine("|---|--------|");
            foreach (var f in findings)
            {
                var num = f.IssueNumber.HasValue ? $"[#{f.IssueNumber}](../../issues/{f.IssueNumber})" : "—";
                sb.AppendLine($"| {num} | {f.Detail.Replace("|", "\\|")} |");
            }
        }
        sb.AppendLine();
    }

    private static string BuildIterationMarkdown(IReadOnlyList<Delivery.Models.IterationCandidate> candidates)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# FlowOS Current Iteration Candidates");
        sb.AppendLine();
        sb.AppendLine($"**Generated:** {DateTimeOffset.UtcNow:yyyy-MM-dd HH:mm} UTC");
        sb.AppendLine($"**Candidates:** {candidates.Count}");
        sb.AppendLine();

        if (candidates.Count == 0)
        {
            sb.AppendLine("_No iteration candidates found._");
        }
        else
        {
            sb.AppendLine("| # | Priority | Size (pts) | Title |");
            sb.AppendLine("|---|----------|-----------|-------|");
            foreach (var c in candidates)
            {
                var sizeMark = c.SizeMissing ? "?" : string.Empty;
                sb.AppendLine($"| #{c.IssueNumber} | P{c.Priority} | {c.SizePoints}{sizeMark} | {c.Title.Replace("|", "\\|")} |");
            }
        }

        sb.AppendLine();
        sb.AppendLine("---");
        sb.AppendLine("_Generated by `flowos-github daemon` scheduled report._");
        return sb.ToString();
    }
}
