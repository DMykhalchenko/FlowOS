// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Telegram.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Telegram.Infrastructure.PlatformAdmin;

/// <summary>
/// #5879 second slice. Any row in <c>platform_telegram_bindings</c> for the actor — active or revoked,
/// unlike the duplicates report (<see cref="Application.Ports.IPlatformTelegramBindingAdminReader"/>),
/// which counts only ACTIVE bindings: a revoked binding is still data the platform holds about the
/// person, so it must not read as «Порожній».
/// </summary>
public sealed class TelegramBindingEmptinessProbe : IEmptinessProbe
{
    private readonly TelegramDbContext _db;

    public TelegramBindingEmptinessProbe(TelegramDbContext db) => _db = db;

    public string SourceName => "Telegram.PlatformTelegramBinding";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var any = await _db.PlatformTelegramBindings
            .AnyAsync(b => b.ActorId == actorId, cancellationToken)
            .ConfigureAwait(false);
        return any ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
