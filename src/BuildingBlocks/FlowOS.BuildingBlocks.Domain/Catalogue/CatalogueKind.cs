// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Domain.Catalogue;

// A closed set on purpose: a third kind is a code change, not a data edit (ADR-0027).
public enum CatalogueKind
{
    Discipline = 0,
    Amenity = 1,
    Audience = 2,
}
