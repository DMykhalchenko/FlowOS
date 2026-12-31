// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Catalogue;

namespace FlowOS.Web.Public;

public sealed record DirectoryAmenityGroup(string Key, string NameUk, string NameEn, IReadOnlyList<CatalogueEntry> Entries);
