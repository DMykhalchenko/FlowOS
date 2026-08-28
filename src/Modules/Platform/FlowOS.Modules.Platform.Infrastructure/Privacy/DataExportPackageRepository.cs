// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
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

    public async Task<DataExportPackage?> DiscardFailedAttemptAsync(DataExportPackage package, CancellationToken cancellationToken)
    {
        // The events the losing attempt raised were already drained into the tracker by the outbox
        // interceptor, during the SaveChanges that then failed. They describe a use that did not happen,
        // and the retry's commit would write them — so they go before the re-read, not after it.
        foreach (var pending in _db.ChangeTracker.Entries<OutboxMessage>().Where(e => e.State == EntityState.Added).ToList())
            pending.State = EntityState.Detached;

        // Detach-and-re-query, NOT Entry(package).ReloadAsync(). Reload writes the store's values into the
        // tracked instance property by property, and EF 10 cannot write into the members of a NULLABLE
        // complex property: it throws ArgumentException, "Field
        // 'DataExportDeliveryLink.<LastUsedAtUtc>k__BackingField' is not defined for type
        // 'Nullable<DataExportDeliveryLink>'". The delivery link is exactly that shape, so the whole
        // retry path died on the reload — which is why this reads a fresh instance instead, and why the
        // port hands one back rather than refreshing in place.
        _db.Entry(package).State = EntityState.Detached;

        return await FindByIdAsync(package.Id, cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            // The xmin token didn't match — another ConsumeLink() on this row won the race between our
            // read and our write. Not an error: the caller re-reads and asks the aggregate again.
            return false;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: UniqueViolation })
        {
            // Two concurrent deliveries of DataExportRequested each found no package and each began one.
            // The index is what stops the actor ending up with two assembled dossiers and two live links;
            // this translation is only so the loser fails with the reason rather than with a stack trace
            // about a constraint name. Retried by the outbox, the loser then finds the winner's package.
            throw new InvalidOperationException("privacy.export_package_already_exists", ex);
        }
    }
}
