// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Relationships.Domain.ValueObjects;

// «Де» of a «Шукаю» request (D52-X63a): a city and, optionally, one of its districts, both slugs of config/catalogues/cities.json
// — the reference spaces pick from. A slug, not a TenantId: the request stays a person's object. Whether the slugs exist is a
// question about the catalogue, so the command asks it; online is a format here, not a place (board SeekFormGeneral).
public readonly record struct SeekPlace(string CitySlug, string? DistrictSlug);
