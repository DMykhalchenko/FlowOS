// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Telegram.Application;

public sealed record TelegramUpdate(
    long UpdateId,
    string UpdateType,
    string? MessageText,
    long? FromUserId,
    long? ChatId,
    string? CallbackQueryId,
    string? CallbackData);
