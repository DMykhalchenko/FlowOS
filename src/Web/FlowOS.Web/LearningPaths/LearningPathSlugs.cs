// SPDX-License-Identifier: Apache-2.0
using System.Text;
using System.Text.RegularExpressions;

namespace FlowOS.Web.LearningPaths;

// Derives a Слаг from Назва for CreateLearningPathPage (#6198 — the editor no longer offers a slug
// field of its own to type into). Same Cyrillic-to-Latin table as
// FlowOS.Modules.Practitioner.Domain.ValueObjects.PractitionerSlug.Derive — copied rather than
// referenced, because a Web-layer UX helper reaching into a sibling module's Domain would cross the
// module boundary this codebase forbids (AGENTS.md → Architecture Rules).
public static class LearningPathSlugs
{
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
        ['э'] = "e",
        ['ъ'] = "",
        ['ё'] = "e",
    };

    public static string? Derive(string? title)
    {
        if (string.IsNullOrWhiteSpace(title))
            return null;

        var lower = title.Trim().ToLowerInvariant();

        var sb = new StringBuilder(lower.Length * 2);
        foreach (var ch in lower)
            sb.Append(CyrillicMap.TryGetValue(ch, out var latin) ? latin : ch);

        var slug = sb.ToString();
        slug = Regex.Replace(slug, @"[^a-z0-9\s\-]", "");
        slug = Regex.Replace(slug, @"\s+", "-");
        slug = Regex.Replace(slug, @"-{2,}", "-").Trim('-');

        // A title that is punctuation/symbols only (rare, but not impossible) derives to nothing — and
        // with no Слаг field left to show a ValidationMessage next to, a null here would block the
        // submit invisibly (the model's [Required] still fires, but there is nowhere left to say why).
        // A short random fallback keeps every non-blank title submittable.
        if (slug.Length == 0)
            slug = "path-" + Guid.NewGuid().ToString("N")[..8];

        return slug;
    }
}
