using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application.Commands;
using FlowOS.Modules.Telegram.Application.Queries;
using FlowOS.Modules.Telegram.Domain.Entities;

namespace FlowOS.Modules.Telegram.Application.Handlers;

public sealed class TelegramBotStartCommandHandler : ITelegramUpdateHandler
{
    private readonly BindTelegramIdentityHandler _bind;
    private readonly GetTelegramIdentityBindingHandler _getBinding;
    private readonly UpdateLastSeenHandler _updateLastSeen;
    private readonly INotificationSender _sender;
    private readonly ITelegramBotConfigurationProvider _configProvider;

    public TelegramBotStartCommandHandler(
        BindTelegramIdentityHandler bind,
        GetTelegramIdentityBindingHandler getBinding,
        UpdateLastSeenHandler updateLastSeen,
        INotificationSender sender,
        ITelegramBotConfigurationProvider configProvider)
    {
        _bind = bind;
        _getBinding = getBinding;
        _updateLastSeen = updateLastSeen;
        _sender = sender;
        _configProvider = configProvider;
    }

    public bool CanHandle(TelegramUpdate update) =>
        string.Equals(update.MessageText?.Trim(), "/start", StringComparison.OrdinalIgnoreCase);

    public async Task HandleAsync(TenantId tenantId, TelegramUpdate update, CancellationToken cancellationToken)
    {
        if (update.FromUserId is not { } userId || update.ChatId is not { } chatId)
            return;

        var existing = await _getBinding.HandleAsync(
            new GetTelegramIdentityBindingQuery(tenantId, userId), cancellationToken);

        string templateKey;
        string? userLocale = null;

        if (existing is null)
        {
            await _bind.HandleAsync(
                new BindTelegramIdentityCommand(tenantId, userId, chatId, null, null, null),
                cancellationToken);

            templateKey = TelegramTemplateKeys.StartOnboardingPrompt;
        }
        else
        {
            userLocale = existing.LanguageCode;
            templateKey = existing.Status switch
            {
                TelegramBindingStatus.Active => TelegramTemplateKeys.StartWelcomeBack,
                TelegramBindingStatus.Revoked => TelegramTemplateKeys.StartRevoked,
                _ => TelegramTemplateKeys.StartOnboardingPrompt,
            };
        }

        var locale = await ResolveLocaleAsync(tenantId, userLocale, cancellationToken);
        await _sender.SendAsync(tenantId, chatId, templateKey, locale, cancellationToken);

        await _updateLastSeen.HandleAsync(
            new UpdateLastSeenCommand(tenantId, userId), cancellationToken);
    }

    private async Task<string> ResolveLocaleAsync(TenantId tenantId, string? userLocale, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(userLocale))
            return userLocale;

        var botConfig = await _configProvider.GetByTenantIdAsync(tenantId, ct);
        return botConfig?.DefaultLocale ?? "en";
    }
}
