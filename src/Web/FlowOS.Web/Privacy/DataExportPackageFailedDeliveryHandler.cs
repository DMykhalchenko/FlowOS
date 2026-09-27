// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Platform.Application.Privacy;
using FlowOS.Modules.Platform.Domain.Privacy;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Privacy;

/// <summary>
/// #4619 — the transport could not carry the message with the export link, for good, whichever of the
/// two ways that happens (see the subclasses' <c>EventType</c>). The package fails, and the privacy
/// request goes back to the operator queue rather than completing.
/// </summary>
/// <remarks>
/// <para>Shared with <see cref="DataExportPackageUndeliverableHandler"/> and
/// <see cref="DataExportPackageUndeliverableViaNoAddressHandler"/> because failing the package is the
/// same action either way — only which event names the outcome, and whether it carries a retry
/// verdict to check, differs between the two.</para>
/// </remarks>
public abstract class DataExportPackageFailedDeliveryHandler : DataExportDeliveryTracker
{
    private readonly GetDataExportPackageByIdQueryHandler _packages;
    private readonly FailDataExportPackageHandler _fail;

    protected DataExportPackageFailedDeliveryHandler(
        INotificationRepository notifications,
        GetDataExportPackageByIdQueryHandler packages,
        FailDataExportPackageHandler fail,
        ILogger logger)
        : base(notifications, logger)
    {
        _packages = packages;
        _fail = fail;
    }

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
            // an event every notification in the platform raises. An escaping refusal fails the whole
            // outbox row, so the drainer retries it — re-running every OTHER subscriber of that message
            // each time, a blast radius that grows with each one added later.
            Logger.LogWarning(
                "The domain refused failing package {PackageId} after an undeliverable notification: {Code}.",
                packageId.Value, ex.Message);
        }
    }
}
