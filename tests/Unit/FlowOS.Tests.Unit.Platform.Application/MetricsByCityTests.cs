using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.Modules.Platform.Application.PlatformAdmin;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// DEC-316 / #7581 L1 — a city below the threshold is never shown by name, and the read model carries no identity.
public sealed class MetricsByCityTests
{
    private static readonly City Kyiv = new("kyiv", "Київ", "у Києві", ["Kyiv"]);
    private static readonly City Lviv = new("lviv", "Львів", "у Львові", ["Lviv"]);

    private sealed class FakeCities : ICityReference
    {
        public IReadOnlyList<City> All { get; } = [Kyiv, Lviv];
        public bool TryGetBySlug(string slug, out City city) { city = All.FirstOrDefault(c => c.Slug == slug)!; return city is not null; }
        public bool TryResolveLocality(string? locality, out City city)
        {
            city = All.FirstOrDefault(c => c.NameUk == locality || c.Aliases.Contains(locality ?? string.Empty))!;
            return city is not null;
        }
    }

    private static SpaceMetricsInput Space(string? locality, int bookings = 0, bool pro = false) => new(locality, bookings, pro);

    [Fact]
    public void ACityWithThreeSpaces_IsShownByName_WithItsSums()
    {
        var rows = MetricsByCity.Fold([Space("Київ", 4, true), Space("Kyiv", 1), Space("Київ", 2, true)], new FakeCities());

        var row = Assert.Single(rows);
        Assert.Equal("kyiv", row.CitySlug);
        Assert.Equal("Київ", row.CityNameUk);
        Assert.Equal(3, row.Spaces);
        Assert.Equal(7, row.Bookings);
        Assert.Equal(2, row.ProSpaces);
        Assert.False(row.IsOtherCities);
    }

    [Fact]
    public void ACityWithTwoSpaces_IsNotNamed_AndFoldsIntoOtherCities_WhichAreShownOnceThereAreThree()
    {
        var rows = MetricsByCity.Fold([Space("Львів", 5, true), Space("Lviv", 3), Space(null, 1)], new FakeCities());

        var row = Assert.Single(rows);
        Assert.True(row.IsOtherCities);
        Assert.Null(row.CitySlug);
        Assert.Null(row.CityNameUk);
        Assert.Equal(3, row.Spaces);
        Assert.Equal(9, row.Bookings);
        Assert.Equal(1, row.ProSpaces);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void OtherCities_HoldingFewerThanThreeSpaces_IsLeftOut_SoNoRowIsOneSpacesFigures(int smallSpaces)
    {
        var spaces = Enumerable.Range(0, smallSpaces).Select(_ => Space("Львів", 5, true)).ToList();

        Assert.Empty(MetricsByCity.Fold(spaces, new FakeCities()));
    }

    [Fact]
    public void AnUnresolvedLocality_NamesNoCity_AndJoinsTheSmallCitiesInOneRow()
    {
        var rows = MetricsByCity.Fold(
            [Space("Київ"), Space("Київ"), Space("Київ"), Space("Львів", 2), Space("Невідоме село", 1), Space(null, 4)],
            new FakeCities());

        Assert.Equal(2, rows.Count);
        Assert.Equal("kyiv", rows[0].CitySlug);
        Assert.True(rows[1].IsOtherCities);
        Assert.Equal(3, rows[1].Spaces);
        Assert.Equal(7, rows[1].Bookings);
    }

    [Fact]
    public void NamedCities_AreOrderedBySpaces_AndOtherCitiesIsLast()
    {
        var spaces = new List<SpaceMetricsInput>();
        spaces.AddRange(Enumerable.Repeat(Space("Львів"), 3));
        spaces.AddRange(Enumerable.Repeat(Space("Київ"), 4));
        spaces.AddRange(Enumerable.Repeat(Space(null), 3));

        var rows = MetricsByCity.Fold(spaces, new FakeCities());

        Assert.Equal(["kyiv", "lviv", null], rows.Select(r => r.CitySlug));
    }

    [Fact]
    public void NoSpaces_GiveNoRows()
    {
        Assert.Empty(MetricsByCity.Fold([], new FakeCities()));
    }

    [Fact]
    public void TheReadModelTypes_CarryNoIdentity()
    {
        foreach (var type in new[] { typeof(SpaceMetricsInput), typeof(CityMetricsRow) })
        {
            var names = type.GetProperties().Select(p => p.Name).ToList();
            Assert.DoesNotContain(names, n => n.Contains("Id", StringComparison.Ordinal) && !n.Equals("Pro", StringComparison.Ordinal)
                || n.Contains("Name", StringComparison.Ordinal) && !n.Equals("CityNameUk", StringComparison.Ordinal)
                || n.Contains("Student", StringComparison.Ordinal) || n.Contains("Phone", StringComparison.Ordinal)
                || n.Contains("Email", StringComparison.Ordinal));
        }
    }
}
