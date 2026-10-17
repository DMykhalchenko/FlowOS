// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Domain.Events;

// #4077 — carries no Parameters, on purpose and by construction. This event is serialised whole into the
// outbox inside the same SaveChanges (ADR-0015), and nothing purges outbox payloads, so anything captured
// here outlives whatever retention bound the row itself observes (e.g. NotificationRequest's own
// ForgetRecipientAddress). Today NO IOutboxEventHandler subscribes to NotificationRequested at all — a
// subscriber reacting to "a notification was requested" needs the notification's IDENTITY (who, which
// template, which channel), not the rendered content that identity was given. A future subscriber that
// genuinely needs specific template data should read it from the still-live NotificationRequest row (before
// delivery scrubs anything) rather than have it carried here — that keeps the exclusion total instead of a
// denylist a new parameterised template could silently miss (the shape #3915's RecipientAddress-only scrub
// left every other key exempt by omission).
public sealed record NotificationRequested(
    // Null for a request with no studio (DEC-366): a class with no studio sends its reminder and closed-class email to a person, not under a tenant.
    TenantId? TenantId,
    NotificationId NotificationId,
    NotificationChannel Channel,
    string TemplateKey,
    string RecipientRef,
    DateTimeOffset RequestedAtUtc,
    string CorrelationKey);
