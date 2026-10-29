// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Application.Commands;

// #8685 — the retention sweep of notification_requests: 12 months (owner, 2026-10-29; data-retention.md → Notifications ruling).
public sealed record PurgeExpiredNotificationsCommand(DateTimeOffset NowUtc);
