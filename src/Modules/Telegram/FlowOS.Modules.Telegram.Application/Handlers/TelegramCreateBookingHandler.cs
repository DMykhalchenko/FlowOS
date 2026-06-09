using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application.Commands;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Application.Queries;
using FlowOS.Modules.Telegram.Domain.Entities;

namespace FlowOS.Modules.Telegram.Application.Handlers;

public sealed class TelegramCreateBookingHandler : ITelegramUpdateHandler
{
    private const string CallbackPrefix = "booking:create:";

    private readonly GetTelegramIdentityBindingHandler _getBinding;
    private readonly UpdateLastSeenHandler _updateLastSeen;
    private readonly INotificationSender _sender;
    private readonly ITelegramBookingPort _bookingPort;
    private readonly ITelegramBotConfigurationProvider _configProvider;

    public TelegramCreateBookingHandler(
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
        update.CallbackData?.StartsWith(CallbackPrefix, StringComparison.OrdinalIgnoreCase) == true;

    public async Task HandleAsync(TenantId tenantId, TelegramUpdate update, CancellationToken cancellationToken)
    {
        if (update.FromUserId is not { } userId || update.ChatId is not { } chatId)
            return;

        if (!Guid.TryParse(update.CallbackData?[CallbackPrefix.Length..], out var slotId))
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

        var result = await _bookingPort.RequestBookingAsync(tenantId, clientId, slotId, cancellationToken);

        var templateKey = result.Outcome switch
        {
            TelegramBookingOutcome.Confirmed => TelegramTemplateKeys.BookingConfirmed,
            TelegramBookingOutcome.ClassFull => TelegramTemplateKeys.BookingClassFull,
            TelegramBookingOutcome.AlreadyBooked => TelegramTemplateKeys.BookingAlreadyBooked,
            _ => TelegramTemplateKeys.BookingConfirmed,
        };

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
