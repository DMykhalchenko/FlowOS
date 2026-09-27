// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Platform.Application.Privacy;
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
///
/// <para>#6412 — a recipient with no address at all raises <c>NotificationUndeliverable</c> instead of
/// this event now, so <see cref="DataExportPackageUndeliverableViaNoAddressHandler"/> covers that shape;
/// this handler stays subscribed to genuine transport failures only.</para>
/// </remarks>
public sealed class DataExportPackageUndeliverableHandler : DataExportPackageFailedDeliveryHandler
{
    public DataExportPackageUndeliverableHandler(
        INotificationRepository notifications,
        GetDataExportPackageByIdQueryHandler packages,
        FailDataExportPackageHandler fail,
        ILogger<DataExportPackageUndeliverableHandler> logger)
        : base(notifications, packages, fail, logger)
    {
    }

    public override string EventType => typeof(FlowOS.Modules.Notifications.Domain.Events.NotificationFailed).FullName!;

    protected override bool IsFinal(NotificationDeliveryPayload payload) => !payload.WillRetry;
}
