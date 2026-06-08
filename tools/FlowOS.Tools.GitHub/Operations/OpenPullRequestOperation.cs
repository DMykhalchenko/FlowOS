using System.Text;
using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.LocalRules.Models;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.ProjectFields;
using FlowOS.Tools.GitHub.Services;

namespace FlowOS.Tools.GitHub.Operations;

public sealed record OpenPullRequestCommand(
    GitHubRepositoryRef Repository,
    string Branch,
    string BaseBranch,
    int LinkedIssueNumber,
    FlowOSPullRequestTemplateDefinition Template,
    string? ProjectTitle = null,
    string? ProjectNodeId = null);

public sealed record OpenPullRequestReport(
    int PullRequestNumber,
    string Url,
    string GeneratedBody,
    IReadOnlyList<string> ManualVerificationRequired);

public sealed class OpenPullRequestOperation
{
    private const string InReviewStatus = "In Review";
    private const string StatusFieldName = "Status";

    private static readonly HashSet<string> ProjectSyncableFields = new(StringComparer.OrdinalIgnoreCase)
    {
        "Priority", "Domain", "Work Type", "Size", "Risk", "Readiness", "Owner Role", "Team",
        "Target Milestone", "Trace IDs",
    };

    private readonly IGitHubIssueService _issueService;
    private readonly IGitHubPullRequestService _pullRequestService;
    private readonly IGitHubProjectService _projectService;

    public OpenPullRequestOperation(
        IGitHubIssueService issueService,
        IGitHubPullRequestService pullRequestService,
        IGitHubProjectService projectService)
    {
        _issueService = issueService;
        _pullRequestService = pullRequestService;
        _projectService = projectService;
    }

    public async Task<Result<OpenPullRequestReport>> ExecuteAsync(OpenPullRequestCommand command, CancellationToken cancellationToken)
    {
        var issueResult = await _issueService.GetIssueAsync(command.Repository, command.LinkedIssueNumber, cancellationToken).ConfigureAwait(false);
        if (issueResult.IsFailure)
            return Result<OpenPullRequestReport>.Failure(issueResult.Errors);

        var issue = issueResult.Value!;
        var bodyContext = BuildPullRequestBodyContext(issue);
        var body = GeneratePullRequestBody(issue, bodyContext, command.Template);
        var title = $"{StripIssueTypePrefix(issue.Title)} (#{issue.Number})";

        var createResult = await _pullRequestService.CreatePullRequestAsync(
            command.Repository, title, command.Branch, command.BaseBranch, body, cancellationToken).ConfigureAwait(false);

        if (createResult.IsFailure)
            return Result<OpenPullRequestReport>.Failure(createResult.Errors);

        var (prNumber, prUrl) = createResult.Value!;
        var manualVerification = new List<string>(bodyContext.ManualVerificationRequired);
        manualVerification.AddRange(await TryCarryOverSupportedMetadataAsync(command.Repository, prNumber, issue, command, cancellationToken).ConfigureAwait(false));

        return Result<OpenPullRequestReport>.Success(new OpenPullRequestReport(prNumber, prUrl, body, manualVerification));
    }

