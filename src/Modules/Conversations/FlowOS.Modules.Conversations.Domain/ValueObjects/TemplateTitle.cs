// SPDX-License-Identifier: Apache-2.0
using System.Globalization;

namespace FlowOS.Modules.Conversations.Domain.ValueObjects;

/// <summary>
/// The name of a user template, as the picker lists it: trimmed, not empty, at most <see cref="MaxTextElements"/> characters (a character
/// is what a person sees as one sign). <see cref="Key"/> is the form two titles are compared by — case-insensitively — so «Нагадування»
/// and «нагадування» are one name for one owner.
/// </summary>
public readonly record struct TemplateTitle
{
    public const int MaxTextElements = 60;

    private TemplateTitle(string value) => Value = value;

    public string Value { get; }

    public string Key => Value.ToLowerInvariant();

    public static TemplateTitle Create(string? raw)
    {
        var text = raw?.Trim() ?? string.Empty;

        if (text.Length == 0 || text.All(c => char.IsWhiteSpace(c) || CharUnicodeInfo.GetUnicodeCategory(c) is UnicodeCategory.Format or UnicodeCategory.Control))
            throw new InvalidOperationException("conversations.template_title_empty");

        if (new StringInfo(text).LengthInTextElements > MaxTextElements || text.Length > MaxTextElements * 4)
            throw new InvalidOperationException("conversations.template_title_too_long");

        return new TemplateTitle(text);
    }

    public override string ToString() => Value;
}
