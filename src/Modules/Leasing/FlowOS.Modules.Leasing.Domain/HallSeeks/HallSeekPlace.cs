// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Leasing.Domain.HallSeeks;

// «Де» of a hall request: a city and, optionally, one of its districts, both slugs of config/catalogues/cities.json. A host sees the
// request by the CITY only (D52-X63t, as D52-X63q): the district is shown, never matched. Whether the slugs exist is a question about
// the catalogue, so the command asks it; the domain holds the shape.
public readonly record struct HallSeekPlace(string CitySlug, string? DistrictSlug);
