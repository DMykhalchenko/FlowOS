// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Attribution;

namespace FlowOS.Web.PlatformServices;

/// <summary>The first and the last non-direct touch (UTM, referrer) captured on this device, read at the moment of a conversion. Optional metadata: a read that cannot be made answers <c>null</c>, never an error.</summary>
public interface IAttributionReader
{
    Task<AttributionInfo?> ReadFirstAsync();

    Task<AttributionInfo?> ReadLastAsync();
}
