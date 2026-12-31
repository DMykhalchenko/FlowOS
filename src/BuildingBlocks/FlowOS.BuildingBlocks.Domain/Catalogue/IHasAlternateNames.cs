// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Domain.Catalogue;

/// <summary>
/// A place with other names (DEC-412 item 6, owner 2026-11-16): the one table of them lives in <c>config/catalogues/cities.json</c>. The public pages are
/// Ukrainian only; a Russian-speaking visitor is reached by the place's other names — as <c>alternateName</c> in JSON-LD, and once, naturally, in a
/// parenthesis in the text («Поділ (Подол)») — never as a sentence, a title or a heading, never hidden text or <c>meta keywords</c>.
/// </summary>
public interface IHasAlternateNames
{
    string NameUk { get; }

    /// <summary>Every other spelling, Cyrillic and Latin, in the order of the table. <c>NameUk</c> itself is never in it.</summary>
    IReadOnlyList<string> AlternateNames { get; }
}

public static class PlaceNames
{
    /// <summary>The Cyrillic other name the parenthesis uses — the first of the table that is not the Ukrainian name — or null when the place has none.</summary>
    public static string? CyrillicAlternate(this IHasAlternateNames place) =>
        place.AlternateNames.FirstOrDefault(n => n.Any(c => c is >= '\u0400' and <= '\u04FF') && !string.Equals(n, place.NameUk, StringComparison.Ordinal));

    /// <summary>«Поділ (Подол)» for a place with a Cyrillic other name (a Ukrainian spoken one when the table writes it first: «Лівобережна (Лівий берег)»), the plain name for one without. For the first natural mention in a text only.</summary>
    public static string WithRussianInParentheses(this IHasAlternateNames place) =>
        place.CyrillicAlternate() is { } other ? $"{place.NameUk} ({other})" : place.NameUk;
}
