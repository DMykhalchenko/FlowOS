// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Places;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Domain;

public sealed class PlaceAmenitiesTests
{
    private static readonly TenantId TenantId = new(Guid.NewGuid());
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    [Fact]
    public void SetAmenities_ReplacesTheWholeSet_AndRaisesOneEvent()
    {
        var place = PlaceCharacteristics.Create(TenantId);
        place.SetAmenities([PlaceAmenity.Plain("comfort.shower")], [OwnAmenity.Create("Чайна кімната", "comfort")], "owner", Now);

        place.SetAmenities([PlaceAmenity.WithHours("power.generator", 6)], [], "owner", Now);

        Assert.Equal("power.generator", Assert.Single(place.Amenities).Key);
        Assert.Empty(place.OwnAmenities);
        Assert.Equal(2, place.DomainEvents.OfType<PlaceAmenitiesUpdated>().Count());
    }

    [Fact]
    public void SetAmenities_EmptyIsValid_NoOpinion()
    {
        var place = PlaceCharacteristics.Create(TenantId);

        place.SetAmenities([], [], "owner", Now);

        Assert.Empty(place.Amenities);
    }

    [Fact]
    public void SetAmenities_DuplicateKey_IgnoringCase_IsRefused()
    {
        var place = PlaceCharacteristics.Create(TenantId);

        var ex = Assert.Throws<InvalidOperationException>(() => place.SetAmenities(
            [PlaceAmenity.Plain("comfort.shower"), PlaceAmenity.Plain("COMFORT.SHOWER")], [], "owner", Now));
        Assert.Equal("place.amenity_duplicate", ex.Message);
    }

    [Fact]
    public void SetAmenities_MoreThanTenOwn_IsRefused()
    {
        var place = PlaceCharacteristics.Create(TenantId);
        var own = Enumerable.Range(1, 11).Select(i => OwnAmenity.Create($"Своє {i}", null)).ToList();

        var ex = Assert.Throws<InvalidOperationException>(() => place.SetAmenities([], own, "owner", Now));
        Assert.Equal("place.own_amenities_limit", ex.Message);
    }

    [Fact]
    public void SetAmenities_TenOwn_IsTheLimitAndAllowed()
    {
        var place = PlaceCharacteristics.Create(TenantId);
        var own = Enumerable.Range(1, 10).Select(i => OwnAmenity.Create($"Своє {i}", null)).ToList();

        place.SetAmenities([], own, "owner", Now);

        Assert.Equal(10, place.OwnAmenities.Count);
    }

