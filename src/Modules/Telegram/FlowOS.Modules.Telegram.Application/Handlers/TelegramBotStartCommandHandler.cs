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

    public TelegramBotStartCommandHandler(
        BindTelegramIdentityHandler bind,
        GetTelegramIdentityBindingHandler getBinding,
        UpdateLastSeenHandler updateLastSeen,
        INotificationSender sender)
    {
        _bind = bind;
        _getBinding = getBinding;
        _updateLastSeen = updateLastSeen;
        _sender = sender;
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

        await _sender.SendAsync(tenantId, chatId, templateKey, userLocale, cancellationToken);

        await _updateLastSeen.HandleAsync(
            new UpdateLastSeenCommand(tenantId, userId), cancellationToken);
    }
}
