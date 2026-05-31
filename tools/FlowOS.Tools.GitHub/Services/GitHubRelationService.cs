using System.Text.RegularExpressions;
using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Process;

namespace FlowOS.Tools.GitHub.Services;

internal sealed class GitHubRelationService : IGitHubRelationService
{
    private readonly IGitHubIssueService _issueService;

    public GitHubRelationService(IGitHubIssueService issueService)
    {
        _issueService = issueService;
    }

    public async Task<Result<RelationPatchResult>> EnsureParentRelationAsync(GitHubRepositoryRef repository, int parentIssueNumber, int childIssueNumber, GitHubRelationMode mode, bool dryRun, CancellationToken cancellationToken)
    {
        var childIssueResult = await _issueService.GetIssueAsync(repository, childIssueNumber, cancellationToken).ConfigureAwait(false);
        if (childIssueResult.IsFailure)
        {
            return Result<RelationPatchResult>.Failure(childIssueResult.Errors);
        }

        var childIssue = childIssueResult.Value!;
        var existingParents = ParseParentRelations(childIssue.Body, repository);
        var existingNumbers = existingParents.Select(r => r.ParentIssueNumber).ToArray();

        if (existingNumbers.Contains(parentIssueNumber))
        {
            return Result<RelationPatchResult>.Success(RelationPatchResult.NoChange());
        }

        if (existingNumbers.Any() && existingNumbers.Any(p => p != parentIssueNumber))
        {
            return Result<RelationPatchResult>.Failure($"Conflicting parent relation already exists for issue {childIssueNumber}.");
        }

        var patchText = BuildParentRelationLine(parentIssueNumber);
        var updatedBody = AppendRelationLine(childIssue.Body, patchText);
        if (dryRun)
        {
            return Result<RelationPatchResult>.Success(new RelationPatchResult(true, updatedBody, $"Would append relation line: {patchText}", Array.Empty<string>(), false));
        }

        var updateResult = await _issueService.UpdateIssueBodyAsync(childIssue.NodeId, updatedBody, dryRun, cancellationToken).ConfigureAwait(false);
        if (updateResult.IsFailure)
        {
            return Result<RelationPatchResult>.Failure(updateResult.Errors);
        }

        return Result<RelationPatchResult>.Success(new RelationPatchResult(true, updatedBody, $"Appended relation line: {patchText}", Array.Empty<string>(), false));
    }

