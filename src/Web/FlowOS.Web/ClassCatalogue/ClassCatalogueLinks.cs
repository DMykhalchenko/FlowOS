// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.Web.Guides;
using FlowOS.Web.Localization;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.ClassCatalogue;

internal sealed class ClassCatalogueLinks(
    IClassCatalogueClient catalogue, IClassCatalogueResolver resolver, ICityReference cities, ICatalogueReader reader, IStringLocalizer<PublicResource> localizer,
    FlowOS.Web.Guides.IGuideCatalogue guides) : IClassCatalogueLinks
{
    public async Task<ClassCatalogueLink?> ForSpaceAsync(string spaceSlug, CancellationToken cancellationToken) =>
        await TopPageAsync((await catalogue.GetPlacedAsync(cancellationToken).ConfigureAwait(false)).Where(c => string.Equals(c.Place?.Slug, spaceSlug, StringComparison.OrdinalIgnoreCase)), cancellationToken).ConfigureAwait(false);

    public async Task<ClassCatalogueLink?> GuideForSpaceAsync(string spaceSlug, CancellationToken cancellationToken)
    {
        var placed = (await catalogue.GetPlacedAsync(cancellationToken).ConfigureAwait(false))
            .Where(c => string.Equals(c.Place?.Slug, spaceSlug, StringComparison.OrdinalIgnoreCase) && c.District is not null)
            .GroupBy(c => (c.City, c.District))
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key.City, StringComparer.Ordinal)
            .FirstOrDefault();
        if (placed is null)
            return null;

        var (city, district) = (placed.Key.City, placed.Key.District!);
        var direction = placed.GroupBy(c => c.Group).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).First().Key;
        if (guides.ForDistrict(city, district, direction) is not { } guide || guide.BlockFor(city, district) is not { } block)
            return null;

        var culture = CultureInfo.CurrentUICulture;
        var text = new ClassCatalogueText(localizer, culture, cities, reader);
        var words = $"{text.GroupName(block.Group).ToLower(culture)} {text.PlaceLocative(new ClassCatalogueTarget(city, block.Group, district))}";
        return new ClassCatalogueLink($"/guides/{guide.Slug}", string.Format(culture, localizer["Catalogue.SpaceGuideLine"].Value, words));
    }

    public async Task<ClassCatalogueLink?> ForTeacherAsync(string teacherSlug, CancellationToken cancellationToken) =>
        await TopPageAsync((await catalogue.GetPlacedAsync(cancellationToken).ConfigureAwait(false)).Where(c => string.Equals(c.TeacherSlug, teacherSlug, StringComparison.OrdinalIgnoreCase)), cancellationToken).ConfigureAwait(false);

    public async Task<ClassCatalogueLink?> ForDirectionAsync(string directionKey, CancellationToken cancellationToken)
    {
        var groups = ClassCatalogueGroups.All(reader).Where(g => GroupsOfDirection(directionKey).Contains(g.Key, StringComparer.Ordinal)).ToList();
        if (groups.Count != 1)
            return null;

        var pages = (await resolver.ResolveAllAsync(cancellationToken).ConfigureAwait(false))
            .Where(r => r.Target.Group == groups[0].Key && r.Target.District is null)
            .OrderByDescending(r => r.Classes)
            .ThenBy(r => r.Target.City, StringComparer.Ordinal)
            .ToList();

        return pages.Count == 0 ? null : Link(pages[0].Target);
    }

    public async Task<string?> CityPathAsync(string city, CancellationToken cancellationToken)
    {
        var target = new ClassCatalogueTarget(city, null);
        var page = await resolver.ResolveAsync(target, cancellationToken).ConfigureAwait(false);
        return page.State == ClassCataloguePageState.Absent ? null : target.Path;
    }

    public async Task<bool> CatalogueExistsAsync(CancellationToken cancellationToken) =>
        (await resolver.ResolveAsync(new ClassCatalogueTarget(null, null), cancellationToken).ConfigureAwait(false)).State != ClassCataloguePageState.Absent;

    // The keys of the page groups that belong to a direction: its families, or the direction itself when it has none (the groups are the families where there are families, else the direction — baseline §4.1).
    private IEnumerable<string> GroupsOfDirection(string directionKey)
    {
        var direction = reader.GetGroups(CatalogueKind.Discipline).FirstOrDefault(d => string.Equals(d.Key, directionKey, StringComparison.Ordinal));
        if (direction is null)
            return [];

        return direction.Families is { Count: > 0 } families ? families.Select(f => f.Key) : [direction.Key];
    }

    private async Task<ClassCatalogueLink?> TopPageAsync(IEnumerable<ClassCataloguePlaced> classes, CancellationToken cancellationToken)
    {
        var top = classes.GroupBy(c => (c.City, c.Group))
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key.City, StringComparer.Ordinal)
            .ThenBy(g => g.Key.Group, StringComparer.Ordinal)
            .FirstOrDefault();
        if (top is null)
            return null;

        var target = new ClassCatalogueTarget(top.Key.City, top.Key.Group);
        return (await resolver.ResolveAsync(target, cancellationToken).ConfigureAwait(false)).State == ClassCataloguePageState.Absent ? null : Link(target);
    }

    private ClassCatalogueLink Link(ClassCatalogueTarget target)
    {
        var culture = CultureInfo.CurrentUICulture;
        var text = new ClassCatalogueText(localizer, culture, cities, reader);
        var group = text.GroupName(target.Group!);
        var words = target.City == ICityReference.OnlineSlug
            ? string.Format(culture, localizer["Catalogue.H1.Online"].Value, group.ToLower(culture)).ToLower(culture)
            : $"{group.ToLower(culture)} {text.Locative(target.City!)}";

        return new ClassCatalogueLink(target.Path, string.Format(culture, localizer["Catalogue.MoreLine"].Value, words));
    }
}
