// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Notifications.Application.PlatformAdmin;

public enum OperatorNotificationAction
{
    RetryNow,
    Discard,
}

// DEC-305 «Повторити зараз» / «Відкинути». Admin and above (DEC-138), enforced at the caller like every operator action
// (FlowOS.Web.Platform.NotificationsOperabilityAdminClient). The reason is mandatory (DEC-306) and goes to the audit
// through the event the aggregate raises, committed with the change (ADR-0022 §1).
public sealed record OperatorNotificationActionCommand(
    Guid NotificationId, OperatorNotificationAction Action, PlatformActorId OperatorId, string Reason);
