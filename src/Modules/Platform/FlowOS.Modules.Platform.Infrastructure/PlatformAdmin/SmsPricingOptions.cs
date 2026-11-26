// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.PlatformAdmin;
using Microsoft.Extensions.Options;

namespace FlowOS.Modules.Platform.Infrastructure.PlatformAdmin;

/// <summary>#7553 / D34-K-O2 — the price of one SMS code, bound from <c>Platform:SmsPricing</c>. 1.26 ₴ is the
/// provider's tariff at the time of D32-K-A5; changing it is a configuration change, not a code change.</summary>
public sealed class SmsPricingOptions
{
    public const string SectionName = "Platform:SmsPricing";

    public const decimal DefaultPricePerCodeUah = 1.26m;

    public decimal PricePerCodeUah { get; set; } = DefaultPricePerCodeUah;
}

public sealed class ConfiguredSmsPriceSource : ISmsPriceSource
{
    private readonly IOptions<SmsPricingOptions> _options;

    public ConfiguredSmsPriceSource(IOptions<SmsPricingOptions> options) => _options = options;

    public decimal PricePerCodeUah => _options.Value.PricePerCodeUah is > 0m and var p ? p : SmsPricingOptions.DefaultPricePerCodeUah;
}
