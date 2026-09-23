// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Messenger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Messenger.Infrastructure.PlatformAdmin;

/// <summary>
/// #6064. Any <c>MessengerLinkCode</c> row naming the actor — issued or consumed, expired or live: a code
/// is still data the platform holds about the person until nothing at all is left, not only while it is
/// redeemable.
/// </summary>
public sealed class MessengerLinkCodeEmptinessProbe : IEmptinessProbe
{
    private readonly MessengerDbContext _db;

    public MessengerLinkCodeEmptinessProbe(MessengerDbContext db) => _db = db;

    public string SourceName => "Messenger.MessengerLinkCode";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var any = await _db.MessengerLinkCodes
            .AnyAsync(c => c.ActorId == actorId, cancellationToken)
            .ConfigureAwait(false);
        return any ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
