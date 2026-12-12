// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Telegram.Application;
using global::Telegram.Bot.Types.ReplyMarkups;

namespace FlowOS.Modules.Telegram.Infrastructure;

internal static class InlineButtonRow
{
    // One row, in the order given. Null when there is nothing to draw, or when a label has no text: a button with no words is not sent.
    public static InlineKeyboardMarkup? Build(IReadOnlyList<TelegramButton>? buttons, Func<string, string?> label)
    {
        if (buttons is not { Count: > 0 })
            return null;

        var row = new List<InlineKeyboardButton>(buttons.Count);
        foreach (var button in buttons)
        {
            var text = label(button.LabelKey);
            if (string.IsNullOrWhiteSpace(text))
                return null;

            row.Add(button.Url is { } url
                ? InlineKeyboardButton.WithUrl(text, url)
                : InlineKeyboardButton.WithCallbackData(text, button.CallbackData!));
        }

        return new InlineKeyboardMarkup(row);
    }
}
