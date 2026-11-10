// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.ContentHub.Domain.Aggregates;

namespace FlowOS.Modules.ContentHub.Application.Queries;

/// <summary>
/// The SEO fields here are already the EFFECTIVE ones (<see cref="FlowOS.Modules.ContentHub.Domain.ValueObjects.EffectiveSeo"/>)
/// — a filled field where the host set one, a page-derived fallback where they didn't. A public route
/// renders these as-is; it must not re-derive.
/// </summary>
public sealed record PublicContentPageDto(
    string Slug,
    string Title,
    IReadOnlyList<ContentBlockDto> Blocks,
    string EffectiveTitle,
    string EffectiveDescription,
    string? EffectiveOgImageUrl,
    string? EffectiveOgImageMediaRef,
    DateTimeOffset? PublishedAt)
{
    /// <summary>Owning studio/tenant display name, composed by the client for public branding chrome (#2227). Not part of the ContentHub aggregate.</summary>
    public string? TenantName { get; init; }

    /// <summary>The studio's city (<c>Tenant.AddressLocality</c>), composed by the client beside <see cref="TenantName"/> for the page title (#9979).</summary>
    public string? TenantCity { get; init; }

    /// <summary>The date of the last edit — the «оновлено» of the content page template (DEC-314).</summary>
    public DateTimeOffset? UpdatedAt { get; init; }

    public static PublicContentPageDto From(ContentPage page)
    {
        var seo = page.EffectiveSeo;
        return new(
            page.Slug.Value,
            page.Title,
            page.Blocks.Select(ContentBlockDto.From).ToList(),
            seo.Title,
            seo.Description,
            seo.OgImageUrl,
            seo.OgImageMediaRef,
            page.PublishedAt)
        {
            UpdatedAt = page.UpdatedAt,
        };
    }

    public static PublicContentPageDto From(PlatformContentPage page)
    {
        var seo = page.EffectiveSeo;
        return new(
            page.Slug.Value,
            page.Title,
            page.Blocks.Select(ContentBlockDto.From).ToList(),
            seo.Title,
            seo.Description,
            seo.OgImageUrl,
            seo.OgImageMediaRef,
            page.PublishedAt)
        {
            UpdatedAt = page.UpdatedAt,
        };
    }
}
