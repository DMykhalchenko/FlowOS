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

        return mode switch
        {
            GitHubRelationMode.NativePreferred or GitHubRelationMode.NativeOnly =>
                await EnsureNativeRelationAsync(repository, childIssue, parentIssueNumber, childIssueNumber, mode, dryRun, cancellationToken).ConfigureAwait(false),
            GitHubRelationMode.BodyMirrorOnly =>
                await EnsureBodyMirrorAsync(repository, childIssue, parentIssueNumber, childIssueNumber, dryRun, cancellationToken).ConfigureAwait(false),
            _ => Result<RelationPatchResult>.Failure($"Relation mode {mode} does not support mutation."),
        };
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

            var childIssue = childIssueResult.Value!;

            // Native GitHub sub-issue relations are the canonical hierarchy (AGENTS.md). A body-mirror line is
            // only a human-readable fallback and never satisfies the relation on its own — so the native parent
            // is the source of truth here, and a body mirror without a native link reports as Missing (repairable).
            if (childIssue.NativeParentNumber == parent)
            {
                relations.Add(new GitHubIssueRelationInfo(parent, child, $"native sub-issue of #{parent}", defaultRepository, defaultRepository, RelationStatus.Present, RelationEvidenceSource.Native));
                continue;
            }

            if (childIssue.NativeParentNumber is int nativeParent && nativeParent != parent)
            {
                warnings.Add($"Issue {defaultRepository.FullName}#{child} has native parent #{nativeParent} but expected #{parent}.");
                relations.Add(new GitHubIssueRelationInfo(parent, child, $"native sub-issue of #{nativeParent}", defaultRepository, defaultRepository, RelationStatus.Conflicting, RelationEvidenceSource.Native));
                continue;
            }

            var parsedRelations = ParseParentRelations(childIssue.Body, defaultRepository);

            if (parsedRelations.Count == 0)
            {
                relations.Add(new GitHubIssueRelationInfo(parent, child, string.Empty, defaultRepository, defaultRepository, RelationStatus.Missing, RelationEvidenceSource.Missing));
                continue;
            }

            var matchingMirror = parsedRelations.FirstOrDefault(r =>
                r.ParentIssueNumber == parent &&
                string.Equals(r.ParentRepository?.Owner, defaultRepository.Owner, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(r.ParentRepository?.Name, defaultRepository.Name, StringComparison.OrdinalIgnoreCase));

            if (matchingMirror is not null)
            {
                // Body mirror points at the expected parent but the native relation is absent — repairable.
                relations.Add(matchingMirror with { ChildIssueNumber = child, ChildRepository = defaultRepository, Status = RelationStatus.Missing, EvidenceSource = RelationEvidenceSource.BodyMirror });
                continue;
            }

            // A body mirror points at the expected parent number but in a different repository — manual check.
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

            // A different parent number is mirrored in the body.
            var conflictingParents = parsedRelations.Select(r => $"{r.ParentRepository?.FullName ?? defaultRepository.FullName}#{r.ParentIssueNumber}").ToArray();
            warnings.Add($"Issue {defaultRepository.FullName}#{child} has parent(s) [{string.Join(", ", conflictingParents)}] but expected {defaultRepository.FullName}#{parent}.");
            relations.Add(new GitHubIssueRelationInfo(parent, child, string.Empty, defaultRepository, defaultRepository, RelationStatus.Conflicting, RelationEvidenceSource.BodyMirror));
        }

        return Result<FlowOSRelationAuditReport>.Success(new FlowOSRelationAuditReport(defaultRepository, relations, warnings, manualReview));
    }

    private async Task<Result<RelationPatchResult>> EnsureNativeRelationAsync(GitHubRepositoryRef repository, GitHubIssueDetails childIssue, int parentIssueNumber, int childIssueNumber, GitHubRelationMode mode, bool dryRun, CancellationToken cancellationToken)
    {
        if (childIssue.NativeParentNumber == parentIssueNumber)
        {
            return Result<RelationPatchResult>.Success(RelationPatchResult.NoChange());
        }

        if (childIssue.NativeParentNumber is int existingParent && existingParent != parentIssueNumber)
        {
            return Result<RelationPatchResult>.Failure($"Conflicting native parent relation (#{existingParent}) already exists for issue {childIssueNumber}.");
        }

        var parentIssueResult = await _issueService.GetIssueAsync(repository, parentIssueNumber, cancellationToken).ConfigureAwait(false);
        if (parentIssueResult.IsFailure)
        {
            // NativePreferred degrades to a body mirror so the relation is at least recorded; NativeOnly fails hard.
            return mode == GitHubRelationMode.NativePreferred
                ? await EnsureBodyMirrorAsync(repository, childIssue, parentIssueNumber, childIssueNumber, dryRun, cancellationToken).ConfigureAwait(false)
                : Result<RelationPatchResult>.Failure(parentIssueResult.Errors);
        }

        var description = $"native sub-issue relation: #{childIssueNumber} -> parent #{parentIssueNumber}";
        if (dryRun)
        {
            return Result<RelationPatchResult>.Success(new RelationPatchResult(true, childIssue.Body, $"Would add {description}", Array.Empty<string>(), false));
        }

        var addResult = await _issueService.AddSubIssueAsync(parentIssueResult.Value!.NodeId, childIssue.NodeId, dryRun, cancellationToken).ConfigureAwait(false);
        if (addResult.IsFailure)
        {
            return mode == GitHubRelationMode.NativePreferred
                ? await EnsureBodyMirrorAsync(repository, childIssue, parentIssueNumber, childIssueNumber, dryRun, cancellationToken).ConfigureAwait(false)
                : Result<RelationPatchResult>.Failure(addResult.Errors);
        }

        return Result<RelationPatchResult>.Success(new RelationPatchResult(true, childIssue.Body, $"Added {description}", Array.Empty<string>(), false));
    }

    private async Task<Result<RelationPatchResult>> EnsureBodyMirrorAsync(GitHubRepositoryRef repository, GitHubIssueDetails childIssue, int parentIssueNumber, int childIssueNumber, bool dryRun, CancellationToken cancellationToken)
    {
        var existingParents = ParseParentRelations(childIssue.Body, repository);
        var existingNumbers = existingParents.Select(r => r.ParentIssueNumber).ToArray();

        if (existingNumbers.Contains(parentIssueNumber))
        {
            return Result<RelationPatchResult>.Success(RelationPatchResult.NoChange());
        }

        if (existingNumbers.Any(p => p != parentIssueNumber))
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

    private static IReadOnlyList<GitHubIssueRelationInfo> ParseParentRelations(string body, GitHubRepositoryRef childRepository)
    {
        var parsed = RelationBodyMirrorParser.Parse(body, childRepository.Owner, childRepository.Name);
        return parsed.Select(p =>
        {
            var parentRepo = new GitHubRepositoryRef(p.Owner, p.Repo);
            return new GitHubIssueRelationInfo(p.ParentNumber, 0, $"Parent relation: #{p.ParentNumber}", parentRepo, childRepository, RelationStatus.Present, RelationEvidenceSource.BodyMirror);
        }).ToArray();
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
