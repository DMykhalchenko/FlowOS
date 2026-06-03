using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Audit;
using FlowOS.Tools.GitHub.Config;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Operations;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tools.GitHub.Cli.Commands;

internal static class IssueSyncCommand
{
    private const string FeedbackMarker = "<!-- flowos-issue-process-feedback -->";

    public static async Task<int> ExecuteAsync(IServiceProvider provider, string[] args)
    {
        if (!CommandHelper.TryGetInt(args, "--issue", out var issueNumber))
        {
            Console.Error.WriteLine("Missing --issue parameter.");
            return 1;
        }

        var config = provider.GetRequiredService<FlowOSGitHubConfig>();

        var owner = CommandHelper.Resolve(args, "--owner", config.Repository.Owner);
        var repo = CommandHelper.Resolve(args, "--repo", config.Repository.Name);
        var project = CommandHelper.Resolve(args, "--project", config.Project.Title) ?? "FlowOS Roadmap";
        var projectNodeId = CommandHelper.GetOption(args, "--project-node-id") ?? config.Project.NodeId;
        var auditPath = CommandHelper.GetOption(args, "--audit-out");
        var eventAction = CommandHelper.GetOption(args, "--event-action");

        if (owner is null || repo is null)
        {
            Console.Error.WriteLine("Missing --owner or --repo parameter.");
            return 1;
        }

        var repository = new GitHubRepositoryRef(owner, repo);
        var auditLogger = auditPath is not null ? new AuditLogger(auditPath) : null;

        var operation = new SyncIssueOperation(
            provider.GetRequiredService<IGitHubIssueService>(),
            provider.GetRequiredService<IGitHubProcessGuardService>(),
            provider.GetRequiredService<IGitHubProjectService>());

        var skipNeedsInfoAdd = string.Equals(eventAction, "edited", StringComparison.OrdinalIgnoreCase);
        var result = await operation.ExecuteAsync(
            new SyncIssueCommand(repository, issueNumber, project, auditLogger, skipNeedsInfoAdd, projectNodeId),
            CancellationToken.None).ConfigureAwait(false);
        if (result.IsFailure)
        {
            Console.Error.WriteLine("Issue sync failed: " + string.Join(';', result.Errors));
            return 1;
        }

        var report = result.Value!;
        var pipeline = report.Pipeline;

        Console.WriteLine(pipeline.ToMarkdownSummary($"#{report.Issue.Number} {report.Issue.Title}"));

        // Post or update feedback comment on the issue.
        var issueService = provider.GetRequiredService<IGitHubIssueService>();
        var commentBody = BuildCommentBody(pipeline);
        var existingCommentId = await issueService.FindCommentByMarkerAsync(repository, issueNumber, FeedbackMarker, CancellationToken.None).ConfigureAwait(false);

        if (existingCommentId.IsSuccess && existingCommentId.Value.HasValue)
            await issueService.UpdateCommentAsync(repository, existingCommentId.Value.Value, commentBody, CancellationToken.None).ConfigureAwait(false);
        else
            await issueService.PostCommentAsync(repository, issueNumber, commentBody, CancellationToken.None).ConfigureAwait(false);

        return pipeline.ExitCode;
    }

    private static string BuildCommentBody(global::FlowOS.Tools.GitHub.Process.ProcessPipelineResult pipeline)
    {
        var lines = new System.Text.StringBuilder();
        lines.AppendLine(FeedbackMarker);

        if (pipeline.IsClean && pipeline.Applied.Count == 0)
        {
            lines.AppendLine("FlowOS process check: all required issue fields are complete.");
            return lines.ToString();
        }

        if (pipeline.Applied.Count > 0)
        {
            lines.AppendLine("FlowOS process: the following fixes were applied automatically:");
            foreach (var f in pipeline.Applied)
                lines.AppendLine($"- {f.Message}");
        }

        if (pipeline.ManualOnly.Count > 0)
        {
            lines.AppendLine();
            lines.AppendLine("FlowOS process check found missing items:");
            foreach (var f in pipeline.ManualOnly)
            {
                lines.AppendLine($"- {f.Message}");
                if (f.RecommendedFix is not null)
                    lines.AppendLine($"  - Fix: {f.RecommendedFix}");
            }
            lines.AppendLine();
            lines.AppendLine("Please update this issue to move it toward `Ready` status.");
            lines.AppendLine("Reference: `docs/process/project-management/collaboration-workflow.md`");
        }

        return lines.ToString();
    }
}
