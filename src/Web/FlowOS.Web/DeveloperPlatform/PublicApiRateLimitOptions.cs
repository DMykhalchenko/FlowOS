// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.DeveloperPlatform;

// ADR-0028 §8. Defaults to be measured, not promises.
public sealed class PublicApiRateLimitOptions
{
    public const string SectionName = "DeveloperPlatform:RateLimit";

    public int RequestsPerMinute { get; set; } = 300;
    public int Burst { get; set; } = 60;
    public int PerAddressPerMinute { get; set; } = 60;
}
