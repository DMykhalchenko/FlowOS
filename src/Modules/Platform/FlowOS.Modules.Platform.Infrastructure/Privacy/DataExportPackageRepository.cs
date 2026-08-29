// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Privacy;
using FlowOS.Modules.Platform.Domain.Privacy;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FlowOS.Modules.Platform.Infrastructure.Privacy;

public sealed class DataExportPackageRepository : IDataExportPackageRepository
{
    // Postgres' unique_violation. The index it names is the at-most-one-package-per-request backstop.
    private const string UniqueViolation = "23505";

    private readonly PlatformDbContext _db;

    public DataExportPackageRepository(PlatformDbContext db) => _db = db;

    public Task<DataExportPackage?> FindByIdAsync(DataExportPackageId id, CancellationToken cancellationToken)
        => _db.DataExportPackages.FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

    public Task<DataExportPackage?> FindByRequestAsync(PrivacyRequestId requestId, CancellationToken cancellationToken)
        => _db.DataExportPackages.FirstOrDefaultAsync(p => p.PrivacyRequestId == requestId, cancellationToken);

    public Task AddAsync(DataExportPackage package, CancellationToken cancellationToken)
    {
        _db.DataExportPackages.Add(package);
        return Task.CompletedTask;
    }

    public async Task<IReadOnlyList<DataExportPackage>> GetExpiredWithArtifactAsync(
        DateTimeOffset now, int batchSize, CancellationToken cancellationToken)
    {
        // ArtifactRef is a plain column and pushes down cleanly; the expiry test reads DeliveryLink, a
        // nullable complex property, so it is evaluated here rather than risking a query EF cannot
        // translate. The working set this loads is bounded by how many packages currently hold an
        // uncollected archive at all — small by construction, since a collected or never-built package has
        // no ArtifactRef and drops out of this query entirely.
        var withArtifact = await _db.DataExportPackages
            .Where(p => p.ArtifactRef != null)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return withArtifact
            .Where(p => p.DeliveryLink is { } link && link.IsExpired(now))
            .OrderBy(p => p.DeliveryLink!.Value.ExpiresAtUtc)
            .Take(batchSize)
            .ToList();
    }

    public async Task<IReadOnlyList<DataExportPackage>> GetWithArtifactByActorAsync(
        PlatformActorId actorId, CancellationToken cancellationToken)
        => await _db.DataExportPackages
            .Where(p => p.ActorId == actorId && p.ArtifactRef != null)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    // Status and BuiltAtUtc are plain columns (unlike the nullable-complex DeliveryLink above), so this
    // translates and pushes down whole — no in-memory filter needed.
    public async Task<IReadOnlyList<DataExportPackage>> GetStalledBuiltAsync(
        DateTimeOffset builtBefore, int batchSize, CancellationToken cancellationToken)
        => await _db.DataExportPackages
            .Where(p => p.Status == DataExportPackageStatus.Built && p.BuiltAtUtc < builtBefore)
            .OrderBy(p => p.BuiltAtUtc)
            .Take(batchSize)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<DataExportPackage?> ReReadAsync(DataExportPackage package, CancellationToken cancellationToken)
    {
        // Detach-and-re-query, NOT Entry(package).ReloadAsync(). Reload writes the store's values into the
        // tracked instance property by property, and EF 10 cannot write into the members of a NULLABLE
        // complex property: it throws ArgumentException, "Field
        // 'DataExportDeliveryLink.<LastUsedAtUtc>k__BackingField' is not defined for type
        // 'Nullable<DataExportDeliveryLink>'". The delivery link is exactly that shape, so the whole retry
        // path died on the reload — which is why this reads a fresh instance instead, and why the port
        // hands one back rather than refreshing in place.
        _db.Entry(package).State = EntityState.Detached;

        return await FindByIdAsync(package.Id, cancellationToken).ConfigureAwait(false);
    }

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException ex) when (IsDuplicatePackage(ex))
        {
            throw new InvalidOperationException("privacy.export_package_already_exists", ex);
        }
    }

    public async Task<bool> TrySaveChangesAsync(CancellationToken cancellationToken)
    {
        // What the interceptor is about to add during SaveChanges is what has to be dropped if the commit
        // then loses its race — so the "before" set is taken here, while the tracker still holds only the
        // caller's own work. Dropping every Added entry instead would be wrong in a way nothing would
        // report: PlatformDbContext is scoped, and in Blazor Server one scope is the whole circuit, so it
        // would throw away another component's pending events while leaving its entity changes tracked —
        // state committed by the retry with no events published for it.
        var before = new HashSet<object>(
            _db.ChangeTracker.Entries().Where(e => e.State == EntityState.Added).Select(e => e.Entity),
            ReferenceEqualityComparer.Instance);

        try
        {
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            // The xmin token didn't match — another ConsumeLink() on this row won the race between our
            // read and our write. Not an error: the caller re-reads and asks the aggregate again.
            foreach (var added in _db.ChangeTracker.Entries()
                         .Where(e => e.State == EntityState.Added && !before.Contains(e.Entity))
                         .ToList())
                added.State = EntityState.Detached;

            return false;
        }
        catch (DbUpdateException ex) when (IsDuplicatePackage(ex))
        {
            throw new InvalidOperationException("privacy.export_package_already_exists", ex);
        }
    }

    // Two concurrent deliveries of DataExportRequested each found no package and each began one. The index
    // is what stops the actor ending up with two assembled dossiers and two live links; this translation is
    // so the loser fails with the reason rather than with a stack trace about a constraint name — and so
    // the building handler can recognise the race and collect the archive it had just stored.
    private static bool IsDuplicatePackage(DbUpdateException ex)
        => ex.InnerException is PostgresException { SqlState: UniqueViolation };
}
