// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Domain.Catalogue;

// Key is the permanent identifier and is never localised or renamed; for a discipline it is the stored
// name. Group is the source of truth about grouping — a key's prefix is only a namespace (ADR-0027).
// Presentation is an element colour for a discipline and an icon key for an amenity. Pinned is the
// 1-based place of an entry in the short list a picker shows before «all» (1–8, unique per kind).
public sealed record CatalogueEntry(
    string Key,
    CatalogueKind Kind,
    string NameUk,
    string NameEn,
    string? Group = null,
    IReadOnlyList<string>? Synonyms = null,
    string? Presentation = null,
    CatalogueDetailKind Detail = CatalogueDetailKind.None,
    IReadOnlyList<string>? DetailOptions = null,
    int? Pinned = null,
    string? Family = null);
