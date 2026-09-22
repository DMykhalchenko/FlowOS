// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application;
using FlowOS.Modules.Telegram.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Telegram.Infrastructure;

internal sealed class TelegramAnnouncementDeduplicationStore : ITelegramAnnouncementDeduplicationStore
{
    private readonly TelegramDbContext _db;

    public TelegramAnnouncementDeduplicationStore(TelegramDbContext db) => _db = db;

    public Task<bool> WasAnnouncedAsync(Guid outboxMessageId, CancellationToken cancellationToken) =>
        _db.TelegramAnnouncementDeliveries
            .AnyAsync(x => x.OutboxMessageId == outboxMessageId, cancellationToken);

    public async Task MarkAnnouncedAsync(TenantId tenantId, Guid outboxMessageId, CancellationToken cancellationToken)
    {
        _db.TelegramAnnouncementDeliveries.Add(new TelegramAnnouncementDelivery
        {
            OutboxMessageId = outboxMessageId,
            TenantId = tenantId.Value,
            AnnouncedAtUtc = DateTimeOffset.UtcNow,
        });

        await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
