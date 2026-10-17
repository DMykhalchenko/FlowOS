// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Application.Queries;

// One unread notification, reduced to what a reader-side projection needs to place it and to mark it read:
// which studio wrote it, what it is about (CorrelationKey — the SOURCE aggregate's id), and where its card
// deep-links (TargetRoute, when the dispatching handler stored one). No body, no recipient address.
public sealed record UnreadNotificationRef(
    Guid Id, Guid? TenantId, string TemplateKey, string CorrelationKey, string? TargetRoute);
