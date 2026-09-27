// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Platform.Application.Privacy;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Privacy;

/// <summary>
/// #6412 — the export-ready notification's recipient had no address on its channel at all (a
/// phone-only client), which raises <c>NotificationUndeliverable</c> rather than <c>NotificationFailed</c>.
/// The package still needs to fail exactly as it does for a genuine transport rejection
/// (<see cref="DataExportPackageUndeliverableHandler"/>) — the privacy request must not look completed
/// when the link never had anywhere to go.
/// </summary>
/// <remarks>
/// There is no retry verdict to check here: nothing about a missing address is ever retried, so unlike
/// its sibling this handler needs no <c>IsFinal</c> override — every delivery of this event is already
/// final, which is what <see cref="DataExportDeliveryTracker"/> already assumes by default.
/// </remarks>
public sealed class DataExportPackageUndeliverableViaNoAddressHandler : DataExportPackageFailedDeliveryHandler
{
    public DataExportPackageUndeliverableViaNoAddressHandler(
        INotificationRepository notifications,
        GetDataExportPackageByIdQueryHandler packages,
        FailDataExportPackageHandler fail,
        ILogger<DataExportPackageUndeliverableViaNoAddressHandler> logger)
        : base(notifications, packages, fail, logger)
    {
    }

    public override string EventType => typeof(FlowOS.Modules.Notifications.Domain.Events.NotificationUndeliverable).FullName!;
}
