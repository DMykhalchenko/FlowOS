// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Places;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// The jsonb conversion is what the database stores. It is exercised through the model's own converter,
// so a change to the mapping is what fails here — no connection is opened.
public sealed class PlaceAmenitiesStorageTests
{
    private static Microsoft.EntityFrameworkCore.Metadata.IProperty Property(string name)
    {
        var options = new DbContextOptionsBuilder<PlatformDbContext>()
            .UseNpgsql("Host=localhost;Database=none").Options;
        using var context = new PlatformDbContext(options);
        return context.Model.FindEntityType(typeof(PlaceCharacteristics))!.FindProperty(name)!;
    }

    [Fact]
    public void Amenities_RoundTripThroughTheStoredShape_KeepingEveryDetail()
    {
        var converter = Property(nameof(PlaceCharacteristics.Amenities)).GetValueConverter()!;
        IReadOnlyList<PlaceAmenity> source =
        [
            PlaceAmenity.Plain("comfort.shower"),
            PlaceAmenity.WithHours("power.generator", 6),
            PlaceAmenity.WithFloor("access.lift", 3),
            PlaceAmenity.WithChoice("comfort.parking", "paid"),
            PlaceAmenity.Shelter(
                "safety.shelter", "підвал за двором", 0, ShelterAlarmOutcome.ContinueOnSite, "продовжуємо внизу"),
        ];

        var json = (string)converter.ConvertToProvider(source)!;
        var back = (IReadOnlyList<PlaceAmenity>)converter.ConvertFromProvider(json)!;

        Assert.Equal(source, back);
    }

    [Fact]
    public void OwnAmenities_RoundTrip()
    {
        var converter = Property(nameof(PlaceCharacteristics.OwnAmenities)).GetValueConverter()!;
        IReadOnlyList<OwnAmenity> source = [OwnAmenity.Create("Чайна кімната", "comfort"), OwnAmenity.Create("Піаніно", null)];

        var back = (IReadOnlyList<OwnAmenity>)converter.ConvertFromProvider(converter.ConvertToProvider(source))!;

        Assert.Equal(source, back);
    }

    [Fact]
    public void EmptyArray_IsTheMigrationsDefault_AndReadsAsEmpty()
    {
        var converter = Property(nameof(PlaceCharacteristics.Amenities)).GetValueConverter()!;

        Assert.Empty((IReadOnlyList<PlaceAmenity>)converter.ConvertFromProvider("[]")!);
    }

    [Fact]
    public void AStoredRowOutsideTodaysBounds_StillReads_AReadNeverThrows()
    {
        var converter = Property(nameof(PlaceCharacteristics.Amenities)).GetValueConverter()!;

        var back = (IReadOnlyList<PlaceAmenity>)converter.ConvertFromProvider(
            """[{"Key":"power.generator","Hours":99,"Floor":null,"Choice":null,"ShelterWhere":null,"ShelterMinutes":null,"ShelterOnAlarm":null}]""")!;

        Assert.Equal(99, Assert.Single(back).Hours);
    }

    [Fact]
    public void ALegacyFreeTextAlarmLine_ReadsAsTheNote_CutToTheLimit_NeverThrowing()
    {
        var converter = Property(nameof(PlaceCharacteristics.Amenities)).GetValueConverter()!;
        var legacy = new string('x', 450);

        var back = Assert.Single((IReadOnlyList<PlaceAmenity>)converter.ConvertFromProvider(
            $$"""[{"Key":"safety.shelter","Hours":null,"Floor":null,"Choice":null,"ShelterWhere":"підвал","ShelterMinutes":2,"ShelterOnAlarm":"{{legacy}}"}]""")!);

        Assert.Null(back.ShelterOutcome);
        Assert.Equal(PlaceAmenity.MaxNoteLength, back.ShelterNote!.Length);
    }

