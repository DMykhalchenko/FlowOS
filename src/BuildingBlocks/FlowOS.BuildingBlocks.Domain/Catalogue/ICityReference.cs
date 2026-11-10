// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Domain.Catalogue;

/// <summary>
/// The small system reference of cities the class catalogue has pages for (ADR-0027 shape: contract here, loader and data in
/// Platform). <c>Tenant.AddressLocality</c> is free text from a geocoder, so a locality is matched against a city's name and
/// aliases; one that matches nothing has no catalogue page and is never transliterated on the fly (§4.1).
/// </summary>
public interface ICityReference
{
    /// <summary>The URL segment that stands for online classes, not a city. A city may never take it.</summary>
    const string OnlineSlug = "online";

    IReadOnlyList<City> All { get; }

    bool TryGetBySlug(string slug, out City city);

    /// <summary>The city a free-text locality names, or false (the caller logs it, once, and lists the class nowhere).</summary>
    bool TryResolveLocality(string? locality, out City city);
}
