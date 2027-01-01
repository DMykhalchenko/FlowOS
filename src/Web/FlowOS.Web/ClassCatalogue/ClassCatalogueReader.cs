// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.Web.Guides;

namespace FlowOS.Web.ClassCatalogue;

/// <summary>The catalogue read where the server is: the resolver decides whether a page exists, the client gives its classes.</summary>
public sealed class ClassCatalogueReader(
    IClassCatalogueResolver resolver, IClassCatalogueClient catalogue, IGuideCatalogue guides, IReleaseFlagGate flags) : IClassCatalogueReader
{
    public async Task<ClassCataloguePageData?> ReadPageAsync(ClassCatalogueTarget target, CancellationToken cancellationToken)
    {
        var resolution = await resolver.ResolveAsync(target, cancellationToken);
        if (resolution.State == ClassCataloguePageState.Absent)
            return null;

        var pages = await resolver.ResolveAllAsync(cancellationToken);
        var content = await catalogue.GetPageAsync(target, cancellationToken);

        var spaces = new Dictionary<string, int>(StringComparer.Ordinal);
        if (target is { City: { } city, Group: null })
        {
            foreach (var page in pages.Where(p => p.Target.City == city && p.Target is { Group: not null, District: null }))
                spaces[page.CanonicalPath] = (await catalogue.GetPageAsync(page.Target, cancellationToken)).Spaces;
        }

        return new ClassCataloguePageData(resolution, content, pages, spaces, GuidesOf(target, pages), flags.IsEnabled(ReleaseFlags.RelationshipsSeek));
    }

    public async Task<ClassCataloguePageContent?> ReadCalendarAsync(ClassCatalogueTarget target, CancellationToken cancellationToken) =>
        (await resolver.ResolveAsync(target, cancellationToken)).State == ClassCataloguePageState.Absent
            ? null
            : await catalogue.GetCalendarAsync(target, cancellationToken);

    public async Task<ClassCataloguePeek?> ReadPeekAsync(ClassCataloguePeekSubject subject, CancellationToken cancellationToken) =>
        await catalogue.GetPeekAsync(subject, cancellationToken);

    // #10476 — the published guides of the districts of this group: the guide is reached from the catalogue, not only from the guide index.
    private Dictionary<string, string> GuidesOf(ClassCatalogueTarget target, IReadOnlyList<ClassCatalogueResolution> pages)
    {
        var found = new Dictionary<string, string>(StringComparer.Ordinal);
        if (target is not { City: { } city, Group: { } group } || city == ICityReference.OnlineSlug)
            return found;

        foreach (var district in pages.Where(p => p.Target.City == city && p.Target.Group == group).Select(p => p.Target.District).Append(target.District).OfType<string>().Distinct())
        {
            if (guides.ForDistrict(city, district, group) is { } guide)
                found[district] = guide.Slug;
        }

        return found;
    }
}
