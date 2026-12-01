// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Practitioner.Application.Hiding;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Scheduling.Application.Queries;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.ContentHub;

// What a storefront link needs and nothing else. `ContentPageListItemDto` also carries `Id`, `Status`
// and `UpdatedAt`; a public page has no use for any of them, and the narrow shape is what keeps a
// future caller from rendering an internal id into anonymous HTML.
public sealed record PublicContentPageLink(string Slug, string Title);

// #4085 — the studio's Сторінки region also surfaces its founder/instructors' own Content Hub
// pages, and those are actor-owned and portable (ADR-0013 dual-scope model), never tenant-scoped —
// so a row's target is not always `/pages/{tenantSlug}/{slug}`. This carries the resolved href
// instead of letting the page assume one shape for every row.
// D52-X36 — `Excerpt` is the first paragraph of the page's text, without markup, about a hundred characters, cut by the server;
// null when the page has no text (the row then shows the title alone, no placeholder).
public sealed record StudioContentPageLink(string Title, string Href, string? Excerpt = null);

public interface IPublicContentClient
{
    Task<PublicContentPageDto?> GetPublishedPageBySlugAsync(
        string tenantSlug, string slug, CancellationToken cancellationToken);

    Task<IReadOnlyList<StudioContentPageLink>> ListPublishedPagesAsync(
        string tenantSlug, CancellationToken cancellationToken);
}

