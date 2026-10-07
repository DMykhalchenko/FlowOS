// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Messenger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Messenger.Infrastructure.PlatformAdmin;

/// <summary>
/// #7121. Any <c>PlatformMessengerBinding</c> row naming the actor — any status, including a revoked
/// one, like <c>TelegramBindingEmptinessProbe</c>. Its <c>ActorId</c> is never null.
/// </summary>
public sealed class PlatformMessengerBindingEmptinessProbe : IEmptinessProbe
{
    private readonly MessengerDbContext _db;

    public PlatformMessengerBindingEmptinessProbe(MessengerDbContext db) => _db = db;

    public string SourceName => "Messenger.PlatformMessengerBinding";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var any = await _db.PlatformMessengerBindings
            .AnyAsync(b => b.ActorId == actorId, cancellationToken)
            .ConfigureAwait(false);
        return any ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
