// SPDX-License-Identifier: Apache-2.0
using System.Text;
using System.Text.RegularExpressions;

namespace FlowOS.Modules.Practitioner.Domain.ValueObjects;

public readonly record struct PractitionerSlug
{
    private static readonly Regex ValidPattern = new(@"^[a-z0-9][a-z0-9\-]{1,58}[a-z0-9]$", RegexOptions.Compiled);

    // Ukrainian/Russian Cyrillic → Latin transliteration (Ukrainian Cabinet romanisation).
    // Applied in Derive() so display names with Cyrillic produce distinct, readable slugs.
    private static readonly Dictionary<char, string> CyrillicMap = new()
    {
        ['а'] = "a",
        ['б'] = "b",
        ['в'] = "v",
        ['г'] = "h",
        ['ґ'] = "g",
        ['д'] = "d",
        ['е'] = "e",
        ['є'] = "ie",
        ['ж'] = "zh",
        ['з'] = "z",
        ['и'] = "y",
        ['і'] = "i",
        ['ї'] = "i",
        ['й'] = "i",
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
        ['ь'] = "",
        ['ю'] = "iu",
        ['я'] = "ia",
        // Russian-only letters, kept for fallback
        ['э'] = "e",
        ['ъ'] = "",
        ['ё'] = "e",
    };

    public string Value { get; }

    private PractitionerSlug(string value) => Value = value;

    public static PractitionerSlug From(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            throw new InvalidOperationException("practitioner.slug_required");

        var slug = raw.Trim().ToLowerInvariant();

        if (slug.Length < 3 || slug.Length > 60)
            throw new InvalidOperationException("practitioner.slug_length_invalid");

        if (!ValidPattern.IsMatch(slug))
            throw new InvalidOperationException("practitioner.slug_format_invalid");

        return new PractitionerSlug(slug);
    }

    // #5229 — for callers to whom a malformed slug is not an error but a 404. The public profile route
    // and the existence middleware take whatever is between the slashes (`^/p/(?<slug>[^/]+)/?$`), so
    // "/p/ab" and "/p/спец" are ordinary internet traffic, not a user mistake to explain. Those paths
    // need an answer, not a throw; From() stays the form for the editor, which must say WHICH rule the
    // handle broke. Same rules, one implementation — a second regex here is how the two would drift.
    public static bool TryFrom(string? raw, out PractitionerSlug slug)
    {
        slug = default;

        if (string.IsNullOrWhiteSpace(raw))
            return false;

        var candidate = raw.Trim().ToLowerInvariant();

        if (candidate.Length < 3 || candidate.Length > 60 || !ValidPattern.IsMatch(candidate))
            return false;

        slug = new PractitionerSlug(candidate);
        return true;
    }

    // Derives a slug from a display name — caller must still check uniqueness.
    public static PractitionerSlug Derive(string displayName)
    {
        var lower = displayName.Trim().ToLowerInvariant();

        // Transliterate Cyrillic characters before the ASCII-only strip.
        var sb = new StringBuilder(lower.Length * 2);
        foreach (var ch in lower)
        {
            if (CyrillicMap.TryGetValue(ch, out var latin))
                sb.Append(latin);
            else
                sb.Append(ch);
        }

        var slug = sb.ToString();
        slug = Regex.Replace(slug, @"[^a-z0-9\s\-]", "");
        slug = Regex.Replace(slug, @"\s+", "-");
        slug = Regex.Replace(slug, @"-{2,}", "-").Trim('-');

        if (slug.Length < 3) slug = slug.PadRight(3, '0');
        if (slug.Length > 60) slug = slug[..60].TrimEnd('-');

        return new PractitionerSlug(slug);
    }

    public override string ToString() => Value;
}
