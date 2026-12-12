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
    //
    // #4619 — and an export the MACHINE completed is not news at all. That path completes the request
    // precisely because it already handed the person their archive, in a message they have just
    // received; «ваш запит виконано» arriving a minute later says nothing they were not told and reads
    // as a duplicate. So the automated resolver is silent here, and an OPERATOR completing the same
    // request by hand — the fallback path, whenever assembly or delivery failed — still writes.
    protected override string? TemplateKeyFor(PrivacyRequestType requestType, string? resolvedBy) => requestType switch
    {
        PrivacyRequestType.DataExport =>
            resolvedBy == CompletePrivacyRequestOnPackageDeliveryHandler.ResolvedBy
                ? null
                : PrivacyNotificationTemplateKeys.ExportCompleted,
        PrivacyRequestType.AccountDeletion => PrivacyNotificationTemplateKeys.DeletionCompleted,
        PrivacyRequestType.DataCorrection => PrivacyNotificationTemplateKeys.CorrectionCompleted,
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
