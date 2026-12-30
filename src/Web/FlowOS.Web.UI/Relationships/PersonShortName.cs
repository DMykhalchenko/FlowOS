// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Relationships;

public static class PersonShortName
{
    /// <summary>«Марія Б.» (boards MySeekRequests, ActualNext): the first name and the initial of the last. Null for a blank name.</summary>
    public static string? Of(string? displayName)
    {
        var parts = displayName?.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) ?? [];
        return parts.Length switch
        {
            0 => null,
            1 => parts[0],
            _ => $"{parts[0]} {char.ToUpperInvariant(parts[^1][0])}.",
        };
    }
}
