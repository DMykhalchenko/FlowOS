// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FlowOS.Modules.Notifications.Infrastructure.Persistence;

public sealed class ActionItemRepository : IActionItemRepository
{
    private readonly NotificationsDbContext _db;

    public ActionItemRepository(NotificationsDbContext db) => _db = db;

    public async Task<bool> TryAddAsync(ActionItem item, CancellationToken cancellationToken)
    {
        _db.ActionItems.Add(item);

        try
        {
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            _db.Entry(item).State = EntityState.Detached;
            return false;
        }
    }

    public Task<ActionItem?> FindAsync(
        TenantId? tenantId, string recipientRef, ActionItemType type, ActionItemSubjectKind subjectKind, Guid subjectId,
        CancellationToken cancellationToken)
        => _db.ActionItems.FirstOrDefaultAsync(
            a => a.TenantId == tenantId && a.RecipientRef == recipientRef && a.Type == type
                 && a.SubjectKind == subjectKind && a.SubjectId == subjectId,
            cancellationToken);

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
