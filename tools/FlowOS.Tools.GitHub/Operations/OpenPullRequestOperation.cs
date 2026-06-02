using System.Text;
using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.LocalRules.Models;
using FlowOS.Tools.GitHub.Models;

namespace FlowOS.Tools.GitHub.Operations;

public sealed record OpenPullRequestCommand(
    GitHubRepositoryRef Repository,
    string Branch,
    string BaseBranch,
    int LinkedIssueNumber,
    FlowOSPullRequestTemplateDefinition Template);

public sealed record OpenPullRequestReport(int PullRequestNumber, string Url, string GeneratedBody);

public sealed class OpenPullRequestOperation
{
    private readonly IGitHubIssueService _issueService;
    private readonly IGitHubPullRequestService _pullRequestService;

    public OpenPullRequestOperation(IGitHubIssueService issueService, IGitHubPullRequestService pullRequestService)
    {
        _issueService = issueService;
        _pullRequestService = pullRequestService;
    }

    public async Task<Result<OpenPullRequestReport>> ExecuteAsync(OpenPullRequestCommand command, CancellationToken cancellationToken)
    {
        var issueResult = await _issueService.GetIssueAsync(command.Repository, command.LinkedIssueNumber, cancellationToken).ConfigureAwait(false);
        if (issueResult.IsFailure)
            return Result<OpenPullRequestReport>.Failure(issueResult.Errors);

        var issue = issueResult.Value!;
        var body = GeneratePullRequestBody(issue, command.Template);
        var title = $"{StripIssueTypePrefix(issue.Title)} (#{issue.Number})";

        var createResult = await _pullRequestService.CreatePullRequestAsync(
            command.Repository, title, command.Branch, command.BaseBranch, body, cancellationToken).ConfigureAwait(false);

        if (createResult.IsFailure)
            return Result<OpenPullRequestReport>.Failure(createResult.Errors);

        var (prNumber, prUrl) = createResult.Value!;
        return Result<OpenPullRequestReport>.Success(new OpenPullRequestReport(prNumber, prUrl, body));
    }

    private static string GeneratePullRequestBody(GitHubIssueDetails issue, FlowOSPullRequestTemplateDefinition template)
    {
        var body = issue.Body ?? string.Empty;
        var traceIds = ExtractSection(body, "Trace IDs:") ?? "TRC-TBD (fill in before merge)";

        var sb = new StringBuilder();
        sb.AppendLine("## Summary");
        sb.AppendLine();
        sb.AppendLine($"<!-- Generated from #{issue.Number}: {issue.Title} -->");
        sb.AppendLine($"<!-- Describe what changed and why. Expand on issue context as needed. -->");
        sb.AppendLine();

        sb.AppendLine("## Related Issues");
        sb.AppendLine();
        sb.AppendLine($"Closes #{issue.Number}");
        sb.AppendLine();

        sb.AppendLine("## Scope / Impact");
        sb.AppendLine();
        var scope = ExtractSection(body, "## Scope");
        if (scope is not null)
            sb.AppendLine(scope.Trim());
        else
            sb.AppendLine("<!-- List what changed. Fill in from issue scope. -->");
        sb.AppendLine();
        sb.AppendLine("- [ ] Tenant boundaries reviewed");
        sb.AppendLine("- [ ] Security/privacy impact reviewed");
        sb.AppendLine("- [ ] Audit impact reviewed");
        sb.AppendLine();

        sb.AppendLine("## Validation");
        sb.AppendLine();
        var ac = ExtractSection(body, "## Acceptance criteria");
        if (ac is not null)
        {
            sb.AppendLine("Acceptance criteria from issue:");
            sb.AppendLine(ac.Trim());
        }
        else
        {
            sb.AppendLine("<!-- Describe how this was verified. -->");
        }
        sb.AppendLine();
        sb.AppendLine("- [ ] Tests pass");
        sb.AppendLine("- [ ] Manually verified");
        sb.AppendLine("- Commands run / reason not run:");
        sb.AppendLine();

        sb.AppendLine("## Traceability");
        sb.AppendLine();
        sb.AppendLine($"- Trace IDs: {traceIds}");
        sb.AppendLine();

        sb.AppendLine("## Notes");
        sb.AppendLine();
        sb.AppendLine("<!-- Optional: risks, rollback plan, follow-up work -->");

        return sb.ToString();
    }

    private static string? ExtractSection(string body, string sectionHeader)
    {
        var idx = body.IndexOf(sectionHeader, StringComparison.OrdinalIgnoreCase);
        if (idx < 0) return null;

        var start = body.IndexOf('\n', idx);
        if (start < 0) return null;
        start++;

        // find next ## heading
        var next = body.IndexOf("\n## ", start, StringComparison.Ordinal);
        return next < 0
            ? body.Substring(start).Trim()
            : body.Substring(start, next - start).Trim();
    }

    private static string StripIssueTypePrefix(string title)
    {
        foreach (var prefix in new[] { "[Epic] ", "[Feature] ", "[Task] ", "[Bug] " })
        {
            if (title.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return title.Substring(prefix.Length);
        }
        return title;
    }
}
