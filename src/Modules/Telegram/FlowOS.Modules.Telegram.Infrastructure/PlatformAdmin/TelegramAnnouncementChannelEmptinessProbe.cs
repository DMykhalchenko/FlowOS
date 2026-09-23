// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Telegram.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Telegram.Infrastructure.PlatformAdmin;

/// <summary>
/// #6064. Any <c>TelegramAnnouncementChannel</c> the actor registered or revoked — a real host action on
/// the person's own record, not an audit-of-audit column (unlike <c>OperatorAuditEntry</c>, excluded on
/// purpose): registering or revoking a studio announcement channel is data about that person.
/// </summary>
public sealed class TelegramAnnouncementChannelEmptinessProbe : IEmptinessProbe
{
    private readonly TelegramDbContext _db;

    public TelegramAnnouncementChannelEmptinessProbe(TelegramDbContext db) => _db = db;

    public string SourceName => "Telegram.TelegramAnnouncementChannel";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var any = await _db.TelegramAnnouncementChannels
            .AnyAsync(c => c.RegisteredByActorId == actorId || c.RevokedByActorId == actorId, cancellationToken)
            .ConfigureAwait(false);
        return any ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
