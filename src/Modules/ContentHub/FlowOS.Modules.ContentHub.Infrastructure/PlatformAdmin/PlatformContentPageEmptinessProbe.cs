// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.ContentHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.ContentHub.Infrastructure.PlatformAdmin;

/// <summary>#6064. Any platform content page authored by the actor (<c>ActorId</c> == <c>AuthorActorId</c> at creation, and the field of record thereafter).</summary>
public sealed class PlatformContentPageEmptinessProbe : IEmptinessProbe
{
    private readonly ContentHubPlatformDbContext _db;

    public PlatformContentPageEmptinessProbe(ContentHubPlatformDbContext db) => _db = db;

    public string SourceName => "ContentHub.PlatformContentPage";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var any = await _db.PlatformContentPages
            .AnyAsync(p => p.ActorId == actorId || p.AuthorActorId == actorId, cancellationToken)
            .ConfigureAwait(false);
        return any ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
