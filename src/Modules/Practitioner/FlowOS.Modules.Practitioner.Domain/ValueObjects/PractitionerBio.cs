// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Practitioner.Domain.ValueObjects;

// The practitioner's self-declared "about me and my practice" text, surfaced on the unified Profile hero
// (#2773). A free-text paragraph, mirroring Location's value-object shape: non-empty and length-bounded.
// Absence of a bio is modelled by a null `PractitionerBio?` on the aggregate (there is no "empty bio"), so
// clearing is ClearBio(), never SetBio("").
public readonly record struct PractitionerBio
{
    public const int MaxLength = 1000;

    public string Text { get; }

    public PractitionerBio(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            throw new InvalidOperationException("practitioner.bio_required");

        var trimmed = text.Trim();
        if (trimmed.Length > MaxLength)
            throw new InvalidOperationException("practitioner.bio_too_long");

        Text = trimmed;
    }
}
