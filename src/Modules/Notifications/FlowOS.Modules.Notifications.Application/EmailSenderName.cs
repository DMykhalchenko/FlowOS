// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Application;

/// <summary>
/// The text of a From display name that was typed by a person (D42-K-E2, DEC-366). It is user-entered data headed for a mail header and shown in a mail
/// client, so two kinds of character are removed: the control characters (CR/LF would split the header) and the Unicode bidirectional controls
/// (U+061C, U+200E/F, U+202A–202E, U+2066–2069), which reorder a name on screen — a right-to-left override can make «{name} через FlowOS» read as
/// something else — and the line and paragraph separators (U+2028, U+2029), which some mail clients draw as a line break: a name has none. The other format characters are kept: a zero-width non-joiner is part of some names.
/// </summary>
public static class EmailSenderName
{
    /// <summary>The name trimmed and stripped as above, or null when nothing readable remains.</summary>
    public static string? Clean(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return null;

        var cleaned = new string([.. name.Where(c => !IsStripped(c))]).Trim();
        return cleaned.Length == 0 ? null : cleaned;
    }

    private static bool IsStripped(char c) =>
        char.IsControl(c)
        || c is '\u061C' or '\u200E' or '\u200F'
        || c is >= '\u202A' and <= '\u202E'
        || c is '\u2028' or '\u2029'
        || c is >= '\u2066' and <= '\u2069';
}
