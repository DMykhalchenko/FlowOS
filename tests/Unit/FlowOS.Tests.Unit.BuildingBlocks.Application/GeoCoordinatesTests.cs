using FlowOS.BuildingBlocks.Domain.Geo;
using Xunit;

namespace FlowOS.Tests.Unit.BuildingBlocks.Application;

public class GeoCoordinatesTests
{
    [Fact]
    public void Create_ValidPair_RoundTrips()
    {
        var coordinates = GeoCoordinates.Create(50.4501, 30.5234);

        Assert.Equal(50.4501, coordinates.Latitude);
        Assert.Equal(30.5234, coordinates.Longitude);
    }

    [Theory]
    [InlineData(90, 180)]
    [InlineData(-90, -180)]
    public void Create_AcceptsRangeBoundaries(double latitude, double longitude)
    {
        var coordinates = GeoCoordinates.Create(latitude, longitude);

        Assert.Equal(latitude, coordinates.Latitude);
        Assert.Equal(longitude, coordinates.Longitude);
    }

    [Theory]
    [InlineData(91)]
    [InlineData(-91)]
    public void Create_OutOfRangeLatitude_Throws(double latitude)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => GeoCoordinates.Create(latitude, 30.5234));

        Assert.Equal("geo.latitude_out_of_range", ex.Message);
    }

    [Theory]
    [InlineData(181)]
    [InlineData(-181)]
    public void Create_OutOfRangeLongitude_Throws(double longitude)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => GeoCoordinates.Create(50.4501, longitude));

        Assert.Equal("geo.longitude_out_of_range", ex.Message);
    }

    [Fact]
    public void CreateOptional_BothNull_IsNull()
    {
        Assert.Null(GeoCoordinates.CreateOptional(null, null));
    }

    [Fact]
    public void CreateOptional_BothPresent_IsPair()
    {
        var coordinates = GeoCoordinates.CreateOptional(50.4501, 30.5234);

        Assert.Equal(GeoCoordinates.Create(50.4501, 30.5234), coordinates);
    }

    [Theory]
    [InlineData(50.4501, null)]
    [InlineData(null, 30.5234)]
    public void CreateOptional_HalfPair_Throws(double? latitude, double? longitude)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => GeoCoordinates.CreateOptional(latitude, longitude));

        Assert.Equal("geo.incomplete_pair", ex.Message);
    }

    [Fact]
    public void CreateOptional_OutOfRangePair_ThrowsRangeError()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => GeoCoordinates.CreateOptional(91, 30.5234));

        Assert.Equal("geo.latitude_out_of_range", ex.Message);
    }

    [Fact]
    public void DistanceKm_SamePoint_IsZero()
    {
        var point = GeoCoordinates.Create(50.4501, 30.5234);

        Assert.Equal(0, point.DistanceKm(point), precision: 6);
    }

    [Fact]
    public void DistanceKm_IsSymmetric()
    {
        var a = GeoCoordinates.Create(50.4501, 30.5234); // Kyiv
        var b = GeoCoordinates.Create(49.8397, 24.0297); // Lviv

        Assert.Equal(a.DistanceKm(b), b.DistanceKm(a), precision: 9);
    }

    [Fact]
    public void DistanceKm_KyivToLviv_MatchesKnownGreatCircleDistance()
    {
        // Known great-circle distance Kyiv <-> Lviv is ~470km.
        var kyiv = GeoCoordinates.Create(50.4501, 30.5234);
        var lviv = GeoCoordinates.Create(49.8397, 24.0297);

        var distance = kyiv.DistanceKm(lviv);

        Assert.InRange(distance, 465, 475);
    }
}
