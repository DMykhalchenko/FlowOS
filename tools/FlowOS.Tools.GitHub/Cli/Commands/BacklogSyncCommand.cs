using FlowOS.Tools.GitHub.Cli.Report;
using FlowOS.Tools.GitHub.Config;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Operations;
using Microsoft.Extensions.DependencyInjection;
using System.Text;

namespace FlowOS.Tools.GitHub.Cli.Commands;

internal static class BacklogSyncCommand
{
    public static async Task<int> ExecuteAsync(IServiceProvider provider, string[] args)
    {
        var config = provider.GetRequiredService<FlowOSGitHubConfig>();

        var owner = CommandHelper.Resolve(args, "--owner", config.Repository.Owner);
        var repo = CommandHelper.Resolve(args, "--repo", config.Repository.Name);
        var project = CommandHelper.Resolve(args, "--project", config.Project.Title) ?? "FlowOS Roadmap";
        var projectNodeId = CommandHelper.GetOption(args, "--project-node-id") ?? config.Project.NodeId;
        var dryRun = CommandHelper.HasFlag(args, "--dry-run");
        var includeClosed = CommandHelper.HasFlag(args, "--include-closed");
        var detailsLimit = CommandHelper.TryGetInt(args, "--details-limit", out var parsedDetailsLimit)
            ? Math.Max(0, parsedDetailsLimit)
            : 10;
        var reportWriter = new CommandReportWriter("backlog sync", CommandHelper.GetOption(args, "--report-out"));

        if (owner is null || repo is null)
        {
            Console.Error.WriteLine("Missing --owner or --repo parameter.");
            await reportWriter.WriteAsync(1).ConfigureAwait(false);
            return 1;
        }

        var repository = new GitHubRepositoryRef(owner, repo);
        var operation = provider.GetRequiredService<BulkSyncOperation>();

        var result = await operation.ExecuteAsync(
            new BulkSyncCommand(repository, project, projectNodeId, dryRun, includeClosed),
            CancellationToken.None).ConfigureAwait(false);

        if (result.IsFailure)
        {
            Console.Error.WriteLine("Bulk sync failed: " + string.Join(';', result.Errors));
            foreach (var e in result.Errors)
                reportWriter.AddError(e);
            await reportWriter.WriteAsync(1).ConfigureAwait(false);
            return 1;
        }

        var report = result.Value!;
        var mode = report.DryRun ? " (dry-run)" : string.Empty;

        Console.WriteLine(RenderReport(report, mode, detailsLimit));

        if (report.Errors.Count > 0)
        {
            Console.WriteLine();
            Console.WriteLine("Errors:");
            foreach (var (issueNumber, error) in report.Errors)
            {
                Console.WriteLine($"  #{issueNumber}: {error}");
                reportWriter.AddError(error, target: $"#{issueNumber}");
            }
        }

        reportWriter.SetProcessed(report.Total);
        for (var i = 0; i < report.Failed; i++)
            reportWriter.AddError("sync failed", target: "see errors above");

        var exitCode = report.Failed > 0 ? 2 : 0;
        await reportWriter.WriteAsync(exitCode).ConfigureAwait(false);
        return exitCode;
    }

    private static string RenderReport(BulkSyncReport report, string mode, int detailsLimit)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Backlog sync complete{mode}: {report.Total} issues scanned.");
        sb.AppendLine($"  Applied:      {report.Changed}");
        sb.AppendLine($"  Planned:      {report.Planned}");
        sb.AppendLine($"  Unchanged:    {report.Unchanged}");
        sb.AppendLine($"  Manual only:  {report.ManualOnly}");
        sb.AppendLine($"  Failed:       {report.Failed}");

        var applied = report.Details.Where(d => d.Applied.Count > 0).Take(detailsLimit).ToArray();
        var planned = report.Details.Where(d => d.Planned.Count > 0).Take(detailsLimit).ToArray();
        var manual = report.Details.Where(d => d.ManualOnly.Count > 0).Take(detailsLimit).ToArray();

        AppendDetailSection(sb, "Applied details", applied, d => d.Applied);
        AppendDetailSection(sb, "Planned details", planned, d => d.Planned);
        AppendDetailSection(sb, "Manual-only details", manual, d => d.ManualOnly);

        var shownIssueNumbers = applied
            .Concat(planned)
            .Concat(manual)
            .Select(d => d.IssueNumber)
            .Distinct()
            .Count();
        var hidden = report.Details.Count - shownIssueNumbers;
        if (hidden > 0)
        {
            sb.AppendLine();
            sb.AppendLine($"Details truncated: {hidden} additional issue(s) had findings.");
        }

        return sb.ToString().TrimEnd();
    }

    private static void AppendDetailSection(
        StringBuilder sb,
        string title,
        IReadOnlyList<BulkSyncIssueDetail> details,
        Func<BulkSyncIssueDetail, IReadOnlyList<string>> actionSelector)
    {
        if (details.Count == 0)
            return;

        sb.AppendLine();
        sb.AppendLine($"{title}:");

        foreach (var detail in details)
        {
            sb.AppendLine($"  #{detail.IssueNumber}: {detail.Title}");
            foreach (var action in actionSelector(detail).Take(3))
                sb.AppendLine($"    - {action}");

            var remaining = actionSelector(detail).Count - 3;
            if (remaining > 0)
                sb.AppendLine($"    - ... {remaining} more action(s)");
        }
    }
}
