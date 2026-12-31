// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Web.ClassCatalogue;
using FlowOS.Web.ContentHub;
using FlowOS.Web.LearningPaths;
using FlowOS.Web.Memberships;
using FlowOS.Web.Messenger;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Profile;
using FlowOS.Web.Scheduling;
using FlowOS.Web.Student;

namespace FlowOS.Web.Public;

/// <summary>The page with what only the site draws over it: the plans of its sheets.</summary>
public sealed record TeacherPageParts(TeacherPage Page, IReadOnlyList<PublicPlanView> Plans, IReadOnlyList<TeacherMembershipPlanDto> Gifts);

// The page of a teacher for a visitor of the site and for a request of the app alike.
public sealed class TeacherPageReader(
    IPractitionerClient practitioners, IPersonAvatarClient avatars, IPublicPlatformContentClient content, IPublicScheduleClient schedule, ICollaborationClient collaborations,
    IPractitionerInstagramClient instagram, IConductedClassesClient conducted, IPlanStartClient plans, ITeacherGiftClient gifts, IClassCatalogueLinks links, IClassCataloguePeers peers,
    ICatalogueReader catalogue, IFollowClient follows, IReleaseFlagGate released) : ITeacherPageReader
{
    public async Task<TeacherPage?> ReadAsync(string slug, PlatformActorId? viewer, CancellationToken cancellationToken)
    {
        if (await practitioners.GetPublicProfileBySlugAsync(slug, cancellationToken) is not { } profile)
            return null;

        var (page, _, _) = await ComposeAsync(profile, preview: false, cancellationToken);
        return viewer is { } person && person.Value != profile.ActorId
            ? page with { Favorite = await follows.IsFollowingActorAsync(person, new PlatformActorId(profile.ActorId), cancellationToken) }
            : page;
    }

    /// <summary>The page of a profile that has been read already.</summary>
    /// <param name="preview">The owner's own view of a profile that is not public: nothing on it is for sale.</param>
    public async Task<TeacherPageParts> ComposeAsync(PublicPractitionerProfileDto profile, bool preview, CancellationToken cancellationToken)
    {
        var teacher = new PlatformActorId(profile.ActorId);
        var avatar = await avatars.GetAsync(teacher, cancellationToken);
        var pages = await content.ListPublishedPagesAsync(teacher, cancellationToken);
        var sessions = await schedule.GetUpcomingClassesByInstructorAsync(profile.ActorId, cancellationToken);
        var studios = await collaborations.GetActiveCollaborationsAsync(teacher, cancellationToken);
        var confirmed = await instagram.GetAsync(profile.ActorId, cancellationToken);
        var held = await conducted.CountAsync(profile.ActorId, cancellationToken);
        var published = await plans.GetPlansAsync(PlanOwner.Practitioner(teacher), cancellationToken);
        // #12603 — empty while the gift flag is off, or when no plan is sold as a gift: then there is no key and no tab.
        var giftable = preview ? [] : await gifts.GetGiftablePlansAsync(teacher, cancellationToken);

        return new TeacherPageParts(
            new TeacherPage(
                profile, avatar, sessions, [.. studios.Select(s => new TeacherPageStudio(s.TenantName, s.TenantSlug, s.TenantLogoRef))], pages, Audiences(profile), confirmed?.Username, held,
                published.Count > 0, giftable.Count > 0, released.IsEnabled(ReleaseFlags.RelationshipsSeek),
                await links.ForTeacherAsync(profile.Slug, cancellationToken), await peers.ForTeacherAsync(profile.Slug, cancellationToken), Favorite: null),
            published, giftable);
    }

    private List<string> Audiences(PublicPractitionerProfileDto profile)
    {
        var ukrainian = string.Equals(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName, "uk", StringComparison.OrdinalIgnoreCase);
        return [.. (profile.Audiences ?? [])
            .Select(key => catalogue.TryGet(CatalogueKind.Audience, key, out var entry) ? ukrainian ? entry.NameUk : entry.NameEn : null)
            .OfType<string>()];
    }
}
