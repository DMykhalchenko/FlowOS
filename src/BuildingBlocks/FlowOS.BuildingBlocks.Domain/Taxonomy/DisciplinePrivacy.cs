// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Domain.Taxonomy;

/// <summary>Which disciplines are private, by their place in the list. One rule for the host and for the app, which carries the list inside itself (#13932).</summary>
public static class DisciplinePrivacy
{
    // D49-D12: the direction «Психологічна підтримка» and the family «Після поранень» (the «Для кого» audiences are not disciplines and never reach this list).
    public static bool IsConfidential(string? direction, string? family) =>
        string.Equals(direction, "psychological-support", StringComparison.OrdinalIgnoreCase)
        || string.Equals(family, "post-injury", StringComparison.OrdinalIgnoreCase);

    // DEC-452: the confidential ones, rehabilitation and first aid.
    public static bool IsSensitive(string? direction, string? family) =>
        IsConfidential(direction, family)
        || string.Equals(direction, "rehabilitation", StringComparison.OrdinalIgnoreCase)
        || string.Equals(direction, "first-aid-safety", StringComparison.OrdinalIgnoreCase);
}
