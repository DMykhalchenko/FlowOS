// SPDX-License-Identifier: Apache-2.0
using System.Globalization;

namespace FlowOS.Modules.Conversations.Domain.ValueObjects;

/// <summary>
/// The text of a message (D24-Q8): trimmed, not empty, and at most <see cref="MaxTextElements"/> characters — a character
/// being what a person sees as one sign (a Unicode text element, so 👍 and a family emoji each count as one). A second
/// ceiling on UTF-16 units, <see cref="MaxUtf16Units"/>, stops composed sequences from inflating the text; it carries the
/// same error key. The column is unbounded <c>text</c>; this type is where the limit lives.
/// </summary>
public readonly record struct MessageText
{
    public const int MaxTextElements = 2000;
    public const int MaxUtf16Units = 8000;

    private MessageText(string value) => Value = value;

    public string Value { get; }

    public static MessageText Create(string? raw)
    {
        var text = raw?.Trim() ?? string.Empty;

        if (text.Length == 0)
            throw new InvalidOperationException("conversations.message_empty");

        if (text.Length > MaxUtf16Units || new StringInfo(text).LengthInTextElements > MaxTextElements)
            throw new InvalidOperationException("conversations.message_too_long");

        return new MessageText(text);
    }

    public override string ToString() => Value;
}
