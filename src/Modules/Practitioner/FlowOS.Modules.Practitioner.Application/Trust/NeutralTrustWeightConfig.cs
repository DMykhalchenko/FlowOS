using FlowOS.Modules.Practitioner.Domain.TrustLedger;

namespace FlowOS.Modules.Practitioner.Application.Trust;

// Placeholder neutral pricing for the M6 neutral phase. Values are NOT governance-final — they are
// a structural stand-in until #1098 externalises the table to versioned JSON under CODEOWNERS
// (DEC-027 / DEC-030 A). Only positive/neutral acts are priced; breach (penalty) acts carry no
// configured weight in M6 — a single entry floors at 0 (invariant 5), so a negative delta would be
// inert. Penalties activate only with the M7 act taxonomy and a multiplier/floor policy, so
// appending an unpriced act is rejected (trust.weight_not_configured_for_act).
public sealed class NeutralTrustWeightConfig : ITrustWeightConfig
{
    private static readonly WeightConfigVersion NeutralV1 = new("neutral-v1");

    private static readonly IReadOnlyDictionary<TrustActType, decimal> BaseDeltas =
        new Dictionary<TrustActType, decimal>
        {
            [TrustActType.BookingMadeOnTime] = 1m,
            [TrustActType.SessionCompleted] = 1m,
            [TrustActType.AttendanceConfirmed] = 1m,
            [TrustActType.ReviewLeftForSession] = 1m,
            [TrustActType.CancellationWithSufficientNotice] = 1m,
            [TrustActType.PorukaGranted] = 1m,
            [TrustActType.SubstitutionHandledWithNotice] = 1m,
            [TrustActType.ModulePublished] = 1m,
            [TrustActType.ModuleInstalled] = 1m,
            [TrustActType.ModuleDeprecatedWithNotice] = 1m,
        };

    public bool TryResolveBaseDelta(WeightConfigVersion version, TrustActType actType, out TrustDelta baseDelta)
    {
        baseDelta = default;

        if (version != NeutralV1 || !BaseDeltas.TryGetValue(actType, out var value))
            return false;

        baseDelta = new TrustDelta(value);
        return true;
    }
}