// Resolves its handler and repository from a fresh DI child scope instead of constructor-injecting
// them, so overlapping calls from a page and its children never share (and race on) the one
// circuit-scoped DbContext — the hazard behind #2453. See ADR-0014.
public sealed class PublicContentClient : IPublicContentClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public const int MaxLinks = 12;

    public PublicContentClient(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
    }

    public async Task<PublicContentPageDto?> GetPublishedPageBySlugAsync(
        string tenantSlug, string slug, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var tenants = scope.ServiceProvider.GetRequiredService<ITenantRepository>();
        var handler = scope.ServiceProvider.GetRequiredService<GetPublishedPageBySlugQueryHandler>();

        var tenant = await tenants.FindBySlugAsync(tenantSlug, cancellationToken).ConfigureAwait(false);
        if (tenant is null) return null;

        Slug pageSlug;
        try { pageSlug = Slug.Create(slug); }
        catch (InvalidOperationException) { return null; }

        var page = await handler.HandleAsync(
            new GetPublishedPageBySlugQuery(tenant.Id, pageSlug), cancellationToken).ConfigureAwait(false);

        return page is null ? null : ResolveTenantFactCtas(page, tenant) with { TenantName = tenant.Name, TenantCity = tenant.AddressLocality };
    }

    // DEC-100 / #4593: a CTA block that ADDRESSES a tenant fact carries no href of its own — it is
    // resolved here, at render time, against the tenant the page actually belongs to, never baked into
    // the stored block. Kept in the Web layer deliberately: ContentHub's Domain/Application stay
    // tenant-fact-ignorant (no cross-module reference), the same reason `TenantName` above is composed
    // here rather than inside the ContentHub module.
    internal static PublicContentPageDto ResolveTenantFactCtas(PublicContentPageDto page, Tenant tenant) =>
        page with
        {
            Blocks = page.Blocks
                .Select(block => block.CtaTenantFact is { } fact
                    ? block with { CtaUrl = ResolveTenantFact(fact, tenant) }
                    : block)
                .ToList()
        };

    // Absent fact resolves to null, never a dead `tel:` link or a raw placeholder — PublicContentPage
    // already omits a Cta block entirely when CtaUrl is null.
    private static string? ResolveTenantFact(TenantFact fact, Tenant tenant) => fact switch
    {
        TenantFact.Telephone => string.IsNullOrWhiteSpace(tenant.Telephone) ? null : $"tel:{tenant.Telephone}",
        TenantFact.ScheduleUrl => $"/s/{tenant.Slug}/classes",
        _ => throw new InvalidOperationException("content.block.unknown_tenant_fact")
    };

    // The storefront's "Сторінки" region (#3720). Two things here are load-bearing:
    //
    // · `ContentPageStatus.Published` is passed EXPLICITLY. The sibling `GetAllTenantContentPagesQuery`
    //   takes no filter, and using it would put drafts on an anonymous page — a null filter here means
    //   "every status", not "the safe default".
    // · The page size is a BOUND, not paging. This region is a doorway into the studio's content, not
    //   its archive; there is no "show more" on a storefront front door. The repository orders by
    //   `UpdatedAt` descending, so what survives the bound is what the studio last worked on.
    //
    // #4085 — the studio's own pages fill the region first; an instructor's own (actor-owned, portable)
    // pages fill whatever slots remain, in roster order (`GetStudioInstructorsHandler`, the same source
    // already used for Викладачі — see `StudioPublicHomeClient`). Appended, never merged by date: the
    // two live in disjoint tables (`ContentPage` vs `PlatformContentPage`), so a shared "freshest first"
    // order would cost a new query this region has twice already declined to add (see spec).
    public async Task<IReadOnlyList<StudioContentPageLink>> ListPublishedPagesAsync(
        string tenantSlug, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var tenants = sp.GetRequiredService<ITenantRepository>();

        var tenant = await tenants.FindBySlugAsync(tenantSlug, cancellationToken).ConfigureAwait(false);
        if (tenant is null) return [];

        // Published only, newest first, bounded — and WITH the blocks, which the excerpt is cut from (D52-X36).
        var tenantPages = await sp.GetRequiredService<IContentPageRepository>()
            .GetPublishedWithBlocksAsync(tenant.Id, MaxLinks, cancellationToken).ConfigureAwait(false);

        var links = tenantPages
            .Select(p => new StudioContentPageLink(p.Title, $"/pages/{tenantSlug}/{p.Slug.Value}", p.ListExcerpt))
            .ToList();

        if (links.Count < MaxLinks)
        {
            links.AddRange(await ListInstructorPagesAsync(
                sp, tenant.Id, MaxLinks - links.Count, cancellationToken).ConfigureAwait(false));
        }

        return links;
    }

    private static async Task<IReadOnlyList<StudioContentPageLink>> ListInstructorPagesAsync(
        IServiceProvider sp, FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, int remaining, CancellationToken ct)
    {
        var instructors = await sp.GetRequiredService<GetStudioInstructorsHandler>()
            .HandleAsync(new GetStudioInstructorsQuery(tenantId), ct).ConfigureAwait(false);

        var practitioners = sp.GetRequiredService<IPractitionerProfileRepository>();
        var platformPages = sp.GetRequiredService<IPlatformContentPageRepository>();

        // #9975, DEC-139 — a teacher hidden everywhere (an account lock) has no content page listed on a studio's public page; not seeded hides everyone.
        var hiddenEverywhere = await sp.GetRequiredService<IPractitionerHiddenActors>()
            .GetAsync(HidingLevels.Everywhere, ct).ConfigureAwait(false);

        var links = new List<StudioContentPageLink>();
        foreach (var instructor in instructors)
        {
            if (links.Count >= remaining) break;
            if (instructor.LinkedActorId is not { } linkedActorId) continue;
            if (hiddenEverywhere.Hides(new PlatformActorId(linkedActorId))) continue;

            var profile = await practitioners
                .FindByActorAsync(new PlatformActorId(linkedActorId), ct).ConfigureAwait(false);
            if (profile is not { IsLinkable: true }) continue;

            var pages = await platformPages
                .GetPublishedWithBlocksAsync(new PlatformActorId(linkedActorId), remaining - links.Count, ct).ConfigureAwait(false);

            var actorSlug = profile.Slug.Value;
            links.AddRange(pages.Select(p => new StudioContentPageLink(p.Title, $"/p/{actorSlug}/pages/{p.Slug.Value}", p.ListExcerpt)));
        }

        return links;
    }
}
