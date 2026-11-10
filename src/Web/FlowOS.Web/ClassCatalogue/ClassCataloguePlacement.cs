// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Platform;

namespace FlowOS.Web.ClassCatalogue;

/// <summary>One class the catalogue placed on a page: which city and group it belongs to, the public slot, and the listable place that hosts it (null for a teacher's own online class).</summary>
public sealed record ClassCataloguePlaced(string City, string Group, PublicSlotDto Slot, ListablePlaceRef? Place);

/// <summary>The supply of the catalogue together with the classes behind its counts.</summary>
public sealed record ClassCataloguePlacement(ClassCatalogueSupply Supply, IReadOnlyList<ClassCataloguePlaced> Classes);
