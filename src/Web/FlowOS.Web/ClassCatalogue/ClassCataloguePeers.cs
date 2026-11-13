// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Web.Localization;
using FlowOS.Web.SEO;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.ClassCatalogue;

/// <summary>One teacher of the block «Інші викладачі напряму …»: the profile address, the name and the disciplines the teacher declared.</summary>
public sealed record ClassCataloguePeer(string Slug, string Name, string Disciplines);

/// <summary>The block's words («Інші викладачі напряму «Йога» у Києві») and its 3-4 teachers.</summary>
public sealed record ClassCataloguePeers(string Heading, string Group, IReadOnlyList<ClassCataloguePeer> Teachers);

/// <summary>
/// Internal linking between teachers of one catalogue page (#10318, board PublicProfileSched / DeskPublic): the other teachers who hold classes in the group and the city of this teacher's biggest page.
/// A peer is Active (the placed class's TeacherSlug is the listed-profile slug), has a page a search engine may index (<see cref="PublicPageIndexing"/>, the sitemap's rule) and is not the teacher; the block is absent below two teachers
/// altogether, so a page never links to a list of one.
/// </summary>
public interface IClassCataloguePeers
{
    Task<ClassCataloguePeers?> ForTeacherAsync(string teacherSlug, CancellationToken cancellationToken);
}

internal sealed class ClassCataloguePeersReader(
    IClassCatalogueClient catalogue, IClassCatalogueResolver resolver, IServiceScopeFactory scopeFactory, IPublicClassActivity activity,
    ICityReference cities, ICatalogueReader reader, IDisciplineTaxonomyReader taxonomy, IStringLocalizer<PublicResource> localizer) : IClassCataloguePeers
{
    /// <summary>The most teachers the block shows.</summary>
    public const int MaxPeers = 4;

    /// <summary>Fewer teachers than this and the block is not drawn.</summary>
    public const int MinPeers = 2;

    public async Task<ClassCataloguePeers?> ForTeacherAsync(string teacherSlug, CancellationToken cancellationToken)
    {
        var placed = await catalogue.GetPlacedAsync(cancellationToken).ConfigureAwait(false);
        var top = placed.Where(c => string.Equals(c.TeacherSlug, teacherSlug, StringComparison.OrdinalIgnoreCase))
            .GroupBy(c => (c.City, c.Group))
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key.City, StringComparer.Ordinal)
            .ThenBy(g => g.Key.Group, StringComparer.Ordinal)
            .FirstOrDefault();
        if (top is null)
            return null;

        if ((await resolver.ResolveAsync(new ClassCatalogueTarget(top.Key.City, top.Key.Group), cancellationToken).ConfigureAwait(false)).State == ClassCataloguePageState.Absent)
            return null;

        var candidates = placed.Where(c => c.City == top.Key.City && c.Group == top.Key.Group
                && c.TeacherSlug is not null && !string.Equals(c.TeacherSlug, teacherSlug, StringComparison.OrdinalIgnoreCase)
                && (c.Slot.InstructorActorId ?? c.Slot.OwnerActorId) is not null)
            .GroupBy(c => c.TeacherSlug!, StringComparer.OrdinalIgnoreCase)
            .Select(g => (Slug: g.Key, Actor: (g.First().Slot.InstructorActorId ?? g.First().Slot.OwnerActorId)!.Value, Classes: g.Count()))
            .OrderByDescending(t => t.Classes)
            .ThenBy(t => t.Slug, StringComparer.Ordinal)
            .ToList();
        if (candidates.Count < MinPeers)
            return null;

        var activeNow = await activity.GetAsync(cancellationToken).ConfigureAwait(false);
        await using var scope = scopeFactory.CreateAsyncScope();
        var profiles = (await scope.ServiceProvider.GetRequiredService<IPractitionerProfileRepository>()
                .GetByActorIdsAsync([.. candidates.Select(t => new PlatformActorId(t.Actor))], cancellationToken).ConfigureAwait(false))
            .ToDictionary(p => p.ActorId.Value);

        var entries = taxonomy.GetAll();
        var peers = new List<ClassCataloguePeer>();
        foreach (var candidate in candidates)
        {
            if (peers.Count == MaxPeers)
                break;

            if (!profiles.TryGetValue(candidate.Actor, out var profile)
                || !PublicPageIndexing.IsPractitionerIndexable(profile.Bio?.Text, activeNow.HasActor(candidate.Actor)))
                continue;

            peers.Add(new ClassCataloguePeer(candidate.Slug, profile.DisplayName,
                string.Join(", ", profile.Disciplines.Select(d => DisciplineDisplayName.Resolve(d.Name, entries)))));
        }

        if (peers.Count < MinPeers)
            return null;

        var culture = CultureInfo.CurrentUICulture;
        var text = new ClassCatalogueText(localizer, culture, cities, reader);
        var group = text.GroupName(top.Key.Group);
        var heading = top.Key.City == ICityReference.OnlineSlug
            ? string.Format(culture, localizer["Peers.Heading.Online"].Value, group)
            : string.Format(culture, localizer["Peers.Heading"].Value, group, text.Locative(top.Key.City));

        return new ClassCataloguePeers(heading, group, peers);
    }
}
