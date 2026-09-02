// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.ContentHub.Domain.ValueObjects;

/// <summary>
/// The SEO copy a page actually emits: a stored field where the host filled one in, a page-derived
/// fallback where they didn't (<see cref="SeoMetadata.Effective"/>). <see cref="OgImageUrl"/> is the
/// host's own absolute URL; <see cref="OgImageMediaRef"/> is a stored media reference from the page's
/// first image block. When both are null the caller falls back to the platform's default share asset —
/// a decision this layer does not make, because it depends on the request's base URI.
/// </summary>
public readonly record struct EffectiveSeo(
    string Title,
    string Description,
    string? OgImageUrl,
    string? OgImageMediaRef);
