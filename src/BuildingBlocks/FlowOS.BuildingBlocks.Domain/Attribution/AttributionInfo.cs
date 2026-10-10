// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Domain.Attribution;

/// <summary>
/// First-touch marketing attribution captured on a visitor's first landing (UTM parameters + the
/// referring host) and threaded through, unmodified, to whatever record they eventually convert on
/// (a signup or a booking). Deliberately minimal — no IP address, no user agent, no full referrer
/// URL (only the host, so a query string on the referring page never rides along) — this is
/// first-party attribution, not a third-party tracking payload, so there is no PII to gate behind
/// consent (docs/architecture/seo-analytics-attribution.md — Attribution Model).
/// </summary>
public readonly record struct AttributionInfo(
    string? UtmSource,
    string? UtmMedium,
    string? UtmCampaign,
    string? UtmTerm,
    string? UtmContent,
    string? ReferrerHost)
{
    /// <summary>The longest value a field keeps. The input is a URL or a cookie a visitor controls (#7256).</summary>
    public const int MaxFieldLength = 120;

    /// <summary>
    /// Normalizes raw, untrusted input (blank → null, trims whitespace, drops control characters, cuts
    /// each field to <see cref="MaxFieldLength"/>) and returns null when every
    /// field ended up empty — "nothing worth attaching" is represented as the absence of a value,
    /// not an all-null struct, so callers never persist a meaningless empty record.
    /// </summary>
    public static AttributionInfo? Capture(
        string? utmSource,
        string? utmMedium,
        string? utmCampaign,
        string? utmTerm,
        string? utmContent,
        string? referrerHost)
    {
        var info = new AttributionInfo(
            NullIfBlank(utmSource),
            NullIfBlank(utmMedium),
            NullIfBlank(utmCampaign),
            NullIfBlank(utmTerm),
            NullIfBlank(utmContent),
            NullIfBlank(referrerHost));

        return info.IsEmpty ? null : info;
    }

    public bool IsEmpty =>
        UtmSource is null && UtmMedium is null && UtmCampaign is null &&
        UtmTerm is null && UtmContent is null && ReferrerHost is null;

    private static string? NullIfBlank(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;

        var clean = string.Concat(value.Where(c => !char.IsControl(c))).Trim();
        if (clean.Length == 0) return null;
        return clean.Length <= MaxFieldLength ? clean : clean[..MaxFieldLength].TrimEnd();
    }
}
