// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Telegram.Application;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;

namespace FlowOS.Modules.Telegram.Infrastructure;

internal static class TelegramUpdateMapper
{
    internal static TelegramUpdate Map(Update update)
    {
        var updateType = update.Type.ToString();

        return update.Type switch
        {
            UpdateType.Message => new TelegramUpdate(
                UpdateId: update.Id,
                UpdateType: updateType,
                MessageText: update.Message?.Text,
                FromUserId: update.Message?.From?.Id,
                ChatId: update.Message?.Chat.Id,
                CallbackQueryId: null,
                CallbackData: null,
                ContactPhoneNumber: update.Message?.Contact?.PhoneNumber,
                ContactUserId: update.Message?.Contact?.UserId,
                ChatType: update.Message?.Chat.Type.ToString()),

            UpdateType.CallbackQuery => new TelegramUpdate(
                UpdateId: update.Id,
                UpdateType: updateType,
                MessageText: null,
                FromUserId: update.CallbackQuery?.From.Id,
                ChatId: update.CallbackQuery?.Message?.Chat.Id,
                CallbackQueryId: update.CallbackQuery?.Id,
                CallbackData: update.CallbackQuery?.Data),

            _ => new TelegramUpdate(
                UpdateId: update.Id,
                UpdateType: updateType,
                MessageText: null,
                FromUserId: null,
                ChatId: null,
                CallbackQueryId: null,
                CallbackData: null)
        };
    }
}
