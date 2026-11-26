// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.PlatformAdmin;

/// <summary>The price of one SMS in hryvnias — configuration, never a constant in code (D34-K-O2).</summary>
public interface ISmsPriceSource
{
    decimal PricePerCodeUah { get; }
}

/// <summary>
/// #7553 / D34-O2 — the sum shown beside the count of SMS codes. An ESTIMATE by construction: the count is an upper bound
/// on the SMS actually sent (<see cref="SmsSpendSummary.IssuedCount"/>) and the price is the configured one, not the
/// provider's invoice, so the figure is always drawn with «≈».
/// </summary>
public readonly record struct SmsSpendEstimate(int Codes, decimal PricePerCodeUah, decimal EstimatedUah)
{
    public static SmsSpendEstimate From(int codes, decimal pricePerCodeUah) =>
        new(codes, pricePerCodeUah, decimal.Round(codes * pricePerCodeUah, 0, MidpointRounding.AwayFromZero));
}
