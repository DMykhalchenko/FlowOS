// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Media;

namespace FlowOS.Media;

/// <summary>
/// The upload pipeline for the Media capability (ADR-0011 §6): validate the bytes against the
/// <see cref="MediaUploadPolicy"/>, generate the fixed variant set on upload, store every
/// rendition under a freshly minted opaque key, and return the resulting <see cref="MediaRef"/>
/// for the caller to hold inline on its aggregate.
/// </summary>
public sealed class MediaUploadService
{
    private readonly IMediaStore _store;
    private readonly IMediaVariantGenerator _variantGenerator;
    private readonly MediaUploadPolicy _policy;

    public MediaUploadService(IMediaStore store, IMediaVariantGenerator variantGenerator, MediaUploadPolicy policy)
    {
        _store = store;
        _variantGenerator = variantGenerator;
        _policy = policy;
    }

    public async Task<MediaRef> UploadAsync(MediaContent content, MediaScope scope, CancellationToken cancellationToken = default)
    {
        _policy.Validate(content.ContentType, content.Length);

        // The key tags the owner scope (so serving can enforce isolation without a MediaAsset
        // index) and carries a fresh random component, keeping the full key non-enumerable —
        // opacity is a security property here, not only an abstraction (ADR-0011 §3).
        var reference = MediaRef.From(scope.ToKey(Guid.NewGuid()));

        var variants = _variantGenerator.Generate(content);
        foreach (var (variant, renditionContent) in variants)
            await _store.PutAsync(reference, variant, renditionContent, cancellationToken);

        return reference;
    }
}
