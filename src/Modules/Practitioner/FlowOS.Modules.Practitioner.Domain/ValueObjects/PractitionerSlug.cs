using System.Text.RegularExpressions;

namespace FlowOS.Modules.Practitioner.Domain.ValueObjects;

public readonly record struct PractitionerSlug
{
    private static readonly Regex ValidPattern = new(@"^[a-z0-9][a-z0-9\-]{1,58}[a-z0-9]$", RegexOptions.Compiled);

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

    // Derives a slug from a display name — caller must still check uniqueness.
    public static PractitionerSlug Derive(string displayName)
    {
        var slug = displayName.Trim().ToLowerInvariant();
        slug = Regex.Replace(slug, @"[^a-z0-9\s\-]", "");
        slug = Regex.Replace(slug, @"\s+", "-");
        slug = Regex.Replace(slug, @"-{2,}", "-").Trim('-');

        if (slug.Length < 3) slug = slug.PadRight(3, '0');
        if (slug.Length > 60) slug = slug[..60].TrimEnd('-');

        return new PractitionerSlug(slug);
    }

    public override string ToString() => Value;
}
