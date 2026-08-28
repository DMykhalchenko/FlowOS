// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Events;
using FlowOS.Modules.Platform.Application.Privacy;
using FlowOS.Modules.Platform.Domain.Privacy;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Privacy;

/// <summary>
/// #4619 — the transport accepted the message carrying the link, so the package is delivered. See
/// <see cref="DataExportDeliveryTracker"/> for why this, and not the enqueue, is what counts.
/// </summary>
public sealed class DataExportPackageDeliveredHandler : DataExportDeliveryTracker
{
    private readonly RecordDataExportPackageDeliveredHandler _delivered;

    public DataExportPackageDeliveredHandler(
        INotificationRepository notifications,
        RecordDataExportPackageDeliveredHandler delivered,
        ILogger<DataExportPackageDeliveredHandler> logger)
        : base(notifications, logger)
        => _delivered = delivered;

    public override string EventType => typeof(FlowOS.Modules.Notifications.Domain.Events.NotificationSent).FullName!;

    protected override async Task ActAsync(
        DataExportPackageId packageId, NotificationDeliveryPayload payload, CancellationToken cancellationToken)
    {
        try
        {
            // Idempotent in the aggregate: a redelivered NotificationSent no-ops rather than throwing, so
            // an ordinary outbox repeat does not become a failing background job.
            await _delivered
                .HandleAsync(new RecordDataExportPackageDeliveredCommand(packageId), cancellationToken)
                .ConfigureAwait(false);
        }
        catch (InvalidOperationException ex) when (ex.Message is "privacy.export_package_not_found")
        {
            // The correlation key parsed as a guid and named no package. Nothing to record and nothing a
            // retry would fix — a throw here would redeliver this row forever.
            Logger.LogWarning("An export-ready notification names package {PackageId}, which does not exist.", packageId.Value);
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            // Every OTHER domain refusal — including any invariant the package aggregate grows later.
            // Logged rather than rethrown, because this runs from the outbox: a refusal redelivered is
            // still a refusal, and retrying it forever would poison the row while changing nothing.
            Logger.LogWarning(
                "The domain refused recording delivery of package {PackageId}: {Code}.", packageId.Value, ex.Message);
        }
    }
}
