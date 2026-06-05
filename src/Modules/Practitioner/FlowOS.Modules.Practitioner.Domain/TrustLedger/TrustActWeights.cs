namespace FlowOS.Modules.Practitioner.Domain.TrustLedger;

// DEC-027: weight parameters are community-governed, not hardcoded.
// This object is loaded from versioned configuration, not from constants.
// All threshold and delta values must be published openly (TRC-CONSTITUTION-001 Article III-B).
public sealed class TrustActWeights
{
    private readonly IReadOnlyDictionary<TrustMilestone, decimal> _milestoneThresholds;

    public TrustActWeights(IReadOnlyDictionary<TrustMilestone, decimal> milestoneThresholds)
    {
        if (milestoneThresholds is null || milestoneThresholds.Count == 0)
            throw new InvalidOperationException("trust.weights_thresholds_required");

        _milestoneThresholds = milestoneThresholds;
    }

    public decimal ThresholdFor(TrustMilestone milestone) =>
        _milestoneThresholds.TryGetValue(milestone, out var threshold)
            ? threshold
            : throw new InvalidOperationException($"trust.threshold_not_configured_for_{milestone}");

    // Placeholder defaults — to be replaced by community-governed configuration (DEC-027).
    public static TrustActWeights Placeholder() => new(new Dictionary<TrustMilestone, decimal>
    {
        [TrustMilestone.Учень] = 10m,
        [TrustMilestone.Практик] = 50m,
        [TrustMilestone.Майстер] = 200m,
        [TrustMilestone.Наставник] = 500m,
    });
}
