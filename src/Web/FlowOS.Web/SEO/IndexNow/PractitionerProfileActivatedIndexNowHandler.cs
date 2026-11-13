// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;

namespace FlowOS.Web.SEO.IndexNow;

/// <summary>
/// Announces a practitioner's public page <c>/p/{slug}</c> to IndexNow when the profile becomes Active (#5628).
/// </summary>
/// <remarks>
/// <para>
/// A profile is Draft until <c>Activate()</c>, and <c>/p/{slug}</c> hides a Draft one — so activation is the
/// moment the address starts to exist for a visitor, and the moment a crawler would otherwise take days to
/// notice. The content-page handlers only cover what a practitioner publishes under that address, not the
/// address itself.
/// </para>
/// <para>
/// The profile is read back through the same public-visibility read the sitemap uses
/// (<c>ListPublicProfilesAsync</c>: Active, not an internal actor) rather than trusting the event, and the
/// slug filter is the sitemap's too: a phone-shaped slug is never advertised, whatever the status (#6937).
/// A profile suspended between the commit and the drain is read in its current state and not announced.
/// </para>
/// <para>
/// Outbox delivery is at-least-once; a repeat submission of the same URL is a no-op for IndexNow.
/// </para>
/// </remarks>
internal sealed class PractitionerProfileActivatedIndexNowHandler : IOutboxEventHandler
{
    private readonly IServiceScopeFactory _scopeFactory;

    public PractitionerProfileActivatedIndexNowHandler(IServiceScopeFactory scopeFactory)
        => _scopeFactory = scopeFactory;

    public string EventType =>
        typeof(FlowOS.Modules.Practitioner.Domain.Events.PractitionerProfileActivated).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<Payload>(message.Payload);
        if (payload is null)
            return;

        using var scope = _scopeFactory.CreateScope();

        var practitioners = scope.ServiceProvider.GetRequiredService<IPractitionerProfileRepository>();
        var profile = (await practitioners.ListPublicProfilesAsync(cancellationToken).ConfigureAwait(false))
            .FirstOrDefault(p => p.ActorId == payload.ActorId);

        if (profile is null || PractitionerSlug.LooksLikePhone(profile.Slug))
            return;

        // #10314 — a thin profile (no bio worth showing, or no class in the window) is not advertised: the sitemap leaves it out by the same rule, and lists it once it qualifies.
        var bio = (await practitioners.GetByActorIdsAsync([profile.ActorId], cancellationToken).ConfigureAwait(false)).FirstOrDefault()?.Bio?.Text;
        var activity = await scope.ServiceProvider.GetRequiredService<IPublicClassActivity>().GetAsync(cancellationToken).ConfigureAwait(false);
        if (!PublicPageIndexing.IsPractitionerIndexable(bio, activity.HasActor(profile.ActorId.Value)))
            return;

        await scope.ServiceProvider.GetRequiredService<IIndexNowSubmitter>()
            .SubmitAsync($"/p/{profile.Slug}", cancellationToken)
            .ConfigureAwait(false);
    }

    private sealed record Payload(PlatformActorId ActorId);
}
