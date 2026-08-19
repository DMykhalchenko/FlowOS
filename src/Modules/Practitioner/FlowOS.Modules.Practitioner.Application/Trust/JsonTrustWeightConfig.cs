// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.Modules.Practitioner.Domain.TrustLedger;

namespace FlowOS.Modules.Practitioner.Application.Trust;

// DEC-030 A — base_delta and the weight version come from versioned JSON under CODEOWNERS
// (config/trust/weights.<version>.json), loaded read-only at startup; platform-level, never
// tenant-overridable (blueprint §7). The config's multiplier is intentionally NOT surfaced: in M6
// the handler forces TrustMultiplier.Neutral(), so 1.0 is the source of truth regardless of config.
public sealed class JsonTrustWeightConfig : ITrustWeightConfig
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    private readonly WeightConfigVersion _version;
    private readonly IReadOnlyDictionary<TrustActType, decimal> _baseDeltas;

    private JsonTrustWeightConfig(WeightConfigVersion version, IReadOnlyDictionary<TrustActType, decimal> baseDeltas)
    {
        _version = version;
        _baseDeltas = baseDeltas;
    }

    public static JsonTrustWeightConfig FromJson(string json)
    {
        var document = JsonSerializer.Deserialize<WeightsDocument>(json, Options)
            ?? throw new InvalidOperationException("Trust weight config is empty.");

        if (string.IsNullOrWhiteSpace(document.WeightVersion))
            throw new InvalidOperationException("Trust weight config is missing weightVersion.");

        var baseDeltas = new Dictionary<TrustActType, decimal>();
        foreach (var (act, delta) in document.BaseDelta ?? new Dictionary<string, decimal>())
        {
            // Reject numeric keys (Enum.TryParse would silently map "5" to an ordinal) and any value
            // that is not a defined act name; casing is forgiven for governance authors.
            if (int.TryParse(act, out _)
                || !Enum.TryParse<TrustActType>(act, ignoreCase: true, out var actType)
                || !Enum.IsDefined(actType))
                throw new InvalidOperationException($"Trust weight config has an unknown act type: {act}.");

            baseDeltas[actType] = delta;
        }

        return new JsonTrustWeightConfig(new WeightConfigVersion(document.WeightVersion), baseDeltas);
    }

    public bool TryResolveBaseDelta(WeightConfigVersion version, TrustActType actType, out TrustDelta baseDelta)
    {
        baseDelta = default;

        if (version != _version || !_baseDeltas.TryGetValue(actType, out var value))
            return false;

        baseDelta = new TrustDelta(value);
        return true;
    }

    // The file's `multiplier` is intentionally not bound: M6 forces TrustMultiplier.Neutral(), so it
    // is documentation/forward-shape only and unmapped JSON properties are ignored.
    private sealed record WeightsDocument(
        string WeightVersion,
        IReadOnlyDictionary<string, decimal>? BaseDelta);
}
