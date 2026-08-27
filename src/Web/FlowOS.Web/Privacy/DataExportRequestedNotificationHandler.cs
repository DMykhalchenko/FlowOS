// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Domain.Taxonomy;

namespace FlowOS.Web.Privacy;

/// <summary>
/// #3883 — someone asked for their data. The platform administrators are told; see
/// <see cref="PrivacyRequestArrivedNotificationHandler"/> for the whole rule.
/// </summary>
public sealed class DataExportRequestedNotificationHandler : PrivacyRequestArrivedNotificationHandler
{
    public DataExportRequestedNotificationHandler(PrivacyRequestAdminAlerter alerter) : base(alerter)
    {
    }

    public override string EventType => typeof(FlowOS.Modules.Platform.Domain.Privacy.DataExportRequested).FullName!;

    protected override string TemplateKey => PrivacyNotificationTemplateKeys.ExportRequested;
}
