// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Booking;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Profile;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.SEO.SocialCards;

// The three page types' sources (#7545): each reads the PUBLIC data its page already reads, from a fresh scope (ADR-0014: a source is used from a singleton and the clients are circuit/request
// scoped), and hands it to the same builder the page uses.

/// <summary><c>/s/{slug}</c> — the id is the studio's slug.</summary>
internal sealed class SpaceSocialCardSource(IServiceScopeFactory scopes) : ISocialCardSource
{
    public SocialCardKind Kind => SocialCardKind.Space;

    public async Task<SocialCardModel?> FindAsync(string id, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var home = await scope.ServiceProvider.GetRequiredService<IStudioPublicHomeClient>().GetAsync(id, cancellationToken).ConfigureAwait(false);
        return home is null ? null : SocialCardBuilders.Space(home);
    }
}

/// <summary><c>/p/{slug}</c> — the id is the practitioner's public slug.</summary>
internal sealed class InstructorSocialCardSource(IServiceScopeFactory scopes) : ISocialCardSource
{
    public SocialCardKind Kind => SocialCardKind.Instructor;

    public async Task<SocialCardModel?> FindAsync(string id, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var profile = await scope.ServiceProvider.GetRequiredService<IPractitionerClient>().GetPublicProfileBySlugAsync(id, cancellationToken).ConfigureAwait(false);
        if (profile is null)
            return null;

        var avatar = await scope.ServiceProvider.GetRequiredService<IPersonAvatarClient>().GetAsync(new PlatformActorId(profile.ActorId), cancellationToken).ConfigureAwait(false);
        return SocialCardBuilders.Instructor(profile, avatar);
    }
}

/// <summary>
/// <c>/s/{slug}/book/{slotId}</c> — the id is «{slug}~{slotId}» (a slug never holds «~»); <c>/events/{slotId}/book</c>, a venue-less class with no space, has no slug, so its id is the bare «{slotId}».
/// </summary>
internal sealed class EventSocialCardSource(IServiceScopeFactory scopes) : ISocialCardSource
{
    public SocialCardKind Kind => SocialCardKind.Event;

    /// <summary>The card id of an event page.</summary>
    internal static string IdOf(string slug, Guid slotId) => slug + "~" + slotId.ToString("D");

    /// <summary>The card id of a venue-less event page.</summary>
    internal static string IdOfVenueless(Guid slotId) => slotId.ToString("D");

    public async Task<SocialCardModel?> FindAsync(string id, CancellationToken cancellationToken)
    {
        if (Guid.TryParse(id, out var venuelessSlotId))
            return await FindVenuelessAsync(venuelessSlotId, cancellationToken).ConfigureAwait(false);

        var split = id.LastIndexOf('~');
        if (split < 1 || !Guid.TryParse(id[(split + 1)..], out var slotId))
            return null;

        await using var scope = scopes.CreateAsyncScope();
        var lookup = await scope.ServiceProvider.GetRequiredService<IPublicScheduleClient>().GetSlotDetailAsync(id[..split], slotId, cancellationToken).ConfigureAwait(false);
        return lookup.Detail is null ? null : SocialCardBuilders.Event(lookup.Detail, scope.ServiceProvider.GetRequiredService<StudioTime>());
    }

    private async Task<SocialCardModel?> FindVenuelessAsync(Guid slotId, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var detail = await scope.ServiceProvider.GetRequiredService<IEventDetailClient>().GetAsync(slotId, cancellationToken).ConfigureAwait(false);
        return detail is null ? null : SocialCardBuilders.VenuelessEvent(detail, scope.ServiceProvider.GetRequiredService<StudioTime>());
    }
}
