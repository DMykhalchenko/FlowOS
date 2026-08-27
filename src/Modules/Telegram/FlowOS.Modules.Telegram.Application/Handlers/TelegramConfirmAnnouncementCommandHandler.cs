// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application.Commands;

namespace FlowOS.Modules.Telegram.Application.Handlers;

// The /confirm side of studio-bot-in-groups (#4527), mirroring TelegramBotStartCommandHandler's shape.
public sealed class TelegramConfirmAnnouncementCommandHandler : ITelegramUpdateHandler
{
    private const string ConfirmCommand = "/confirm";

    private readonly ConfirmTelegramAnnouncementChannelHandler _confirm;
    private readonly INotificationSender _sender;

    public TelegramConfirmAnnouncementCommandHandler(
        ConfirmTelegramAnnouncementChannelHandler confirm, INotificationSender sender)
    {
        _confirm = confirm;
        _sender = sender;
    }

    public TelegramCommandDescriptor? Command =>
        new("confirm", "Підтвердити цю групу як канал оголошень студії");

    public bool CanHandle(TelegramUpdate update)
    {
        var text = update.MessageText?.Trim();
        if (text is null)
            return false;

        return text.Equals(ConfirmCommand, StringComparison.OrdinalIgnoreCase)
            || text.StartsWith(ConfirmCommand + " ", StringComparison.OrdinalIgnoreCase);
    }

    private static string? PayloadOf(TelegramUpdate update)
    {
        var text = update.MessageText?.Trim();
        if (text is null || text.Length <= ConfirmCommand.Length)
            return null;

        var payload = text[ConfirmCommand.Length..].Trim();
        return string.IsNullOrWhiteSpace(payload) ? null : payload;
    }

    public async Task HandleAsync(TenantId tenantId, TelegramUpdate update, CancellationToken cancellationToken)
    {
        if (update.FromUserId is not { } userId || update.ChatId is not { } chatId)
            return;

        // #4527 — the inverse of #4503's /start guard: an announcement channel IS a group by definition,
        // so /confirm must refuse everywhere else (Private, Channel, or an update carrying no chat type
        // at all) instead of the other way around.
        if (update.ChatType is not ("Group" or "Supergroup"))
        {
            await _sender.SendAsync(tenantId, chatId, TelegramTemplateKeys.ConfirmWrongChatType, null, cancellationToken);
            return;
        }

        // A bare "/confirm" with no code is not an error — there is simply nothing to do yet.
        if (PayloadOf(update) is not { } code)
            return;

        try
        {
            await _confirm.HandleAsync(
                new ConfirmTelegramAnnouncementChannelCommand(tenantId, code, userId, chatId, update.ChatTitle),
                cancellationToken);
        }
        catch (InvalidOperationException)
        {
            await _sender.SendAsync(tenantId, chatId, TelegramTemplateKeys.ConfirmFailed, null, cancellationToken);
            return;
        }

        await _sender.SendAsync(tenantId, chatId, TelegramTemplateKeys.ConfirmSucceeded, null, cancellationToken);
    }
}
