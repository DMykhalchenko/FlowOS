// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Platform.Domain.Privacy;
using FlowOS.Web.Platform;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Privacy;

/// <summary>
/// #3883 — the request was refused, and the person is told that it was, and that a human will explain.
/// See <see cref="PrivacyRequestResolvedNotificationHandler"/> for the whole rule, including why the
/// operator's reason is not in this message.
/// </summary>
public sealed class PrivacyRequestRejectedNotificationHandler : PrivacyRequestResolvedNotificationHandler
{
    public PrivacyRequestRejectedNotificationHandler(
        RequestNotificationHandler requestNotification,
        IActorAddressResolver addresses,
        ILogger<PrivacyRequestRejectedNotificationHandler> logger)
        : base(requestNotification, addresses, logger)
    {
    }

    public override string EventType => typeof(FlowOS.Modules.Platform.Domain.Privacy.PrivacyRequestRejected).FullName!;

    protected override string? TemplateKeyFor(PrivacyRequestType requestType, string? resolvedBy) => requestType switch
    {
        PrivacyRequestType.DataExport => PrivacyNotificationTemplateKeys.ExportRejected,
        PrivacyRequestType.AccountDeletion => PrivacyNotificationTemplateKeys.DeletionRejected,
        PrivacyRequestType.DataCorrection => PrivacyNotificationTemplateKeys.CorrectionRejected,
        _ => null,
    };
}
