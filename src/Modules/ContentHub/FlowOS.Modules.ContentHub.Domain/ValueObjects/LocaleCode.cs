// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;

namespace FlowOS.Modules.ContentHub.Domain.ValueObjects;

/// <summary>A BCP-47-shaped locale identifier, normalized to lowercase (e.g. <c>uk</c>, <c>en</c>).</summary>
/// <remarks>
/// Validates SHAPE, not membership. Which locales the product actually offers lives in
/// <c>SupportedCultures</c> in the Web layer. Which are *required* before a document may publish is the
/// aggregate's own rule (<c>LegalDocument.RequiredLocales</c>, DEC-304 item 4).
/// </remarks>
public readonly partial record struct LocaleCode
{
    public const int MaxLength = 5;

    public string Value { get; }

    private LocaleCode(string value) => Value = value;

    public static LocaleCode Create(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new InvalidOperationException("legal.locale_invalid");

        var normalized = value.Trim().ToLowerInvariant();
        if (!LocalePattern().IsMatch(normalized))
            throw new InvalidOperationException("legal.locale_invalid");

        return new LocaleCode(normalized);
    }

    public override string ToString() => Value;

    [GeneratedRegex("^[a-z]{2}(-[a-z]{2})?$")]
    private static partial Regex LocalePattern();
}
