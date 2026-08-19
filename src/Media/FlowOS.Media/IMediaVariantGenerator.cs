// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Media;

namespace FlowOS.Media;

/// <summary>
/// Produces the fixed set of renditions stored for an uploaded asset (ADR-0011 §4 — variants
/// generated on upload, no on-demand transform infra). The result must always include
/// <see cref="MediaVariant.Original"/>. Real pixel-resizing is a swap of the implementation
/// behind this port — no caller change.
/// </summary>
public interface IMediaVariantGenerator
{
    IReadOnlyDictionary<MediaVariant, MediaContent> Generate(MediaContent original);
}
