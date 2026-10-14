# ADR-0027: One Reference Catalogue of System Entries — Disciplines and Space Amenities Read Through the Same Contract

Trace ID: TRC-ADR-0027
Status: Proposed (review note for #7663; the code waits for the owner's «да»)
Related: DEC-352 (space amenities, item 9), DEC-353 (disciplines), D48-A8, D49-D11,
`docs/ui/redesign/decisions-D48-space-amenities.md` §2a-4, `decisions-D49-disciplines.md` §2a,
`docs/architecture/discipline-taxonomy.md`, #7663, #7664, #7665, #7667, #7668, #7670

## Context

Two ratified decisions need the same kind of thing: a **fixed list of system entries** a person picks
from, each with a key, a group, a Ukrainian and an English name, synonyms for search, an icon or a colour,
and sometimes a small structured detail (generator hours, shelter minutes, a floor). D48 asks for it for
the amenities of a space; D49 for the disciplines of a teacher. D48 §2a-4 already rules the mechanism:
*generalise the existing reader, do not copy it*.

What exists: `config/disciplines/taxonomy.json` v3 (67 entries: `name`, `element`, `nameUk`), read by
`JsonDisciplineTaxonomyReader : IDisciplineTaxonomyReader` — contract in `BuildingBlocks.Domain.Taxonomy`,
implementation in `Practitioner.Application`, 12 consumers (Practitioner, Scheduling, Platform, Web). The
stored discipline name is the key and must not be renamed (D49 §2a-1). Amenities do not exist in code at
all (D48 §2a-2).

## Decision

1. **Module: the shared kernel, `BuildingBlocks.Domain.Catalogue`** — a read-only reference contract, not
   a bounded context. It has no tenant, no aggregate, no invariant beyond «the document is well formed»,
   and it is consumed by four modules that may not reference one another; the discipline reader's
   contract already lives in `BuildingBlocks`. A new module would add a fifth sibling to a thing that
   has no behaviour. (This is the narrow reading of «cross-cutting contracts» in AGENTS.md; if the owner
   reads the kernel rule more strictly, the fallback is `Platform` — the data and the shape do not change,
   only the project the contract sits in.)
2. **Shape.**
   - `CatalogueKind` — `Discipline`, `Amenity` (a closed set; a third kind is a code change on purpose).
   - `CatalogueEntry(Key, Kind, Group?, Family?, NameUk, NameEn, Synonyms, Presentation, Detail)`:
     - `Key` — the stable identifier. For disciplines it **is** the stored name (`Vinyasa`); new entries
       get a slug (`music.violin`). Never localised, never renamed.
     - `Group` / `Family` — D48's five amenity groups; D49's direction → family. Optional.
     - `Synonyms` — uk and en, for search (D49-D10).
     - `Presentation` — an element colour for a discipline (D49-D9) or an icon key (the Solar registry
       names, `docs/product/icon-adapter-solar-registry.md`) for an amenity. One field, two cases.
     - `Detail` — `None`, `Hours`, `Minutes`, `Floor`, `Choice(options)`, or `Shelter` (where, minutes,
       what we do on an alarm). The detail's **value** is data of the owner and lives in the owning
       aggregate (#7664); the catalogue only says which kind an entry takes.
   - `ICatalogueReader` — `Get(kind)`, `TryGet(kind, key)`, `Search(kind, text, culture)`, groups in their
     declared order. Singleton, loaded once, immutable, fail-fast on a malformed document (as today).
   - **Where the loader lives.** The contract (`ICatalogueReader`, `CatalogueEntry`, the kinds) is in
     `BuildingBlocks.Domain.Catalogue`; the **loader** (file read, fail-fast validation, `Search`) is in
     `BuildingBlocks.Infrastructure`, registered once as a singleton by the composition root. It cannot
     sit in `BuildingBlocks.Domain` (no I/O there) and cannot stay in `Practitioner.Application` once
     Scheduling and Platform read amenities. If the owner picks `Platform` for Q1, the contract and loader
     move together to its Domain and Infrastructure projects.
3. **What the catalogue is not.** An owner's **own** entry («своє»: a text of at most 30 characters, no
   key, no translation, not searchable) is not in the catalogue and is never read through it — it is data
   of the space or the practitioner (#7664, #7668). **Promotion** of an own entry to a system one (≥ 10
   owners, D48-A5 / D49-D7) is v1 *an edit of the JSON and a release*, exactly as D48 §2a-3 ruled; a
   table and an operator screen come later and would sit behind the same `ICatalogueReader`.
4. **Storage and translation.** One JSON document per kind under `config/catalogues/`, each versioned,
   carrying uk and en inline (no resx: the content is data, edited with the entries). The discipline
   document stays `config/disciplines/taxonomy.json` and gains optional `direction`, `family`,
   `synonyms` fields in v4 (content task #7667); until then those fields are empty and nothing breaks.
5. **Migration with no change of stored names.** `IDisciplineTaxonomyReader` becomes a thin adapter over
   `ICatalogueReader` (`TryGetElement`, `GetAll` keep their signatures), so the 12 consumers do not
   change in slice 1. `JsonDisciplineTaxonomyReader` is replaced by the catalogue loader; the
   `taxonomy.json` v3 file parses unchanged.
6. **Slicing.** (a) this note; (b) the contract, the loader, the adapter, tests proving the 67 existing
   disciplines read identically (same `Name`, same element, same `NameUk`); (c) the amenities document
   `config/catalogues/amenities.json` with the D48-A2 content, as part of #7664 / #7665, because the
   entries are content the owner ratifies, not code.

## Consequences

- One place to add a system entry, one search implementation (synonyms), one fail-fast loader.
- The shared kernel gains a contract with no behaviour; the architecture tests that forbid a module from
  referencing another are unaffected (nothing new is referenced across modules).
- A tenant never sees another tenant's entries because there are none to see: the catalogue is global,
  platform content, with no personal data (D48-A8).
- Replacing the JSON with a table later changes the loader, not a consumer.

## Open questions for the owner

1. **Placement** (decision 1): `BuildingBlocks` as proposed, or `Platform`?
2. **Amenity keys** are namespaced as in D48-A8 (`power.generator`) and the group is a separate field, so
   a key never encodes its group. Confirm.
3. **English names** for the 67 existing disciplines are not in `taxonomy.json` (only `nameUk`). The
   catalogue requires `NameEn`; until #7667 supplies them, the key itself is the English name for a
   discipline, which is what it already is.
