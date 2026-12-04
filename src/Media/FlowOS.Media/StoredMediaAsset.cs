// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Media;

namespace FlowOS.Media;

/// <summary>One asset as the store holds it: its key and when any of its renditions was last written.</summary>
public sealed record StoredMediaAsset(MediaRef Reference, DateTimeOffset LastModified);
