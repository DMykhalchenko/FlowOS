// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Domain.Catalogue;

// ClassesOfUk is the complement of «занять» in a Ukrainian sentence («з йоги»): stored, never derived, because a
// declension cannot be computed from a name (#9976, visibility baseline §4.1). Null = the group has no catalogue page.
public sealed record CatalogueFamily(string Key, string NameUk, string NameEn, string? ClassesOfUk = null);

// A discipline's group is its direction; the families under it are navigation only (D49-D1).
public sealed record CatalogueGroup(string Key, CatalogueKind Kind, string NameUk, string NameEn, IReadOnlyList<CatalogueFamily>? Families = null, string? ClassesOfUk = null);
