// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Geo;

// #3537 — one address suggestion, as our own endpoint returns it. Coordinates travel WITH the suggestion
// because Photon answers the whole query in one response; there is no second "fetch the details of the
// chosen place" call to make, so resolving a pick needs no server round-trip and no server-side session
// state keyed on a query the user has already typed past.
public sealed record GeoSuggestion(
    string PlaceId,
    string Main,
    string Secondary,
    string Street,
    string Locality,
    double? Latitude,
    double? Longitude);
