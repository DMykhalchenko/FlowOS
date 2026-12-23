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

    public async Task<IReadOnlyList<ActionItem>> GetOpenVisibleAsync(
        IReadOnlyCollection<string> recipientRefs, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var refs = recipientRefs.ToArray();
        return await _db.ActionItems
            .AsNoTracking()
            .Where(a => refs.Contains(a.RecipientRef) && a.Status == ActionItemStatus.Open && a.VisibleFromUtc <= now)
            .OrderBy(a => a.DeadlineUtc == null)
            .ThenBy(a => a.DeadlineUtc)
            .ThenBy(a => a.ClassStartsAtUtc == null)
            .ThenBy(a => a.ClassStartsAtUtc)
            .ThenBy(a => a.CreatedAtUtc)
            .ThenBy(a => a.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<ActionItem>> GetClosedAsync(
        IReadOnlyCollection<string> recipientRefs, int take, CancellationToken cancellationToken)
    {
        var refs = recipientRefs.ToArray();
        return await _db.ActionItems
            .AsNoTracking()
            .Where(a => refs.Contains(a.RecipientRef) && a.Status != ActionItemStatus.Open)
            .OrderByDescending(a => a.ClosedAtUtc)
            .ThenByDescending(a => a.Id)
            .Take(take)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<ActionItem>> GetOpenBySubjectAsync(
        ActionItemType type, ActionItemSubjectKind subjectKind, Guid subjectId, string? recipientRef, CancellationToken cancellationToken)
        => await _db.ActionItems
            .Where(a => a.Type == type && a.SubjectKind == subjectKind && a.SubjectId == subjectId && a.Status == ActionItemStatus.Open
                        && (recipientRef == null || a.RecipientRef == recipientRef))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<Guid>> GetOpenSubjectIdsAsync(
        ActionItemType type, ActionItemSubjectKind subjectKind, CancellationToken cancellationToken)
        => await _db.ActionItems
            .AsNoTracking()
            .Where(a => a.Type == type && a.SubjectKind == subjectKind && a.Status == ActionItemStatus.Open)
            .Select(a => a.SubjectId)
            .Distinct()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<ActionItem>> GetForSpacesAsync(IReadOnlyCollection<ActionItemType> types, CancellationToken cancellationToken)
    {
        var wanted = types.ToArray();
        const string space = ActionItemRecipient.SpaceKind + ":";
        return await _db.ActionItems
            .Where(a => wanted.Contains(a.Type) && a.RecipientRef.StartsWith(space))
            .OrderBy(a => a.CreatedAtUtc)
            .ThenBy(a => a.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<ActionItem>> GetOpenWithDeadlineBetweenAsync(
        IReadOnlyCollection<ActionItemType> types, DateTimeOffset from, DateTimeOffset to, int take, CancellationToken cancellationToken)
        => await _db.ActionItems
            .Where(a => a.Status == ActionItemStatus.Open && types.Contains(a.Type) && a.DeadlineUtc > from && a.DeadlineUtc <= to)
            .OrderBy(a => a.DeadlineUtc)
            .Take(take)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<ActionItem>> GetDueForExpiryAsync(DateTimeOffset now, int take, CancellationToken cancellationToken)
        => await _db.ActionItems
            .Where(a => a.Status == ActionItemStatus.Open && a.DeadlineUtc != null && a.DeadlineUtc <= now)
            .OrderBy(a => a.DeadlineUtc)
            .Take(take)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<ActionItem>> GetByRecipientAcrossTenantsAsync(string recipientRef, CancellationToken cancellationToken)
        => await _db.ActionItems
            .Where(a => a.RecipientRef == recipientRef)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task RemoveAsync(ActionItem item, CancellationToken cancellationToken)
    {
        _db.ActionItems.Remove(item);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
