// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.ClassCatalogue;

/// <summary>What the catalogue «Заняття» reads (#13990): on the web from the server's own services, in the app over the first-party API.</summary>
public interface IClassCatalogueReader
{
    /// <summary>The page, or null when there is no such page.</summary>
    Task<ClassCataloguePageData?> ReadPageAsync(ClassCatalogueTarget target, CancellationToken cancellationToken);

    /// <summary>The page's classes over the calendar's longer window, or null when there is no such page.</summary>
    Task<ClassCataloguePageContent?> ReadCalendarAsync(ClassCatalogueTarget target, CancellationToken cancellationToken);

    /// <summary>The preview a name opens, or null when there is nothing to show.</summary>
    Task<ClassCataloguePeek?> ReadPeekAsync(ClassCataloguePeekSubject subject, CancellationToken cancellationToken);
}
