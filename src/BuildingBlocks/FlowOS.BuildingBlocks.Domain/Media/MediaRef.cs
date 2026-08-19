// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Domain.Media;

/// <summary>
/// An opaque, non-enumerable reference to a stored media asset, held inline on the owning
/// aggregate so the asset's scope is inherited from its owner (platform-scoped for avatars,
/// tenant-scoped for product images — ADR-0011 / DEC-038). This is a pure addressing
/// primitive: <see cref="Key"/> is opaque (not a filesystem path, not a URL, not
/// person-joinable) and carries no storage-location coupling. A specific rendition is
/// addressed by pairing the ref with a <see cref="MediaVariant"/> at the store/serving
/// boundary; this type holds no business logic.
/// </summary>
public readonly record struct MediaRef(string Key)
{
    /// <summary>Wrap an opaque storage key, rejecting an empty key at the boundary.</summary>
    public static MediaRef From(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
            throw new InvalidOperationException("media.ref_key_required");

        return new MediaRef(key);
    }

    public bool IsEmpty => string.IsNullOrWhiteSpace(Key);

    public override string ToString() => Key;
}
