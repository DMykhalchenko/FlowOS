// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Domain.Catalogue;

/// <summary>
/// A neighbourhood of a city, the name people search by («Поділ» for «йога на Подолі», #10213, visibility baseline §4.6). Not a
/// geocoder micro-district and not an administrative raion. <c>Slug</c> is what a space stores and the last segment of the reserved
/// <c>/classes/{city}/{group}/{district}</c> route, so it never changes once a space holds it; <c>LocativeUk</c> («на Подолі») is
/// written, never derived. <c>AlternateNames</c> are the other spellings of the place (DEC-412 item 6): see <see cref="IHasAlternateNames"/>.
/// </summary>
public sealed record District(string Slug, string NameUk, string LocativeUk, IReadOnlyList<string>? AlternateNames = null, string? NameEn = null) : IHasAlternateNames
{
    IReadOnlyList<string> IHasAlternateNames.AlternateNames => AlternateNames ?? [];
}