    [Fact]
    public void SetAmenities_DuplicateOwnText_IgnoringCase_IsRefused()
    {
        var place = PlaceCharacteristics.Create(TenantId);

        var ex = Assert.Throws<InvalidOperationException>(() => place.SetAmenities(
            [], [OwnAmenity.Create("Піаніно", null), OwnAmenity.Create("піаніно", "props")], "owner", Now));
        Assert.Equal("place.own_amenity_duplicate", ex.Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void OwnAmenity_BlankText_IsRefused(string text) =>
        Assert.Equal("place.own_amenity_text_required",
            Assert.Throws<InvalidOperationException>(() => OwnAmenity.Create(text, null)).Message);

    [Fact]
    public void OwnAmenity_ThirtyCharactersFit_ThirtyOneDoNot()
    {
        Assert.Equal(30, OwnAmenity.Create(new string('а', 30), null).Text.Length);
        Assert.Equal("place.own_amenity_text_too_long",
            Assert.Throws<InvalidOperationException>(() => OwnAmenity.Create(new string('а', 31), null)).Message);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(25)]
    public void Hours_OutsideSanityBounds_IsRefused(int hours) =>
        Assert.Equal("place.amenity_hours_invalid",
            Assert.Throws<InvalidOperationException>(() => PlaceAmenity.WithHours("power.generator", hours)).Message);

    [Fact]
    public void Shelter_NeedsWhereAndMinutesTogether()
    {
        var full = PlaceAmenity.Shelter(
            "safety.shelter", "підвал за двором", 4, ShelterAlarmOutcome.PauseAndShelter, "ідемо в укриття");
        Assert.Equal(4, full.ShelterMinutes);
        Assert.Equal(ShelterAlarmOutcome.PauseAndShelter, full.ShelterOutcome);
        Assert.Equal(45, full.ShelterTransferAfterMinutes);

        Assert.Equal("place.amenity_shelter_incomplete",
            Assert.Throws<InvalidOperationException>(() =>
                PlaceAmenity.Build("safety.shelter", null, null, null, "підвал", null, null, null, null)).Message);
        Assert.Equal("place.amenity_shelter_incomplete",
            Assert.Throws<InvalidOperationException>(() =>
                PlaceAmenity.Build("safety.shelter", null, null, null, null, 4, null, null, null)).Message);
        Assert.Equal("place.amenity_shelter_incomplete",
            Assert.Throws<InvalidOperationException>(() =>
                PlaceAmenity.Build("safety.shelter", null, null, null, null, null, ShelterAlarmOutcome.Cancel, null, null)).Message);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(30, true)]
    [InlineData(-1, false)]
    [InlineData(31, false)]
    public void ShelterMinutes_AreZeroToThirty_ZeroMeansInsideTheBuilding(int minutes, bool valid)
    {
        if (valid)
            Assert.Equal(minutes, PlaceAmenity.Shelter("safety.shelter", "підвал", minutes).ShelterMinutes);
        else
            Assert.Equal("place.amenity_shelter_minutes_invalid",
                Assert.Throws<InvalidOperationException>(() => PlaceAmenity.Shelter("safety.shelter", "підвал", minutes)).Message);
    }

    [Fact]
    public void ADeclaredShelter_DefaultsToPauseAndShelter_With45MinutesToTransfer()
    {
        var shelter = PlaceAmenity.Shelter("safety.shelter", "підвал", 2);

        Assert.Equal(ShelterAlarmOutcome.PauseAndShelter, shelter.ShelterOutcome);
        Assert.Equal(45, shelter.ShelterTransferAfterMinutes);
    }

    [Fact]
    public void TheTransferThreshold_BelongsToPauseAndShelterOnly_AndIsBounded()
    {
        Assert.Equal(90, PlaceAmenity.Shelter("safety.shelter", "підвал", 2, ShelterAlarmOutcome.PauseAndShelter, null, 90)
            .ShelterTransferAfterMinutes);
        Assert.Null(PlaceAmenity.Shelter("safety.shelter", "підвал", 2, ShelterAlarmOutcome.ContinueOnSite)
            .ShelterTransferAfterMinutes);
        Assert.Equal("place.amenity_shelter_transfer_invalid",
            Assert.Throws<InvalidOperationException>(() =>
                PlaceAmenity.Shelter("safety.shelter", "підвал", 2, ShelterAlarmOutcome.Cancel, null, 45)).Message);
        Assert.Equal("place.amenity_shelter_transfer_invalid",
            Assert.Throws<InvalidOperationException>(() =>
                PlaceAmenity.Shelter("safety.shelter", "підвал", 2, null, null, 241)).Message);
    }

    [Fact]
    public void ShelterNote_IsCappedAtThreeHundred_AndAnUndefinedOutcomeIsRefused()
    {
        Assert.Equal(300, PlaceAmenity.Shelter("safety.shelter", "підвал", 3, null, new string('я', 300)).ShelterNote!.Length);
        Assert.Equal("place.amenity_text_invalid",
            Assert.Throws<InvalidOperationException>(() =>
                PlaceAmenity.Shelter("safety.shelter", "підвал", 3, null, new string('я', 301))).Message);
        Assert.Equal("place.amenity_shelter_outcome_invalid",
            Assert.Throws<InvalidOperationException>(() =>
                PlaceAmenity.Shelter("safety.shelter", "підвал", 3, (ShelterAlarmOutcome)99)).Message);
    }

    [Fact]
    public void TwoDetailsOnOneAmenity_AreRefused() =>
        Assert.Equal("place.amenity_detail_ambiguous",
            Assert.Throws<InvalidOperationException>(() =>
                PlaceAmenity.Build("access.lift", 3, 2, null, null, null, null, null, null)).Message);
}
