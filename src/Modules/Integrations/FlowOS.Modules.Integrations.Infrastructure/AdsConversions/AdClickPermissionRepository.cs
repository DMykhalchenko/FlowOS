// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Integrations.Application.AdsConversions;
using FlowOS.Modules.Integrations.Domain.AdsConversions;
using FlowOS.Modules.Integrations.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Integrations.Infrastructure.AdsConversions;

public sealed class AdClickPermissionRepository(IntegrationsDbContext db) : IAdClickPermissionRepository
{
    public async Task<AdClickPermission?> FindAsync(AdsRecipient recipient, Guid visitorKey, CancellationToken cancellationToken) => recipient switch
    {
        AdsRecipient.Space space => await db.SpaceAdClickPermissions
            .FirstOrDefaultAsync(p => p.TenantId == space.TenantId && p.VisitorKey == visitorKey, cancellationToken).ConfigureAwait(false),
        AdsRecipient.Teacher teacher => await db.TeacherAdClickPermissions
            .FirstOrDefaultAsync(p => p.ActorId == teacher.ActorId && p.VisitorKey == visitorKey, cancellationToken).ConfigureAwait(false),
        _ => throw new ArgumentOutOfRangeException(nameof(recipient)),
    };

    public async Task<IReadOnlyList<AdClickPermission>> ListCurrentAsync(Guid visitorKey, DateTimeOffset now, CancellationToken cancellationToken) =>
    [
        .. await db.SpaceAdClickPermissions.AsNoTracking().Where(p => p.VisitorKey == visitorKey && p.ExpiresAt > now).OrderByDescending(p => p.GivenAt).ToListAsync(cancellationToken).ConfigureAwait(false),
        .. await db.TeacherAdClickPermissions.AsNoTracking().Where(p => p.VisitorKey == visitorKey && p.ExpiresAt > now).OrderByDescending(p => p.GivenAt).ToListAsync(cancellationToken).ConfigureAwait(false),
    ];

    public void Add(AdClickPermission permission) => db.Add(permission);

    public void Remove(AdClickPermission permission) => db.Remove(permission);

    public Task DeleteAllForAsync(AdsRecipient recipient, CancellationToken cancellationToken) => recipient switch
    {
        AdsRecipient.Space space => db.SpaceAdClickPermissions.Where(p => p.TenantId == space.TenantId).ExecuteDeleteAsync(cancellationToken),
        AdsRecipient.Teacher teacher => db.TeacherAdClickPermissions.Where(p => p.ActorId == teacher.ActorId).ExecuteDeleteAsync(cancellationToken),
        _ => throw new ArgumentOutOfRangeException(nameof(recipient)),
    };

    public Task DeleteUsedAsync(AdClickPermission permission, CancellationToken cancellationToken) => permission switch
    {
        SpaceAdClickPermission space => db.SpaceAdClickPermissions
            .Where(p => p.TenantId == space.TenantId && p.VisitorKey == space.VisitorKey && p.GivenAt == space.GivenAt).ExecuteDeleteAsync(cancellationToken),
        TeacherAdClickPermission teacher => db.TeacherAdClickPermissions
            .Where(p => p.ActorId == teacher.ActorId && p.VisitorKey == teacher.VisitorKey && p.GivenAt == teacher.GivenAt).ExecuteDeleteAsync(cancellationToken),
        _ => throw new ArgumentOutOfRangeException(nameof(permission)),
    };

    public async Task<int> DeleteExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken) =>
        await db.SpaceAdClickPermissions.Where(p => p.ExpiresAt <= now).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false)
        + await db.TeacherAdClickPermissions.Where(p => p.ExpiresAt <= now).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}
