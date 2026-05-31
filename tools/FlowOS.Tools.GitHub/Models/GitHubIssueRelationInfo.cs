namespace FlowOS.Tools.GitHub.Models;

public enum RelationStatus
{
    Present,
    Missing,
    Conflicting,
    Ambiguous,
    ManualVerificationRequired
}

public enum RelationEvidenceSource
{
    Native,
    BodyMirror,
    Missing,
    Fallback
}

public sealed record GitHubIssueRelationInfo(
    int ParentIssueNumber,
    int ChildIssueNumber,
    string RelationText,
    GitHubRepositoryRef? ParentRepository = null,
    GitHubRepositoryRef? ChildRepository = null,
    RelationStatus Status = RelationStatus.Present,
    RelationEvidenceSource EvidenceSource = RelationEvidenceSource.BodyMirror);
