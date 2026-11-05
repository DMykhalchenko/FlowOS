// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Domain.Catalogue;

public sealed record CatalogueFamily(string Key, string NameUk, string NameEn);

// A discipline's group is its direction; the families under it are navigation only (D49-D1).
public sealed record CatalogueGroup(string Key, CatalogueKind Kind, string NameUk, string NameEn, IReadOnlyList<CatalogueFamily>? Families = null);
