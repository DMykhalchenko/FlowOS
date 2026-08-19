// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Practitioner.Domain.TrustLedger;

// DEC-027: until a community governs weighting, the multiplier is neutral (1.0). Neutral() is the
// only public way to construct a meaningful value, so "neutral until community" is a compile-time
// guarantee rather than a config value an operator can fat-finger. AppendActEntry additionally
// rejects any non-neutral value (e.g. a default(TrustMultiplier)) — trust.multiplier_not_neutral.
public readonly record struct TrustMultiplier
{
    public decimal Value { get; private init; }

    public static TrustMultiplier Neutral() => new() { Value = 1.0m };
}
