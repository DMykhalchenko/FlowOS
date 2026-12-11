// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Domain.Catalogue;

/// <summary>
/// A city that has a class-catalogue page (#9976, visibility baseline §4.1). <c>Slug</c> is the URL segment
/// (<c>kyiv</c>), <c>LocativeUk</c> the form a Ukrainian sentence needs («у Києві») — stored, never derived, because a
/// declension cannot be computed from a name. <c>Aliases</c> are the spellings a geocoder returns for the same place.
/// </summary>
public sealed record City(string Slug, string NameUk, string LocativeUk, IReadOnlyList<string> Aliases) : IHasAlternateNames
{
    /// <summary>The other names of the city for structured data and the one parenthesis in the text (DEC-412 item 6); see <see cref="IHasAlternateNames"/>.</summary>
    public IReadOnlyList<string> AlternateNames { get; init; } = [];

    /// <summary>The name an English page prints (#12647); null falls back to <c>NameUk</c>, so a city without one is never blank.</summary>
    public string? NameEn { get; init; }

    /// <summary>The neighbourhoods a space of this city may pick from (#10213); empty when the city has no list.</summary>
    public IReadOnlyList<District> Districts { get; init; } = [];

    public bool TryGetDistrict(string? slug, out District district)
    {
        district = Districts.FirstOrDefault(d => string.Equals(d.Slug, slug, StringComparison.Ordinal))!;
        return district is not null;
    }
}
