// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Catalogue;

namespace FlowOS.Web.ClassCatalogue;

/// <summary>What the catalogue says about one page: how many classes and teachers it holds and the state that follows (§4.3).</summary>
public sealed record ClassCatalogueResolution(ClassCatalogueTarget Target, ClassCataloguePageState State, int Classes, int Teachers)
{
    /// <summary>The page's own path, which is also its canonical.</summary>
    public string CanonicalPath => Target.Path;

    /// <summary>Only an Indexable page is in the sitemap; a Thin one answers but is in no sitemap and no <c>llms.txt</c>.</summary>
    public bool InSitemap => State == ClassCataloguePageState.Indexable;

    /// <summary>The robots directive the page carries: Thin says <c>noindex, follow</c> (its links still lead somewhere), Indexable and Absent say nothing.</summary>
    public string? RobotsDirective => State == ClassCataloguePageState.Thin ? "noindex, follow" : null;
}

public interface IClassCatalogueResolver
{
    /// <summary>The state of one page. <c>Absent</c> — a 404 — when the release flag is off, when the target is not a page, or when it holds no qualifying class.</summary>
    Task<ClassCatalogueResolution> ResolveAsync(ClassCatalogueTarget target, CancellationToken cancellationToken);

    /// <summary>Every page that exists (not Absent), the root included — what a sitemap or an index page is built from. Empty while the flag is off.</summary>
    Task<IReadOnlyList<ClassCatalogueResolution>> ResolveAllAsync(CancellationToken cancellationToken);
}

/// <summary>
/// The one decision about a catalogue page, shared by the page, the sitemap and the index so they cannot disagree: the supply
/// (<see cref="IClassCatalogueClient"/>), the thresholds with their keep-line memory, and the release flag.
/// </summary>
public sealed class ClassCatalogueResolver(
    IClassCatalogueClient catalogue, IClassCatalogueIndexMemory memory, IReleaseFlagGate flags, ICatalogueReader disciplines) : IClassCatalogueResolver
{
    public async Task<ClassCatalogueResolution> ResolveAsync(ClassCatalogueTarget target, CancellationToken cancellationToken)
    {
        if (!flags.IsEnabled(ReleaseFlags.ClassesCatalogue))
            return Absent(target);

        var all = await ResolveAllAsync(cancellationToken).ConfigureAwait(false);
        return all.FirstOrDefault(r => r.Target == target) ?? await DirectionAsync(target, cancellationToken).ConfigureAwait(false);
    }

    // #13166 (D51-L11) — a direction's page in a city is not one of the listed pages: it holds the classes of all the direction's groups, and with none it answers
    // anyway (Thin: noindex, in no sitemap), so the landing tile never leads to a 404.
    private async Task<ClassCatalogueResolution> DirectionAsync(ClassCatalogueTarget target, CancellationToken cancellationToken)
    {
        if (!flags.IsEnabled(ReleaseFlags.LandingClassDoors)
            || target is not { City: { } city, Group: { } key, District: null }
            || city == ICityReference.OnlineSlug
            || ClassCatalogueGroups.Direction(disciplines, key) is null)
        {
            return Absent(target);
        }

        var page = await catalogue.GetPageAsync(target, cancellationToken).ConfigureAwait(false);
        return page.Rows.Count == 0
            ? new ClassCatalogueResolution(target, ClassCataloguePageState.Thin, 0, 0)
            : Resolve(target, page.Rows.Count, page.Teachers);
    }

    public async Task<IReadOnlyList<ClassCatalogueResolution>> ResolveAllAsync(CancellationToken cancellationToken)
    {
        if (!flags.IsEnabled(ReleaseFlags.ClassesCatalogue))
            return [];

        var supply = await catalogue.GetSupplyAsync(cancellationToken).ConfigureAwait(false);

        var pages = supply.Pages
            .Select(p => Resolve(new ClassCatalogueTarget(p.City, p.Group, p.District), p.Classes, p.Teachers))
            .Where(r => r.State != ClassCataloguePageState.Absent)
            .ToList();

        // /classes lists the cities and groups that have a page: it exists when any page does, and is indexable when at least one child is (§4.3).
        if (pages.Count > 0)
        {
            var any = pages.Any(p => p.State == ClassCataloguePageState.Indexable);
            var root = new ClassCatalogueResolution(
                new ClassCatalogueTarget(null, null),
                any ? ClassCataloguePageState.Indexable : ClassCataloguePageState.Thin,
                supply.Pages.Where(p => p.Group is null).Sum(p => p.Classes) + supply.Pages.Where(p => p.City == ICityReference.OnlineSlug).Sum(p => p.Classes),
                supply.Pages.Where(p => p.Group is null).Sum(p => p.Teachers));
            memory.Remember(root.CanonicalPath, any);
            pages.Insert(0, root);
        }

        return pages;
    }

    private ClassCatalogueResolution Resolve(ClassCatalogueTarget target, int classes, int teachers)
    {
        var state = ClassCatalogueThresholds.Evaluate(classes, teachers, memory.WasIndexable(target.Path));
        memory.Remember(target.Path, state == ClassCataloguePageState.Indexable);
        return new ClassCatalogueResolution(target, state, classes, teachers);
    }

    private static ClassCatalogueResolution Absent(ClassCatalogueTarget target) =>
        new(target, ClassCataloguePageState.Absent, 0, 0);
}
