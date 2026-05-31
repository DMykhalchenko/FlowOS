namespace FlowOS.Tools.GitHub.Milestone;

public enum MilestoneNormalizationClassification { SafeToApply, RequiresConfirmation, ManualOnly, Info }

public enum MilestoneNormalizationActionType { Missing, Mismatch, Ambiguous, UnknownGitHub }

public sealed record MilestoneNormalizationAction(
    string Title,
    MilestoneNormalizationClassification Classification,
    MilestoneNormalizationActionType ActionType,
    string Reason,
    int? GitHubNumber = null
);

public sealed record MilestoneNormalizeReport(
    DateTimeOffset GeneratedAt,
    string Repository,
    bool DryRun,
    IReadOnlyList<MilestoneNormalizationAction> Actions
)
{
    public int SafeToApplyCount => Actions.Count(a => a.Classification == MilestoneNormalizationClassification.SafeToApply);
    public int RequiresConfirmationCount => Actions.Count(a => a.Classification == MilestoneNormalizationClassification.RequiresConfirmation);
    public int ManualOnlyCount => Actions.Count(a => a.Classification == MilestoneNormalizationClassification.ManualOnly);
    public int InfoCount => Actions.Count(a => a.Classification == MilestoneNormalizationClassification.Info);
}
