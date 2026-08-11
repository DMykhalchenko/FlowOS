using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Platform.Domain.Privacy;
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
        ILogger<PrivacyRequestCompletedNotificationHandler> logger)
        : base(requestNotification, logger)
    {
    }

    public override string EventType => "FlowOS.Modules.Platform.Domain.Privacy.PrivacyRequestCompleted";

    // An export completed and a deletion completed are different news, not one outcome with a noun
    // swapped: one says data is on its way to you, the other that an account is gone.
    protected override string? TemplateKeyFor(PrivacyRequestType requestType) => requestType switch
    {
        PrivacyRequestType.DataExport => PrivacyNotificationTemplateKeys.ExportCompleted,
        PrivacyRequestType.AccountDeletion => PrivacyNotificationTemplateKeys.DeletionCompleted,
        _ => null,
    };
}
