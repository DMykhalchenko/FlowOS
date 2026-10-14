// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Domain.Catalogue;

// The contract only. The loader, the data and the registration live in Platform (ADR-0027); every other
// module depends on this interface and never on that implementation.
public interface ICatalogueReader
{
    IReadOnlyList<CatalogueEntry> GetAll(CatalogueKind kind);
    IReadOnlyList<CatalogueGroup> GetGroups(CatalogueKind kind);
    bool TryGet(CatalogueKind kind, string key, out CatalogueEntry entry);
}
