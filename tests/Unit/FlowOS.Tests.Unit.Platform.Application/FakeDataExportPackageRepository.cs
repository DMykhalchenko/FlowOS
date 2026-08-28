using FlowOS.Modules.Platform.Application.Privacy;
using FlowOS.Modules.Platform.Domain.Privacy;

namespace FlowOS.Tests.Unit.Platform.Application;

internal sealed class FakeDataExportPackageRepository : IDataExportPackageRepository
{
    private readonly List<DataExportPackage> _stored = [];

    /// <summary>How many commits to answer as a lost optimistic-concurrency race before letting one through.</summary>
    public int LoseNextSaves { get; set; }

    public int DiscardedAttempts { get; private set; }

    public IReadOnlyList<DataExportPackage> Stored => _stored;

    public Task<DataExportPackage?> FindByIdAsync(DataExportPackageId id, CancellationToken cancellationToken)
        => Task.FromResult(_stored.FirstOrDefault(p => p.Id == id));

    public Task<DataExportPackage?> FindByRequestAsync(PrivacyRequestId requestId, CancellationToken cancellationToken)
        => Task.FromResult(_stored.FirstOrDefault(p => p.PrivacyRequestId == requestId));

    public Task AddAsync(DataExportPackage package, CancellationToken cancellationToken)
    {
        _stored.Add(package);
        return Task.CompletedTask;
    }

    // The real one re-reads the row and drops the losing attempt's outbox rows. Neither has an in-memory
    // equivalent — which is exactly why the race itself is proved against a real database
    // (DataExportPackagePersistenceTests) and only the handler's retry BUDGET is proved here.
    public Task<DataExportPackage?> DiscardFailedAttemptAsync(DataExportPackage package, CancellationToken cancellationToken)
    {
        DiscardedAttempts++;
        return Task.FromResult<DataExportPackage?>(package);
    }

    public Task<bool> SaveChangesAsync(CancellationToken cancellationToken)
    {
        if (LoseNextSaves <= 0)
            return Task.FromResult(true);

        LoseNextSaves--;
        return Task.FromResult(false);
    }
}
