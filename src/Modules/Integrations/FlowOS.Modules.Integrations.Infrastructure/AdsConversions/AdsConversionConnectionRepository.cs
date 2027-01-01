// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.AdsConversions;
using FlowOS.Modules.Integrations.Domain.AdsConversions;
using FlowOS.Modules.Integrations.Infrastructure.Persistence;
using FlowOS.BuildingBlocks.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Integrations.Infrastructure.AdsConversions;

public sealed class AdsConversionConnectionRepository(IntegrationsDbContext db) : IAdsConversionConnectionRepository
{
    public Task<SpaceAdsConversionConnection?> FindForSpaceAsync(TenantId tenantId, CancellationToken cancellationToken) =>
        db.SpaceAdsConversionConnections.FirstOrDefaultAsync(c => c.TenantId == tenantId, cancellationToken);

    public Task<TeacherAdsConversionConnection?> FindForTeacherAsync(PlatformActorId actorId, CancellationToken cancellationToken) =>
        db.TeacherAdsConversionConnections.FirstOrDefaultAsync(c => c.ActorId == actorId, cancellationToken);

    public async Task<AdsConversionConnection?> ReadAsync(AdsRecipient recipient, CancellationToken cancellationToken) => recipient switch
    {
        AdsRecipient.Space space => await db.SpaceAdsConversionConnections.AsNoTracking()
            .FirstOrDefaultAsync(c => c.TenantId == space.TenantId, cancellationToken).ConfigureAwait(false),
        AdsRecipient.Teacher teacher => await db.TeacherAdsConversionConnections.AsNoTracking()
            .FirstOrDefaultAsync(c => c.ActorId == teacher.ActorId, cancellationToken).ConfigureAwait(false),
        _ => throw new ArgumentOutOfRangeException(nameof(recipient)),
    };

    public Task RecordEventAsync(AdsRecipient recipient, string datasetId, DateTimeOffset at, CancellationToken cancellationToken) => recipient switch
    {
        AdsRecipient.Space space => db.SpaceAdsConversionConnections
            .Where(c => c.TenantId == space.TenantId && c.DatasetId == datasetId && (c.LastEventAt == null || c.LastEventAt < at))
            .ExecuteUpdateAsync(set => set.SetProperty(c => c.LastEventAt, at), cancellationToken),
        AdsRecipient.Teacher teacher => db.TeacherAdsConversionConnections
            .Where(c => c.ActorId == teacher.ActorId && c.DatasetId == datasetId && (c.LastEventAt == null || c.LastEventAt < at))
            .ExecuteUpdateAsync(set => set.SetProperty(c => c.LastEventAt, at), cancellationToken),
        _ => throw new ArgumentOutOfRangeException(nameof(recipient)),
    };

    public async Task RemoveForTeacherAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        if (await FindForTeacherAsync(actorId, cancellationToken).ConfigureAwait(false) is { } connection)
            db.TeacherAdsConversionConnections.Remove(connection);
    }

    public void Add(AdsConversionConnection connection) => db.Add(connection);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);

    public async Task<bool> TrySaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            return false;
        }
        catch (DbUpdateException ex) when (ex.IsUniqueViolation())
        {
            // The key is the owner, so the second of two first connects fails on the insert, not on the row version.
            return false;
        }
    }
}
