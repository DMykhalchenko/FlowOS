// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.ClassCatalogue;

/// <summary>
/// Everything one page of the class catalogue is drawn from, in one read (#13990), so the app asks once.
/// </summary>
/// <param name="Resolution">The page itself: its state and its counts.</param>
/// <param name="Content">Its classes of the fortnight.</param>
/// <param name="Pages">Every page of the catalogue that exists, the root and the district pages included.</param>
/// <param name="Spaces">How many spaces hold the classes of each group of the city, by the page's path; only the page of a city asks for it.</param>
/// <param name="Guides">The guide of a district of this page's group and city, by the district's slug.</param>
/// <param name="RequestOffered">An empty direction offers to leave a request.</param>
public sealed record ClassCataloguePageData(
    ClassCatalogueResolution Resolution,
    ClassCataloguePageContent Content,
    IReadOnlyList<ClassCatalogueResolution> Pages,
    IReadOnlyDictionary<string, int> Spaces,
    IReadOnlyDictionary<string, string> Guides,
    bool RequestOffered);
