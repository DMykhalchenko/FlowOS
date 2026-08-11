using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Web.Platform;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Privacy;

/// <summary>
/// #3883 — someone asked for their data. The platform administrators are told; see
/// <see cref="PrivacyRequestArrivedNotificationHandler"/> for the whole rule.
/// </summary>
public sealed class DataExportRequestedNotificationHandler : PrivacyRequestArrivedNotificationHandler
{
    public DataExportRequestedNotificationHandler(
        RequestNotificationHandler requestNotification,
        IPlatformAdminResolver admins,
        ILogger<DataExportRequestedNotificationHandler> logger)
        : base(requestNotification, admins, logger)
    {
    }

    public override string EventType => "FlowOS.Modules.Platform.Domain.Privacy.DataExportRequested";

    protected override string TemplateKey => PrivacyNotificationTemplateKeys.ExportRequested;
}
