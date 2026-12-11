// SPDX-License-Identifier: Apache-2.0
using System.Text;

namespace FlowOS.Modules.Telegram.Application;

/// <summary>
/// DEC-338 / D42-T1 (#7627) — one inline button under a bot message: its label is a template key (so it is localized like the text),
/// and it either carries a callback the bot answers or opens a link.
/// </summary>
public sealed record TelegramButton
{
    // Telegram refuses a message with more than this many buttons from FlowOS's point of view: «up to two inline buttons» (DEC-338 item 1).
    public const int MaxPerMessage = 2;

    // Telegram's own limit on callback_data, in bytes.
    public const int MaxCallbackBytes = 64;

    private TelegramButton(string labelKey, string? callbackData, string? url)
    {
        LabelKey = labelKey;
        CallbackData = callbackData;
        Url = url;
    }

    public string LabelKey { get; }

    public string? CallbackData { get; }

    public string? Url { get; }

    public static TelegramButton Callback(string labelKey, string callbackData)
    {
        if (string.IsNullOrWhiteSpace(labelKey) || string.IsNullOrWhiteSpace(callbackData))
            throw new InvalidOperationException("telegram.button_unreadable");
        if (Encoding.UTF8.GetByteCount(callbackData) > MaxCallbackBytes)
            throw new InvalidOperationException("telegram.button_callback_too_long");
        return new TelegramButton(labelKey, callbackData, null);
    }

    public static TelegramButton Link(string labelKey, string url)
    {
        if (string.IsNullOrWhiteSpace(labelKey)
            || !Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || uri.Scheme is not ("https" or "http"))
            throw new InvalidOperationException("telegram.button_unreadable");
        return new TelegramButton(labelKey, null, uri.AbsoluteUri);
    }

    public static void EnsureWithinLimit(IReadOnlyList<TelegramButton>? buttons)
    {
        if (buttons is { Count: > MaxPerMessage })
            throw new InvalidOperationException("telegram.too_many_buttons");
    }
}
