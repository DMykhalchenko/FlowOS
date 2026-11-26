// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Telegram.Application.Ports;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Telegram.Infrastructure.Persistence;

internal sealed class PlatformTelegramBindingAdminReader : IPlatformTelegramBindingAdminReader
{
    private readonly TelegramDbContext _db;

    public PlatformTelegramBindingAdminReader(TelegramDbContext db) => _db = db;

    public async Task<IReadOnlyList<ActiveTelegramBindingView>> ListActiveForActorsAsync(
        IReadOnlyCollection<Guid> actorIds, CancellationToken cancellationToken)
    {
        var ids = actorIds.Select(PlatformActorId.From).ToList();
        var rows = await _db.PlatformTelegramBindings
            .Where(b => ids.Contains(b.ActorId) && b.TelegramUserId != null
                        && b.ActivatedAtUtc != null && b.RevokedAtUtc == null)
            .Select(b => new { b.ActorId, b.TelegramUserId, b.ActivatedAtUtc })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return [.. rows.Select(r => new ActiveTelegramBindingView(
            r.ActorId.Value, r.TelegramUserId!.Value, r.ActivatedAtUtc!.Value))];
    }

    // Grouped in memory: the table holds one active row per verified person, and translating a
    // "distinct actors per Telegram user" HAVING through the value-converted ActorId is more fragile than
    // reading three columns of a small table.
    public async Task<IReadOnlyList<DuplicateTelegramUser>> ListUsersActiveUnderMultipleActorsAsync(
        CancellationToken cancellationToken)
    {
        var rows = await _db.PlatformTelegramBindings
            .Where(b => b.TelegramUserId != null && b.ActivatedAtUtc != null && b.RevokedAtUtc == null)
            .Select(b => new { b.ActorId, b.TelegramUserId, b.ActivatedAtUtc })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return [.. rows
            .GroupBy(r => r.TelegramUserId!.Value)
            .Where(g => g.Select(r => r.ActorId).Distinct().Count() > 1)
            .OrderBy(g => g.Key)
            .Select(g => new DuplicateTelegramUser(
                g.Key,
                // #11449 — the groups by Telegram user and the bindings inside one by when they were activated, the actor last
                [.. g.OrderBy(r => r.ActivatedAtUtc).ThenBy(r => r.ActorId.Value).Select(r => new ActiveTelegramBindingView(r.ActorId.Value, g.Key, r.ActivatedAtUtc!.Value))]))];
    }
}
