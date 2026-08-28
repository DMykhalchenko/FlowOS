// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Privacy;

namespace FlowOS.Modules.Platform.Application.Privacy;

/// <summary>
/// Assembly or delivery did not work; record why, and leave the request to a human (#4617).
/// </summary>
/// <remarks>
/// Keyed by the REQUEST, not by a package id, because the commonest failure happens before any package
/// exists — assembly threw on its way to the store, and there is nothing to name. The handler begins one
/// so the failure has somewhere to land: without that row the operator picking the request out of the
/// queue sees only that nothing happened, which is the case they most need a reason for.
/// </remarks>
public sealed record FailDataExportPackageCommand(
    PlatformActorId ActorId,
    PrivacyRequestId RequestId,
    string Reason);

public sealed class FailDataExportPackageHandler
{
    private readonly IDataExportPackageRepository _packages;

    public FailDataExportPackageHandler(IDataExportPackageRepository packages) => _packages = packages;

    public async Task HandleAsync(FailDataExportPackageCommand command, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var package = await _packages.FindByRequestAsync(command.RequestId, cancellationToken).ConfigureAwait(false);

        if (package is null)
        {
            package = DataExportPackage.Begin(command.ActorId, command.RequestId, now);
            await _packages.AddAsync(package, cancellationToken).ConfigureAwait(false);
        }

        // Empty reasons, a repeat, and a failure arriving after a successful delivery are all decided in
        // the aggregate — the last of those is a no-op there, so a late failure cannot un-discharge an
        // obligation that was already met.
        package.Fail(command.Reason, now);

        await _packages.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
