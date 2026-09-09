// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Tenants;

// #5447 — the studio's own words about what this place is, rendered on its public front door
// (`/s/{slug}` → Про студію). Deliberately field-for-field the same shape as Practitioner's
// `PractitionerBio`: the two public pages are the same page in two voices, so the studio's half must
// not be sourced or modelled differently from the practitioner's. Non-empty and length-bounded; the
// absence of an About is a null `StudioAbout?` on the tenant (there is no "empty about"), so clearing
// is ClearAbout(), never SetAbout("").
public readonly record struct StudioAbout
{
    public const int MaxLength = 1000;

    public string Text { get; }

    public StudioAbout(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            throw new InvalidOperationException("tenant.about_required");

        var trimmed = text.Trim();
        if (trimmed.Length > MaxLength)
            throw new InvalidOperationException("tenant.about_too_long");

        Text = trimmed;
    }
}
