using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application.Commands;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Application.Queries;
using FlowOS.Modules.Telegram.Domain.Entities;

namespace FlowOS.Modules.Telegram.Application.Handlers;

public sealed class TelegramGetUpcomingBookingsHandler : ITelegramUpdateHandler
{
    private readonly GetTelegramIdentityBindingHandler _getBinding;
    private readonly UpdateLastSeenHandler _updateLastSeen;
    private readonly INotificationSender _sender;
    private readonly ITelegramBookingPort _bookingPort;
    private readonly ITelegramBotConfigurationProvider _configProvider;

    public TelegramGetUpcomingBookingsHandler(
        GetTelegramIdentityBindingHandler getBinding,
        UpdateLastSeenHandler updateLastSeen,
        INotificationSender sender,
        ITelegramBookingPort bookingPort,
        ITelegramBotConfigurationProvider configProvider)
    {
        _getBinding = getBinding;
        _updateLastSeen = updateLastSeen;
        _sender = sender;
        _bookingPort = bookingPort;
        _configProvider = configProvider;
    }

    public bool CanHandle(TelegramUpdate update) =>
        string.Equals(update.MessageText?.Trim(), "/bookings", StringComparison.OrdinalIgnoreCase);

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

        if (binding.ClientId is not { } clientId)
        {
            await _sender.SendAsync(tenantId, chatId, TelegramTemplateKeys.ErrorAccountNotLinked, locale, cancellationToken);
            return;
        }

        var bookings = await _bookingPort.GetUpcomingBookingsAsync(tenantId, clientId, cancellationToken);
        var templateKey = bookings.Count > 0
            ? TelegramTemplateKeys.BookingUpcomingList
            : TelegramTemplateKeys.BookingNoUpcoming;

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
