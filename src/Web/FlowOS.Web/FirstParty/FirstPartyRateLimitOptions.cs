// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.FirstParty;

// ADR-0032 §6: 120 requests a minute for a person, in a burst of 30. Section "FirstPartyAuth:RateLimit".
public sealed class FirstPartyRateLimitOptions
{
    public const string SectionName = "FirstPartyAuth:RateLimit";

    public int Burst { get; set; } = 30;

    public int RequestsPerMinute { get; set; } = 120;
}
