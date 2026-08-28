// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Privacy;

namespace FlowOS.Modules.Platform.Application.Privacy;

/// <summary>
/// The notification carrying the link was accepted by its transport (#4617).
/// </summary>
/// <remarks>
/// Per the owner ruling on #4539 this — not a click — is what completes the privacy request. "Accepted by
/// its transport" is the tightening that ruling carries: a send that failed must reach
/// the failing command instead, or a delivery failure would close the obligation. It is named here in
/// prose rather than by a cref on purpose: the orphaned-handler guard reads any mention of a handler as a
/// caller, so a cross-reference would make that one read as wired while nothing calls it (#4619).
/// </remarks>
public sealed record RecordDataExportPackageDeliveredCommand(DataExportPackageId PackageId);

public sealed class RecordDataExportPackageDeliveredHandler
{
    private readonly IDataExportPackageRepository _packages;

    public RecordDataExportPackageDeliveredHandler(IDataExportPackageRepository packages) => _packages = packages;

    public async Task HandleAsync(RecordDataExportPackageDeliveredCommand command, CancellationToken cancellationToken)
    {
        var package = await _packages.FindByIdAsync(command.PackageId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("privacy.export_package_not_found");

        // Idempotent because the aggregate is: a redelivered notification-sent event no-ops rather than
        // throwing, so an ordinary outbox repeat does not turn into a failing background job.
        package.RecordDelivered(DateTimeOffset.UtcNow);

        await _packages.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
