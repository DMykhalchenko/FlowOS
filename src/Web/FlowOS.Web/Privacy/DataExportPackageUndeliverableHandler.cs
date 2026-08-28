// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Events;
using FlowOS.Modules.Platform.Application.Privacy;
using FlowOS.Modules.Platform.Domain.Privacy;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Privacy;

/// <summary>
/// #4619 — the transport rejected the message carrying the link, for good. The package fails, and the
/// privacy request goes back to the operator queue rather than completing.
/// </summary>
/// <remarks>
/// <para>This is the edge the owner ruling on #4539 added: without it a send that never went out would
/// leave the package sitting in Built while the request looked handled. It is also why
/// <c>DataExportPackage.Fail</c> is reachable from Built at all.</para>
///
/// <para><b>Only a FINAL failure acts.</b> <c>MarkFailed</c> raises this event on every failed attempt,
/// and a row can read Failed and be a minute away from arriving — the same trap
/// <c>NotificationDto.DeliveryFailedForGood</c> exists for. Failing the package on a retryable attempt
/// would hand a request to a human that the machine was about to finish.</para>
/// </remarks>
public sealed class DataExportPackageUndeliverableHandler : DataExportDeliveryTracker
{
    private readonly GetDataExportPackageByIdQueryHandler _packages;
    private readonly FailDataExportPackageHandler _fail;

    public DataExportPackageUndeliverableHandler(
        INotificationRepository notifications,
        GetDataExportPackageByIdQueryHandler packages,
        FailDataExportPackageHandler fail,
        ILogger<DataExportPackageUndeliverableHandler> logger)
        : base(notifications, logger)
    {
        _packages = packages;
        _fail = fail;
    }

    public override string EventType => typeof(FlowOS.Modules.Notifications.Domain.Events.NotificationFailed).FullName!;

    protected override bool IsFinal(NotificationDeliveryPayload payload) => !payload.WillRetry;

    protected override async Task ActAsync(
        DataExportPackageId packageId, NotificationDeliveryPayload payload, CancellationToken cancellationToken)
    {
        // The failing command is keyed by the REQUEST, not the package, because its commonest caller has no
        // package yet — so this one has to read the package to learn which request and actor it belongs to.
        var package = await _packages
            .HandleAsync(new GetDataExportPackageByIdQuery(packageId), cancellationToken)
            .ConfigureAwait(false);

        if (package is null)
        {
            Logger.LogWarning("An export-ready notification names package {PackageId}, which does not exist.", packageId.Value);
            return;
        }

        Logger.LogWarning(
            "The export-ready notification for package {PackageId} could not be delivered ({FailureCode}); "
            + "the privacy request stays open for the manual path.",
            packageId.Value, payload.FailureCode);

        try
        {
            await _fail
                .HandleAsync(
                    new FailDataExportPackageCommand(
                        new PlatformActorId(package.ActorId),
                        new PrivacyRequestId(package.PrivacyRequestId),
                        "privacy.export_notification_undeliverable"),
                    cancellationToken)
                .ConfigureAwait(false);
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            // The same guard its delivered sibling carries, and it matters MORE here: this subscribes to
            // NotificationFailed, which every notification in the platform raises. An escaping refusal
            // fails the whole outbox row, so the drainer retries it — re-running every OTHER subscriber
            // of that message each time, a blast radius that grows with each one added later.
            Logger.LogWarning(
                "The domain refused failing package {PackageId} after an undeliverable notification: {Code}.",
                packageId.Value, ex.Message);
        }
    }
}
