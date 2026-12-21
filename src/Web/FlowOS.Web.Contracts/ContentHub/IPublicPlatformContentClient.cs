// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.ContentHub;

public interface IPublicPlatformContentClient
{
    Task<PublicContentPageDto?> GetPublishedPageAsync(PlatformActorId actorId, string pageSlug, CancellationToken ct);

    Task<IReadOnlyList<PublicContentPageLink>> ListPublishedPagesAsync(PlatformActorId actorId, CancellationToken ct);
}
