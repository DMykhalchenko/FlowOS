// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application;
using FlowOS.Modules.Telegram.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Telegram.Infrastructure;

internal sealed class TelegramDeduplicationStore : ITelegramDeduplicationStore
{
    private readonly TelegramDbContext _db;

    public TelegramDeduplicationStore(TelegramDbContext db) => _db = db;

    public async Task<bool> IsDuplicateAsync(TenantId tenantId, long updateId, CancellationToken cancellationToken)
    {
        return await _db.TelegramProcessedUpdates
            .AnyAsync(x => x.TenantId == tenantId.Value && x.UpdateId == updateId, cancellationToken);
    }

    public async Task MarkProcessedAsync(TenantId tenantId, long updateId, CancellationToken cancellationToken)
    {
        _db.TelegramProcessedUpdates.Add(new TelegramProcessedUpdate
        {
            TenantId = tenantId.Value,
            UpdateId = updateId,
            ProcessedAt = DateTimeOffset.UtcNow
        });

        await _db.SaveChangesAsync(cancellationToken);
    }
}