    private async Task<IReadOnlyList<string>> TryCarryOverSupportedMetadataAsync(
        GitHubRepositoryRef repository,
        int pullRequestNumber,
        GitHubIssueDetails issue,
        OpenPullRequestCommand command,
        CancellationToken cancellationToken)
    {
        var manualVerification = new List<string>();
        var prResult = await _pullRequestService.GetPullRequestAsync(repository, pullRequestNumber, cancellationToken).ConfigureAwait(false);
        if (prResult.IsFailure)
        {
            manualVerification.Add($"PR metadata carry-over could not be verified automatically: {string.Join("; ", prResult.Errors)}. Manually verify milestone, labels, and Project v2 metadata on PR #{pullRequestNumber}.");
            return manualVerification;
        }

        var pr = prResult.Value!;
        var labels = issue.LabelNames.Where(label => !string.IsNullOrWhiteSpace(label)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (labels.Length > 0)
        {
            var labelResult = await _issueService.AddLabelsAsync(repository, pr.NodeId, labels, cancellationToken).ConfigureAwait(false);
            if (labelResult.IsFailure)
                manualVerification.Add($"Labels were not carried over automatically: {string.Join("; ", labelResult.Errors)}. Manually apply labels: {string.Join(", ", labels)}.");
        }

        if (!string.IsNullOrWhiteSpace(issue.Milestone?.Title))
        {
            var milestoneResult = await _issueService.SetMilestoneAsync(pr.NodeId, repository, issue.Milestone.Title, cancellationToken).ConfigureAwait(false);
            if (milestoneResult.IsFailure)
                manualVerification.Add($"Milestone was not carried over automatically: {string.Join("; ", milestoneResult.Errors)}. Manually set PR milestone to '{issue.Milestone.Title}'.");
        }

        if (!string.IsNullOrWhiteSpace(command.ProjectTitle))
        {
            var projectNodeId = string.IsNullOrWhiteSpace(command.ProjectNodeId) ? null : new GitHubNodeId(command.ProjectNodeId);
            var project = new GitHubProjectRef(repository.Owner, command.ProjectTitle, projectNodeId);
            var addResult = await _projectService.AddItemToProjectAsync(project, pr.NodeId, cancellationToken).ConfigureAwait(false);
            if (addResult.IsSuccess)
            {
                var itemId = addResult.Value!;
                var prStatusResult = await _projectService.SetProjectFieldValueAsync(itemId, StatusFieldName, InReviewStatus, cancellationToken).ConfigureAwait(false);
                if (prStatusResult.IsFailure)
                    manualVerification.Add($"PR #{pullRequestNumber} project Status was not set automatically: {string.Join("; ", prStatusResult.Errors)}. Manually set Status to '{InReviewStatus}'.");

                var inferred = IssueFieldValueInferrer.Infer(issue.LabelNames.ToList(), issue.Milestone?.Title, issue.Body);
                foreach (var (fieldName, fieldValue) in inferred)
                {
                    if (!ProjectSyncableFields.Contains(fieldName))
                        continue;
                    await _projectService.SetProjectFieldValueAsync(itemId, fieldName, fieldValue, cancellationToken).ConfigureAwait(false);
                }
                manualVerification.Add($"PR #{pullRequestNumber} added to project '{command.ProjectTitle}' with inferred fields. Verify Iteration, Quarter, and any other manual-only fields.");
            }
            else
            {
                manualVerification.Add($"PR #{pullRequestNumber} could not be added to project '{command.ProjectTitle}' automatically: {string.Join("; ", addResult.Errors)}. Add manually and set project fields.");
            }
        }
        else if (issue.ProjectItems.Any())
        {
            foreach (var item in issue.ProjectItems)
            {
                var fields = item.FieldValues.Any()
                    ? string.Join(", ", item.FieldValues.Select(kv => $"{kv.Key}={kv.Value}"))
                    : "no field values";
                manualVerification.Add($"Project v2 metadata is Manual Verification Required: add PR #{pullRequestNumber} to '{item.ProjectTitle}' and verify fields ({fields}).");
            }
        }

        foreach (var item in issue.ProjectItems)
        {
            var result = await _projectService.SetProjectFieldValueAsync(item.ItemId, StatusFieldName, InReviewStatus, cancellationToken).ConfigureAwait(false);
            if (result.IsFailure)
                manualVerification.Add($"Linked issue #{issue.Number} project Status was not set automatically in '{item.ProjectTitle}': {string.Join("; ", result.Errors)}. Manually set Status to '{InReviewStatus}'.");
        }

        return manualVerification;
    }

    private static PullRequestBodyContext BuildPullRequestBodyContext(GitHubIssueDetails issue)
    {
        var body = issue.Body ?? string.Empty;
        var traceIds = ExtractLineValue(body, "Trace IDs") ?? ExtractHeadingValue(body, "Trace IDs");
        var commandQueryScope = ExtractLineValue(body, "Command/Query Scope");
        var invariants = ExtractLineValue(body, "Invariants Covered");
        var events = ExtractLineValue(body, "Events Affected");
        var parentIssue = ExtractParentIssueNumber(body, issue.Repository);
        var validationExpectations = ExtractValidationExpectations(body);

        // Chore and documentation issues carry no domain trace and frequently no runtime
        // validation; treat absent traceability/validation as N/A instead of flagging it.
        var traceabilityOptional = IsTraceabilityOptional(issue.LabelNames);

        var manualVerification = new List<string>();
        if (string.IsNullOrWhiteSpace(traceIds))
        {
            if (traceabilityOptional)
            {
                traceIds = "N/A";
            }
            else
            {
                traceIds = "TRC-TBD (Manual Verification Required before merge)";
                manualVerification.Add("Trace IDs missing or not parseable from linked issue. Manually verify PR traceability before merge.");
            }
        }

        if (string.IsNullOrWhiteSpace(validationExpectations) && !traceabilityOptional)
        {
            manualVerification.Add("Validation expectations missing or not parseable from linked issue. Manually document commands/tests before merge.");
        }

        return new PullRequestBodyContext(
            TraceIds: traceIds!,
            CommandQueryScope: commandQueryScope,
            Invariants: invariants,
            Events: events,
            ParentIssueNumber: parentIssue,
            ValidationExpectations: validationExpectations,
            ManualVerificationRequired: manualVerification);
    }

    private static string GeneratePullRequestBody(GitHubIssueDetails issue, PullRequestBodyContext context, FlowOSPullRequestTemplateDefinition template)
    {
        var sb = new StringBuilder();
        sb.AppendLine("## Summary");
        sb.AppendLine();
        sb.AppendLine($"<!-- Generated from #{issue.Number}: {issue.Title} -->");
        var objective = ExtractFirstAvailableSection(issue.Body, "Task objective", "Feature summary", "Bug summary", "Context");
        sb.AppendLine(objective ?? "<!-- Describe what changed and why. Expand on issue context as needed. -->");
        sb.AppendLine();

        sb.AppendLine("## Related Issues");
        sb.AppendLine();
        sb.AppendLine($"Closes #{issue.Number}");
        if (context.ParentIssueNumber is not null && context.ParentIssueNumber.Value != issue.Number)
        {
            sb.AppendLine($"Related: #{context.ParentIssueNumber.Value}");
        }
        sb.AppendLine();

        sb.AppendLine("## Scope / Impact");
        sb.AppendLine();
        var scope = ExtractFirstAvailableSection(issue.Body, "Scope", "Tenant and role impact");
        if (scope is not null)
            sb.AppendLine(scope.Trim());
        else
            sb.AppendLine("<!-- List what changed. Fill in from issue scope. -->");
        sb.AppendLine();
        sb.AppendLine("Issue metadata:");
        sb.AppendLine($"- Milestone: {issue.Milestone?.Title ?? "None"}");
        sb.AppendLine($"- Labels: {(issue.LabelNames.Any() ? string.Join(", ", issue.LabelNames) : "None")}");
        sb.AppendLine($"- Project context: {FormatProjectContext(issue.ProjectItems)}");
        sb.AppendLine();
        sb.AppendLine("- [ ] Tenant boundaries reviewed");
        sb.AppendLine("- [ ] Security/privacy impact reviewed");
        sb.AppendLine("- [ ] Audit impact reviewed");
        sb.AppendLine();

        sb.AppendLine("## Validation");
        sb.AppendLine();
        if (!string.IsNullOrWhiteSpace(context.ValidationExpectations))
        {
            sb.AppendLine("Validation expectations from issue:");
            sb.AppendLine(context.ValidationExpectations.Trim());
        }
        else
        {
            sb.AppendLine("Manual Verification Required: linked issue did not include parseable validation expectations.");
        }
        sb.AppendLine();
        sb.AppendLine("- [ ] Tests pass");
        sb.AppendLine("- [ ] Manually verified");
        sb.AppendLine("- Commands run / reason not run:");
        sb.AppendLine();

        sb.AppendLine("## Traceability");
        sb.AppendLine();
        sb.AppendLine($"- Trace IDs: {context.TraceIds}");
        sb.AppendLine($"- Command/Query Scope: {context.CommandQueryScope ?? "N/A"}");
        sb.AppendLine($"- Invariants: {context.Invariants ?? "N/A"}");
        sb.AppendLine($"- Events: {context.Events ?? "N/A"}");
        sb.AppendLine();

        sb.AppendLine("## Notes");
        sb.AppendLine();
        if (context.ManualVerificationRequired.Any())
        {
            sb.AppendLine("Manual Verification Required:");
            foreach (var item in context.ManualVerificationRequired)
            {
                sb.AppendLine($"- {item}");
            }
            sb.AppendLine();
        }
        sb.AppendLine("<!-- Optional: risks, rollback plan, follow-up work -->");

        return sb.ToString();
    }

    private static string? ExtractFirstAvailableSection(string body, params string[] sectionHeaders)
        => sectionHeaders.Select(section => ExtractSection(body, section)).FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));

    private static string? ExtractSection(string body, string sectionHeader)
    {
        var lines = body.Replace("\r\n", "\n").Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].Trim();
            if (!LabelMatches(line, sectionHeader))
            {
                continue;
            }

            var inline = ValueAfterLabel(line, sectionHeader);
            var values = new List<string>();
            if (!string.IsNullOrWhiteSpace(inline))
            {
                values.Add(inline);
            }

            for (var j = i + 1; j < lines.Length; j++)
            {
                var next = lines[j].TrimEnd();
                if (LooksLikeIssueFieldLabel(next))
                {
                    break;
                }

                values.Add(next);
            }

            var value = string.Join(Environment.NewLine, values).Trim();
            return string.IsNullOrWhiteSpace(value) ? null : value;
        }

        return null;
    }

    private static string? ExtractLineValue(string body, string label)
    {
        foreach (var rawLine in body.Replace("\r\n", "\n").Split('\n'))
        {
            var line = rawLine.Trim();
            if (!LabelMatches(line, label))
            {
                continue;
            }

            var value = ValueAfterLabel(line, label);
            if (!string.IsNullOrWhiteSpace(value))
            {
                return value.Trim();
            }
        }

        return null;
    }

    private static string? ExtractValidationExpectations(string body)
        => ExtractFirstAvailableSection(
            body,
            "Validation",
            "Test plan",
            "Definition of done for this task",
            "Acceptance criteria",
            "Epic acceptance criteria",
            "Regression Test Needed");

    private static int? ExtractParentIssueNumber(string body, GitHubRepositoryRef repository)
    {
        var parsed = RelationBodyMirrorParser.Parse(body, repository.Owner, repository.Name);
        var parent = parsed.FirstOrDefault().ParentNumber;
        if (parent > 0)
        {
            return parent;
        }

        var parentSection = ExtractSection(body, "Parent relation");
        if (string.IsNullOrWhiteSpace(parentSection))
        {
            return null;
        }

        foreach (var token in parentSection.Split(new[] { ' ', '\t', '\r', '\n', '/', '#' }, StringSplitOptions.RemoveEmptyEntries))
        {
            if (int.TryParse(token, out var number))
            {
                return number;
            }
        }

        return null;
    }

    private static bool LabelMatches(string line, string label)
    {
        var normalized = line.TrimStart('#', ' ', '\t');
        return normalized.Equals(label, StringComparison.OrdinalIgnoreCase) ||
               normalized.StartsWith(label + ":", StringComparison.OrdinalIgnoreCase);
    }

    // Resolves the value of a Markdown section heading ("## Trace IDs") whose value sits on a
    // following line, returning the first non-empty, non-heading line. Complements ExtractLineValue,
    // which only reads the inline "Trace IDs: ..." form.
    private static string? ExtractHeadingValue(string body, string label)
    {
        var lines = body.Replace("\r\n", "\n").Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].Trim();
            if (!line.StartsWith("#", StringComparison.Ordinal))
                continue;
            if (!line.TrimStart('#', ' ', '\t').Equals(label, StringComparison.OrdinalIgnoreCase))
                continue;

            for (var j = i + 1; j < lines.Length; j++)
            {
                var next = lines[j].Trim();
                if (string.IsNullOrWhiteSpace(next))
                    continue;
                if (next.StartsWith("#", StringComparison.Ordinal))
                    break;
                return next;
            }

            return null;
        }

        return null;
    }

    private static bool IsTraceabilityOptional(IEnumerable<string> labels)
        => labels.Any(label =>
            label.Equals("type:chore", StringComparison.OrdinalIgnoreCase) ||
            label.Equals("domain:documentation", StringComparison.OrdinalIgnoreCase));

    private static string? ValueAfterLabel(string line, string label)
    {
        var normalized = line.TrimStart('#', ' ', '\t');
        if (normalized.StartsWith(label + ":", StringComparison.OrdinalIgnoreCase))
        {
            return normalized.Substring(label.Length + 1).Trim();
        }

        return null;
    }

    private static bool LooksLikeIssueFieldLabel(string line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return false;
        }

        var labels = new[]
        {
            "Parent relation", "Task objective", "Feature summary", "Context", "Scope",
            "Acceptance criteria", "Definition of done for this task", "Tenant and role impact",
            "Test plan", "Target milestone", "Project", "Trace IDs", "Command/Query Scope",
            "Invariants Covered", "Events Affected"
        };

        return labels.Any(label => LabelMatches(line.Trim(), label));
    }

    private static string FormatProjectContext(IReadOnlyList<GitHubProjectItemInfo> projectItems)
    {
        if (!projectItems.Any())
        {
            return "None";
        }

        return string.Join("; ", projectItems.Select(item =>
        {
            var fields = item.FieldValues.Any()
                ? string.Join(", ", item.FieldValues.Select(kv => $"{kv.Key}={kv.Value}"))
                : "no field values";
            return $"{item.ProjectTitle} ({fields})";
        }));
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

    private sealed record PullRequestBodyContext(
        string TraceIds,
        string? CommandQueryScope,
        string? Invariants,
        string? Events,
        int? ParentIssueNumber,
        string? ValidationExpectations,
        IReadOnlyList<string> ManualVerificationRequired);
}
