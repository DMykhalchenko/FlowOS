// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Domain.Events;

// DEC-305 / DEC-306 (#7559) — an operator asked for one more attempt of a failed delivery now. Carries the operator and the reason so the audit bridge in Web
// turns it into the operator audit entry, committed with the change through the outbox (ADR-0015, ADR-0022 §1).
// Never the message: the operator does not see it, and the audit does not keep it.
public sealed record NotificationRetriedByOperator(
    // Null for a request with no studio (DEC-366).
    TenantId? TenantId,
    NotificationId NotificationId,
    NotificationChannel Channel,
    PlatformActorId OperatorId,
    string Reason,
    DateTimeOffset OccurredAtUtc);
