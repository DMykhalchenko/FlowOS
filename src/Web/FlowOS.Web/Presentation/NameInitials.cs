// SPDX-License-Identifier: Apache-2.0
using System.Text;

namespace FlowOS.Web.Presentation;

/// <summary>
/// The letters a name is abbreviated to on an avatar or a logo placeholder. Quotes, dashes, digits and every
/// other non-letter are skipped, so «Студія «Вітер»» reads «СВ», never «С«» (#7294). One rule for every surface:
/// a page that needs initials calls this instead of taking <c>name[0]</c>.
/// </summary>
public static class NameInitials
{
    public const string Placeholder = "?";

    public static string Of(string? name, int count = 1)
    {
        var sb = new StringBuilder();
        foreach (var word in (name ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            if (FirstLetter(word) is { } letter)
                sb.Append(letter);
            if (sb.Length >= count)
                break;
        }

        return sb.Length == 0 ? Placeholder : sb.ToString();
    }

    /// <summary>The initial of the first candidate that has a letter; the placeholder when none does.</summary>
    public static string OfFirst(params string?[] candidates)
    {
        foreach (var candidate in candidates)
        {
            if (Of(candidate) is var initial && initial != Placeholder)
                return initial;
        }

        return Placeholder;
    }

    private static string? FirstLetter(string word)
    {
        foreach (var rune in word.EnumerateRunes())
        {
            if (Rune.IsLetter(rune))
                return Rune.ToUpperInvariant(rune).ToString();
        }

        return null;
    }
}
