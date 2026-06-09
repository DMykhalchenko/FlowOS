using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application.Commands;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Application.Queries;
using FlowOS.Modules.Telegram.Domain.Entities;

namespace FlowOS.Modules.Telegram.Application.Handlers;

public sealed class TelegramGetScheduleHandler : ITelegramUpdateHandler
{
    private readonly GetTelegramIdentityBindingHandler _getBinding;
    private readonly UpdateLastSeenHandler _updateLastSeen;
    private readonly INotificationSender _sender;
    private readonly ITelegramSchedulePort _schedulePort;
    private readonly ITelegramBotConfigurationProvider _configProvider;

    public TelegramGetScheduleHandler(
        GetTelegramIdentityBindingHandler getBinding,
        UpdateLastSeenHandler updateLastSeen,
        INotificationSender sender,
        ITelegramSchedulePort schedulePort,
        ITelegramBotConfigurationProvider configProvider)
    {
        _getBinding = getBinding;
        _updateLastSeen = updateLastSeen;
        _sender = sender;
        _schedulePort = schedulePort;
        _configProvider = configProvider;
    }

    public bool CanHandle(TelegramUpdate update) =>
        string.Equals(update.MessageText?.Trim(), "/schedule", StringComparison.OrdinalIgnoreCase);

    public async Task HandleAsync(TenantId tenantId, TelegramUpdate update, CancellationToken cancellationToken)
    {
        if (update.FromUserId is not { } userId || update.ChatId is not { } chatId)
            return;

        var binding = await _getBinding.HandleAsync(
            new GetTelegramIdentityBindingQuery(tenantId, userId), cancellationToken);

        var locale = await ResolveLocaleAsync(tenantId, binding?.LanguageCode, cancellationToken);

        if (binding is null || binding.Status != TelegramBindingStatus.Active)
        {
            await _sender.SendAsync(tenantId, chatId, TelegramTemplateKeys.ErrorBindingRequired, locale, cancellationToken);
            return;
        }

        var slots = await _schedulePort.GetUpcomingSlotsAsync(tenantId, cancellationToken);
        var templateKey = slots.Count > 0
            ? TelegramTemplateKeys.ScheduleUpcomingSlots
            : TelegramTemplateKeys.ScheduleNoSlots;

        await _sender.SendAsync(tenantId, chatId, templateKey, locale, cancellationToken);

        await _updateLastSeen.HandleAsync(new UpdateLastSeenCommand(tenantId, userId), cancellationToken);
    }

    private async Task<string> ResolveLocaleAsync(TenantId tenantId, string? userLocale, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(userLocale)) return userLocale;
        var cfg = await _configProvider.GetByTenantIdAsync(tenantId, ct);
        return cfg?.DefaultLocale ?? "en";
    }
}
