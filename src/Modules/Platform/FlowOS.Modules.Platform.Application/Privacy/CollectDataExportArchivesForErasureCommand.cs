// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Platform.Application.Privacy;

/// <summary>
/// The Art. 17 half of #4666: an actor being erased takes any export archive on file with them, whether or
/// not its delivery link has expired — the task's DoD is explicit this must not wait for expiry.
/// </summary>
public sealed record CollectDataExportArchivesForErasureCommand(PlatformActorId ActorId, DateTimeOffset Now);

public sealed class CollectDataExportArchivesForErasureHandler
{
    private readonly IDataExportPackageRepository _packages;
    private readonly IPrivacyExportStore _store;

    public CollectDataExportArchivesForErasureHandler(IDataExportPackageRepository packages, IPrivacyExportStore store)
    {
        _packages = packages;
        _store = store;
    }

    public async Task<int> HandleAsync(CollectDataExportArchivesForErasureCommand command, CancellationToken cancellationToken)
    {
        var packages = await _packages
            .GetWithArtifactByActorAsync(command.ActorId, cancellationToken)
            .ConfigureAwait(false);

        if (packages.Count == 0)
            return 0;

        foreach (var package in packages)
        {
            await _store.DeleteAsync(package.ArtifactRef!, cancellationToken).ConfigureAwait(false);
            package.Erase(command.Now);
        }

        await _packages.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return packages.Count;
    }
}
