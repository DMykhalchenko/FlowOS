using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Telegram.Application;

public sealed record TelegramBotConfiguration(
    TenantId TenantId,
    string WebhookSecret,
    string DefaultLocale,
    IReadOnlyList<string> EnabledCommands);
