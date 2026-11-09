// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Media;

/// <summary>
/// Technical upload validation for media (size + content type). Not a domain invariant — Media
/// has no business rules of its own (ADR-0011 §6); this is boundary validation of untrusted
/// bytes. Bound from the <c>Media:Upload</c> configuration section.
/// </summary>
public sealed class MediaUploadPolicy
{
    public long MaxSizeBytes { get; set; } = 10 * 1024 * 1024;

    public IReadOnlyCollection<string> AllowedContentTypes { get; set; } =
        ["image/jpeg", "image/png", "image/webp"];

    /// <summary>
    /// Rejects empty, oversize, or disallowed-content-type uploads with a dot-namespaced key.
    /// Content-type matching is case-insensitive.
    /// </summary>
    public void Validate(string contentType, long sizeBytes)
    {
        if (sizeBytes <= 0)
            throw new InvalidOperationException("media.upload_empty");

        if (sizeBytes > MaxSizeBytes)
            throw new InvalidOperationException("media.upload_too_large");

        if (!AllowedContentTypes.Contains(contentType, StringComparer.OrdinalIgnoreCase))
            throw new InvalidOperationException("media.content_type_not_allowed");
    }
}
