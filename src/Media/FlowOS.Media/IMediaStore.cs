// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Media;

namespace FlowOS.Media;

/// <summary>
/// Port for binary media storage, addressed by an opaque <see cref="MediaRef"/> key paired with
/// a <see cref="MediaVariant"/> (ADR-0011). Adapters: <see cref="FilesystemMediaStore"/>
/// (dev/interim) and, later, a private-R2 adapter behind this same port. The store is
/// scope-agnostic — it keeps bytes under an opaque key; owner/tenant scope is enforced by the
/// caller at the reference and serving boundary, never here.
/// </summary>
public interface IMediaStore
{
    /// <summary>Store (or overwrite) one rendition of an asset.</summary>
    Task PutAsync(MediaRef reference, MediaVariant variant, MediaContent content, CancellationToken cancellationToken = default);

    /// <summary>Read one rendition, or <c>null</c> if it is not present.</summary>
    Task<MediaContent?> GetAsync(MediaRef reference, MediaVariant variant, CancellationToken cancellationToken = default);

    /// <summary>Delete every rendition of an asset. Idempotent — a missing asset is a no-op.</summary>
    Task DeleteAsync(MediaRef reference, CancellationToken cancellationToken = default);

    /// <summary>
    /// Every asset whose key starts with <paramref name="keyPrefix"/>, one entry per asset (not per rendition). Only for
    /// an operator's sweep of files no record points at (#12136): no product path may depend on listing the store.
    /// </summary>
    IAsyncEnumerable<StoredMediaAsset> ListAsync(string keyPrefix, CancellationToken cancellationToken = default);
}
