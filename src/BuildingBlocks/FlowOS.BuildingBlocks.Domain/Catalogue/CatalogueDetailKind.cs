// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Domain.Catalogue;

// Which typed detail an entry takes. The VALUE of a detail is the owner's data and lives in the owning
// aggregate; the catalogue only says what kind of value the entry accepts (ADR-0027).
public enum CatalogueDetailKind
{
    None = 0,
    Hours = 1,
    Minutes = 2,
    Floor = 3,
    Choice = 4,
    Shelter = 5,
}
