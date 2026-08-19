// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Media;

/// <summary>
/// The bytes of a single stored rendition plus its content type. A transport record for the
/// store/serving boundary — no business logic, no scope (scope is inherited from the owning
/// aggregate that holds the <see cref="BuildingBlocks.Domain.Media.MediaRef"/>).
/// </summary>
public sealed record MediaContent(byte[] Bytes, string ContentType)
{
    public long Length => Bytes.LongLength;
}
