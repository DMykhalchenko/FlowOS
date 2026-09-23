// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Telegram.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Telegram.Infrastructure.PlatformAdmin;

/// <summary>
/// #6064. The tenant-scoped studio-bot binding (a person's private chat with a studio's own bot) —
/// distinct from <c>TelegramBindingEmptinessProbe</c>, which covers <c>PlatformTelegramBinding</c>, a
/// separate aggregate and table. Any status counts, mirroring the platform probe.
/// </summary>
public sealed class TelegramIdentityBindingEmptinessProbe : IEmptinessProbe
{
    private readonly TelegramDbContext _db;

    public TelegramIdentityBindingEmptinessProbe(TelegramDbContext db) => _db = db;

    public string SourceName => "Telegram.TelegramIdentityBinding";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var any = await _db.TelegramIdentityBindings
            .AnyAsync(b => b.ActorId == actorId, cancellationToken)
            .ConfigureAwait(false);
        return any ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
