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

        if (IsInvisible(text))
            throw new InvalidOperationException("conversations.message_empty");

        if (text.Length > MaxUtf16Units || new StringInfo(text).LengthInTextElements > MaxTextElements)
            throw new InvalidOperationException("conversations.message_too_long");

        return new MessageText(text);
    }

    // «Empty» is what a person sees as nothing: a text of only whitespace, control or format characters (a zero-width space, a
    // joiner, a byte-order mark, a word joiner) shows nothing, so it is refused like an empty one. A joiner INSIDE an emoji
    // sequence is fine — there are visible characters around it. Other blank-looking letters (a Braille blank, a Hangul filler)
    // are not caught: there is no category that names them without also catching real text.
    private static bool IsInvisible(string text) =>
        text.All(c => char.IsWhiteSpace(c)
                      || CharUnicodeInfo.GetUnicodeCategory(c) is UnicodeCategory.Format or UnicodeCategory.Control);

    public override string ToString() => Value;
}
