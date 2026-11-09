// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Domain.Media;

/// <summary>
/// Addressable renditions of a stored media asset. A bounded set (one source instead of
/// free-form variant strings); a specific rendition is addressed by pairing a
/// <see cref="MediaRef"/> with a variant at the store/serving boundary (ADR-0011).
/// Persisted by ordinal in object keys and URLs: append only, never renumber.
/// </summary>
public enum MediaVariant
{
    Original = 0,
    Thumbnail = 1,
    Small = 2,
    Medium = 3,
    Large = 4,
}
