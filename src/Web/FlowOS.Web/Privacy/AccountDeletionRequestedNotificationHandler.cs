// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Web.Platform;

namespace FlowOS.Web.Privacy;

/// <summary>
/// #3883 — someone asked to be deleted. The platform administrators are told; see
/// <see cref="PrivacyRequestArrivedNotificationHandler"/> for the whole rule.
/// </summary>
public sealed class AccountDeletionRequestedNotificationHandler : PrivacyRequestArrivedNotificationHandler
{
    public AccountDeletionRequestedNotificationHandler(PrivacyRequestAdminAlerter alerter, IActorAddressResolver addresses)
        : base(alerter, addresses)
    {
    }

    public override string EventType => typeof(FlowOS.Modules.Platform.Domain.Privacy.AccountDeletionRequested).FullName!;

    protected override string TemplateKey => PrivacyNotificationTemplateKeys.DeletionRequested;
}
