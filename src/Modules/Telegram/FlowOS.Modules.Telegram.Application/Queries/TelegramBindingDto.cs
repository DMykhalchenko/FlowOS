using FlowOS.Modules.Telegram.Domain.Entities;

namespace FlowOS.Modules.Telegram.Application.Queries;

public sealed record TelegramBindingDto(
    Guid Id,
    Guid TenantId,
    long TelegramUserId,
    long? TelegramChatId,
    Guid? ClientId,
    string? DisplayName,
    string? LanguageCode,
    TelegramBindingStatus Status,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? LastSeenAtUtc)
{
    public static TelegramBindingDto From(TelegramIdentityBinding b) => new(
        b.Id.Value,
        b.TenantId.Value,
        b.TelegramUserId,
        b.TelegramChatId,
        b.ClientId,
        b.DisplayName,
        b.LanguageCode,
        b.Status,
        b.CreatedAtUtc,
        b.LastSeenAtUtc);
}