    [Theory]
    [InlineData("PauseUntilAllClear", ShelterAlarmOutcome.PauseAndShelter)]
    [InlineData("ContinueInShelter", ShelterAlarmOutcome.PauseAndShelter)] // protective reading, not ContinueOnSite
    [InlineData("Cancelled", ShelterAlarmOutcome.Cancel)]
    public void AnOutcomeStoredUnderTheOldName_StillReadsAsItsRule(string stored, ShelterAlarmOutcome expected)
    {
        var converter = Property(nameof(PlaceCharacteristics.Amenities)).GetValueConverter()!;

        var back = Assert.Single((IReadOnlyList<PlaceAmenity>)converter.ConvertFromProvider(
            $$"""[{"Key":"safety.shelter","ShelterWhere":"підвал","ShelterMinutes":2,"ShelterOutcome":"{{stored}}"}]""")!);

        Assert.Equal(expected, back.ShelterOutcome);
        Assert.Equal(
            expected == ShelterAlarmOutcome.PauseAndShelter ? PlaceAmenity.DefaultTransferAfterMinutes : null,
            back.ShelterTransferAfterMinutes);
    }

    [Fact]
    public void TheEnumsNamesAndNumbers_ArePinned_BecauseTheyArePersisted()
    {
        // The outcome is stored by NAME in a jsonb column: renaming a value orphans every stored row that
        // holds the old one. Renaming is a decision with a read-compatibility line in StoredAmenity.ToDomain.
        Assert.Equal(
            ["PauseAndShelter=1", "ContinueOnSite=2", "Cancel=3"],
            Enum.GetValues<ShelterAlarmOutcome>().Select(v => $"{v}={(int)v}"));
    }

    [Fact]
    public void AnUnknownStoredOutcome_ReadsAsNone_NeverThrowing()
    {
        var converter = Property(nameof(PlaceCharacteristics.Amenities)).GetValueConverter()!;

        var back = Assert.Single((IReadOnlyList<PlaceAmenity>)converter.ConvertFromProvider(
            """[{"Key":"safety.shelter","ShelterWhere":"підвал","ShelterMinutes":2,"ShelterOutcome":"FromTheFuture"}]""")!);

        Assert.Null(back.ShelterOutcome);
    }

    [Fact]
    public void Nearby_RoundTripsByName_AndAnUnknownKindIsDroppedNotThrown()
    {
        var converter = Property(nameof(PlaceCharacteristics.Nearby)).GetValueConverter()!;
        IReadOnlyList<PlaceNearby> source =
        [
            PlaceNearby.AtDistance(PlaceNearbyKind.Metro, 400),
            PlaceNearby.At(PlaceNearbyKind.Shelter, PlaceNearbyPlace.InYard),
        ];

        var json = (string)converter.ConvertToProvider(source)!;
        var back = (IReadOnlyList<PlaceNearby>)converter.ConvertFromProvider(json)!;

        Assert.Equal(source, back);
        Assert.Contains("\"Metro\"", json);
        var withUnknown = (IReadOnlyList<PlaceNearby>)converter.ConvertFromProvider(
            """[{"Kind":"Parking","Metres":10,"Place":null},{"Kind":"Metro","Metres":90000,"Place":null}]""")!;
        Assert.Equal(90000, Assert.Single(withUnknown).Metres);
        var withUnknownPlace = (IReadOnlyList<PlaceNearby>)converter.ConvertFromProvider("""[{"Kind":"Shelter","Metres":null,"Place":"OnRoof"}]""")!;
        Assert.Empty(withUnknownPlace);
    }

    [Fact]
    public void Nearby_EmptyArray_IsTheMigrationsDefault_AndReadsAsEmpty()
    {
        var converter = Property(nameof(PlaceCharacteristics.Nearby)).GetValueConverter()!;

        Assert.Empty((IReadOnlyList<PlaceNearby>)converter.ConvertFromProvider("[]")!);
    }
}
