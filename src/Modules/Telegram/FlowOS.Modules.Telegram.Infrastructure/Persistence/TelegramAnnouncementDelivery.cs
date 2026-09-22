// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Telegram.Infrastructure.Persistence;

// #6054 — a persistence record about "this outbox message already fanned out to Telegram", not a
// domain concept, so it lives here rather than in Domain (same shape as TelegramProcessedUpdate).
internal sealed class TelegramAnnouncementDelivery
{
    public Guid OutboxMessageId { get; init; }
    public Guid TenantId { get; init; }
    public DateTimeOffset AnnouncedAtUtc { get; init; }
}
