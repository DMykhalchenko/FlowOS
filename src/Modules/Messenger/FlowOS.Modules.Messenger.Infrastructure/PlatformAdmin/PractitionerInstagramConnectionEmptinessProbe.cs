// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Messenger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Messenger.Infrastructure.PlatformAdmin;

/// <summary>
/// Meta v2 L1 (#10243). Any <c>PractitionerInstagramConnection</c> row naming the actor — connected or disconnected, like
/// <c>PlatformMessengerBindingEmptinessProbe</c>: a disconnected row still holds the @username the person once confirmed.
/// </summary>
public sealed class PractitionerInstagramConnectionEmptinessProbe : IEmptinessProbe
{
    private readonly MessengerDbContext _db;

    public PractitionerInstagramConnectionEmptinessProbe(MessengerDbContext db) => _db = db;

    public string SourceName => "Messenger.PractitionerInstagramConnection";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var any = await _db.PractitionerInstagramConnections
            .AnyAsync(c => c.ActorId == actorId, cancellationToken)
            .ConfigureAwait(false);
        return any ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
