// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Public;

/// <summary>What the filters of the catalogue offer. <paramref name="LikelyCity"/> is the proxy's guess and, like the profile's city, only orders the cities.</summary>
public sealed record DirectoryOptions(
    bool CatalogueExists,
    bool SeekOn,
    IReadOnlyList<string> Localities,
    string? ProfileCity,
    string? LikelyCity,
    IReadOnlyList<DirectoryAmenityGroup> Amenities,
    IReadOnlyList<DirectoryDirection> Directions);
