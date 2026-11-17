// SPDX-License-Identifier: Apache-2.0
using System.Text;

namespace FlowOS.BuildingBlocks.Domain.Slugs;

// DEC-414 — the ONE way an address (slug) is derived from a name, for every place that has a public address: the Ukrainian Cabinet romanisation
// (КМУ № 55, 2010) of the name, lower-case, [a-z0-9-], one hyphen between words, no hyphen at either end, capped in length.
// A name that derives to nothing (punctuation only) answers an empty string — what to do then (a fallback, a refusal) is the caller's, never a second derivation.
public static class SlugDerivation
{
    public const int DefaultMaxLength = 60;

    // Letters that romanise the same in any position.
    private static readonly Dictionary<char, string> Plain = new()
    {
        ['а'] = "a",
        ['б'] = "b",
        ['в'] = "v",
        ['г'] = "h",
        ['ґ'] = "g",
        ['д'] = "d",
        ['е'] = "e",
        ['ж'] = "zh",
        ['з'] = "z",
        ['и'] = "y",
        ['і'] = "i",
        ['к'] = "k",
        ['л'] = "l",
        ['м'] = "m",
        ['н'] = "n",
        ['о'] = "o",
        ['п'] = "p",
        ['р'] = "r",
        ['с'] = "s",
        ['т'] = "t",
        ['у'] = "u",
        ['ф'] = "f",
        ['х'] = "kh",
        ['ц'] = "ts",
        ['ч'] = "ch",
        ['ш'] = "sh",
        ['щ'] = "shch",
        ['ь'] = string.Empty,
        ['\''] = string.Empty,
        ['’'] = string.Empty,
        ['ʼ'] = string.Empty,
        // Russian letters a person may still type: not part of the table, kept readable rather than dropped.
        ['э'] = "e",
        ['ы'] = "y",
        ['ъ'] = string.Empty,
        ['ё'] = "e",
    };

    // КМУ № 55: these five stand differently at the start of a word and elsewhere.
    private static readonly Dictionary<char, (string Initial, string Inner)> Positional = new()
    {
        ['є'] = ("ye", "ie"),
        ['ї'] = ("yi", "i"),
        ['й'] = ("y", "i"),
        ['ю'] = ("yu", "iu"),
        ['я'] = ("ya", "ia"),
    };

    public static string Derive(string? name, int maxLength = DefaultMaxLength)
    {
        if (string.IsNullOrWhiteSpace(name))
            return string.Empty;

        var lower = name.Trim().ToLowerInvariant();
        var builder = new StringBuilder(lower.Length * 2);
        var wordStart = true;

        for (var i = 0; i < lower.Length; i++)
        {
            var ch = lower[i];

            if (Positional.TryGetValue(ch, out var positional))
            {
                builder.Append(wordStart ? positional.Initial : positional.Inner);
                wordStart = false;
            }
            else if (ch == 'г' && i > 0 && lower[i - 1] == 'з')
            {
                // «зг» is «zgh», so it is not read as «zh» (КМУ № 55).
                builder.Append("gh");
                wordStart = false;
            }
            else if (Plain.TryGetValue(ch, out var latin))
            {
                builder.Append(latin);
                // An apostrophe or a soft sign inside a word does not start a new one.
                wordStart = false;
            }
            else if (ch is >= 'a' and <= 'z' or >= '0' and <= '9')
            {
                builder.Append(ch);
                wordStart = false;
            }
            else if (FoldAccent(ch) is { } folded)
            {
                // A Latin letter with a mark (é, ö, ñ) is its base letter, not a separator and not dropped — «Café» is «cafe».
                builder.Append(folded);
                wordStart = false;
            }
            else
            {
                // Anything else — a space, a dash, punctuation, another script — separates words.
                if (builder.Length > 0 && builder[^1] != '-')
                    builder.Append('-');
                wordStart = true;
            }
        }

        var slug = builder.ToString().Trim('-');
        if (slug.Length > maxLength)
            slug = slug[..maxLength].TrimEnd('-');

        return slug;
    }

    private static char? FoldAccent(char ch)
    {
        if (ch < '\u00C0' || ch > '\u024F')
            return null;

        var decomposed = ch.ToString().Normalize(NormalizationForm.FormD);
        return decomposed.Length > 0 && decomposed[0] is >= 'a' and <= 'z' ? decomposed[0] : null;
    }
}
