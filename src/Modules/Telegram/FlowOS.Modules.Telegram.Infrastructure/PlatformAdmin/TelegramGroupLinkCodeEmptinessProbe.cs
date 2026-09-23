// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Telegram.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Telegram.Infrastructure.PlatformAdmin;

/// <summary>#6064. Any <c>TelegramGroupLinkCode</c> the actor issued — a host action on their own record.</summary>
public sealed class TelegramGroupLinkCodeEmptinessProbe : IEmptinessProbe
{
    private readonly TelegramDbContext _db;

    public TelegramGroupLinkCodeEmptinessProbe(TelegramDbContext db) => _db = db;

    public string SourceName => "Telegram.TelegramGroupLinkCode";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var any = await _db.TelegramGroupLinkCodes
            .AnyAsync(c => c.IssuedByActorId == actorId, cancellationToken)
            .ConfigureAwait(false);
        return any ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
