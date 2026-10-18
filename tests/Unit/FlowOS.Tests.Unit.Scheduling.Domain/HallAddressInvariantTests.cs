// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Scheduling.Domain.Entities;
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Domain;

// DEC-229 item 9 (owner 2026-10-18): one address per space. The halls of a studio share its address, shelter
// and conditions, so a Hall must not grow a place of its own — that would let two halls of one space stand at
// different addresses, which the owner ruled is a different space.
public sealed class HallAddressInvariantTests
{
    private static readonly string[] PlaceWords =
        ["address", "street", "locality", "city", "coordinates", "latitude", "longitude", "location", "shelter", "amenities", "nearby"];

    // Whole PascalCase words, not substrings: "Capacity" contains "city" and is not a place.
    private static List<string> PlaceMembersOf(Type type)
        => [.. type.GetProperties()
            .Select(p => p.Name)
            .Where(n => Regex.Matches(n, "[A-Z][a-z0-9]*").Any(w => PlaceWords.Contains(w.Value.ToLowerInvariant())))];

    [Fact]
    public void Hall_HasNoMemberThatDescribesAPlace()
        => Assert.Empty(PlaceMembersOf(typeof(Hall)));

    // The control: a type that does carry a place must be seen, or the empty result above proves nothing.
    [Fact]
    public void TheCheckCanSeeAPlace_OnATypeThatCarriesOne()
        => Assert.Equal(["StreetAddress", "AddressLocality"], PlaceMembersOf(typeof(AHallWithAPlace)));

    private sealed class AHallWithAPlace
    {
        public string Name { get; set; } = "";
        public string? StreetAddress { get; set; }
        public string? AddressLocality { get; set; }
    }
}
