// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Telegram.Infrastructure.Persistence;

internal sealed class TelegramProcessedUpdate
{
    public Guid TenantId { get; init; }
    public long UpdateId { get; init; }
    public DateTimeOffset ProcessedAt { get; init; }
}
