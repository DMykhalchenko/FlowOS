// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.ContentHub.Domain.ValueObjects;

/// <summary>Optional search-engine and social-share metadata for a content page.</summary>
public readonly record struct SeoMetadata(
    string? MetaTitle,
    string? MetaDescription,
    string? OgImageUrl)
{
    public static readonly SeoMetadata Empty = new(null, null, null);
}
