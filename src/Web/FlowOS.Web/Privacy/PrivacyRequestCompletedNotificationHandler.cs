// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Platform.Domain.Privacy;
using FlowOS.Web.Platform;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Privacy;

/// <summary>
/// #3883 — the obligation was discharged, and the person is told so. See
/// <see cref="PrivacyRequestResolvedNotificationHandler"/> for the whole rule.
/// </summary>
public sealed class PrivacyRequestCompletedNotificationHandler : PrivacyRequestResolvedNotificationHandler
{
    public PrivacyRequestCompletedNotificationHandler(
        RequestNotificationHandler requestNotification,
        IActorAddressResolver addresses,
        ILogger<PrivacyRequestCompletedNotificationHandler> logger)
        : base(requestNotification, addresses, logger)
    {
    }

    public override string EventType => typeof(FlowOS.Modules.Platform.Domain.Privacy.PrivacyRequestCompleted).FullName!;

    // An export completed and a deletion completed are different news, not one outcome with a noun
    // swapped: one says data is on its way to you, the other that an account is gone.
    protected override string? TemplateKeyFor(PrivacyRequestType requestType) => requestType switch
    {
        PrivacyRequestType.DataExport => PrivacyNotificationTemplateKeys.ExportCompleted,
        PrivacyRequestType.AccountDeletion => PrivacyNotificationTemplateKeys.DeletionCompleted,
        _ => null,
    };

    // #3915 — the one case in the product where the recipient's account is the thing that was just
    // deleted, so the address must be captured now rather than looked up when the email goes out. A
    // completed EXPORT is not that case: nothing was removed, the account is still there, and a
    // send-time lookup is the better read because it is the current one. A REJECTED deletion is not
    // that case either — a refusal means nothing was deleted, which is why this override lives here and
    // not on the shared base.
    protected override bool CapturesSubjectAddress(PrivacyRequestType requestType)
        => requestType is PrivacyRequestType.AccountDeletion;
}
