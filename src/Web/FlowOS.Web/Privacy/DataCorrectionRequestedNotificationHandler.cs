// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Web.Platform;

namespace FlowOS.Web.Privacy;

/// <summary>
/// #10541 (DEC-303 item 1) — someone asked for a correction. The platform administrators are told; see
/// <see cref="PrivacyRequestArrivedNotificationHandler"/> for the whole rule.
/// </summary>
public sealed class DataCorrectionRequestedNotificationHandler : PrivacyRequestArrivedNotificationHandler
{
    public DataCorrectionRequestedNotificationHandler(PrivacyRequestAdminAlerter alerter, IActorAddressResolver addresses)
        : base(alerter, addresses)
    {
    }

    public override string EventType => typeof(FlowOS.Modules.Platform.Domain.Privacy.DataCorrectionRequested).FullName!;

    protected override string TemplateKey => PrivacyNotificationTemplateKeys.CorrectionRequested;
}
