// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Public;

/// <summary>A space must have every amenity and welcome any of the disciplines.</summary>
public sealed record DirectorySpacesRequest(IReadOnlyList<string> Amenities, IReadOnlyList<string> Disciplines, string? Locality, int Take);
