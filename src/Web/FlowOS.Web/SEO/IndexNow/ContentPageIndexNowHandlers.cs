// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Web.Platform;

namespace FlowOS.Web.SEO.IndexNow;

/// <summary>
/// Announces a newly published Content Hub page to IndexNow (#5628).
/// </summary>
/// <remarks>
/// <para>
/// <b>Why these two events and not more.</b> IndexNow's value is highest where a public URL appears or
/// changes far more often than a crawler would revisit, and on FlowOS that is the Content Hub — a studio
/// or a practitioner publishing their own page. The other public URL families move on a different clock:
/// a studio's storefront and its class list change constantly but at addresses a crawler already knows,
/// and the static marketing pages change on deploy. Adding them is additive and needs no new mechanism;
/// leaving them out of the first slice is a scope decision, written here so it reads as one.
/// </para>
/// <para>
/// <b>Both handlers re-check visibility rather than trusting the event.</b> An event says what happened
/// to an aggregate; it does not say whether the resulting URL is public. A page published inside a studio
/// the catalog withholds has no public address, and announcing one would ask Bing to index a page that
/// answers as if it does not exist — the soft-404 shape <c>SitemapEndpoints</c>' own remarks are about.
/// So the same predicate the sitemap uses is applied here: the tenant must be listable, the author must
/// have a public profile.
/// </para>
/// <para>
/// <b>Idempotency:</b> outbox delivery is at-least-once, and a resubmission of the same URL is exactly
/// what IndexNow is for — the protocol treats a repeat as a no-op. So a redelivered event costs one HTTP
/// call and changes nothing, which is the cheapest possible way to satisfy the contract.
/// </para>
/// </remarks>
internal sealed class TenantContentPagePublishedIndexNowHandler : IOutboxEventHandler
{
    private readonly IServiceScopeFactory _scopeFactory;

    public TenantContentPagePublishedIndexNowHandler(IServiceScopeFactory scopeFactory)
        => _scopeFactory = scopeFactory;

    public string EventType =>
        typeof(FlowOS.Modules.ContentHub.Domain.Events.ContentPagePublished).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<Payload>(message.Payload);
        if (payload is null || string.IsNullOrWhiteSpace(payload.Slug.Value))
            return;

        using var scope = _scopeFactory.CreateScope();

        var studios = scope.ServiceProvider.GetRequiredService<IPublicStudioDirectoryClient>();
        var listable = await studios.GetAllListableStudiosAsync(cancellationToken).ConfigureAwait(false);

        var studio = listable.FirstOrDefault(s => s.TenantId == payload.TenantId);
        if (studio is null)
            return;

        await scope.ServiceProvider.GetRequiredService<IIndexNowSubmitter>()
            .SubmitAsync($"/pages/{studio.Slug}/{payload.Slug.Value}", cancellationToken)
            .ConfigureAwait(false);
    }

    private sealed record Payload(TenantId TenantId, Slug Slug);
}

/// <summary>
/// The practitioner half: a published platform content page at <c>/p/{actorSlug}/pages/{pageSlug}</c>.
/// </summary>
/// <remarks>
/// The event carries the page id but not its slug, so the page is read back — which is also what makes
/// the status re-check free: a page unpublished again between the commit and the drain is read in its
/// current state and correctly not announced.
/// </remarks>
internal sealed class PlatformContentPagePublishedIndexNowHandler : IOutboxEventHandler
{
    private readonly IServiceScopeFactory _scopeFactory;

    public PlatformContentPagePublishedIndexNowHandler(IServiceScopeFactory scopeFactory)
        => _scopeFactory = scopeFactory;

    public string EventType =>
        typeof(FlowOS.Modules.ContentHub.Domain.Events.PlatformContentPagePublished).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<Payload>(message.Payload);
        if (payload is null)
            return;

        using var scope = _scopeFactory.CreateScope();

        var pages = scope.ServiceProvider.GetRequiredService<IPlatformContentPageRepository>();
        var page = await pages.FindAsync(payload.ActorId, payload.PageId, cancellationToken)
            .ConfigureAwait(false);

        if (page is null || page.Status != ContentPageStatus.Published
            || string.IsNullOrWhiteSpace(page.Slug.Value))
            return;

        var practitioners = scope.ServiceProvider.GetRequiredService<IPractitionerProfileRepository>();
        var author = (await practitioners.ListPublicProfilesAsync(cancellationToken).ConfigureAwait(false))
            .FirstOrDefault(p => p.ActorId == payload.ActorId);

        // An author with no public profile has no address to hang the page on. The sitemap skips this
        // case for the same reason rather than guessing a segment.
        if (author is null)
            return;

        await scope.ServiceProvider.GetRequiredService<IIndexNowSubmitter>()
            .SubmitAsync($"/p/{author.Slug}/pages/{page.Slug.Value}", cancellationToken)
            .ConfigureAwait(false);
    }

    private sealed record Payload(PlatformActorId ActorId, ContentPageId PageId);
}
