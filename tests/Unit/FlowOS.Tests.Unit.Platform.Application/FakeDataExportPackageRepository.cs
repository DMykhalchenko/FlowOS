using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Privacy;
using FlowOS.Modules.Platform.Domain.Privacy;

namespace FlowOS.Tests.Unit.Platform.Application;

internal sealed class FakeDataExportPackageRepository : IDataExportPackageRepository
{
    private readonly List<DataExportPackage> _stored = [];

    /// <summary>How many commits to answer as a lost optimistic-concurrency race before letting one through.</summary>
    public int LoseNextSaves { get; set; }

    public int ReReads { get; private set; }

    /// <summary>Make the next committing save answer as the unique index firing on privacy_request_id.</summary>
    public bool FailNextSaveAsDuplicate { get; set; }

    public IReadOnlyList<DataExportPackage> Stored => _stored;

    public Task<DataExportPackage?> FindByIdAsync(DataExportPackageId id, CancellationToken cancellationToken)
        => Task.FromResult(_stored.FirstOrDefault(p => p.Id == id));

    /// <summary>Answer the next by-request read as if the winner had not committed yet.</summary>
    /// <remarks>
    /// The only way to stage the race the unique index exists for: the loser has to read BEFORE the winner
    /// commits and write after it, and a fake that always sees the winner can only ever exercise the quiet
    /// path where no index is needed at all.
    /// </remarks>
    public bool HideNextFindByRequest { get; set; }

    public Task<DataExportPackage?> FindByRequestAsync(PrivacyRequestId requestId, CancellationToken cancellationToken)
    {
        if (HideNextFindByRequest)
        {
            HideNextFindByRequest = false;
            return Task.FromResult<DataExportPackage?>(null);
        }

        return Task.FromResult(_stored.FirstOrDefault(p => p.PrivacyRequestId == requestId));
    }

    private readonly List<DataExportPackage> _pending = [];

    public Task AddAsync(DataExportPackage package, CancellationToken cancellationToken)
    {
        _stored.Add(package);
        _pending.Add(package);
        return Task.CompletedTask;
    }

    // The real one re-reads the row and drops the losing attempt's outbox rows. Neither has an in-memory
    // equivalent — which is exactly why the race itself is proved against a real database
    // (DataExportPackagePersistenceTests) and only the handler's retry BUDGET is proved here.
    public Task<DataExportPackage?> ReReadAsync(DataExportPackage package, CancellationToken cancellationToken)
    {
        ReReads++;
        return Task.FromResult<DataExportPackage?>(package);
    }

    // Deliberately NOT sharing the lost-race counter with TrySaveChangesAsync below: this one is the
    // throwing contract, and a test that made it answer a race quietly would be asserting the shape the
    // review of #4617 found wrong.
    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        if (FailNextSaveAsDuplicate)
        {
            FailNextSaveAsDuplicate = false;

            // The insert never lands in a real database, so it must not linger here either — otherwise the
            // handler's recovery read would find the loser's own package and the test would pass on it.
            foreach (var rolledBack in _pending)
                _stored.Remove(rolledBack);

            _pending.Clear();
            throw new InvalidOperationException("privacy.export_package_already_exists");
        }

        _pending.Clear();
        return Task.CompletedTask;
    }

    public Task<bool> TrySaveChangesAsync(CancellationToken cancellationToken)
    {
        if (LoseNextSaves <= 0)
            return Task.FromResult(true);

        LoseNextSaves--;
        return Task.FromResult(false);
    }

    public Task<IReadOnlyList<DataExportPackage>> GetExpiredWithArtifactAsync(
        DateTimeOffset now, int batchSize, CancellationToken cancellationToken)
    {
        var expired = _stored
            .Where(p => p.ArtifactRef is not null && p.DeliveryLink is { } link && link.IsExpired(now))
            .OrderBy(p => p.DeliveryLink!.Value.ExpiresAtUtc)
            .Take(batchSize)
            .ToList();

        return Task.FromResult((IReadOnlyList<DataExportPackage>)expired);
    }

    public Task<IReadOnlyList<DataExportPackage>> GetWithArtifactByActorAsync(
        PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var withArtifact = _stored.Where(p => p.ActorId == actorId && p.ArtifactRef is not null).ToList();
        return Task.FromResult((IReadOnlyList<DataExportPackage>)withArtifact);
    }

    // #4668 — mirrors the real repository's filter exactly: Built, and built before the cutoff.
    public Task<IReadOnlyList<DataExportPackage>> GetStalledBuiltAsync(
        DateTimeOffset builtBefore, int batchSize, CancellationToken cancellationToken)
    {
        var stalled = _stored
            .Where(p => p.Status == DataExportPackageStatus.Built && p.BuiltAtUtc < builtBefore)
            .OrderBy(p => p.BuiltAtUtc)
            .Take(batchSize)
            .ToList();

        return Task.FromResult((IReadOnlyList<DataExportPackage>)stalled);
    }
}
