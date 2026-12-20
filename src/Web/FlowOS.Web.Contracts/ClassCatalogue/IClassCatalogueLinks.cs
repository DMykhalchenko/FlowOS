// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.BuildingBlocks.Domain.Catalogue;

namespace FlowOS.Web.ClassCatalogue;

/// <summary>A link into the catalogue: its path and the words of it («Ще йога у Києві ›»).</summary>
public sealed record ClassCatalogueLink(string Path, string Label);

/// <summary>
/// The links that lead INTO the catalogue from the rest of the site (visibility baseline §4.5, owner's answers D52-C13): a space's and a teacher's «Ще {група} {місто} ›», the landing's direction chips, and the
/// one question «does the catalogue exist». Every link is conditional on its target not being Absent — never a link to a 404, never a link while the release flag is off (the resolver answers Absent for all then).
/// </summary>
public interface IClassCatalogueLinks
{
    /// <summary>«Ще йога у Києві ›» for a space: the group with the most classes of that space, in its city (or online); null when that page does not exist or the space has no class.</summary>
    Task<ClassCatalogueLink?> ForSpaceAsync(string spaceSlug, CancellationToken cancellationToken);

    /// <summary>«У гіді: йога на Подолі ›» for a space (#10476, boards SpaceSched / DeskSpacePublic): the published guide of the district the space's classes are placed in; null when the space has no district or no guide names it.</summary>
    Task<ClassCatalogueLink?> GuideForSpaceAsync(string spaceSlug, CancellationToken cancellationToken);

    /// <summary>The same for a teacher, by the slug of the public profile.</summary>
    Task<ClassCatalogueLink?> ForTeacherAsync(string teacherSlug, CancellationToken cancellationToken);

    /// <summary>The page a landing direction chip leads to: the page of the discipline group of that direction, in the city that has the most classes of it. Null when the direction has no group page, or more than one (no map is invented).</summary>
    Task<ClassCatalogueLink?> ForDirectionAsync(string directionKey, CancellationToken cancellationToken);

    /// <summary>The page of all classes of a city, or null when it does not exist — a door must not lead to a 404.</summary>
    Task<string?> CityPathAsync(string city, CancellationToken cancellationToken);

    /// <summary>Whether <c>/classes</c> exists — the directory tab and the help line are drawn only then.</summary>
    Task<bool> CatalogueExistsAsync(CancellationToken cancellationToken);
}
