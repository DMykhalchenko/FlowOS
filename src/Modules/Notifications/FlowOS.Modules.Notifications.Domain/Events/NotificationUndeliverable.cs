// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Domain.Events;

// #6412 — deliberately does NOT end in "Failed": analytics.event_rollup counts *Failed events as
// delivery failures, and a missing address is an expected outcome, never retried and never retryable.
public sealed record NotificationUndeliverable(
    TenantId TenantId,
    NotificationId NotificationId,
    NotificationChannel Channel,
    string FailureCode,
    DateTimeOffset OccurredAtUtc,
    string AttemptKey);
