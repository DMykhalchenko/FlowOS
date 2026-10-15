# ADR-0027: One Reference Catalogue of System Entries — Disciplines and Space Amenities Read Through the Same Contract

Trace ID: TRC-ADR-0027
Status: Accepted (owner answers 2026-10-14; first slice authorised, #7663)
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

1. **Module: the contract in `BuildingBlocks`, the implementation in `Platform`** (owner, 2026-10-14).
   `BuildingBlocks.Domain.Catalogue` holds only the contract — `ICatalogueReader` and the immutable
   entry DTOs. No loader, no data, no DI registration there. `Platform` (Infrastructure) holds the
   loader of the JSON documents, the `ICatalogueReader` implementation, the facade over
   `IDisciplineTaxonomyReader` and the DI registration; the operator's promotion of an own entry to a
   system one (D48/D49) will live there later. Every other module (Practitioner, Scheduling, Web, …)
   depends **only on the contract in `BuildingBlocks`**, never on Platform; an architecture test pins it.
   The catalogue is a system reference, not an aggregate: `ITenantOwned` does not apply. A teacher's or
   a space's own entries are tenant data and stay in their own modules.
2. **Shape.**
   - `CatalogueKind` — `Discipline`, `Amenity` (a closed set; a third kind is a code change on purpose).
   - `CatalogueEntry(Key, Kind, Group?, Family?, NameUk, NameEn, Synonyms, Presentation, Detail)`:
     - `Key` — the stable identifier. For disciplines it **is** the stored name (`Vinyasa`); new entries
       get a slug (`music.violin`). Never localised, never renamed.
     - `Group` / `Family` — D48's five amenity groups; D49's direction → family. Optional.
     - `Synonyms` — uk and en, for search (D49-D10). Search matches **the name (uk and en) and the
       synonyms**, so a synonym is an *additional* spelling only: the loader refuses one that repeats the
       entry's own name (#7744).
     - `Pinned` — optional 1–8, unique per kind: the entry's place in the short list a picker shows before
       «all» (the owner's top-8 of the amenity filter, #7746). The list is catalogue data, not code.
     - `Presentation` — an element colour for a discipline (D49-D9) or an icon key (the Solar registry
       names, `docs/product/icon-adapter-solar-registry.md`) for an amenity. One field, two cases.
     - `Detail` — `None`, `Hours`, `Minutes`, `Floor`, `Choice(options)`, or `Shelter` (where, minutes,
       what we do on an alarm). The detail's **value** is data of the owner and lives in the owning
       aggregate (#7664); the catalogue only says which kind an entry takes.
   - `ICatalogueReader` — `Get(kind)`, `TryGet(kind, key)`, `Search(kind, text, culture)`, groups in their
     declared order. Singleton, loaded once, immutable, fail-fast on a malformed document (as today).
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

## Owner answers (2026-10-14)

1. **Placement** — contract in `BuildingBlocks`, loader and implementation in `Platform` (decision 1).
2. **Keys** — `power.generator` form, the group is a separate `group` field and the source of truth
   about grouping; a key is permanent, its prefix is only a namespace. The 67 existing disciplines keep
   their stored name as the key (D49 §2a-1) and are an explicitly listed exception to the key format
   `^[a-z0-9]+(\.[a-z0-9_]+)+$`, which every new entry must match; keys are unique in the catalogue.
3. **English names** — until #7667 (taxonomy v4) the English name of a discipline equals its key; #7667
   fills `nameEn` for every entry including the 67, after which the key fallback applies only to an
   owner's own entry.
