using System.Text.Json;
using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Services;

namespace FlowOS.Tools.GitHub.Operations;

public sealed record CollectIssueWorkContextCommand(GitHubRepositoryRef Repository, int IssueNumber, string OutputPath);

public sealed record IssueWorkContext(
    int IssueNumber,
    string Title,
    string Body,
    string State,
    string? Milestone,
    IReadOnlyList<string> Labels,
    IReadOnlyList<IssueWorkContextProjectItem> ProjectFields,
    IReadOnlyList<IssueWorkContextRelation> Relations,
    IReadOnlyList<IssueWorkContextComment> Comments,
    IReadOnlyList<string> ManualVerificationRequired,
    DateTimeOffset CollectedAt);

public sealed record IssueWorkContextProjectItem(string Project, IReadOnlyDictionary<string, string> Fields);

public sealed record IssueWorkContextRelation(int ParentIssueNumber, string EvidenceSource);

public sealed record IssueWorkContextComment(long Id, string Author, string Body, DateTimeOffset CreatedAt);

public sealed record CollectIssueWorkContextReport(IssueWorkContext Context, string ArtifactPath);

public sealed class CollectIssueWorkContextOperation
{
    private readonly IGitHubIssueService _issueService;

    public CollectIssueWorkContextOperation(IGitHubIssueService issueService)
    {
        _issueService = issueService;
    }

    public async Task<Result<CollectIssueWorkContextReport>> ExecuteAsync(CollectIssueWorkContextCommand command, CancellationToken cancellationToken)
    {
        var issueResult = await _issueService.GetIssueAsync(command.Repository, command.IssueNumber, cancellationToken).ConfigureAwait(false);
        if (issueResult.IsFailure)
            return Result<CollectIssueWorkContextReport>.Failure(issueResult.Errors);

        var issue = issueResult.Value!;
        var manualVerification = new List<string>();

        var projectFields = issue.ProjectItems
            .Select(p => new IssueWorkContextProjectItem(p.ProjectTitle, p.FieldValues))
            .ToList();

        if (!issue.ProjectItems.Any())
            manualVerification.Add("Project v2 fields not available — verify project membership and field values manually.");

        // Native GitHub sub-issue relations are canonical (AGENTS.md); body mirrors are a fallback. Prefer the
        // native parent, then add any body-mirror parents not already covered natively.
        var relations = new List<IssueWorkContextRelation>();
        if (issue.NativeParentNumber is int nativeParent && nativeParent > 0)
            relations.Add(new IssueWorkContextRelation(nativeParent, "Native"));

        relations.AddRange(RelationBodyMirrorParser.Parse(issue.Body, command.Repository.Owner, command.Repository.Name)
            .Where(r => r.ParentNumber > 0 && r.ParentNumber != issue.NativeParentNumber)
            .Select(r => new IssueWorkContextRelation(r.ParentNumber, "BodyMirror")));

        var commentsResult = await _issueService.ListCommentsAsync(command.Repository, command.IssueNumber, cancellationToken).ConfigureAwait(false);
        IReadOnlyList<IssueWorkContextComment> comments;
        if (commentsResult.IsFailure)
        {
            manualVerification.Add($"Issue comments could not be fetched: {string.Join("; ", commentsResult.Errors)}. Review comments manually before implementation.");
            comments = Array.Empty<IssueWorkContextComment>();
        }
        else
        {
            comments = commentsResult.Value!
                .Select(c => new IssueWorkContextComment(c.Id, c.Author, c.Body, c.CreatedAt))
                .ToList();
        }

        var context = new IssueWorkContext(
            IssueNumber: issue.Number,
            Title: issue.Title,
            Body: issue.Body,
            State: issue.State,
            Milestone: issue.Milestone?.Title,
            Labels: issue.LabelNames.ToList(),
            ProjectFields: projectFields,
            Relations: relations,
            Comments: comments,
            ManualVerificationRequired: manualVerification,
            CollectedAt: DateTimeOffset.UtcNow);

        var artifactPath = command.OutputPath;
        var dir = Path.GetDirectoryName(artifactPath);
        if (!string.IsNullOrWhiteSpace(dir))
            Directory.CreateDirectory(dir);

        var json = JsonSerializer.Serialize(context, new JsonSerializerOptions { WriteIndented = true });
        await File.WriteAllTextAsync(artifactPath, json, cancellationToken).ConfigureAwait(false);

        return Result<CollectIssueWorkContextReport>.Success(new CollectIssueWorkContextReport(context, artifactPath));
    }
}
