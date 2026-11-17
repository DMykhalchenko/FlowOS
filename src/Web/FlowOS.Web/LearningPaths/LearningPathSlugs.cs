// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Slugs;

namespace FlowOS.Web.LearningPaths;

// Derives a Слаг from Назва for CreateLearningPathPage (#6198 — the editor no longer offers a slug field of its own to type into). The derivation is DEC-414's one
// (SlugDerivation); what is added here is only the fallback below.
public static class LearningPathSlugs
{
    public static string? Derive(string? title)
    {
        if (string.IsNullOrWhiteSpace(title))
            return null;

        var slug = SlugDerivation.Derive(title);

        // A title that is punctuation/symbols only (rare, but not impossible) derives to nothing — and
        // with no Слаг field left to show a ValidationMessage next to, a null here would block the
        // submit invisibly (the model's [Required] still fires, but there is nowhere left to say why).
        // A short random fallback keeps every non-blank title submittable.
        if (slug.Length == 0)
            slug = "path-" + Guid.NewGuid().ToString("N")[..8];

        return slug;
    }
}
