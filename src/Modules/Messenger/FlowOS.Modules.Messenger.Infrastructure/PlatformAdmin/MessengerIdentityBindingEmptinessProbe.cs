// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Messenger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Messenger.Infrastructure.PlatformAdmin;

/// <summary>
/// #6064. Any <c>MessengerIdentityBinding</c> row naming the actor — a nullable <c>ActorId</c>, so a
/// still-<c>Pending</c> binding correctly excludes itself without a status check. Mirrors
/// <c>TelegramBindingEmptinessProbe</c>: any status counts, including a revoked binding.
/// </summary>
public sealed class MessengerIdentityBindingEmptinessProbe : IEmptinessProbe
{
    private readonly MessengerDbContext _db;

    public MessengerIdentityBindingEmptinessProbe(MessengerDbContext db) => _db = db;

    public string SourceName => "Messenger.MessengerIdentityBinding";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var any = await _db.MessengerIdentityBindings
            .AnyAsync(b => b.ActorId == actorId, cancellationToken)
            .ConfigureAwait(false);
        return any ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