    public async Task<Result<FlowOSRelationAuditReport>> AuditRelationsAsync(IReadOnlyDictionary<int, int> backlogMap, GitHubRepositoryRef defaultRepository, GitHubRelationMode mode, CancellationToken cancellationToken)
    {
        var relations = new List<GitHubIssueRelationInfo>();
        var warnings = new List<string>();
        var manualReview = new List<string>();

        foreach (var (child, parent) in backlogMap)
        {
            if (parent <= 0)
            {
                warnings.Add($"Child issue {defaultRepository.FullName}#{child} has no parent mapping.");
                continue;
            }

            var childIssueResult = await _issueService.GetIssueAsync(defaultRepository, child, cancellationToken).ConfigureAwait(false);
            if (childIssueResult.IsFailure)
            {
                warnings.Add($"Could not fetch {defaultRepository.FullName}#{child}: {string.Join("; ", childIssueResult.Errors)}");
                relations.Add(new GitHubIssueRelationInfo(parent, child, string.Empty, defaultRepository, defaultRepository, RelationStatus.Missing, RelationEvidenceSource.Missing));
                continue;
            }

            var body = childIssueResult.Value!.Body;
            var parsedRelations = ParseParentRelations(body, defaultRepository);

            if (parsedRelations.Count == 0)
            {
                relations.Add(new GitHubIssueRelationInfo(parent, child, string.Empty, defaultRepository, defaultRepository, RelationStatus.Missing, RelationEvidenceSource.Missing));
                continue;
            }

            var matchingRelation = parsedRelations.FirstOrDefault(r =>
                r.ParentIssueNumber == parent &&
                string.Equals(r.ParentRepository?.Owner, defaultRepository.Owner, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(r.ParentRepository?.Name, defaultRepository.Name, StringComparison.OrdinalIgnoreCase));

            if (matchingRelation is not null)
            {
                relations.Add(matchingRelation with { ChildIssueNumber = child, ChildRepository = defaultRepository, Status = RelationStatus.Present });
                continue;
            }

            // Check if a different parent exists in a different repo - requires manual verification.
            var crossRepoRelation = parsedRelations.FirstOrDefault(r =>
                r.ParentIssueNumber == parent &&
                (!string.Equals(r.ParentRepository?.Owner, defaultRepository.Owner, StringComparison.OrdinalIgnoreCase) ||
                 !string.Equals(r.ParentRepository?.Name, defaultRepository.Name, StringComparison.OrdinalIgnoreCase)));

            if (crossRepoRelation is not null)
            {
                var note = $"Issue {defaultRepository.FullName}#{child} has parent #{parent} but in repository {crossRepoRelation.ParentRepository?.FullName ?? "unknown"} rather than {defaultRepository.FullName}.";
                manualReview.Add(note);
                relations.Add(crossRepoRelation with { ChildIssueNumber = child, ChildRepository = defaultRepository, Status = RelationStatus.ManualVerificationRequired });
                continue;
            }

            // A different parent number is present.
            var conflictingParents = parsedRelations.Select(r => $"{r.ParentRepository?.FullName ?? defaultRepository.FullName}#{r.ParentIssueNumber}").ToArray();
            warnings.Add($"Issue {defaultRepository.FullName}#{child} has parent(s) [{string.Join(", ", conflictingParents)}] but expected {defaultRepository.FullName}#{parent}.");
            relations.Add(new GitHubIssueRelationInfo(parent, child, string.Empty, defaultRepository, defaultRepository, RelationStatus.Conflicting, RelationEvidenceSource.BodyMirror));
        }

        return Result<FlowOSRelationAuditReport>.Success(new FlowOSRelationAuditReport(defaultRepository, relations, warnings, manualReview));
    }

    // Parses "Parent relation: #<number>" and "Parent relation: https://github.com/owner/repo/issues/<number>" from issue body.
    // Short form (#number) is resolved relative to childRepository.
    private static IReadOnlyList<GitHubIssueRelationInfo> ParseParentRelations(string body, GitHubRepositoryRef childRepository)
    {
        var results = new List<GitHubIssueRelationInfo>();
        foreach (var line in body.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var trimmed = line.Trim();
            if (!trimmed.StartsWith("Parent relation:", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var parts = trimmed.Substring("Parent relation:".Length).Trim();

            // Try full GitHub URL first: https://github.com/owner/repo/issues/123
            var urlMatch = Regex.Match(parts, @"https://github\.com/([^/]+)/([^/]+)/issues/(\d+)", RegexOptions.IgnoreCase);
            if (urlMatch.Success)
            {
                var owner = urlMatch.Groups[1].Value;
                var repo = urlMatch.Groups[2].Value;
                var number = int.Parse(urlMatch.Groups[3].Value);
                var parentRepo = new GitHubRepositoryRef(owner, repo);
                results.Add(new GitHubIssueRelationInfo(number, 0, trimmed, parentRepo, childRepository, RelationStatus.Present, RelationEvidenceSource.BodyMirror));
                continue;
            }

            // Short form: #123 — resolved against child's repository
            if (parts.StartsWith("#") && int.TryParse(parts.Substring(1), out var shortNumber))
            {
                results.Add(new GitHubIssueRelationInfo(shortNumber, 0, trimmed, childRepository, childRepository, RelationStatus.Present, RelationEvidenceSource.BodyMirror));
            }
        }

        return results;
    }

    private static string BuildParentRelationLine(int parentIssueNumber) => $"Parent relation: #{parentIssueNumber}";

    private static string AppendRelationLine(string body, string relationLine)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return relationLine;
        }

        return body.TrimEnd() + "\n\n" + relationLine;
    }
}
