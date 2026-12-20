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
