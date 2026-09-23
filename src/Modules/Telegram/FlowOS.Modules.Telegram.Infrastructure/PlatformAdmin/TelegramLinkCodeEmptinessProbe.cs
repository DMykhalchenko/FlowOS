// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Telegram.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Telegram.Infrastructure.PlatformAdmin;

/// <summary>#6064. Any <c>TelegramLinkCode</c> naming the actor — the person the code speaks for.</summary>
public sealed class TelegramLinkCodeEmptinessProbe : IEmptinessProbe
{
    private readonly TelegramDbContext _db;

    public TelegramLinkCodeEmptinessProbe(TelegramDbContext db) => _db = db;

    public string SourceName => "Telegram.TelegramLinkCode";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var any = await _db.TelegramLinkCodes
            .AnyAsync(c => c.ActorId == actorId, cancellationToken)
            .ConfigureAwait(false);
        return any ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
