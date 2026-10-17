// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Domain.Events;

// #6412 — deliberately does NOT end in "Failed": analytics.event_rollup counts *Failed events as
// delivery failures, and a missing address is an expected outcome, never retried and never retryable.
public sealed record NotificationUndeliverable(
    // Null for a request with no studio (DEC-366): a class with no studio sends its reminder and closed-class email to a person, not under a tenant.
    TenantId? TenantId,
    NotificationId NotificationId,
    NotificationChannel Channel,
    string FailureCode,
    DateTimeOffset OccurredAtUtc,
    string AttemptKey);
