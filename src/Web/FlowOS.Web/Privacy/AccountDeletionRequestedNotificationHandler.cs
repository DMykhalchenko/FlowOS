using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Web.Platform;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Privacy;

/// <summary>
/// #3883 — someone asked to be deleted. The platform administrators are told; see
/// <see cref="PrivacyRequestArrivedNotificationHandler"/> for the whole rule.
/// </summary>
public sealed class AccountDeletionRequestedNotificationHandler : PrivacyRequestArrivedNotificationHandler
{
    public AccountDeletionRequestedNotificationHandler(
        RequestNotificationHandler requestNotification,
        IPlatformAdminResolver admins,
        ILogger<AccountDeletionRequestedNotificationHandler> logger)
        : base(requestNotification, admins, logger)
    {
    }

    public override string EventType => "FlowOS.Modules.Platform.Domain.Privacy.AccountDeletionRequested";

    protected override string TemplateKey => PrivacyNotificationTemplateKeys.DeletionRequested;
}
