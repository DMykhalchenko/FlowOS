// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Geo;

/// <summary>
/// D52-P8 (#7444): the one way the address of a space is written on a public or personal line — «вул. Сагайдачного, 12, Київ · 2 поверх».
/// The clarification (floor, yard, entrance) follows the address after « · »; blank adds nothing. Not for structured data or a map query: those
/// keep the street and the city only, because a floor is not part of a postal address a search engine or a router can use.
/// </summary>
public static class SpaceAddress
{
    public const string NoteSeparator = " · ";

    /// <summary>«street, city · note», each part optional; null when there is nothing to say.</summary>
    public static string? Line(string? street, string? locality, string? note)
        => Join(NoteSeparator, Postal(street, locality), Clean(note));

    /// <summary>«city · note» — the second line of a block whose first line is the street itself (the «Умови» sheet).</summary>
    public static string? SecondLine(string? locality, string? note)
        => Join(NoteSeparator, Clean(locality), Clean(note));

    private static string? Postal(string? street, string? locality)
        => Join(", ", Clean(street), Clean(locality));

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string? Join(string separator, string? first, string? second)
        => (first, second) switch
        {
            (null, null) => null,
            (null, _) => second,
            (_, null) => first,
            _ => first + separator + second,
        };
}
