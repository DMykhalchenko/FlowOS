// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.ClassCatalogue;

/// <summary>
/// How much the catalogue has to say about one page: the classes and the distinct teachers on it. <c>City</c> is a city slug or
/// <see cref="FlowOS.BuildingBlocks.Domain.Catalogue.ICityReference.OnlineSlug"/>; <c>Group</c> null is the city's page as a whole; <c>District</c> is a district slug
/// of the city for the page of one group in one district (#10317), null otherwise. Counts only — nothing here names a person, a space or a student.
/// </summary>
public sealed record ClassCataloguePage(string City, string? Group, int Classes, int Teachers, string? District = null)
{
    public ClassCataloguePageState State => ClassCatalogueThresholds.Evaluate(Classes, Teachers);
}

/// <summary>
/// What the read found: every page that has at least one qualifying class, and what it did not place. The unplaced counts are
/// the honest half of the report — a class the catalogue could not put on a page is the reason a page looks thinner than the
/// supply, and a total that hides them reads as «nothing is missing».
/// </summary>
public sealed record ClassCatalogueSupply(
    DateTimeOffset FromUtc,
    DateTimeOffset ToUtc,
    IReadOnlyList<ClassCataloguePage> Pages,
    int ClassesConsidered,
    int NotPlaced,
    IReadOnlyDictionary<string, int> NotPlacedByReason,
    IReadOnlyList<string> UnknownLocalities);
