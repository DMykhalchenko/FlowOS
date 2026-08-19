// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.ContentHub.Domain.Aggregates;

namespace FlowOS.Modules.ContentHub.Application.Queries;

public sealed record ContentPageListItemDto(
    Guid Id,
    string Slug,
    string Title,
    string Status,
    DateTimeOffset? PublishedAt,
    DateTimeOffset UpdatedAt)
{
    public static ContentPageListItemDto From(ContentPage page) => new(
        page.Id.Value,
        page.Slug.Value,
        page.Title,
        page.Status.ToString(),
        page.PublishedAt,
        page.UpdatedAt);

    public static ContentPageListItemDto From(PlatformContentPage page) => new(
        page.Id.Value,
        page.Slug.Value,
        page.Title,
        page.Status.ToString(),
        page.PublishedAt,
        page.UpdatedAt);
}
