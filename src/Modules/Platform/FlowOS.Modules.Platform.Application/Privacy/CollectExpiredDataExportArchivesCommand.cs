// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.Privacy;

/// <summary>
/// The clock-driven half of #4666: for every package whose delivery link has expired, delete the archive
/// through <see cref="IPrivacyExportStore"/> and clear the reference — leaving the row as the audit trail
/// that the obligation was met.
/// </summary>
public sealed record CollectExpiredDataExportArchivesCommand(DateTimeOffset Now, int BatchSize = 200);

public sealed class CollectExpiredDataExportArchivesHandler
{
    private readonly IDataExportPackageRepository _packages;
    private readonly IPrivacyExportStore _store;

    public CollectExpiredDataExportArchivesHandler(IDataExportPackageRepository packages, IPrivacyExportStore store)
    {
        _packages = packages;
        _store = store;
    }

    public async Task<int> HandleAsync(CollectExpiredDataExportArchivesCommand command, CancellationToken cancellationToken)
    {
        var expired = await _packages
            .GetExpiredWithArtifactAsync(command.Now, command.BatchSize, cancellationToken)
            .ConfigureAwait(false);

        if (expired.Count == 0)
            return 0;

        foreach (var package in expired)
        {
            // Store delete first: it is idempotent (a missing archive is a no-op), so if the commit below
            // never happens — this tick crashes, the process dies — the next sweep re-reads the same row,
            // re-deletes nothing, and clears the reference cleanly. Clearing the reference first would risk
            // the opposite order on a crash: a cleared row pointing nowhere, with the bytes still sitting
            // in the store and nothing left in this table to find them by.
            await _store.DeleteAsync(package.ArtifactRef!, cancellationToken).ConfigureAwait(false);
            package.Collect(command.Now);
        }

        await _packages.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return expired.Count;
    }
}
