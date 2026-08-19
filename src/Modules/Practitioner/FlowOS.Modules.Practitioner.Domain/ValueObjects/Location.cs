// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Practitioner.Domain.ValueObjects;

public readonly record struct Location
{
    private const int MaxCityLength = 120;

    public string City { get; }

    public Location(string city)
    {
        if (string.IsNullOrWhiteSpace(city))
            throw new InvalidOperationException("practitioner.location_city_required");

        var trimmed = city.Trim();
        if (trimmed.Length > MaxCityLength)
            throw new InvalidOperationException("practitioner.location_city_too_long");

        City = trimmed;
    }
}
